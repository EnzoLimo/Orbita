using System.Text.Json.Nodes;

namespace Orbita;

internal record Operation(string Group,string Id,string[] Fields)
{
    public static readonly string[] Groups=["googledocs","googletasks","circleback","bot","claude","cue","manus"];
    public static readonly string[] Labels=["Documentos","Tareas","Reuniones","Bots y grupos","Sesiones de código","Asistentes","Proyectos"];
    public static readonly Dictionary<string,Operation> All=Load();
    private static Dictionary<string,Operation> Load()
    {
        using var stream=typeof(Operation).Assembly.GetManifestResourceStream("Orbita.acciones.tsv")!;
        using var reader=new StreamReader(stream);
        var data=new Dictionary<string,Operation>(StringComparer.Ordinal);
        while(reader.ReadLine() is {} line)
        {
            var parts=line.Split('\t');
            var row=new Operation(parts[0],parts[1],parts[2].Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
            data.Add(row.Id,row);
        }
        return data;
    }
    public static readonly HashSet<string> Removed=new(StringComparer.Ordinal) {
        "claude_setup","cue_connect","cue_signin","cue_credits","manus_connect","manus_credits"
    };
    public bool Local=>!Removed.Contains(Id);
    public bool Cloud=>Group is "googledocs" or "googletasks";
    public string Owner=>Labels[Array.IndexOf(Groups,Group)];
    public string Help=>Id switch
    {
        "manus_publish" or "manus_share"=>"Exporta un archivo HTML o TXT al equipo. No genera enlaces públicos.",
        "claude_issues" or "claude_prs"=>"Consulta GitHub por Internet tras tu aprobación. En folder escribe propietario/repositorio público.",
        "cue_open"=>"Abre una URL HTTPS tras confirmación. Con copy en true solo prepara el enlace.",
        "grokbot_card_upload"=>"Adjunta el archivo al hilo local con el clip. No se sube a ningún servidor.",
        _ when Agent.IsViewer(Id)=>"Selecciona una ventana en Destino. La vista es local, dura hasta un minuto y se detiene con Esc.",
        _ when !Local=>"Vincula una herramienta compatible de un servidor MCP local en esta ficha. La operación requiere confirmación y acceso propio. Nunca se estiman créditos.",
        _ when Group=="circleback"=>"Trabaja con transcripciones importadas y acuerdos de este equipo.",
        _ when Cloud=>"Usa el espacio local o tu propia conexión de Google. Cada cambio requiere revisión.",
        _=>"Usa asistentes y sesiones del equipo. La conversación usa ChatGPT."
    };
    public string Template()
    {
        object? specific=Id switch
        {
            "googledocs_format"=>new{document="",font_size=12,font="Arial"},
            "googledocs_insert"=>new{document="",text="",position="end"},
            "googledocs_polish"=>new{document="",original="",replacement=""},
            "googletasks_update"=>new{task="",title=""},
            "googletasks_complete"=>new{task="",done=true},
            "googletasks_card_sort"=>new{list_id="",sort="title"},
            "cue_create_group"=>new{name="",agents=new[]{"general","codigo"}},
            "grokbot_card_group_create"=>new{groupName="",members=new[]{"general","codigo"}},
            "grokbot_card_upload"=>new{bot="general"},
            "circleback_card_run"=>new{tool="circleback_recap",args=new{meeting=""}},
            "claude_start" or "manus_dispatch" or "manus_send" or "manus_compose"=>new{prompt=""},
            "cue_ask" or "grokbot_send" or "grokbot_card_send"=>new{message=""},
            _=>null
        };
        if(specific!=null)return JsonSerializer.Serialize(specific,new JsonSerializerOptions{WriteIndented=true});
        Dictionary<string,object> example=[];
        foreach(string key in Fields.Where(k=>k is not ("token" or "reopen_token" or "cid" or "from" or "event_id" or "confirm" or "tap" or "disabled_mcp" or "disabled_plugins")))
        {
            if(example.Count>=5)break;
            example[key]=key switch {
                "done" or "include_completed"=>true,"limit"=>10,"days"=>7,"position"=>"end","format"=>"txt",
                "members" or "member_ids" or "agents" or "recipientIds"=>Array.Empty<string>(),
                "args"=>new {},_=>""
            };
        }
        return JsonSerializer.Serialize(example,new JsonSerializerOptions{WriteIndented=true});
    }
}
internal sealed class Args(JsonObject data)
{
    public string Get(params string[] names)
    {
        foreach(var name in names)
        {
            if(data[name] is not {} node)continue;
            string text=node.ToString();
            if(!string.IsNullOrWhiteSpace(text))return name is "content" or "text" or "after" or "before" or "passage" or "original" or "replacement"?text:text.Trim();
        }
        return "";
    }
    public string Need(params string[] keys)
    {
        string text=Get(keys);
        return text.Length==0?throw new InvalidOperationException($"Falta «{keys[0]}»."):text;
    }
    public bool Flag(string name,bool fallback=false)=>Get(name) is {Length:>0} s ? TextUtil.Key(s) switch {
        "true" or "si" or "1" or "hecha" or "completada"=>true,"false" or "no" or "0" or "pendiente"=>false,
        _=>throw new InvalidOperationException("Indica true o false para «"+name+"».")
    }:fallback;
    public int Number(string name,int fallback,int min,int max)=>Get(name) is {Length:>0} s?
        int.TryParse(s,out int n)&&n>=min&&n<=max?n:throw new InvalidOperationException($"«{name}» admite de {min} a {max}."):fallback;
    public string[] Many(params string[] names)
    {
        foreach(string key in names)
        {
            if(data[key] is JsonArray values)return values.Select(v=>v?.ToString().Trim()??"").Where(v=>v!="").ToArray();
            if(Get(key) is {Length:>0} value)return value.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        }
        return [];
    }
    public JsonObject Object(string name)=>data[name] as JsonObject??new();
    public JsonArray ArrayValue(string name)=>data[name] as JsonArray??[];
    public bool Has(string name)=>Get(name)!="";
    public bool Present(string name)=>data.ContainsKey(name);
    public IEnumerable<string> Supplied=>data.Select(x=>x.Key).Where(Has);
    public void Only(params string[] allowed)
    {
        foreach(string key in data.Select(x=>x.Key))
            if(!allowed.Contains(key))throw new InvalidOperationException("Campo no válido en este elemento · "+key);
    }
    public void Exclusive(params string[] keys)
    {
        if(keys.Count(Has)>1)throw new InvalidOperationException("Usa un solo campo entre "+string.Join(", ",keys)+".");
    }
    public string Option(string name,string fallback,params string[] values)
    {
        string key=TextUtil.Key(Get(name));
        if(key=="")return fallback;
        if(!values.Contains(key))throw new InvalidOperationException("Valor de «"+name+"» no admitido aquí. Opciones: "+string.Join(", ",values)+".");
        return key;
    }
    public Args[] Rows(string key)
    {
        if(data[key] is JsonObject obj)return [new(obj)];
        if(data[key] is JsonArray array)return array.Select(v=>v is JsonObject row?new Args(row):throw new InvalidOperationException("Usa objetos en "+key+".")).ToArray();
        if(Has(key))throw new InvalidOperationException("Usa un objeto o lista para "+key+".");
        return [];
    }
    public string Json=>data.ToJsonString(new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
    internal static void ValidateNested(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Array){foreach(var value in node.EnumerateArray())ValidateNested(value);return;}
        if(node.ValueKind!=JsonValueKind.Object)return;
        var fields=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in node.EnumerateObject())
        {
            var key=pair.Name.ToLowerInvariant().Replace("_","").Replace("-","");
            if(!fields.Add(pair.Name)||key is "token" or "reopentoken" or "accesstoken" or "refreshtoken" or "apikey" or "password" or "secret" or "clientsecret" or "authorization" or "cookie")
                throw new InvalidOperationException("Hay un campo repetido o una credencial en los argumentos.");
            ValidateNested(pair.Value);
        }
    }
    public static Args Parse(Operation operation,string input)
    {
        if(input.Length>100000)throw new InvalidOperationException("Utiliza adjuntos para el material extenso.");
        JsonObject root;
        try
        {
            using var document=JsonDocument.Parse(input,new JsonDocumentOptions{MaxDepth=12});
            if(document.RootElement.ValueKind!=JsonValueKind.Object)throw new JsonException();
            ValidateNested(document.RootElement);
            var seen=new HashSet<string>();
            foreach(var item in document.RootElement.EnumerateObject())
            {
                if(!seen.Add(item.Name))throw new InvalidOperationException("Campo repetido · "+item.Name);
                if(!operation.Fields.Contains(item.Name))throw new InvalidOperationException("Parámetro desconocido · "+item.Name);
                if(item.Name is "token" or "reopen_token")throw new InvalidOperationException("No escribas tokens en una instrucción.");
            }
            root=JsonNode.Parse(input)!.AsObject();
        }
        catch(JsonException){throw new InvalidOperationException("Revisa las comillas y las llaves de los parámetros JSON.");}
        return new(root);
    }
}

internal sealed partial class LocalDesk
{
    public static string Id()=>Guid.NewGuid().ToString("N")[..12];
    public static T Pick<T>(IEnumerable<T> source,string term,Func<T,string> id,Func<T,string> name,string kind)
    {
        var list=source.ToArray();
        string match=TextUtil.Key(term);
        if(match=="")return list.LastOrDefault()??throw new InvalidOperationException("Todavía no hay "+kind+".");
        var exact=list.Where(x=>id(x)==term||TextUtil.Key(name(x))==match).ToArray();
        var hits=exact.Length>0?exact:list.Where(x=>TextUtil.Key(name(x)).Contains(match)).ToArray();
        if(hits.Length!=1)throw new InvalidOperationException(hits.Length==0?"No encontré "+kind+" con ese nombre.":"Hay varias coincidencias. Especifica el identificador de "+kind+".");
        return hits[0];
    }
    public static string Join(IEnumerable<string> lines,string empty="No hay resultados.")
    {
        var all=string.Join("\n",lines);
        return all.Length==0?empty:all.Limit(32000);
    }
}

internal sealed partial class Agent
{
    private async Task<string?> RunExtension(string request,Resource? material,CancellationToken token)
    {
        var parsed=ExtensionCommand.Parse(request);
        if(parsed==null)return null;
        PrivateResult=true;
        var (route,id,raw)=parsed;
        if(!Operation.All.TryGetValue(id,out var tool))throw new InvalidOperationException("Acción desconocida. Consulta Espacio local.");
        var args=Args.Parse(tool,raw);
        if(route=="google")
        {
            if(!tool.Cloud)throw new InvalidOperationException("Esta acción no es de Google.");
            var access=profile.Google??throw new InvalidOperationException("Conecta Google en Conexiones o utiliza el espacio local.");
            using var cloud=new GoogleWorkspace(access,view,()=>profile.Google==access){TaskDate=Config.Personal.Now.Date};
            return await cloud.Run(id,args,token);
        }
        if(route=="mcp"||!tool.Local)
        {
            if(material!=null)throw new InvalidOperationException("Quita el adjunto. Los adaptadores solo reciben los parámetros revisados.");
            return await ProviderReadiness.Execute(profile,view,tool,args,token,SessionFactory);
        }
        if(id=="cue_screen"&&args.Flag("stop"))
            return TryStopExtension(request)?"Visor en proceso de cierre.":"No hay un visor de Cue activo para ese destino.";
        if(IsViewer(id)||LocalDesk.IsSend(id))
            return await Track(tool,args,token,ct=>DispatchLocal(tool,args,material,ct));
        return await DispatchLocal(tool,args,material,token);
    }
    private async Task<string> DispatchLocal(Operation tool,Args args,Resource? material,CancellationToken token)
    {
        string id=tool.Id;
        if(await Companion(id,args,material,token) is {} companion)return companion;
        string text=material==null?"":string.Join("\n",material.Sources.Select(s=>s.Text)).Trim();
        async Task Accept(string title,string content)
        {
            await view.Review(new(title,"En este equipo · "+tool.Owner,content,false,"Confirmar",
                VoiceAllowed:VoicePermit.Ordinary(id),LocalOperation:id),token);
            token.ThrowIfCancellationRequested();
        }
        async Task<string> Ask(string instruction,string reference)
        {
            view.Status("Procesando en el equipo · "+tool.Owner);
            var budget=LocalDesk.IsSend(id)?LocalDesk.TokenBudget(profile.Desk.GenerationPreset(args)):800;
            var result=await Reply(instruction,token,reference,material?.Sources.FirstOrDefault(x=>x.Picture!=null)?.Picture,budget);
            token.ThrowIfCancellationRequested();
            return result;
        }
        var local=profile.Desk;
        var result=tool.Group switch{
            "googledocs"=>await local.DocumentsAsync(id,args,text,Accept,Ask,view,token),
            "googletasks"=>await local.TasksAsync(id,args,Accept,Config.Personal.Now.Date),
            "circleback"=>await local.MeetingsAsync(id,args,text,Accept,Ask),
            _=>await local.AssistantsAsync(id,args,material,Accept,Ask,profile.Servers,view,token)
        };
        if(id is not ("googletasks_read" or "googletasks_next" or "googletasks_show" or "googledocs_read" or "googledocs_find" or "circleback_meetings" or "circleback_action_items"))await view.PersistAsync(true);
        return Draft=result;
    }
}

internal record ExtensionCommand(string Route,string Id,string Payload)
{
    internal static ExtensionCommand? TaskOrder(string input)
    {
        if(input.Length>2000)return null;
        const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        var list=Regex.Match(input.Trim(),@"^crea (?:una )?lista de tareas (?:llamada|con el nombre) (?:«([^«»\r\n]+)»|""([^""\r\n]+)"")\.?$",flags);
        if(list.Success)
        {
            string title=(list.Groups[1].Value+list.Groups[2].Value).Trim();
            if(title.Length is >0 and <=180)return new("local","googletasks_new_list",JsonSerializer.Serialize(new{title}));
        }
        var batch=Regex.Match(input.Trim(),@"^(?:añade|agrega|crea) (?<count>\d{1,2}|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez) tareas(?: en este orden)?:\s*(?<items>[^.:\r\n]+)\.\s*Todas para el (?<date>\d{1,2} de \p{L}+ de \d{4}) con prioridad (?<level>alta|media|baja)\.?$",flags);
        if(!batch.Success)return null;
        string number=batch.Groups["count"].Value.ToLowerInvariant();
        int count=int.TryParse(number,out int n)?n:Array.IndexOf(new[]{"","","dos","tres","cuatro","cinco","seis","siete","ocho","nueve","diez"},number);
        var tasks=batch.Groups["items"].Value.Split(',',StringSplitOptions.TrimEntries);
        if(tasks.Length!=count||count is <2 or >30||tasks.Any(t=>t.Length is 0 or >500))return null;
        if(!DateOnly.TryParseExact(batch.Groups["date"].Value,"d 'de' MMMM 'de' yyyy",CultureInfo.GetCultureInfo("es-PE"),DateTimeStyles.None,out var date))return null;
        return new("local","googletasks_add",JsonSerializer.Serialize(new{tasks,due=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),priority=batch.Groups["level"].Value.ToLowerInvariant()}));
    }
    internal static ExtensionCommand? Parse(string input)
    {
        string raw=input.Trim();
        if(TaskOrder(raw) is {} order)return order;
        var explicitCall=Regex.Match(raw,@"(?is)^(local|google|mcp)\s+([a-z][a-z0-9_]+)(?:\s+(\{.*\}))?$");
        if(explicitCall.Success&&explicitCall.Groups[2].Value.Contains('_'))
            return new(explicitCall.Groups[1].Value.ToLowerInvariant(),explicitCall.Groups[2].Value.ToLowerInvariant(),
                explicitCall.Groups[3].Success?explicitCall.Groups[3].Value:"{}");
        var key=TextUtil.Key(raw).TrimEnd('!','?','.');
        ExtensionCommand Call(string id,object args)=>new("local",id,JsonSerializer.Serialize(args));
        string Tail(Match match,int group=1)=>raw.Substring(match.Groups[group].Index,match.Groups[group].Length).Trim();
        if(key is "mis tareas" or "lista mis tareas" or "ver tareas" or "muestra mis tareas")return Call("googletasks_show",new{});
        if(key is "siguiente tarea" or "mi siguiente tarea")return Call("googletasks_next",new{});
        if(key is "deshaz la ultima tarea" or "deshacer cambio de tarea")return Call("googletasks_undo",new{});
        var m=Regex.Match(key,@"^(?:crea|anade|agrega) (?:una )?tarea(?: local)?[: ]+(.+)$");
        if(m.Success)return Call("googletasks_add",new{title=Tail(m)});
        m=Regex.Match(key,@"^(completa|reabre|elimina) (?:la )?tarea (.+)$");
        if(m.Success)return m.Groups[1].Value=="elimina"?Call("googletasks_delete",new{task=Tail(m,2)}):
            Call("googletasks_complete",new{task=Tail(m,2),done=m.Groups[1].Value=="completa"});
        m=Regex.Match(key,@"^crea (?:una )?lista de tareas (.+)$");
        if(m.Success)return Call("googletasks_new_list",new{title=Tail(m)});
        if(key is "mis documentos" or "documentos locales")return Call("googledocs_find",new{});
        m=Regex.Match(key,@"^crea (?:un )?documento(?: local)? ([^:]+?)(?:\s*:\s*(.+))?$",RegexOptions.Singleline);
        if(m.Success)return Call("googledocs_new",new{title=Tail(m),content=Tail(m,2)});
        m=Regex.Match(key,@"^(lee|abre|mejora|exporta) (?:el )?documento (.+)$");
        if(m.Success)return Call(m.Groups[1].Value switch{"mejora"=>"googledocs_polish","exporta"=>"googledocs_download",_=>"googledocs_read"},new{document=Tail(m,2)});
        m=Regex.Match(key,@"^(?:anade|agrega) al documento ([^:]+):\s*(.+)$",RegexOptions.Singleline);
        if(m.Success)return Call("googledocs_insert",new{document=Tail(m),text=Tail(m,2)});
        if(key is "mis reuniones" or "lista mis reuniones")return Call("circleback_meetings",new{});
        m=Regex.Match(key,@"^(importa|resume|prepara) (?:la )?reunion (.+)$");
        if(m.Success)return m.Groups[1].Value=="importa"?Call("circleback_card_connect",new{action=Tail(m,2)}):
            Call(m.Groups[1].Value=="resume"?"circleback_recap":"circleback_prep",new{meeting=Tail(m,2)});
        if(key=="mis asistentes")return Call("cue_agents",new{});
        if(key=="mis proyectos")return Call("manus_projects",new{});
        m=Regex.Match(key,@"^crea (?:un )?asistente ([^:]+):\s*(.+)$",RegexOptions.Singleline);
        if(m.Success)return Call("cue_create_agent",new{name=Tail(m),about=Tail(m,2)});
        m=Regex.Match(key,@"^pregunta (?:a|al asistente) ([^:]+):\s*(.+)$",RegexOptions.Singleline);
        if(m.Success)return Call("cue_ask",new{agent=Tail(m),message=Tail(m,2)});
        return null;
    }
}
