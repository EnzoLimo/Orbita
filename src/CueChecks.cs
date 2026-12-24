namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task CueCases()
    {
        await Case("cue_ask",new{message="Resuelve",agent="general",files=new[]{"guia.txt"},mode="research",intent="evaluar",review=true,route="agent",from="voz"},
            (s,r)=>s.Desk.Threads.Last().Origin=="voz"&&s.Model.Count==1&&new[]{"Resuelve","research","evaluar","Revisa"}.All(t=>s.Model[0].Prompt.Contains(t))&&s.Model[0].Data.Contains("Texto adjunto"),
            new{route="agent",message="sin perfil"},"Resuelve el destinatario y entrega intención, modo, revisión y material al modelo.","Ruta de asistente sin destinatario.",WithFile,LocalModel);
        await Case("cue_agents",new{agent="grupo",message="Debatan",files=new[]{"guia.txt"},from="grupo"},
            (s,r)=>s.Model.Count==2&&s.Desk.Threads.Last().Owner=="grupo"&&s.Desk.Threads.Last().Entries.Count==3&&s.Model.All(m=>m.Data.Contains("Texto adjunto")),
            new{agent="desconocido"},"Invoca a los dos miembros con el adjunto y conserva sus dos respuestas.","Grupo inexistente.",WithFile,LocalModel);
        await Case("cue_agent",new{agent_id="codigo",message="Revisar",from="ficha"},(s,r)=>s.Desk.Threads.Last().Owner=="codigo"&&s.Model.Single().Prompt.Contains("Código")&&s.Reviews[0].Content.StartsWith("Origen"),
            new{agent="general",agent_id="codigo"},"Resuelve el perfil por ID y procesa la petición como ese perfil.","Identificadores contradictorios.",null,LocalModel);
        await Case("cue_activity",new{from="panel"},(s,r)=>r.Split('\n').Length==5&&r.Contains("primero")&&r.Contains("texto previo")&&r.StartsWith("Origen"),
            new{from="entrada\ninválida"},"Muestra una entrada por evento de los dos hilos con su origen.","Origen con control de línea.",HistorySeed);
        await Case("cue_edit_agent",new{agent_id="codigo",name="Otro nombre",about="Guía nueva",from="ficha"},
            (s,r)=>s.Desk.Helpers.Single(h=>h.Id=="codigo") is {Guide:"Guía nueva",Name:"Otro nombre"}&&s.Desk.Helpers[0].Name=="General",
            new{agent="codigo",name="General"},"Renombra el perfil y cambia la guía sin romper su ID.","Nombre ya usado.");
        await Case("cue_decide",new{decision="Continuar",agent="general",task_id="hilo",from="panel"},
            (s,r)=>s.Desk.Threads[0].LastDecision=="Continuar"&&s.Desk.Threads[0].DecisionEntry=="tercera",
            new{decision="otra",agent="codigo",task_id="hilo"},"Vincula la decisión al último evento de la tarea.","Tarea ajena al perfil.",HistorySeed,LocalThread);
        await Case("cue_inbox",new{from="bandeja"},(s,r)=>r.Contains("[hilo]")&&!r.Contains("[viejo]")&&r.Contains("bandeja"),
            new{from=new string('x',160)},"Excluye los hilos leídos.","Origen excesivo.",HistorySeed);
        await Case("cue_recent",new{query="ideas",open=true,from="panel"},(s,r)=>s.Desk.OpenThread=="hilo"&&r.Contains("tercero")&&!r.Contains("texto previo"),
            new{query="ausente",open=true},"Abre el único resultado seleccionado de recientes.","Búsqueda vacía al abrir.",HistorySeed);
        await Case("cue_rename_task",new{task_id="hilo",query="Ide",title="Rodaje"},(s,r)=>s.Desk.Threads[0].Title=="Rodaje"&&s.Desk.Threads[1].Title=="Viejo",
            new{title="Prueba",task_id="viejo",query="Ide"},"Cambia el título si consulta e identificador coinciden.","ID y término contradictorios.",HistorySeed);
        await Case("cue_help",new{from="menú"},(s,r)=>r.StartsWith("Origen · menú")&&r.Contains("cue_ask")&&r.Contains("cue_agent")&&!r.Contains("manus_"),
            new{from="a\tb"},"Presenta la ayuda de Cue desde el origen pedido.","Metadatos con caracteres de control.");
        await Case("cue_reply",new{task_id="hilo",agent="general",text="Otro mensaje",files=new[]{"guia.txt"},from="botón"},
            (s,r)=>s.Desk.Threads.Count==1&&s.Desk.Threads.Single().Entries.Count==3&&s.Model[0].Data.Contains("Resultado A")&&s.Model[0].Prompt.Contains("Otro mensaje"),
            new{task_id="hilo",agent="codigo",text="otro"},"Agrega una respuesta al hilo con contexto del mensaje anterior.","Asistente incorrecto para el hilo.",WithFile,LocalModel);
        await Case("cue_approve",new{task_id="hilo",event_id="tercera",choice="Aceptar",tap=true},
            (s,r)=>s.Desk.Threads[0] is {LastDecision:"Aceptar",DecisionEntry:"tercera"}&&s.Reviews.Count==1,
            new{task_id="hilo",event_id="segunda",choice="Aceptar"},"Registra la elección sobre el evento actual tras revisión.","Evento anterior ya superado.",HistorySeed,LocalThread);
        await Case("cue_open_task",new{task_id="hilo",from="inbox"},(s,r)=>s.Desk.OpenThread=="hilo"&&r.Contains("primero")&&r.Contains("inbox"),
            new{task_id="fantasma"},"Selecciona la tarea preservando su historial.","ID inexistente.",HistorySeed);
        await Case("cue_poll",new{task_id="viejo",agent_id="codigo"},(s,r)=>r.Contains("Archivada")&&r.Contains("1 entradas")&&!r.Contains("Respondida"),
            new{task_id="viejo",agent_id="general"},"Consulta el estado del hilo del asistente correspondiente.","Otro asistente.",HistorySeed,LocalThread);
        await Case("cue_connectors",new{from="ficha"},(s,r)=>r.Contains("activo")&&!r.Contains("oculto")&&r.Contains("ficha"),
            new{from=new string('z',150)},"Filtra servidores habilitados y conserva el origen.","Origen excesivo.",null,"Inventario del perfil local.");
        await Case("cue_profile",new{agent_id="grupo",from="panel"},(s,r)=>r.Contains("Equipo")&&r.Contains("general, codigo")&&r.Contains("Trabajen juntos"),
            new{agent_id="falta"},"Resuelve nombre, miembros y guía del grupo.","Perfil inexistente.");
        await Case("cue_create_agent",new{name="Lector",skip_role=true,background="pizarra",shape="círculo",face="alegre",confirm=true,tap=true,from="panel"},
            (s,r)=>s.Desk.Helpers.Last() is {Guide:"",Shape:"círculo",Face:"alegre",Background:"pizarra"}&&s.Reviews.Count==1,
            new{name="X",skip_role=true,about="Guía"},"Guarda apariencia y perfil sin rol. Las banderas no omiten la confirmación.","Rol contradictorio con skip_role.",null,"Atributos locales, sin avatar del proveedor.");
        await Case("cue_create_group",new{name="Mesa",member_ids=new[]{"codigo","general"},message="Inicien",confirm=true,tap=true,from="grupo"},
            (s,r)=>s.Desk.Helpers.Last().Members.SequenceEqual(["codigo","general"])&&s.Model.Count==2&&s.Desk.Threads.Last().Owner==s.Desk.Helpers.Last().Id,
            new{name="Mesa",agents=new[]{"general","general"}},"Crea grupo y envía el primer mensaje a cada miembro.","Miembros duplicados.",null,LocalModel);
        foreach(string id in new[]{"cue_status","manus_status"})
            await Case(id,new{probe=true},(s,r)=>r.Contains("Referencias no resueltas: 1")&&r.Contains("conectores habilitados: 1"),
                new{probe="fallo"},"La sonda encuentra un hilo huérfano y cuenta solo servidores habilitados.","Valor de sondeo inválido.",
                s=>s.Desk.Threads[0]=s.Desk.Threads[0] with{Owner="sin-destino"},"Sonda de consistencia local. Sin autenticar cuentas.");
    }
}
