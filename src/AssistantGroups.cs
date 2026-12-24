namespace Orbita;

internal sealed partial class LocalDesk
{
    private Helper[] Members(string[] names,Helper? exclude=null)
    {
        var selected=names.Select(HelperOf).ToArray();
        if(selected.Length is <2 or >4||selected.DistinctBy(x=>x.Id).Count()!=selected.Length||selected.Any(x=>x.Members.Length!=0||x==exclude))
            throw new InvalidOperationException("Elige de dos a cuatro asistentes individuales distintos.");
        return selected;
    }
    private void CheckName(string title,Helper? old=null)
    {
        if(title.Length is <1 or >90||old==null&&Helpers.Count>=120||Helpers.Any(x=>x!=old&&TextUtil.Key(x.Name)==TextUtil.Key(title)))
            throw new InvalidOperationException("Usa un nombre único de hasta 90 caracteres. Límite de 120 perfiles.");
    }
    private async Task<string> ChangeHelper(string id,Args a,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask,CancellationToken token)
    {
        Helper? old=id is "cue_edit_agent" or "grokbot_card_group_edit"?HelperOf(a.Need("agent_id","agent","group")):null;
        if(old!=null&&id.Contains("group")!=(old.Members.Length>0))throw new InvalidOperationException("El tipo de perfil no coincide.");
        if(id=="grokbot_card_group_create"&&!a.Flag("newGroup",true))throw new InvalidOperationException("Activa newGroup para crear el grupo.");
        string name=a.Get("name","groupName","label") is {Length:>0} requested?requested:old?.Name??"";
        CheckName(name,old);
        a.Exclusive("agents","member_ids","members");
        var keys=a.Many("agents","member_ids","members");
        Helper[] members=id.Contains("group")?Members(keys.Length==0&&old!=null?old.Members:keys,old):[];
        string about=string.Join("\n",new[]{a.Get("about","description"),a.Get("prompt")}.Where(s=>s!=""));
        if(about.Length>1800)throw new InvalidOperationException("Reduce las instrucciones del perfil.");
        string scope=a.Option("scope",a.Has("folder")?"folder":"global","global","user","local","folder","project");
        string folder=scope is "folder" or "project"?a.Need("folder"):"";
        if(folder==""&&a.Has("folder"))throw new InvalidOperationException("Un perfil global no tiene carpeta.");
        if(a.Flag("skip_role")&&about!="")throw new InvalidOperationException("Quita about o desactiva skip_role.");
        string Attr(string key,int max=60)
        {
            string value=a.Get(key);
            if(value.Length>max||value.Any(char.IsControl))throw new InvalidOperationException("Valor de perfil inválido · "+key);
            return value;
        }
        var helper=new Helper(old?.Id??Id(),name,about!=""?about:old?.Guide??(a.Flag("skip_role")?"":"Asistente local de Órbita."),members.Select(x=>x.Id).ToArray())
        {
            Folder=old?.Folder??folder,Shape=old?.Shape??Attr("shape"),Color=old?.Color??Attr("color"),
            Background=old?.Background??Attr("background"),Face=old?.Face??Attr("face"),Label=old?.Label??Attr("label"),
            Notifications=old?.Notifications??a.Flag("notifications",true)
        };
        string greeting=a.Get("message");
        var held=ResolveFiles(null,a.Many("heldFiles"));
        if((greeting!=""||held.Length>0)&&Threads.Count>=200)throw new InvalidOperationException("No queda espacio para otro hilo.");
        await accept(old==null?"Crear asistente o grupo":"Actualizar asistente",ProfileText(helper)+"\n"+
            string.Join(", ",members.Select(x=>x.Name))+"\n"+greeting+"\n"+string.Join(", ",held.Select(f=>f.Name)));
        ThreadLog? thread=null;
        if(greeting!=""||held.Length>0)
        {
            var entries=new List<Dialogue>{new("Tú",greeting,DateTime.Now,held.Select(f=>f.Name).ToArray())};
            if(greeting!="")
            {
                foreach(var member in members)
                {
                    token.ThrowIfCancellationRequested();
                    string answer=await ask($"{member.Name}. {member.Guide}\n{greeting}",string.Join("\n",held.Select(x=>x.Text)).Limit(5000));
                    entries.Add(new(member.Name,answer.Limit(6500),DateTime.Now,[]));
                }
            }
            thread=new(Id(),helper.Id,name,"",greeting!=""?"Respondida":"Adjunto recibido",entries);
        }
        token.ThrowIfCancellationRequested();
        CheckName(name,old);
        if(old==null)Helpers.Add(helper);
        else
        {
            int index=Helpers.IndexOf(old);
            if(index<0)throw new InvalidOperationException("Cambió el perfil.");
            Helpers[index]=helper;
        }
        if(thread!=null){Threads.Add(thread);OpenThread=thread.Id;}
        return ProfileText(helper)+(thread==null?"":"\n"+ThreadText(thread));
    }
}
