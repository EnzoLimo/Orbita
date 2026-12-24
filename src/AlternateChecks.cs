namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task AlternateInputs()
    {
        async Task Show(string id,object args,Func<Scenario,string,bool> valid,string detail,Action<Scenario>? prepare=null)
        {
            var s=new Scenario(id);HistorySeed(s);prepare?.Invoke(s);
            string problem="";
            try
            {
                var response=await s.Call(args);
                if(valid(s,response))Exercised(id,args);
                else problem="Resultado diferente del esperado";
            }
            catch(Exception e){problem=e.Message.Limit(160);}
            bool ok=problem=="";
            if(!ok)evidence[id][2]="FALLO";
            Check("Variante · "+id+" · "+detail+(ok?"":" · "+problem),ok);
        }
        await Show("circleback_card_toggle",new{id="acuerdo",done=false},(s,r)=>!s.Desk.Commitments.Single().Done&&s.Reviews.Count==1,
            "Un estado explícito prevalece sobre invertir.");
        await Show("claude_start",new{session="hilo",prompt="Continúa",confirm=true},(s,r)=>
            s.Desk.Threads.Count==2&&s.Desk.Threads.Last() is {Id:"hilo",Owner:"general"}&&s.Model[0].Data.Contains("segundo")&&s.Reviews.Count==1,
            "Continúa el hilo elegido y conserva la revisión.");
        await Show("claude_thread",new{session="hilo",show="user"},(s,r)=>r.Contains("primero")&&!r.Contains("segundo"),"Selecciona autor por alias de sesión.");
        await Show("claude_answer",new{session_id="hilo",text="Decisión local"},(s,r)=>s.Desk.Threads.Last().Entries[^2].Text=="Decisión local","Respuesta libre.");
        foreach(object args in new object[]{new{session="hilo"},new{sid="hilo"}})
            await Show("claude_stop",args,(s,r)=>s.Desk.Threads[0].State=="Detenida"&&s.Desk.Threads[1].State=="Archivada","Solo la sesión indicada cambia de estado.");
        await Show("claude_session",new{session_id="hilo",action="archive"},(s,r)=>s.Desk.Threads[0] is {Seen:true,State:"Archivada"},"Archiva mediante session_id.");
        await Show("claude_sync",new{sid="hilo",item="segunda",offset=2},(s,r)=>r=="gundo","Lee una entrada a partir del carácter indicado.");
        await Show("claude_sync",new{sid="hilo",item="segunda",img=true},(s,r)=>s.View.Saved?.Length>0,"Selecciona el PNG de la entrada.",
            s=>{s.Desk.LastImages["hilo/segunda/0"]=TestImage().Png;s.View.OnReview=p=>s.View.Saved=p.Preview;});
        await Show("claude_open_session",new{session="hilo"},(s,r)=>s.Desk.OpenThread=="hilo"&&r.Contains("[primera]"),"Abre mediante alias.");
        await Show("cue_ask",new{task_id="hilo",message="Ampliar"},(s,r)=>s.Desk.Threads.Last().Id=="hilo"&&s.Model.Single().Data.Contains("tercero"),"Conserva contexto de la tarea.");
        await Show("cue_agent",new{agent="codigo",files=new[]{"guia.txt"},message="Analizar"},(s,r)=>s.Desk.Threads.Last().Owner=="codigo"&&s.Model.Single().Data.Contains("Texto adjunto"),"Procesa un adjunto con el perfil elegido.",WithFile);
        await Show("cue_edit_agent",new{agent="general",about="Nueva guía"},(s,r)=>s.Desk.Helpers.Single(x=>x.Id=="general").Guide=="Nueva guía","Modifica la guía por alias.");
        await Show("cue_profile",new{agent="codigo"},(s,r)=>r.Contains("Código")&&!r.Contains("Trabajen juntos"),"Lee la ficha de un perfil individual.");
        await Show("cue_create_agent",new{name="Autor",about="Escribe con claridad"},(s,r)=>s.Desk.Helpers.Last().Guide=="Escribe con claridad","Conserva instrucciones de perfil.");
        await Show("cue_create_group",new{name="Colectivo",agents=new[]{"general","codigo"}},(s,r)=>s.Desk.Helpers.Last().Members.SequenceEqual(["general","codigo"]),"Conserva integrantes en orden.");
        await Show("cue_status",new{from="control",probe=true},(s,r)=>r.StartsWith("Origen · control")&&r.Contains("Referencias no resueltas: 0"),"Diagnóstico de referencias con procedencia.");
        await Show("googledocs_polish",new{document="doc",original="Hola",replacement="Saludos"},(s,r)=>s.Model.Count==0&&s.Desk.Papers.Single().Body=="Saludos Perú","Reemplazo exacto sin inferencia.");
        await Show("googledocs_insert",new{document="doc",position=4,inline=true,text=" hoy"},(s,r)=>s.Desk.Papers.Single().Body=="Hola hoy Perú","Inserción por índice.");
        await Show("googledocs_delete",new{document="doc",passage=" Perú"},(s,r)=>s.Desk.Papers.Single().Body=="Hola","Recorte de un documento concreto.");
        await Show("googletasks_complete",new{tasks=new[]{"dos","uno"}},(s,r)=>s.Desk.Items.Count==3&&s.Desk.Items[0].Done&&s.Desk.Items[1].Done&&!s.Desk.Items[2].Done,"Dos identificadores y una tercera tarea intacta.",
            s=>{s.Desk.Items.Add(new("dos","principal","Segunda","","",""));s.Desk.Items.Add(new("tres","principal","Tercera","","",""));});
        await Show("grokbot_send",new{addressedAs="codigo",message="Alternativa"},(s,r)=>s.Desk.Threads.Last().Entries.First().Text=="Alternativa"&&s.Desk.Threads.Last().Owner=="codigo","Texto y destinatario.");
        await Show("grokbot_card_send",new{bot="codigo",message="Resumen"},(s,r)=>s.Desk.Threads.Last().Owner=="codigo"&&s.Model.Count==1,"Destino individual desde tarjeta.");
        await Show("grokbot_card_send",new{newGroup=true,groupName="Equipo nuevo",members=new[]{"general","codigo"},message="Informe"},(s,r)=>
            s.Desk.Helpers.Last().Name=="Equipo nuevo"&&s.Model.Count==2&&s.Desk.Threads.Last().Owner==s.Desk.Helpers.Last().Id,"Grupo nuevo desde tarjeta y dos respuestas.");
        await Show("manus_dispatch",new{task_id="hilo",project_id="proyecto",prompt="Continúa"},(s,r)=>
            s.Desk.Threads.Last() is {Id:"hilo",Project:"proyecto"}&&s.Model.Single().Prompt.Contains("Serie"),"Continúa tarea y proyecto.");
        await Show("manus_dispatch",new{session="hilo",project="Serie",prompt="Reanuda"},(s,r)=>
            s.Desk.Threads.Last().Id=="hilo"&&s.Model.Single().Data.Contains("segundo"),"Sesión y nombre de proyecto.");
        await Show("manus_task",new{task_id="hilo",thread_turn="segunda",snap=true,z=135},(s,r)=>
            r=="segundo"&&s.Desk.Snapshots["hilo"]=="segundo"&&s.Desk.ResultZoom==1.35,"Captura y ampliación de un turno.");
        await Show("manus_task",new{task_id="hilo",reopen_snap=true},(s,r)=>r=="guardada"&&s.Desk.OpenThread=="hilo","Restaurar una instantánea conservada.",s=>s.Desk.Snapshots["hilo"]="guardada");
        await GuardInputs();
    }
    private static async Task GuardInputs()
    {
        foreach(var op in Operation.All.Values)
        {
            foreach(var key in op.Fields.Where(f=>f is "token" or "reopen_token"))
            {
                var s=new Scenario(op.Id);var before=s.Snapshot();
                bool denied=await Fails<InvalidOperationException>(()=>s.Call(new Dictionary<string,string>{{key,"marcador-de-prueba"}}));
                bool ok=denied&&s.Snapshot()==before&&s.Reviews.Count==0;
                Check("Credencial bloqueada antes de revisar · "+op.Id+" · "+key,ok);
                evidence[op.Id][6]+=" El campo "+key+" está bloqueado en instrucciones.";
                if(!ok)evidence[op.Id][2]="FALLO";
            }
        }
        foreach(string id in new[]{"cue_agent","cue_agents"})
        {
            var s=new Scenario(id);WithFile(s);
            Check("Adjunto sin mensaje rechazado · "+id,await Fails<InvalidOperationException>(()=>s.Call(new{}))&&s.Model.Count==0);
        }
        var manus=new Scenario("manus_task");
        foreach(var data in new object[]{new{task_id="hilo",z=20},new{task_id="hilo",reopen_snap=true},new{task_id="hilo",draft="Sin cambios",since=700},
            new{task_id="hilo",thread_turn=1,since=1},new{task_id="hilo",draft="No guardar",snap=true,reopen_snap=true}})
        {
            var before=manus.Snapshot();
            Check("Consulta incoherente sin mutación de borrador ni vista",await Fails<InvalidOperationException>(()=>manus.Call(data))&&manus.Snapshot()==before&&manus.Desk.ResultZoom==1);
        }
        var privileged=new Scenario("manus_send");
        bool blocked=await Fails<InvalidOperationException>(()=>privileged.Call(new{task_id="hilo",prompt="Ayuda",connectors=new[]{"externo"}}));
        Check("Manus local bloquea el uso implícito de conectores",blocked&&privileged.Model.Count==0&&privileged.Reviews.Count==0);
        evidence["manus_send"][6]+=" connectors requiere un adaptador explícito.";
    }
}
