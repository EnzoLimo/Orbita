namespace Orbita;

internal sealed partial class LocalDesk
{
    public Dictionary<string,string> Snapshots {get;set;}=[];
    [System.Text.Json.Serialization.JsonIgnore] public double ResultZoom {get;set;}=1;
    private static string Present(string text,Args a)=>a.Flag("embed")?JsonSerializer.Serialize(new{local=true,content=text}):text;
    private static string FileKind(string file)=>Path.GetExtension(file).ToLowerInvariant() switch{
        ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif"=>"image",
        ".txt" or ".md" or ".pdf" or ".docx" or ".rtf"=>"document",
        ".csv" or ".json" or ".xlsx"=>"data",".js" or ".py" or ".cs" or ".ts" or ".lua"=>"code",_=>"other"
    };
    private static string Artifacts(string id,Args a,List<ThreadLog> threads)
    {
        string kind=TextUtil.Key(a.Get("type")).TrimStart('.');
        if(kind=="all")kind="";
        if(id=="manus_files")
        {
            var files=threads.SelectMany(t=>t.Entries.SelectMany(e=>e.Files)).Distinct(StringComparer.OrdinalIgnoreCase);
            return Present(Join(files.Where(x=>kind==""||kind==FileKind(x)||TextUtil.Key(Path.GetExtension(x))=="."+kind)),a);
        }
        return Present(Join(threads.SelectMany(t=>t.Entries.Where(e=>e.Who is not ("Tú" or "Adjuntos")&&
            (kind==""||kind==e.Kind)).Select(e=>ThreadTitle(t)+" · "+e.Kind+"\n"+e.Text.Limit(220)))),a);
    }
    private string History(string id,Args a,List<ThreadLog> sessions)
    {
        IEnumerable<ThreadLog> ordered=sessions.AsEnumerable().Reverse().Where(x=>!id.EndsWith("inbox")||!x.Seen);
        if(id=="cue_recent"&&a.Has("open"))
        {
            var open=a.Get("open");
            if(TextUtil.Key(open) is not ("false" or "no" or "0"))
            {
                var picked=Pick(sessions,TextUtil.Key(open) is "true" or "si" or "1"?"":open,x=>x.Id,x=>x.Title,"conversación");
                OpenThread=picked.Id;return ThreadText(picked);
            }
        }
        if(id=="cue_activity")return Join(ordered.SelectMany(t=>t.Entries.Select(e=>$"{e.When:g} · {ThreadTitle(t)} · {e.Who} · {e.Text.Limit(100)}")));
        if(a.Has("recent")&&a.Flag("recent"))ordered=ordered.Where(x=>x.Updated>=DateTime.Now.AddDays(-7));
        int skip=0;
        if(a.Has("cursor"))
        {
            string after=a.Get("cursor");
            if(!int.TryParse(after,out skip))skip=ordered.ToList().FindIndex(x=>x.Id==after) is var n&&n>=0?n+1:-1;
            if(skip<0||skip>ordered.Count())throw new InvalidOperationException("Cursor de historial no válido.");
        }
        int limit=a.Number("limit",100,1,500);
        var rows=ordered.Skip(skip).Take(limit+1).ToArray();
        string next=rows.Length>limit?"\nCursor · "+rows[limit-1].Id:"";
        return Present(Join(rows.Take(limit).Select(ThreadTitle),"No hay conversaciones en esta vista.")+next,a);
    }
    internal static (Dialogue Entry,int Index) EntryOf(ThreadLog item,string key)
    {
        int pos=key==""?item.Entries.Count-1:item.Entries.FindIndex(e=>e.Id==key);
        if(pos<0&&int.TryParse(key,out int seq))pos=seq-item.Base-1;
        if(pos<0||pos>=item.Entries.Count)throw new InvalidOperationException("Entrada de conversación inexistente o vencida.");
        return (item.Entries[pos],pos);
    }
    private static int Cursor(ThreadLog thread,string value)
    {
        if(value=="")return thread.Base;
        if(int.TryParse(value,out int n))
        {
            if(n<thread.Base||n>thread.Sequence+1)throw new InvalidOperationException("Cursor de conversación fuera de rango.");
            return n;
        }
        return thread.Base+EntryOf(thread,value).Index+1;
    }
    private static string PageOf(ThreadLog thread,Args a)
    {
        string show=a.Option("show","full","full","all","last","messages","summary","status","user","assistant","true","false");
        if(show is "status" or "summary" or "false")return ThreadTitle(thread)+" · "+thread.Sequence+" entradas";
        int limit=a.Number("limit",show=="last"?1:30,1,40);
        int after=Cursor(thread,a.Get("cursor","since"));
        int before=a.Has("before")||a.Has("beforeSeq")||a.Has("thread_before")?
            Cursor(thread,a.Get("before","beforeSeq","thread_before")):thread.Sequence+1;
        var selected=thread.Entries.Select((e,i)=>(Entry:e,Number:i+1+thread.Base)).Where(x=>x.Number>after&&x.Number<before&&
            (show!="user"||x.Entry.Who=="Tú")&&(show!="assistant"||x.Entry.Who is not ("Tú" or "Adjuntos"))).TakeLast(limit);
        string text=Join(selected.Select(x=>$"{x.Number} · {x.Entry.Who} [{x.Entry.Id}] v{x.Entry.Version}\n{x.Entry.Text}"),"Sin entradas en este intervalo.");
        int offset=a.Number("offset",0,0,text.Length);
        return ThreadTitle(thread)+"\n"+text[offset..];
    }
    private static async Task Poll(Args a,CancellationToken token)
    {
        if(!a.Has("poll"))return;
        int ms=TextUtil.Key(a.Get("poll")) switch{"true" or "si"=>200,"false" or "no"=>0,_=>a.Number("poll",0,0,2000)};
        if(ms>0)await Task.Delay(ms,token);
    }
    private async Task<string> ThreadAction(string id,Args a,ThreadLog item,Func<string,string,Task> accept,
        IAssistantView view,CancellationToken token)
    {
        void Update(ThreadLog replacement)
        {
            token.ThrowIfCancellationRequested();
            int idx=Threads.IndexOf(item);
            if(idx<0)throw new InvalidOperationException("El hilo cambió durante la revisión.");
            Threads[idx]=replacement;
        }
        if(id is "claude_task_status" or "manus_task")
        {
            await Poll(a,token);
            item=Threads.SingleOrDefault(t=>t.Id==item.Id)??throw new InvalidOperationException("Se cerró la conversación.");
        }
        string op=id switch{
            "claude_ctl" or "claude_session"=>a.Option(id=="claude_ctl"?"op":"action","show","rename","seen","stop","delete","resume","archive","show","status","unarchive"),
            "cue_rename_task" or "manus_rename"=>"rename","grokbot_card_seen"=>"seen",
            "cue_stop" or "claude_stop" or "manus_stop"=>"stop","manus_delete"=>"delete",
            "cue_approve" or "cue_decide" or "manus_confirm" or "grokbot_card_action"=>"decision",_=>"show"
        };
        if(a.Has("embed"))_=a.Flag("embed");
        if(id=="claude_sync"&&(a.Has("item")||a.Flag("img"))&&(a.Has("before")||a.Has("cursor")||a.Flag("img")&&a.Has("offset")))
            throw new InvalidOperationException("Elige la página, el texto de una entrada o su imagen.");
        if(op!="rename"&&a.Has("value"))throw new InvalidOperationException("value solo se usa para renombrar una sesión.");
        if(op=="delete")
        {
            await accept("Eliminar conversación local",ThreadTitle(item));
            if(!Threads.Remove(item))throw new InvalidOperationException("Cambió la conversación.");
            ForgetAttachments(item.Id);
            if(OpenThread==item.Id)OpenThread="";
            Snapshots.Remove(item.Id);
            return "Conversación eliminada.";
        }
        if(op is not ("show" or "status"))
        {
            ThreadLog next;
            if(op=="seen")
            {
                var entry=EntryOf(item,a.Get("entryId"));
                next=item with{Seen=entry.Index==item.Entries.Count-1,LastSeen=entry.Entry.Id};
            }
            else if(op=="decision")
            {
                var decision=EntryOf(item,a.Get("entryId","event_id")).Entry;
                if(decision!=item.Entries.Last()||item.DecisionEntry==decision.Id)
                    throw new InvalidOperationException("La decisión ya se registró o el evento no es actual.");
                string answer=a.Need("decision","choice","action");
                string details=string.Join("\n",new[]{answer,a.Get("values"),a.Get("custom")}.Where(x=>x!=""));
                if(details.Length>1800)throw new InvalidOperationException("Respuesta de tarjeta demasiado extensa.");
                next=item with{State="Decisión · "+answer.Limit(90),LastDecision=details,DecisionEntry=decision.Id};
            }
            else next=op switch{
                "rename"=>item with{Title=a.Need("title","value").Limit(130)},
                "resume" or "unarchive"=>item with{State="Abierta"},
                "archive"=>item with{State="Archivada",Seen=true},
                _=>item with{State="Detenida"}
            };
            if(op!="seen")await accept("Actualizar conversación local",ThreadTitle(next)+"\n"+(op=="decision"?next.LastDecision+"\n":"")+"Cambio local. Sin órdenes externas.");
            Update(next);
            return Present(ThreadTitle(next),a);
        }
        if(id=="grokbot_card_image"||id=="claude_sync"&&a.Has("img")&&a.Flag("img"))
        {
            var entry=EntryOf(item,a.Get("entryId","item")).Entry;
            int index=a.Number("index",0,0,Resource.Max-1);
            string key=$"{item.Id}/{entry.Id}/{index}";
            if(!LastImages.TryGetValue(key,out var image)&&
                !(index==0&&!a.Has("entryId")&&!a.Has("item")&&LastImages.TryGetValue(item.Id,out image)))
                throw new InvalidOperationException("La imagen seleccionada no está en memoria.");
            await view.Review(new("Imagen del hilo",item.Title,"Solo disponible durante la sesión.",false,"Cerrar",image),token);
            return "Imagen revisada.";
        }
        if(id=="grokbot_reply_check")
        {
            string since=a.Get("since");
            var replies=DateTimeOffset.TryParse(since,CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var when)&&since.Contains('-')?
                item.Entries.Where(e=>e.When>when.LocalDateTime):item.Entries.Skip(Cursor(item,since)-item.Base);
            return Join(replies.Where(x=>x.Who is not ("Tú" or "Adjuntos")).Select(x=>x.Id+" · "+x.Text),"Sin respuestas nuevas.");
        }
        if(id is "claude_task_status" or "cue_poll"||op=="status")return ThreadTitle(item)+" · "+item.Sequence+" entradas · "+item.Updated.ToString("g");
        if(id=="grokbot_card_entry"||id=="claude_sync"&&a.Has("item"))
        {
            var entry=EntryOf(item,a.Get("entryId","item","thread_turn")).Entry;
            if(a.Number("version",entry.Version,1,int.MaxValue)!=entry.Version)throw new InvalidOperationException("La versión de la entrada cambió.");
            return Present(entry.Text[a.Number("offset",0,0,entry.Text.Length)..],a);
        }
        if(id=="manus_result")return item.Entries.LastOrDefault(x=>x.Who is not ("Tú" or "Adjuntos"))?.Text??throw new InvalidOperationException("Aún no hay respuesta.");
        if(id is "claude_open_session" or "cue_open_task" or "manus_open")
        {
            if(a.Flag("relaunch"))
            {
                await accept("Volver a abrir en este equipo",ThreadTitle(item));
                var reopened=item with{State="Abierta"};
                Update(reopened);item=reopened;
            }
            OpenThread=item.Id;
        }
        if(id=="manus_task")
        {
            double zoom=a.Number("z",100,70,180)/100d;
            a.Exclusive("snap","reopen_snap");
            bool restore=a.Flag("reopen_snap"),snapshot=a.Flag("snap");
            bool single=a.Has("thread_turn");
            if((single||restore)&&(a.Has("since")||a.Has("thread_before"))||restore&&(single||a.Has("draft")))
                throw new InvalidOperationException("Usa una página, un turno o la instantánea, sin mezclar selectores.");
            string draft=a.Present("draft")?a.Get("draft"):item.Draft;
            if(draft.Length>3600)throw new InvalidOperationException("El borrador supera 3600 caracteres.");
            string page=restore?Snapshots.TryGetValue(item.Id,out var cached)?cached:throw new InvalidOperationException("Sin captura local guardada."):
                (single?EntryOf(item,a.Need("thread_turn")).Entry.Text:PageOf(item,a))+(draft==""?"":"\nBorrador · "+draft);
            if(draft!=item.Draft)await accept("Guardar borrador del hilo",draft==""?"Vaciar borrador":draft);
            if(snapshot)await accept("Guardar captura de texto local",ThreadTitle(item));
            token.ThrowIfCancellationRequested();
            if(!Threads.Contains(item))throw new InvalidOperationException("Cambió el hilo durante la revisión.");
            if(draft!=item.Draft)Update(item with{Draft=draft});
            if(snapshot)
            {
                if(Snapshots.Count>=12&&!Snapshots.ContainsKey(item.Id))Snapshots.Remove(Snapshots.Keys.First());
                Snapshots[item.Id]=page;
            }
            OpenThread=item.Id;
            ResultZoom=zoom;
            return Present(page,a);
        }
        return PageOf(item,a);
    }
}
