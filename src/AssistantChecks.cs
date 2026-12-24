namespace Orbita;

internal static partial class Diagnostics
{
    private const string LocalModel="Motor de respuesta simulado. Conversación local, sin ejecución externa.";
    private const string LocalThread="Registro y controles locales. Sin sesión del proveedor.";
    private static readonly CancellationToken AlreadyStopped=new(true);
    private static void HistorySeed(Scenario s)
    {
        var t=s.Desk.Threads[0];
        s.Desk.Threads[0]=t with{Folder="grupo/lima",Project="proyecto",Entries=[
            new Dialogue("Tú","primero",DateTime.Now.AddMinutes(-2),["nota.md"]){Id="primera"},
            new Dialogue("General","segundo",DateTime.Now.AddMinutes(-1),["imagen.png"]){Id="segunda",Kind="document"},
            new Dialogue("General","tercero",DateTime.Now,[]){Id="tercera"}
        ]};
        s.Desk.Threads.Add(new ThreadLog("viejo","codigo","Viejo","","Archivada",
            [new("Código","texto previo",DateTime.Today.AddDays(-35),["viejo.csv"])],true){Folder="anterior"});
    }
    private static void WithFile(Scenario s)=>s.Material=new("guia.txt","Texto adjunto de control");
    private static async Task AssistantCases()
    {
        await Case("claude_start",new{prompt="Revisa el bucle",intent="diagnóstico",name="Análisis",folder="grupo/lima",agent="codigo",
            style="Conciso",mode="plan",model="local",effort="high",ultracode=true,sessions=new[]{"hilo"},reference="datos adicionales",files=new[]{"guia.txt"},
            add_dirs=new[]{"anterior"},disabled_mcp=new[]{"m1"},disabled_plugins=new[]{"p1"},background=true,worktree=true,from="panel",cid="primer-envio",where="local"},
            (s,r)=>s.Desk.Threads.Last() is {Folder:"grupo/lima",Owner:"codigo",Title:"Análisis",Origin:"panel",Preset:"profundo"}&&
                s.Desk.OpenThread==""&&s.Desk.Sent.Count==1&&new[]{"Conciso","plan","diagnóstico","m1","p1","Rama"}.All(v=>s.Model[0].Prompt.Contains(v))&&
                new[]{"segundo","datos adicionales","Texto adjunto","texto previo"}.All(v=>s.Model[0].Data.Contains(v)),
            new{prompt="p",model="externo"},"Crea sesión con perfil, restricciones, adjuntos y referencias sobre contexto local.","Modelo no configurado.",s=>{HistorySeed(s);WithFile(s);},
            "Modelo sustituido. worktree crea rama del historial. add_dirs consulta carpetas de hilos, sin Git ni lectura arbitraria.");
        await Case("claude_thread",new{session_id="hilo",show="last"},(s,r)=>r.Contains("[tercera]")&&!r.Contains("[segunda]"),
            new{session_id="hilo",show="oculto"},"Obtiene la última intervención del hilo solicitado.","Vista inválida.",HistorySeed);
        await Case("claude_answer",new{sid="hilo",said="Prefiero",picks=new[]{"dos"},answers=new{color="rojo"},choice="salida",rid="r1",from="panel"},
            (s,r)=>s.Desk.Threads.Last().Entries.Count==3&&s.Desk.Sent.Single().Key=="claude_answer/r1"&&
            new[]{"Prefiero","rojo","salida","dos"}.All(k=>s.Model[0].Prompt.Contains(k)),
            new{sid="hilo",text="una",said="otra"},"Entrega elecciones y respuesta, conserva el hilo y registra rid.","Fuentes de texto contradictorias.",null,LocalModel);
        await Case("claude_inbox",new{folder="grupo/lima"},(s,r)=>r.Contains("Ideas")&&!r.Contains("Viejo"),AlreadyStopped,
            "Bandeja excluye hilos leídos y ajenos a la carpeta.","Cancelación antes de resolver la bandeja.",HistorySeed);
        await Case("claude_recents",new{folder="grupo/lima",query="idea",day="hoy",status="respondida"},
            (s,r)=>r.Contains("[hilo]")&&!r.Contains("[viejo]"),new{day="inválido"},"Combina fecha, título, estado y carpeta.","Fecha inválida.",HistorySeed);
        await Case("claude_home",new{prompt="Pendiente",draft="Detalles"},(s,r)=>s.Desk.LocalDraft=="Pendiente\nDetalles"&&r.Contains("[hilo]"),
            null,"Guarda un borrador con la petición y devuelve las sesiones recientes.","Revisión rechazada.");
        await Case("claude_usage",new{},(s,r)=>r.Contains("2 sesiones")&&r.Contains("4 intervenciones")&&r.Contains(s.Desk.Threads.Sum(t=>t.Entries.Sum(e=>e.Text.Length))+" caracteres"),
            AlreadyStopped,"Calcula intervenciones y caracteres desde los datos de dos hilos.","Consulta cancelada.",HistorySeed,"Mide historial local. Sin consumo facturado.");
        await Case("claude_session",new{action="rename",session="hilo",value="Otro",confirm=true},(s,r)=>s.Desk.Threads.Single().Title=="Otro"&&s.Reviews.Count==1,
            new{action="colapsar"},"Renombra la sesión después de revisión.","Operación desconocida.");
        await Case("claude_create_agent",new{name="Revisor",scope="project",folder="equipo",description="Valida",prompt="Sin editar",confirm=true},
            (s,r)=>s.Desk.Helpers.Last() is {Guide:"Valida\nSin editar",Folder:"equipo"}&&s.Reviews.Count==1,
            new{name="R",scope="project"},"Crea un perfil con instrucciones y ámbito de carpeta.","Proyecto sin carpeta.",null,LocalThread);
        foreach(string id in new[]{"claude_skills","manus_skills"})
        {
            string group=Operation.All[id].Group;
            await Case(id,new{},(s,r)=>r.Split('\n').Length==Operation.All.Values.Count(o=>o.Local&&o.Group==group&&!Agent.IsCompanion(o.Id))&&
                r.Contains(group=="claude"?"claude_start":"manus_dispatch")&&!r.Contains("token")&&!r.Contains(group+"_credits"),
                AlreadyStopped,"Lista capacidades instaladas de la familia, sin credenciales ni herramientas externas.","Cancelación previa.",null,"Capacidades de Órbita. Sin inventario de la cuenta.");
        }
        await Case("claude_help",new{page="start"},(s,r)=>r.StartsWith("claude_start")&&r.Contains("prompt"),
            new{page=100},"Resuelve una página específica y genera el ejemplo correspondiente.","Página fuera de rango.");
        await Case("claude_send",new{sid="hilo",text="Continuar",cid="c42",confirm=true,files=new[]{"guia.txt"},from="prueba"},
            (s,r)=>s.Desk.Threads.Count==1&&s.Model[0].Data.Contains("Resultado A")&&s.Model[0].Data.Contains("Texto adjunto")&&
                s.Desk.Threads[0].Entries[^2].Files.Single()=="guia.txt"&&s.Reviews.Count==1,
            new{sid="hilo",text="otro",files=new[]{"extra.txt"}},"Continúa el mismo hilo con su historial y archivo solicitado.","Nombre de adjunto no coincidente.",WithFile,LocalModel);
        await Case("claude_sync",new{sid="hilo",cursor=1,before=3,offset=0,img=false},(s,r)=>r.Contains("[segunda]")&&!r.Contains("[tercera]")&&!r.Contains("[primera]"),
            new{sid="hilo",cursor=25},"Página de intervenciones entre dos cursores.","Cursor fuera de rango.",HistorySeed);
        await Case("claude_ctl",new{op="archive",sid="hilo"},(s,r)=>s.Desk.Threads.Single() is {State:"Archivada",Seen:true},
            new{op="iniciar_programa"},"Archiva y marca leída una sesión.","Operación no admitida.");
        await Case("claude_task_status",new{session_id="hilo",poll=5},(s,r)=>r.Contains("Respondida")&&r.Contains("3 entradas")&&!r.Contains("texto previo"),
            new{session_id="hilo",poll=6000},"Sondeo acotado del estado y número actual de intervenciones.","Espera excesiva.",HistorySeed,LocalThread);
        await Case("claude_open_session",new{query="Idea",session_id="hilo"},(s,r)=>s.Desk.OpenThread=="hilo"&&r.Contains("segundo")&&!r.Contains("texto previo"),
            new{session_id="viejo",query="Idea"},"Filtra y establece el hilo activo.","El ID no corresponde a la búsqueda.",HistorySeed);
        foreach(string id in new[]{"claude_connectors","manus_connectors"})
            await Case(id,id=="claude_connectors"?new{set="oculto",action="enable",on=true,from="panel"}:new{set="oculto",on=true},
                (s,r)=>s.Servers.All(x=>x.Enabled)&&s.Reviews.Single().Content.Contains("4444")&&r.Contains("oculto"),
                new{set="ausente",on=true},"Cambia únicamente el conector seleccionado tras revisión.","Conector inexistente.",null,"Estado de configuración en memoria. Sin contactar a servidores.");
        foreach(string id in new[]{"claude_stop","cue_stop","manus_stop"})
        {
            object data=id switch{"claude_stop"=>new{session_id="hilo",from="panel"},"cue_stop"=>new{agent="general",task_id="hilo",from="panel"},_=>new{task_id="hilo",embed=true}};
            object missing=id=="claude_stop"?new{session_id="ausente"}:new{task_id="ausente"};
            await Case(id,data,(s,r)=>s.Desk.Threads[0].State=="Detenida"&&s.Desk.Threads[1].State=="Archivada"&&s.Reviews.Count==1,
                missing,"Detiene el hilo elegido y conserva el otro.","Sesión inexistente.",HistorySeed,LocalThread);
        }
    }
}
