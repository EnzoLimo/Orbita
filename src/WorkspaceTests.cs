using System.Text.Json.Nodes;

namespace Orbita;

internal static partial class Diagnostics
{
    private static LocalDesk ExampleDesk()
    {
        var desk=new LocalDesk
        {
            Items=[new("uno","principal","Ensayar","Sin ruido","2026-12-28","alta")],
            BeforeTask=new("cambio",[new("principal","Principal")],[]),
            Papers=[new("doc","Ensayo","Hola Perú",DateTime.Now)],
            PaperHistory=[new("edicion","doc",new("doc","Ensayo","Antes",DateTime.Now))],
            Meetings=[new("reunion","Viernes","María hará el guion del video.",DateTime.Now)],
            Commitments=[new("acuerdo","reunion","Guion","María","Detalle",false)],
            Threads=[new("hilo","general","Ideas","","Respondida",[new("General","Resultado A",DateTime.Now,["datos.txt"])])],
            Projects=[new("proyecto","Serie","Resumen")]
        };
        desk.Helpers.Add(new("grupo","Equipo","Trabajen juntos",["general","codigo"]));
        return desk;
    }
    private static object Example(string id)=>id switch {
        "googledocs_new"=>new{title="Nuevo",content="Inicio"},
        "googledocs_find"=>new{query="Ensayo"},
        "googledocs_insert"=>new{text=" mundo",after="Hola",inline=true},
        "googledocs_delete"=>new{passage="Perú"},
        "googledocs_polish"=>new{original="Hola",replacement="Saludos"},
        "googledocs_rename"=>new{new_title="Otra"},
        "googledocs_format"=>new{font_size=16,font="Arial"},
        "googledocs_download"=>new{format="docx"},
        "googledocs_card_file"=>new{file_id="doc",action="open"},
        "googledocs_card_open"=>new{doc_id="doc"},
        "googledocs_card_undo"=>new{edit_id="edicion"},
        "googletasks_add" or "googletasks_card_add"=>new{title="Repasar",due="2026-12-29"},
        "googletasks_update"=>new{task="uno",title="Nuevo título",append_notes="Nuevo"},
        "googletasks_delete" or "googletasks_complete"=>new{task="uno"},
        "googletasks_card_toggle"=>new{task_id="uno",done=true},
        "googletasks_new_list"=>new{title="Secundaria"},
        "googletasks_card_undo"=>new{undo_id="cambio"},
        "googletasks_card_sort"=>new{sort="title",list_id="principal"},
        "circleback_ask"=>new{question="¿Quién prepara el guion?"},
        "circleback_add_action_item"=>new{title="Grabar",meeting="reunion"},
        "circleback_complete_action_item"=>new{item="acuerdo"},
        "circleback_card_toggle"=>new{id="acuerdo"},
        "circleback_card_connect"=>new{action="Lunes"},
        "circleback_card_run"=>new{tool="circleback_recap",args=new{meeting="reunion"}},
        "claude_start" or "manus_dispatch" or "manus_send" or "manus_compose"=>new{prompt="Ayuda"},
        "claude_create_agent" or "cue_create_agent" or "grokbot_create" or "manus_new_project"=>new{name="Nuevo"},
        "cue_create_group"=>new{name="Nuevo",agents=new[]{"general","codigo"}},
        "grokbot_card_group_create"=>new{groupName="Nuevo",members=new[]{"general","codigo"}},
        "grokbot_card_group_edit"=>new{group="grupo",name="Editado",members=new[]{"codigo","general"}},
        "cue_edit_agent"=>new{agent="general",name="Editado"},
        "claude_send" or "claude_answer" or "cue_reply"=>new{text="Más detalles"},
        "claude_ctl"=>new{op="archive"},
        "claude_session"=>new{action="rename",value="Revisión"},
        "cue_ask" or "grokbot_send" or "grokbot_card_send"=>new{message="Resume"},
        "cue_decide"=>new{decision="Aprobada"},
        "cue_approve" or "manus_confirm"=>new{choice="Aprobada"},
        "cue_rename_task" or "manus_rename"=>new{title="Nuevo"},
        "grokbot_card_action"=>new{action="Aprobada"},
        _=>new{}
    };
    internal static int RunActions(string output)
    {
        Directory.CreateDirectory(output);
        try { TestWorkspace(output).GetAwaiter().GetResult(); }
        catch(Exception error) { Check(error.ToString().ReplaceLineEndings(" "),false); }
        File.WriteAllLines(Path.Combine(output,"resultado.txt"),results.Append($"Fallos {failures}"));
        return failures==0?0:1;
    }
    private static async Task TestWorkspace(string output)
    {
        Check("Catálogo · 128 acciones únicas en siete familias",Operation.All.Count==128&&Operation.All.Values.Select(o=>o.Group).Distinct().Count()==7);
        var token=CancellationToken.None;
        var readiness=new Agent(new Simulation(),new Profile(),new Brain(),Task.FromResult(new List<Installed>()),new PracticeDesktop());
        foreach(string id in Operation.Removed)
        {
            try
            {
                await readiness.Run("local "+id,Mode.Agent,null,null,"",token);
                Check("Adaptador retirado · "+id,false);
            }
            catch(InvalidOperationException e){Check("Adaptador retirado · "+id,e.Message.Contains("desconocida"));}
        }
        foreach(var op in Operation.All.Values)
        {
            bool rejected=false;
            try { Args.Parse(op,"{\"campo_fuera_del_catalogo\":true}"); }
            catch(InvalidOperationException) { rejected=true; }
            Check("Validación de esquema · "+op.Id,rejected);
        }
        var image=TestImage();
        var sample=new Resource("Ejemplo","Transcripción de prueba",image);
        foreach(var op in Operation.All.Values.Where(x=>x.Local&&!Agent.IsCompanion(x.Id)))
        {
            var desk=ExampleDesk();
            desk.LastImages["hilo"]=image.Png;
            var view=new Simulation();
            string id=op.Id;
            try
            {
                var args=Args.Parse(op,JsonSerializer.Serialize(Example(id)));
                int approved=0;
                Task Accept(string title,string content){approved++;return Task.CompletedTask;}
                Task<string> Ask(string instruction,string material)=>Task.FromResult("Texto de prueba · "+instruction.Limit(44));
                var result=op.Group switch{
                    "googledocs"=>await desk.DocumentsAsync(id,args,"Texto",Accept,Ask,view,token),
                    "googletasks"=>await desk.TasksAsync(id,args,Accept),
                    "circleback"=>await desk.MeetingsAsync(id,args,sample.Text,Accept,Ask),
                    _=>await desk.AssistantsAsync(id,args,id is "cue_agents" or "cue_agent"?null:sample,Accept,Ask,[new("demo","http://127.0.0.1:1234/mcp")],view,token)
                };
                var item=desk.Threads.LastOrDefault();
                bool passed=id switch {
                    "googledocs_new"=>desk.Papers.Count==2 && approved==1,
                    "googledocs_insert"=>desk.Papers.Single().Body=="Hola mundo Perú",
                    "googledocs_delete"=>desk.Papers.Single().Body=="Hola ",
                    "googledocs_polish"=>desk.Papers.Single().Body=="Saludos Perú",
                    "googledocs_format"=>desk.Papers.Single().Size==16,
                    "googledocs_rename"=>desk.Papers.Single().Title=="Otra",
                    "googledocs_undo" or "googledocs_card_undo"=>desk.Papers.Single().Body=="Antes",
                    "googledocs_download"=>view.SavedFormat=="docx"&&view.Saved?.Length>200,
                    "googledocs_find"=>result.Contains("Ensayo"),
                    "googledocs_open" or "googledocs_read" or "googledocs_card_open" or "googledocs_card_file"=>result=="Hola Perú",
                    "googletasks_new_list"=>desk.Lists.Count==2,
                    "googletasks_complete" or "googletasks_card_toggle"=>desk.Items.Single().Done,
                    "googletasks_add" or "googletasks_card_add"=>desk.Items.Count==2&&approved==1,
                    "googletasks_delete" or "googletasks_undo" or "googletasks_card_undo"=>desk.Items.Count==0,
                    "googletasks_update"=>desk.Items.Single().Notes.Contains("Nuevo")&&desk.Items.Single().Title=="Nuevo título",
                    "circleback_card_connect"=>desk.Meetings.Count==2&&approved==1,
                    "circleback_complete_action_item" or "circleback_card_toggle"=>desk.Commitments.Single().Done,
                    "circleback_add_action_item"=>desk.Commitments.Count==2,
                    "circleback_ask" or "circleback_prep" or "circleback_recap" or "circleback_card_run"=>result.StartsWith("Texto de prueba"),
                    "circleback_meetings"=>result.Contains("Viernes"),
                    "circleback_action_items"=>result.Contains("Guion"),
                    "circleback_card_open" or "circleback_card_transcript"=>result.Contains("María"),
                    "cue_create_agent" or "claude_create_agent" or "grokbot_create" or "cue_create_group" or "grokbot_card_group_create"=>desk.Helpers.Last().Name=="Nuevo",
                    "grokbot_card_group_edit" or "cue_edit_agent"=>desk.Helpers.Any(x=>x.Name=="Editado"),
                    "manus_new_project"=>desk.Projects.Count==2,
                    "manus_projects"=>result.Contains("Serie"),
                    "manus_delete"=>desk.Threads.Count==0,
                    "claude_stop" or "cue_stop" or "manus_stop"=>item?.State=="Detenida",
                    "cue_rename_task" or "manus_rename"=>item?.Title=="Nuevo",
                    "grokbot_card_image"=>view.Count==1,
                    "grokbot_card_seen"=>item?.Seen==true,
                    "grokbot_card_action" or "cue_approve" or "cue_decide" or "manus_confirm"=>item?.State.Contains("Aprobada")==true,
                    "claude_ctl"=>item?.State=="Archivada",
                    "claude_session"=>item?.Title=="Revisión",
                    "manus_files"=>result=="datos.txt",
                    "manus_result" or "grokbot_card_entry"=>result=="Resultado A",
                    "cue_ask" or "manus_send" or "manus_dispatch" or "manus_attach" or "claude_start" or "claude_send" or "claude_answer" or "cue_reply" or "grokbot_send" or "grokbot_card_send"=>item?.Entries.Last().Text.StartsWith("Texto de prueba")==true,
                    _ when op.Group=="googletasks"=>result.Contains("Ensayar"),
                    _ when id.EndsWith("connectors")=>result=="demo",
                    _=>!string.IsNullOrWhiteSpace(result)&&!result.StartsWith("No hay")
                };
                Check("Local · "+id,passed);
            }
            catch(Exception e){Check("Local · "+id+" · "+e.Message.Limit(145),false);}
        }
        var path=Path.Combine(output,"documento.docx");
        var example=new Paper("a","Título","¡Hola Perú!\nA & B <C> 📝",DateTime.Now,"Arial",14);
        File.WriteAllBytes(path,WordFile.Create(example));
        Check("Documento · ida y vuelta DOCX",Library.Read(path).Trim().ReplaceLineEndings("\n")==example.Body);
        using var brain=new Brain();
        var sim=new Simulation();
        var vault=new Vault(Path.Combine(output,"prueba-local"));
        var agent=new Agent(sim,vault.Data,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        Task<string> Run(string request,Resource? attachment=null)=>agent.Run(request,Mode.Agent,null,attachment,"",token);
        await Run("Crea una tarea Ensayar");
        await Run("Completa la tarea Ensayar");
        Check("Órdenes de tareas",vault.Data.Desk.Items is [{Done:true}]);
        await Run("Deshaz la última tarea");
        Check("Revertir sin duplicar",vault.Data.Desk.Items is [{Done:false}]);
        await Run("Crea documento Ideas: Guion");
        await Run("Añade al documento Ideas: Sonido");
        Check("Editar documento por nombre",await Run("Lee el documento Ideas")=="Guion\nSonido");
        await Run("Importa reunión Lunes",sample);
        Check("Conservar el título de reunión",vault.Data.Desk.Meetings.Single().Title=="Lunes");
        sim.Accept=false;
        try{await Run("Elimina la tarea Ensayar");}catch(OperationCanceledException){}
        Check("Rechazo sin pérdida de datos",vault.Data.Desk.Items.Count==1);
        vault.Save();
        var restored=new Vault(Path.Combine(output,"prueba-local")).Data.Desk;
        Check("Reabrir documentos, reuniones y listas",restored.Papers.Count==1&&restored.Meetings.Count==1&&restored.Items.Count==1);
        bool denied=false;
        try{await Run("local circleback_card_run {\"tool\":\"googletasks_delete\",\"args\":{\"task\":\"Ensayar\"}}");}catch(InvalidOperationException){denied=true;}
        Check("No ejecutar una acción cruzada desde reuniones",denied&&restored.Items.Count==1);
        Check("Fuentes locales sin claves ni consultas de red",!brain.Loaded && vault.Data.Google==null);
        await TestCompanion();
    }
}
