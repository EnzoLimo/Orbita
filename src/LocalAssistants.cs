using System.Text.Json.Serialization;

namespace Orbita;

internal record Helper(string Id,string Name,string Guide,string[] Members)
{
    public string Label {get;init;}="";
    public string Color {get;init;}="";
    public string Shape {get;init;}="";
    public string Face {get;init;}="";
    public string Background {get;init;}="";
    public string Folder {get;init;}="";
    public bool Notifications {get;init;}=true;
}
internal record Project(string Id,string Title,string Guide);
internal record Dialogue(string Who,string Text,DateTime When,string[] Files)
{
    public string Id {get;init;}=LocalDesk.Id();
    public int Version {get;init;}=1;
    public string Kind {get;init;}="text";
}
internal record ThreadLog(string Id,string Owner,string Title,string Project,string State,List<Dialogue> Entries,bool Seen=false)
{
    public string Folder {get;init;}="";
    public string Origin {get;init;}="";
    public int Base {get;init;}
    public string LastDecision {get;init;}="";
    public string DecisionEntry {get;init;}="";
    public string LastSeen {get;init;}="";
    public string Draft {get;init;}="";
    public string Preset {get;init;}="equilibrado";
    public DateTime Created {get;init;}=DateTime.Now;
    [JsonIgnore] public DateTime Updated=>Entries.LastOrDefault()?.When??Created;
    [JsonIgnore] public int Sequence=>Base+Entries.Count;
    public ThreadLog Append(params Dialogue[] rows)
    {
        int skip=Math.Max(0,Entries.Count+rows.Length-40);
        return this with{Entries=Entries.Concat(rows).Skip(skip).ToList(),Base=Base+skip};
    }
}

internal sealed partial class LocalDesk
{
    public List<Helper> Helpers {get;set;}=[new("general","General","Responde de forma clara.",[]),
        new("codigo","Código","Analiza el código y propón cambios comprobables. No afirmes haber ejecutado herramientas.",[])];
    public List<Project> Projects {get;set;}=[];
    public List<ThreadLog> Threads {get;set;}=[];
    public string OpenThread {get;set;}="";
    public string LocalDraft {get;set;}="";
    public string DefaultPreset {get;set;}="equilibrado";
    [JsonIgnore] public Dictionary<string,byte[]> LastImages {get;}=[];
    [JsonIgnore] internal int Reconnects {get;private set;}
    internal LocalDesk Snapshot()
    {
        var frozen=(LocalDesk)MemberwiseClone();
        frozen.Helpers=[..Helpers];frozen.Threads=[..Threads];frozen.Projects=[..Projects];frozen.Sent=[..Sent];
        frozen.Lists=[..Lists];frozen.Items=[..Items];frozen.TaskHistory=[..TaskHistory];
        frozen.Papers=[..Papers];frozen.PaperHistory=[..PaperHistory];frozen.Snapshots=new(Snapshots);
        frozen.Meetings=[..Meetings];frozen.Commitments=[..Commitments];
        frozen.Flows=Flows.Select(f=>f.Snapshot()).ToList();
        return frozen;
    }
    internal Helper HelperOf(string term)=>term==""?Helpers[0]:Pick(Helpers,term,x=>x.Id,x=>x.Name,"asistente");
    internal static string ThreadTitle(ThreadLog item)=>$"{item.Title} · {item.State}  [{item.Id}]";
    internal static string ThreadText(ThreadLog item,int limit=30)=>ThreadTitle(item)+"\n\n"+Join(item.Entries.TakeLast(limit).Select(x=>x.Who+"\n"+x.Text));
    internal static string ProfileText(Helper item)=>$"{item.Name}  [{item.Id}]\n{item.Guide}"+
        (item.Members.Length==0?"":"\nMiembros · "+string.Join(", ",item.Members))+
        string.Concat(new[]{("Etiqueta",item.Label),("Carpeta",item.Folder),("Color",item.Color),("Forma",item.Shape),("Fondo",item.Background),("Cara",item.Face)}
            .Where(v=>v.Item2!="").Select(v=>"\n"+v.Item1+" · "+v.Item2))+(item.Notifications?"":"\nAvisos desactivados");
    private static string Preset(string key,string fallback="equilibrado")=>TextUtil.Key(key) switch{
        ""=>fallback,"local" or "default" or "balanced" or "equilibrado" or "qwen3-vl" or "mente.gguf"=>"equilibrado",
        "rapido" or "fast" or "quick" or "low" or "lite"=>"rapido",
        "profundo" or "high" or "deep" or "max" or "quality"=>"profundo",
        _=>throw new InvalidOperationException("Elige un perfil de respuesta: rápido, equilibrado o profundo.")
    };
    internal static int TokenBudget(string profile)=>profile switch{"rapido"=>320,"profundo"=>1200,_=>800};
    private static string Origin(Args a)
    {
        string value=a.Get("from");
        if(value.Length>140||value.Any(char.IsControl))throw new InvalidOperationException("Origen inválido.");
        return value;
    }
    internal static bool IsSend(string id)=>id is "grokbot_send" or "grokbot_card_send" or "claude_start" or "cue_ask" or "cue_agents" or "cue_agent"
        or "manus_dispatch" or "claude_send" or "claude_answer" or "cue_reply" or "manus_send" or "manus_attach";
    private static DateTime? DayFilter(string day)
    {
        if(day=="")return null;
        if(TextUtil.Key(day) is "today" or "hoy")return DateTime.Today;
        if(TextUtil.Key(day) is "yesterday" or "ayer")return DateTime.Today.AddDays(-1);
        return DateTime.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var value)?
            value:throw new InvalidOperationException("Usa hoy, ayer o una fecha AAAA-MM-DD.");
    }
    public async Task<string> AssistantsAsync(string id,Args a,Resource? material,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask,List<ToolServer> servers,IAssistantView view,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!a.Flag("confirm",true)||!a.Flag("tap",true))throw new OperationCanceledException("La orden no está confirmada.");
        string origin=Origin(a);
        async Task Confirm(string title,string content)
        {
            await accept(title,(origin==""?"":"Origen · "+origin+"\n")+content);
            token.ThrowIfCancellationRequested();
        }
        string response=await Dispatch(id,a,material,Confirm,ask,servers,view,token);
        return origin==""?response:"Origen · "+origin+"\n"+response;
    }
    private async Task<string> Dispatch(string id,Args a,Resource? material,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask,List<ToolServer> servers,IAssistantView view,CancellationToken token)
    {
        a.Exclusive("agent","agent_id","bot","addressedAs","group");
        a.Exclusive("task_id","session_id","session","sid");
        a.Exclusive("project","project_id");
        string agentKey=a.Get("agent","agent_id","bot","addressedAs","group");
        string projectKey=a.Get("project_id","project");
        string threadKey=a.Get("task_id","sid","session_id","session","ref_task_id");
        string term=TextUtil.Key(a.Get("query"));
        string folder=a.Get("folder");
        var project=projectKey==""?null:Pick(Projects,projectKey,x=>x.Id,x=>x.Title,"proyecto");
        string message=a.Get("prompt","message","task","text","said","answers","draft");
        if(id is "cue_agents" or "cue_agent"&&message==""&&(material!=null||a.Has("files")))
            throw new InvalidOperationException("Indica un mensaje para procesar los adjuntos.");
        if(id is "cue_create_agent" or "claude_create_agent" or "grokbot_create" or "cue_edit_agent" or "cue_create_group" or "grokbot_card_group_create" or "grokbot_card_group_edit")
            return await ChangeHelper(id,a,accept,ask,token);
        if(IsSend(id)&&!(id is "cue_agents" or "cue_agent"&&message==""))
            return await SendLocal(id,a,material,accept,ask,servers,token);
        var aid=agentKey==""?"":HelperOf(agentKey).Id;
        var day=DayFilter(a.Get("day"));
        string status=TextUtil.Key(a.Get("status"));
        var sessions=Threads.Where(x=>(aid==""||x.Owner==aid)&&(project==null||project.Id==x.Project)&&
            (folder==""||TextUtil.Key(folder)==TextUtil.Key(x.Folder))&&(!day.HasValue||x.Updated.Date==day)&&
            (term==""||TextUtil.Key(x.Title+" "+x.Id).Contains(term))&&(status is "" or "all"||TextUtil.Key(x.State)==status)).ToList();
        switch(id)
        {
            case "cue_agents":case "grokbot_list":
                return Join(Helpers.Where(x=>aid==""||x.Id==aid).Select(ProfileText));
            case "get_grokbots":return JsonSerializer.Serialize(Helpers.Select(h=>new{h.Id,h.Name,h.Label,h.Members,h.Notifications,h.Color,h.Shape}));
            case "cue_agent":case "cue_profile":case "grokbot_show":return ProfileText(HelperOf(agentKey));
            case "manus_projects":return Join(Projects.TakeLast(a.Number("limit",100,1,500)).Select(x=>$"{x.Title}  [{x.Id}]\n{x.Guide}"));
            case "manus_new_project":
                var added=new Project(Id(),a.Need("name").Limit(150),a.Get("instruction").Limit(1300));
                if(Projects.Count>=150||Projects.Any(p=>TextUtil.Key(p.Title)==TextUtil.Key(added.Title)))throw new InvalidOperationException("Límite de proyectos o nombre duplicado.");
                await accept("Nuevo proyecto",added.Title+"\n"+added.Guide);
                Projects.Add(added);
                return "Proyecto local · "+added.Title+"  ["+added.Id+"]";
            case "claude_help":case "grokbot_help":case "cue_help":
                return HelpPage(Operation.All[id].Group,a.Get("page"));
            case "claude_home":
                if(a.Has("prompt")||a.Has("draft"))
                {
                    string draft=string.Join("\n",new[]{a.Get("prompt"),a.Get("draft")}.Where(x=>x!="")).Limit(4000);
                    await accept("Guardar borrador de código",draft);LocalDraft=draft;
                }
                return "Borrador local\n"+LocalDraft+"\nSesiones recientes\n"+Join(Threads.TakeLast(5).Select(ThreadTitle));
            case "claude_skills":case "manus_skills":
                return Join(Operation.All.Values.Where(o=>o.Local&&o.Group==Operation.All[id].Group&&!Agent.IsCompanion(o.Id)).Select(o=>o.Id+" · "+string.Join(", ",o.Fields.Where(k=>!k.Contains("token")))));
            case "manus_model":
                string selected=Preset(a.Get("profile"),DefaultPreset);
                if(selected!=DefaultPreset){await accept("Cambiar presupuesto de respuesta local",selected+" · "+TokenBudget(selected)+" tokens");DefaultPreset=selected;}
                return $"Modelo local · mente.gguf · {selected} · {TokenBudget(selected)} tokens por respuesta.";
            case "cue_status":case "manus_status":case "grokbot_reconnect":
                if(id=="grokbot_reconnect")
                {
                    if(Helpers.Count==0||Threads.Any(t=>Helpers.All(h=>h.Id!=t.Owner)))throw new InvalidOperationException("Hay hilos sin un perfil válido.");
                    if(Threads.All(t=>t.Id!=OpenThread))OpenThread=Threads.LastOrDefault()?.Id??"";
                    Reconnects++;
                }
                string health="";
                if(a.Flag("probe")||id=="grokbot_reconnect")
                {
                    var bad=Threads.Count(t=>Helpers.All(h=>h.Id!=t.Owner)||t.Project!=""&&Projects.All(p=>p.Id!=t.Project));
                    health=$"\nReferencias no resueltas: {bad} · adjuntos en memoria: {LastImages.Count} · conectores habilitados: {servers.Count(s=>s.Enabled)}.";
                }
                return $"Espacio local · {Helpers.Count} perfiles · {Threads.Count} conversaciones · {Projects.Count} proyectos. Sin sesión remota."+health;
            case "claude_usage":return $"Uso local · {Threads.Count} sesiones · {Threads.Sum(x=>x.Entries.Count)} intervenciones guardadas · {Threads.Sum(x=>x.Entries.Sum(e=>e.Text.Length))} caracteres. Sin estimación de créditos.";
            case "claude_connectors":case "cue_connectors":case "manus_connectors":
                return await Connectors(a,servers,accept);
            case "manus_files":case "manus_creations":return Artifacts(id,a,sessions);
            case "claude_inbox":case "claude_recents":case "cue_activity":case "cue_inbox":case "cue_recent":case "manus_inbox":case "manus_history":
                return History(id,a,sessions);
            case "manus_compose":
                string draftText=a.Get("prompt");
                if(threadKey!=""||a.Has("ref_title"))
                {
                    var reference=Pick(Threads,threadKey!=""?threadKey:a.Need("ref_title"),x=>x.Id,x=>x.Title,"hilo");
                    if(a.Has("ref_title")&&a.Get("ref_title")!=reference.Title)throw new InvalidOperationException("El título no coincide con el hilo.");
                    draftText+="\nReferencia · "+reference.Title+"\n"+reference.Entries.LastOrDefault()?.Text.Limit(1500);
                }
                if(draftText!=""){await accept("Preparar borrador",draftText);LocalDraft=draftText.Limit(4000);}
                return Present(LocalDraft==""?"Escribe una petición y elige el proyecto.":LocalDraft,a);
        }
        var existing=Pick(sessions,threadKey,x=>x.Id,x=>x.Title,"conversación");
        return await ThreadAction(id,a,existing,accept,view,token);
    }
    private static string HelpPage(string group,string page)
    {
        var entries=Operation.All.Values.Where(o=>o.Group==group&&o.Local).ToList();
        if(page!=""&&!int.TryParse(page,out _))
        {
            var op=entries.SingleOrDefault(o=>o.Id==page||o.Id.EndsWith("_"+page,StringComparison.Ordinal))??throw new InvalidOperationException("No existe esa página de ayuda.");
            return op.Id+"\n"+op.Help+"\n"+op.Template();
        }
        int n=page==""?1:int.Parse(page);
        if(n<1||n>(entries.Count+5)/6)throw new InvalidOperationException("Página de ayuda fuera de rango.");
        return "Equipo local · página "+n+"\n"+Join(entries.Skip((n-1)*6).Take(6).Select(x=>x.Id+" · "+x.Help));
    }
    private static async Task<string> Connectors(Args a,List<ToolServer> servers,Func<string,string,Task> accept)
    {
        string op=a.Option("action",a.Has("set")?"set":"list","list","set","enable","disable","toggle");
        if(op!="list")
        {
            var server=Pick(servers,a.Need("set"),x=>x.Name,x=>x.Name,"servidor");
            bool enabled=op switch{"enable"=>true,"disable"=>false,"toggle"=>!server.Enabled,_=>a.Has("on")?a.Flag("on"):throw new InvalidOperationException("Indica on.")};
            if(a.Has("on")&&enabled!=a.Flag("on"))throw new InvalidOperationException("Instrucciones de conexión incompatibles.");
            using var validate=new ToolSession(server with{Enabled=true});
            await accept(enabled?"Habilitar conector local":"Deshabilitar conector local",server.Name+" · "+server.Url);
            if(!servers.Contains(server))throw new InvalidOperationException("El servidor cambió.");
            servers[servers.IndexOf(server)]=server with{Enabled=enabled};
        }
        else if(a.Has("on")||a.Has("set"))throw new InvalidOperationException("Elige set para cambiar el estado.");
        return Join(servers.Where(s=>s.Enabled).Select(x=>x.Name),"No hay conectores MCP locales habilitados.");
    }
}
