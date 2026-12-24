using System.Windows.Controls;

namespace Orbita;

internal sealed class Workflow
{
    public string Id {get;set;}=LocalDesk.Id();
    public string Name {get;set;}="";
    public bool Code {get;set;}
    public List<string> Steps {get;set;}=[];
    public int Next {get;set;}
    public bool Paused {get;set;}
    public bool Seen {get;set;}
    public string ThreadId {get;set;}="";
    public bool Unresolved {get;set;}
    internal Workflow Snapshot()
    {
        var item=(Workflow)MemberwiseClone();item.Steps=[..Steps];return item;
    }
    [System.Text.Json.Serialization.JsonIgnore] public string Stage=>Unresolved?"Verificar efecto":Paused?"Pausado":Next==Steps.Count?Seen?"Revisado":"Completado":Next==0?"En espera":"En curso";
    [System.Text.Json.Serialization.JsonIgnore] public string Caption=>$"{Name} · {Stage} · {Next}/{Steps.Count}  [{Id}]";
    [System.Text.Json.Serialization.JsonIgnore] public string Detail=>Caption+"\n"+string.Join("\n",Steps.Select((value,i)=>(i<Next?"✓ ":"○ ")+(i+1)+". "+value));
}

internal sealed partial class LocalDesk
{
    public List<Workflow> Flows {get;set;}=[];
    public Workflow NewFlow(string title,string body,bool code)
    {
        string name=title.Trim();
        var steps=body.Split(['\n','|'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(name.Length is <2 or >90||name.Contains(':')||Flows.Any(f=>TextUtil.Key(f.Name)==TextUtil.Key(name)))
            throw new InvalidOperationException("Elige un nombre único de 2 a 90 caracteres sin dos puntos.");
        if(Flows.Count>=80||steps.Length is <1 or >12||steps.Any(x=>x.Length>2000))
            throw new InvalidOperationException("Usa entre 1 y 12 pasos de hasta 2000 caracteres. Se guardan hasta 80 flujos.");
        return new(){Name=name,Code=code,Steps=steps.ToList()};
    }
}

internal sealed partial class Agent
{
    private static readonly Regex FlowCommand=new(@"^(?<verb>crea|ver|muestra|ejecuta|continua|reanuda|reintenta|omite|pausa|cancela|revisa|anade a|agrega a|responde a) (?:el |un )?flujo(?<code> de codigo)? (?<name>[^:]+)(?<body>:\s*.+)?$",RegexOptions.Singleline);
    private async Task<string?> RunFlow(string input,string key,Resource? attachment,CancellationToken token)
    {
        var desk=profile.Desk;
        if(key is "mis flujos" or "lista mis flujos" or "mis flujos de codigo")
        {
            PrivateResult=true;
            return LocalDesk.Join(desk.Flows.Where(x=>!key.EndsWith("codigo")||x.Code).Select(x=>x.Caption));
        }
        var m=FlowCommand.Match(key);
        if(!m.Success)return null;
        PrivateResult=true;
        if(attachment!=null)throw new InvalidOperationException("Quita el adjunto para usar flujos.");
        var verb=m.Groups["verb"].Value;
        string name=m.Groups["name"].Value.Trim();
        string body=input.Contains(':')?input[(input.IndexOf(':')+1)..].Trim():"";
        async Task Confirm(string caption,string details)
        {
            await view.Review(new(caption,"Flujo en este equipo",details,false,"Continuar"),token);
            token.ThrowIfCancellationRequested();
        }
        if(verb=="crea")
        {
            string title=Regex.Replace(input.Split(':')[0],@"(?i)^crea (?:un |el )?flujo(?: de c[oó]digo)? ","");
            var created=desk.NewFlow(title,body,m.Groups["code"].Success);
            await Confirm("Guardar el flujo",created.Detail);
            desk.Flows.Add(created);view.Persist();
            return created.Detail;
        }
        var flow=LocalDesk.Pick(desk.Flows,name,x=>x.Id,x=>x.Name,"flujo");
        void Verify()
        {
            if(!desk.Flows.Contains(flow))throw new InvalidOperationException("El flujo ya no existe.");
        }
        if(verb is "ver" or "muestra")
        {
            var linked=desk.Threads.FirstOrDefault(x=>x.Id==flow.ThreadId);
            return flow.Detail+(linked==null?"":"\n\n"+LocalDesk.ThreadText(linked));
        }
        if(verb is "anade a" or "agrega a" or "responde a")
        {
            if(body.Length is <1 or >2000||flow.Steps.Count>=12)throw new InvalidOperationException("Indica un paso de hasta 2000 caracteres. Máximo 12 pasos.");
            await Confirm("Añadir al flujo "+flow.Name,body);Verify();
            flow.Steps.Add(body);flow.Seen=false;view.Persist();
            return flow.Detail;
        }
        if(verb is "pausa" or "cancela" or "revisa")
        {
            if(verb=="revisa"&&flow.Next!=flow.Steps.Count)throw new InvalidOperationException("Aún quedan pasos por hacer.");
            await Confirm(verb=="revisa"?"Marcar como revisado":"Detener pasos pendientes",flow.Detail);
            Verify();
            flow.Paused=verb!="revisa";flow.Seen=!flow.Paused;
            view.Persist();
            return flow.Caption;
        }
        if(verb=="omite")
        {
            if(!flow.Unresolved||flow.Next>=flow.Steps.Count)throw new InvalidOperationException("No hay un efecto pendiente de revisión.");
            await Confirm("Ya verifiqué el efecto. Saltar sin ejecutar",flow.Steps[flow.Next]);Verify();
            flow.Next++;flow.Unresolved=false;flow.Paused=true;
            await view.PersistAsync(true);
            return flow.Caption;
        }
        if(flow.Unresolved)throw new InvalidOperationException("Este paso pudo ejecutarse. Comprueba el destino y usa Omitir en Flujos. Nunca se repite automáticamente.");
        if(flow.Next>=flow.Steps.Count)return flow.Caption;
        await Confirm("Ejecutar desde el paso "+(flow.Next+1),flow.Detail);
        Verify();
        flow.Paused=false;
        List<string> results=[];
        try
        {
            while(flow.Next<flow.Steps.Count)
            {
                token.ThrowIfCancellationRequested();Verify();
                string step=flow.Steps[flow.Next];
                if(!flow.Code&&FlowCommand.IsMatch(TextUtil.Key(step)))
                    throw new InvalidOperationException("Un flujo no puede ejecutar otro flujo.");
                await Confirm($"{flow.Name} · paso {flow.Next+1} de {flow.Steps.Count}",step);
                Verify();
                string request=step;
                if(flow.Code)
                {
                    if(flow.ThreadId!=""&&!desk.Threads.Any(t=>t.Id==flow.ThreadId))
                        throw new InvalidOperationException("Se eliminó la conversación de código vinculada.");
                    request=flow.ThreadId==""?"local claude_start "+JsonSerializer.Serialize(new{prompt=step,name=flow.Name}):
                        "local claude_send "+JsonSerializer.Serialize(new{sid=flow.ThreadId,text=step});
                }
                token.ThrowIfCancellationRequested();
                flow.Unresolved=!new QueueItem("",request).ReadOnly;
                if(flow.Unresolved)await view.PersistAsync(true);
                token.ThrowIfCancellationRequested();
                string answer=await RunSingle(request,Mode.Agent,target,null,"",token);
                if(flow.Code&&flow.ThreadId=="")flow.ThreadId=desk.Threads.Last().Id;
                flow.Next++;flow.Unresolved=false;
                await view.PersistAsync(true);
                results.Add(flow.Next+". "+answer.Limit(2500));
            }
            return flow.Caption+"\n\n"+string.Join("\n\n",results);
        }
        catch
        {
            flow.Paused=true;await view.PersistAsync(true);throw;
        }
        finally{PrivateResult=true;}
    }
}

internal partial class MainWindow
{
    private void FlowsPage()
    {
        Heading("Flujos paso a paso","Una instrucción por línea. Cada paso se revisa por separado. Si detienes el flujo, puedes continuar desde el paso pendiente. Verifica cualquier efecto parcial antes de reintentar.");
        var box=new StackPanel();
        var name=FieldBox("","Nombre del flujo");
        var body=FieldBox("","Una instrucción por línea",true);
        body.Height=110;
        box.Children.Add(Label("Nombre",13,"Muted"));box.Children.Add(name);
        box.Children.Add(Label("Pasos · máximo 12",13,"Muted"));box.Children.Add(body);
        void Save(bool code)
        {
            try
            {
                if(phase!=Phase.Idle)return;
                Profile.Desk.Flows.Add(Profile.Desk.NewFlow(name.Text,body.Text,code));
                Refresh();
            }catch(Exception e){Notice(e.Message,true);}
        }
        box.Children.Add(Buttons(Btn("Guardar flujo",()=>Save(false),"Primary"),Btn("Guardar como código",()=>Save(true),"Ghost")));
        box.Children.Add(Label("En un flujo de código el asistente local continúa una conversación y propone cambios. No ejecuta comandos del sistema.",13,"Muted"));
        Card(box);
        foreach(var item in Profile.Desk.Flows.AsEnumerable().Reverse())
        {
            var buttons=Buttons(Btn("Ver",()=>RunHere("Ver flujo "+item.Id),"Ghost"),
                Btn("Añadir",()=>Prepare("Añade a flujo "+item.Id+": "),"Ghost"),
                Btn("Quitar",()=>ForgetLocal(item.Name,()=>Profile.Desk.Flows.Remove(item)),"Ghost"));
            if(item.Unresolved)buttons.Children.Insert(0,Btn("Revisar y omitir",()=>RunHere("Omite flujo "+item.Id),"Ghost"));
            else if(item.Next<item.Steps.Count)
                buttons.Children.Insert(0,Btn(item.Next==0&&!item.Paused?"Ejecutar":"Continuar",()=>RunHere("Ejecuta flujo "+item.Id),"Ghost"));
            else if(!item.Seen)buttons.Children.Insert(0,Btn("Revisado",()=>RunHere("Revisa flujo "+item.Id),"Ghost"));
            buttons.MaxWidth=295;
            Row(item.Name,(item.Code?"Código · ":"")+item.Stage+" · "+item.Next+"/"+item.Steps.Count+"\n"+item.Steps.ElementAtOrDefault(item.Next)?.Limit(130),buttons);
        }
    }
}
