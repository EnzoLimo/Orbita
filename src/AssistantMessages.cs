using System.Security.Cryptography;

namespace Orbita;

internal record Receipt(string Key,string Digest,string Thread);
internal sealed partial class LocalDesk
{
    public List<Receipt> Sent {get;set;}=[];
    public string GenerationPreset(Args a)
    {
        string preset=Preset(a.Get("model","profile"),DefaultPreset);
        string effort=a.Option("effort","","low","medium","high","max","bajo","medio","alto");
        if(effort!="")preset=effort switch{"low" or "bajo"=>"rapido","medium" or "medio"=>"equilibrado",_=>"profundo"};
        return a.Flag("ultracode")?"profundo":preset;
    }
    private static string KindOf(string text)=>text.Contains(new string((char)96,3))?"code":text.Contains("<html",StringComparison.OrdinalIgnoreCase)?"website":
        text.Contains("# ")?"document":"text";
    private static string Digest(Args args,Resource? source)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(args.Json));
        if(source!=null)foreach(var entry in source.Sources)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(entry.Name+"\n"+entry.Text));
            if(entry.Picture!=null)hash.AppendData(entry.Picture.Png);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    private Resource[] MessageFiles(string id,Args a,Resource? material)
    {
        var names=a.Many("files").Concat(a.Many("attachments")).Concat(a.Many("heldFiles")).ToList();
        if(a.Get("attach") is {Length:>0} attach)
        {
            if(TextUtil.Key(attach) is "false" or "no" or "0")
            {
                if(material!=null||names.Count!=0)throw new InvalidOperationException("Desvincula los archivos o activa attach.");
            }
            else if(TextUtil.Key(attach) is "true" or "si" or "1")
            {
                if(names.Count==0&&material==null)throw new InvalidOperationException("Falta el adjunto.");
            }
            else names.AddRange(a.Many("attach"));
        }
        if(id=="manus_attach"&&a.Get("source") is {Length:>0} source&&source is not ("local" or "file" or "clip"))names.Add(source);
        var files=ResolveFiles(material,names.ToArray());
        if(id=="manus_attach"&&files.Length==0)throw new InvalidOperationException("Falta un archivo del clip o de la memoria.");
        return files;
    }
    private string MessageContext(Args a,ThreadLog? prior,Resource[] files)
    {
        var refs=a.Many("sessions").Concat(a.Many("task_references")).ToArray();
        var dirs=a.Many("add_dirs");
        if(refs.Length>4||dirs.Length>3)throw new InvalidOperationException("Usa hasta cuatro referencias y tres carpetas de hilos locales.");
        var content=new List<string>();
        foreach(var file in files)content.Add(file.Name+"\n"+file.Text);
        if(prior!=null)content.Add(ThreadText(prior,4));
        foreach(string item in refs)content.Add(ThreadText(Pick(Threads,item,x=>x.Id,x=>x.Title,"hilo de referencia"),2));
        foreach(string dir in dirs)
        {
            var linked=Threads.Where(t=>t.Folder!=""&&TextUtil.Key(t.Folder)==TextUtil.Key(dir)).TakeLast(2).ToArray();
            if(linked.Length==0)throw new InvalidOperationException("No hay hilos locales en la carpeta "+dir.Limit(90)+".");
            foreach(var source in linked)content.Add(ThreadText(source,1));
        }
        if(a.Has("reference"))
        {
            string refText=a.Get("reference");
            var linked=Threads.SingleOrDefault(t=>t.Id==refText);
            content.Add(linked==null?refText:ThreadText(linked,3));
        }
        return Join(content.Select(s=>s.Limit(7700/Math.Max(1,content.Count))),"");
    }
    private static string Constraints(Args a,string intent,ThreadLog? prior,Project? project,string folder,bool fork)
    {
        string mode=a.Option("mode","chat","chat","ask","plan","code","review","edit","research","auto","agent","default","normal","draft");
        var prompt=new StringBuilder();
        if(intent!="")prompt.AppendLine("Intención: "+intent.Limit(350));
        if(mode!="chat")prompt.AppendLine("Modo local: "+mode+". Propón el resultado sin ejecutar acciones.");
        if(a.Has("style"))prompt.AppendLine("Estilo: "+a.Get("style").Limit(350));
        if(a.Flag("review"))prompt.AppendLine("Revisa el resultado y señala riesgos y dudas.");
        if(a.Flag("ultracode"))prompt.AppendLine("Incluye comprobaciones de código y casos límite.");
        string[] skills=a.Many("skills");
        if(skills.Length>6||skills.Any(s=>s.Length>100))throw new InvalidOperationException("Selecciona hasta seis habilidades breves.");
        if(skills.Length!=0)prompt.AppendLine("Habilidades solicitadas: "+string.Join(", ",skills));
        if(a.Many("connectors").Length>0)throw new InvalidOperationException("Para invocar herramientas externas usa el adaptador MCP con revisión.");
        var disabled=a.Many("disabled_mcp").Concat(a.Many("disabled_plugins")).ToArray();
        if(disabled.Length>0)prompt.AppendLine("Sin herramientas externas. Exclusiones: "+string.Join(", ",disabled).Limit(250));
        if(project!=null)prompt.AppendLine("Proyecto: "+project.Title+". "+project.Guide);
        if(folder!="")prompt.AppendLine("Carpeta de hilos locales: "+folder);
        if(prior!=null&&prior.LastDecision!="")prompt.AppendLine("Respuesta anterior: "+prior.LastDecision.Limit(400));
        if(fork)prompt.AppendLine("Rama de conversación local. No modifiques archivos.");
        return prompt.ToString();
    }
    private async Task<string> SendLocal(string id,Args a,Resource? material,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask,List<ToolServer> servers,CancellationToken token)
    {
        var key=a.Get("cid","send_id","rid");
        string digest="";
        if(key!="")
        {
            if(key.Length>120||key.Any(char.IsControl))throw new InvalidOperationException("Identificador de envío no válido.");
            key=id+"/"+key;
            digest=Digest(a,material);
            if(Sent.LastOrDefault(r=>r.Key==key) is {} receipt)
            {
                if(receipt.Digest!=digest)throw new InvalidOperationException("El identificador ya pertenece a otra petición.");
                return "Envío ya procesado · "+receipt.Thread+". No se repitió.";
            }
        }
        string requested=a.Get("task_id","sid","session_id","session");
        string agent=a.Get("agent_id","agent","bot","addressedAs","group");
        string folder=a.Get("folder");
        if(folder.Length>300)throw new InvalidOperationException("Nombre de carpeta demasiado largo.");
        string route=a.Option("route","local","local","agent","assistant","project","task","auto");
        string where=a.Option("where","local","local","here","panel","background");
        if(route is "agent" or "assistant"&&agent=="")throw new InvalidOperationException("Falta agent para esa ruta.");
        bool another=a.Flag("new_chat");
        if(another&&requested!="")throw new InvalidOperationException("Usa new_chat o una sesión existente.");
        bool follow=!another&&(requested!=""||route=="task"||id is "claude_send" or "claude_answer" or "cue_reply" or "manus_send");
        var prior=follow?Pick(Threads,requested,x=>x.Id,x=>x.Title,"conversación"):null;
        if(prior!=null&&agent!=""&&prior.Owner!=HelperOf(agent).Id)throw new InvalidOperationException("La sesión pertenece a otro asistente.");
        string projectKey=a.Get("project_id","project");
        if(a.Has("route_project"))
        {
            var named=a.Get("route_project");
            if(TextUtil.Key(named) is "true" or "si" or "1")route="project";
            else if(TextUtil.Key(named) is not ("no" or "false" or "0"))
            {
                if(projectKey!="")throw new InvalidOperationException("Usa un solo proyecto de destino.");
                projectKey=named;
            }
        }
        if(projectKey=="")projectKey=prior?.Project??"";
        if(projectKey==""&&route=="project")throw new InvalidOperationException("Falta el proyecto.");
        var project=projectKey==""?null:Pick(Projects,projectKey,x=>x.Id,x=>x.Title,"proyecto");
        if(folder=="")folder=prior?.Folder??"";
        var owner=prior!=null?HelperOf(prior.Owner):HelperOf(agent!=""?agent:id.StartsWith("claude")?"codigo":"general");
        if(owner.Folder!=""&&TextUtil.Key(owner.Folder)!=TextUtil.Key(folder))
            throw new InvalidOperationException("El asistente está limitado a su carpeta de trabajo.");
        if(id=="grokbot_send")a.Exclusive("task","message");
        string message=a.Get("prompt","message","task","text","said");
        if(id=="claude_answer")
        {
            a.Exclusive("text","said");
            var selections=new[]{a.Get("choice"),a.Get("picks"),a.Get("answers")}.Where(x=>x!="");
            message=string.Join("\n",new[]{message}.Concat(selections).Where(x=>x!=""));
        }
        string intent=a.Get("intent");
        if(message==""){message=intent;intent="";}
        var files=MessageFiles(id,a,material);
        if(message==""&&files.Length>0)message="Describe y resume el material adjunto.";
        if(message.Length is <1 or >3000)throw new InvalidOperationException("Escribe un mensaje de 1 a 3000 caracteres.");

        var recipients=a.Many("recipientIds","members");
        bool create=a.Flag("newGroup");
        if(!create&&a.Has("groupName")&&agent==""&&recipients.Length==0)owner=HelperOf(a.Need("groupName"));
        var people=recipients.Length>0?recipients.Select(HelperOf).DistinctBy(x=>x.Id).ToArray():
            owner.Members.Length==0?[owner]:owner.Members.Select(HelperOf).ToArray();
        if(people.Length is <1 or >4||people.Any(x=>x.Members.Length!=0||x.Folder!=""&&TextUtil.Key(x.Folder)!=TextUtil.Key(folder)))
            throw new InvalidOperationException("Selecciona hasta cuatro perfiles individuales de la carpeta.");
        if(create)
        {
            string groupName=a.Need("groupName");CheckName(groupName);
            people=Members(recipients);
            owner=new Helper(Id(),groupName,"Grupo local",people.Select(x=>x.Id).ToArray());
        }
        bool fork=a.Flag("worktree");
        bool background=where=="background"||a.Flag("background");
        string preset=GenerationPreset(a);
        string prompt=Constraints(a,intent,prior,project,folder,fork);
        string context=MessageContext(a,prior,files);
        if(a.Has("name")&&prior!=null&&!fork)throw new InvalidOperationException("Usa claude_session para renombrar una sesión.");
        string title=a.Get("name","groupName") is {Length:>0} label?label:message.Limit(74);
        if(title.Length>150)throw new InvalidOperationException("El nombre es demasiado largo.");
        var thread=prior==null||fork?new ThreadLog(Id(),owner.Id,title,project?.Id??"","Nueva",fork&&prior!=null?prior.Entries.TakeLast(12).ToList():[]):prior;
        if(thread!=prior&&Threads.Count>=200)throw new InvalidOperationException("Elimina una conversación local antes de crear otra.");
        string details=thread.Title+"\n"+string.Join(", ",people.Select(p=>p.Name))+"\n"+message+"\n"+prompt+
            string.Join(", ",files.Select(x=>x.Name))+"\n"+string.Join(", ",a.Many("sessions").Concat(a.Many("task_references")).Concat(a.Many("add_dirs")))+
            (background?"\nMantener en segundo plano.":"");
        await accept("Procesar conversación con ChatGPT",details);
        var answers=new List<Dialogue>();
        foreach(var person in people)
        {
            token.ThrowIfCancellationRequested();
            string reply=await ask($"Actúa como {person.Name}. {person.Guide}\n{prompt}Petición: {message}",context);
            if(string.IsNullOrWhiteSpace(reply))throw new InvalidOperationException("El modelo no devolvió una respuesta.");
            answers.Add(new Dialogue(person.Name,reply.Limit(8000),DateTime.Now,[]){Kind=KindOf(reply)});
        }
        token.ThrowIfCancellationRequested();
        if(prior!=null&&!Threads.Contains(prior)||people.Any(p=>!Helpers.Contains(p)))throw new InvalidOperationException("Cambió el destino mientras se generaba la respuesta.");
        if(create)CheckName(owner.Name);
        var user=new Dialogue("Tú",message,DateTime.Now,files.Select(x=>x.Name).ToArray());
        var result=thread.Append([user,..answers]) with{State="Respondida",Seen=!owner.Notifications,Folder=folder,
            Origin=Origin(a),Project=project?.Id??"",Preset=preset,Draft=""};
        if(Threads.Where(t=>fork||t!=prior).Sum(t=>t.Entries.Sum(e=>e.Text.Length))+result.Entries.Sum(x=>x.Text.Length)>4000000)
            throw new InvalidOperationException("El historial alcanzó el límite local. Exporta y elimina hilos antes de continuar.");
        if(create)Helpers.Add(owner);
        if(prior!=null&&!fork)Threads.Remove(prior);
        Threads.Add(result);
        if(!background)OpenThread=result.Id;
        CacheFiles(result.Id,user.Id,files);
        if(key!="")
        {
            Sent.Add(new(key,digest,result.Id));
            if(Sent.Count>768)Sent.RemoveAt(0);
        }
        return Join(answers.Select(x=>x.Who+"\n"+x.Text));
    }
}
