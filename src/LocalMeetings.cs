namespace Orbita;

internal record Meeting(string Id,string Title,string Transcript,DateTime When);
internal record Commitment(string Id,string MeetingId,string Title,string Person,string Description,bool Done);
internal sealed partial class LocalDesk
{
    public List<Meeting> Meetings {get;set;}=[];
    public List<Commitment> Commitments {get;set;}=[];
    public async Task<string> MeetingsAsync(string id,Args a,string transcript,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask)
    {
        if(id=="circleback_card_run")
        {
            var name=a.Need("tool");
            if(!Operation.All.TryGetValue(name,out var tool)||tool.Group!="circleback"||name.StartsWith("circleback_card_"))
                throw new InvalidOperationException("Elige una acción directa de reuniones.");
            if(a.Has("args")&&!a.Get("args").TrimStart().StartsWith('{'))throw new InvalidOperationException("args debe ser un objeto de parámetros.");
            return await MeetingsAsync(name,Args.Parse(tool,a.Object("args").ToJsonString()),transcript,accept,ask);
        }
        if(id=="circleback_card_connect")
        {
            if(string.IsNullOrWhiteSpace(transcript))throw new InvalidOperationException("Adjunta el texto, DOCX, PDF, VTT o SRT con la transcripción y pon el nombre de la reunión en «action».");
            var title=a.Need("action").Limit(200);
            if(Meetings.Count>=500||transcript.Length>50000||Meetings.Sum(x=>x.Transcript.Length)+transcript.Length>2000000)
                throw new InvalidOperationException("Reduce el tamaño de las transcripciones guardadas.");
            await accept("Importar reunión en este equipo",title+"\n\n"+transcript);
            var added=new Meeting(Id(),title,transcript,DateTime.Now);
            Meetings.Add(added);
            return "Reunión importada · "+title+"  ["+added.Id+"]";
        }
        var term=TextUtil.Key(a.Get("query","search"));
        var person=TextUtil.Key(a.Get("person"));
        string nameOrId=a.Get("meeting","meeting_id");
        static DateTime Date(string value,DateTime fallback)
        {
            if(value=="")return fallback;
            if(TextUtil.Key(value) is "hoy" or "today")return DateTime.Today;
            if(TextUtil.Key(value) is "ayer" or "yesterday")return DateTime.Today.AddDays(-1);
            if(!DateTime.TryParse(value,CultureInfo.GetCultureInfo("es-PE"),DateTimeStyles.AssumeLocal,out var date))
                throw new InvalidOperationException("Indica una fecha válida.");
            return date.Date;
        }
        var from=Date(a.Get("since","date"),DateTime.MinValue);
        var until=Date(a.Get("until","date"),DateTime.MaxValue);
        if(from>until)throw new InvalidOperationException("La fecha inicial es posterior al final.");
        var candidates=Meetings.Where(m=>m.When.Date>=from&&m.When.Date<=until&&
            (id=="circleback_action_items"||TextUtil.Key(m.Title+" "+m.Transcript).Contains(person))).ToArray();
        if(id=="circleback_meetings")return Join(candidates.Reverse().Where(m=>TextUtil.Key(m.Title+" "+m.Transcript).Contains(term))
            .Select(m=>$"{m.When:dd/MM/yyyy} · {m.Title}  [{m.Id}]"));
        string Summary(Commitment c)=>$"{(c.Done?"☑":"☐")} {c.Title} · {c.Person}  [{c.Id}]\n{c.Description}".Trim();
        if(id is "circleback_complete_action_item" or "circleback_card_toggle")
        {
            var list=Commitments.AsEnumerable();
            if(nameOrId!="")
            {
                var match=Pick(candidates,nameOrId,x=>x.Id,x=>x.Title,"reunión");
                list=list.Where(c=>c.MeetingId==match.Id);
            }
            var entry=Pick(list,a.Need("item","id"),x=>x.Id,x=>x.Title,"acuerdo");
            var updated=entry with{Done=a.Flag("done",id=="circleback_complete_action_item"||!entry.Done)};
            await accept("Cambiar estado del acuerdo",Summary(updated));
            Commitments[Commitments.IndexOf(entry)]=updated;
            return Summary(updated);
        }
        if(id=="circleback_action_items")
        {
            var status=a.Option("status","all","all","todos","open","pending","pendiente","complete","completed","hecho");
            return Join(Commitments.Where(c=>candidates.Any(m=>m.Id==c.MeetingId&&(nameOrId==""||m.Id==nameOrId||TextUtil.Key(m.Title).Contains(TextUtil.Key(nameOrId))))&&
                TextUtil.Key(c.Person).Contains(person)&&TextUtil.Key(c.Title+" "+c.Description).Contains(term)&&
                (status switch{"open" or "pending" or "pendiente"=>!c.Done,"complete" or "completed" or "hecho"=>c.Done,_=>true})).Select(Summary));
        }
        var keywords=a.Many("search_terms").Select(TextUtil.Key).Distinct().ToArray();
        if(keywords.Length>16||keywords.Any(k=>k.Length>100))throw new InvalidOperationException("Usa hasta 16 términos breves.");
        static string Excerpt(string body,string[] keys)
        {
            if(keys.Length==0)return body.Limit(1300);
            string normalized=TextUtil.Key(body);
            int index=keys.Select(k=>normalized.IndexOf(k,StringComparison.Ordinal)).Where(i=>i>=0).DefaultIfEmpty(-1).Min();
            if(index<0)return "";
            return body[Math.Max(0,Math.Min(index,body.Length)-480)..].Limit(1300);
        }
        if(id=="circleback_ask" && nameOrId=="")
        {
            a.Need("question");
            var corpus=Join(candidates.Reverse().Where(m=>keywords.Length==0||keywords.Any(k=>TextUtil.Key(m.Transcript).Contains(k)))
                .Take(6).Select(m=>m.Title+"\n"+Excerpt(m.Transcript,keywords)),"");
            if(corpus=="")return "No encontré reuniones que coincidan.";
            return await ask("Responde solo con las transcripciones, identifica la reunión y admite si faltan datos. "+a.Need("question"),corpus);
        }
        var meeting=Pick(candidates,nameOrId,x=>x.Id,x=>x.Title,"reunión");
        var related=Join(Commitments.Where(x=>x.MeetingId==meeting.Id).Select(Summary),"Sin acuerdos registrados.");
        switch(id)
        {
            case "circleback_card_open":
                string tab=a.Option("tab","overview","overview","summary","resumen","transcript","transcripcion","action_items","actions","acuerdos");
                return meeting.Title+"\n"+(tab switch{
                    "transcript" or "transcripcion"=>meeting.Transcript.Limit(24000),
                    "action_items" or "actions" or "acuerdos"=>related,
                    _=>related+"\n\n"+meeting.Transcript.Limit(2400)
                });
            case "circleback_card_transcript":
                int start=a.Number("from",0,0,meeting.Transcript.Length);
                string around=a.Get("around");
                string highlight=a.Get("highlight");
                if(around!="")
                {
                    int found=meeting.Transcript.IndexOf(around,start,StringComparison.OrdinalIgnoreCase);
                    if(found<0)return "No encontré el pasaje.";
                    start=Math.Max(start,found-400);
                }
                string section=meeting.Transcript[start..].Limit(24000);
                if(highlight=="")return section;
                int at=section.IndexOf(highlight,StringComparison.OrdinalIgnoreCase);
                if(at<0)throw new InvalidOperationException("El fragmento no está en la sección seleccionada.");
                return section.Insert(at+highlight.Length,"】").Insert(at,"【");
            case "circleback_add_action_item":
                if(Commitments.Count>=2000||a.Get("title").Length>500||a.Get("description").Length>5000||a.Get("assignee").Length>150)
                    throw new InvalidOperationException("Reduce la extensión o la cantidad de acuerdos.");
                var action=new Commitment(Id(),meeting.Id,a.Need("title"),a.Get("assignee"),a.Get("description"),false);
                await accept("Añadir acuerdo · "+meeting.Title,Summary(action));
                Commitments.Add(action);
                return Summary(action);
            case "circleback_ask":case "circleback_prep":case "circleback_recap":
                string instruction=id switch {
                    "circleback_ask"=>"Responde solo con esta transcripción. "+a.Need("question"),
                    "circleback_prep"=>"Prepara una agenda breve para la próxima reunión con los pendientes y preguntas.",
                    _=>"Resume las decisiones, responsables y plazos citados. No inventes datos ausentes."
                };
                var source=keywords.Length==0?meeting.Transcript:Excerpt(meeting.Transcript,keywords);
                if(source=="")return "No encontré esos términos en la reunión.";
                return await ask(instruction,meeting.Title+"\nAcuerdos\n"+related.Limit(1600)+"\nTranscripción\n"+source);
            default:throw new InvalidOperationException("Acción de reunión desconocida.");
        }
    }
}
