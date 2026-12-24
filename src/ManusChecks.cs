namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task ManusCases()
    {
        await Case("manus_dispatch",new{prompt="Redacta",mode="plan",profile="fast",new_chat=true,route_project="proyecto",attach=true,intent="iniciar",route="project",files=new[]{"guia.txt"},reference="hilo"},
            (s,r)=>s.Desk.Threads.Last() is {Project:"proyecto",Preset:"rapido"}&&s.Model.Single().Data.Contains("Resultado A")&&s.Model[0].Prompt.Contains("Serie")&&s.Model[0].Data.Contains("Texto adjunto"),
            new{prompt="x",new_chat=true,task_id="hilo"},"Inicia un hilo de proyecto con archivo, permiso de adjuntar y referencia a otra tarea.","Hilo existente incompatible con new_chat.",WithFile,LocalModel);
        await Case("manus_task",new{task_id="hilo",query="Ideas",draft="Revisar",embed=true,since=1,poll=2,snap=true,z=120,thread_before=3},
            (s,r)=>s.Desk.Threads[0].Draft=="Revisar"&&s.Desk.ResultZoom==1.2&&s.Desk.Snapshots["hilo"].Contains("segundo")&&
                !s.Desk.Snapshots["hilo"].Contains("tercero")&&r.Contains("\"local\":true"),
            new{task_id="ajeno"},"Persiste borrador e instantánea paginada y selecciona zoom de lectura.","Tarea ajena.",HistorySeed,LocalThread);
        await Case("manus_send",new{prompt="Amplía",task_id="hilo",mode="ask",profile="profundo",project_id="proyecto",attachments=new[]{"guia.txt"},task_references=new[]{"viejo"},skills=new[]{"análisis"},send_id="envio-1"},
            (s,r)=>s.Desk.Sent.Single().Thread=="hilo"&&s.Desk.Threads.Last().Preset=="profundo"&&s.Model.Single().Data.Contains("texto previo")&&s.Model[0].Prompt.Contains("análisis"),
            new{task_id="hilo",prompt="p",connectors=new[]{"no-autorizado"}},"Agrega mensaje en perfil profundo con adjunto, referencia y registro de entrega.","Rechaza invocar conectores implícitos.",s=>{HistorySeed(s);WithFile(s);},LocalModel);
        await Case("manus_confirm",new{task_id="hilo",choice="Conservar",event_id="tercera",embed=true},
            (s,r)=>s.Desk.Threads[0].LastDecision=="Conservar"&&s.Desk.Threads[0].DecisionEntry=="tercera"&&r.Contains("content")&&s.Reviews.Count==1,
            new{task_id="hilo",choice="Conservar",event_id="primera"},"Registra elección y entrega resultado estructurado.","No confirma un evento anterior.",HistorySeed,LocalThread);
        await Case("manus_inbox",new{project="Serie"},(s,r)=>r.Contains("Ideas")&&!r.Contains("Viejo"),
            new{project="noexiste"},"Filtra las tareas no leídas del proyecto.","Proyecto desconocido.",HistorySeed);
        await Case("manus_history",new{day="hoy",query="idea",status="respondida",limit=1,project="Serie",embed=true,recent=true,cursor=0},
            (s,r)=>r.Contains("[hilo]")&&!r.Contains("viejo")&&r.Contains("content"),new{cursor="x-123"},
            "Historial filtrado y paginado con salida estructurada.","Cursor no encontrado.",HistorySeed);
        await Case("manus_open",new{task_id="viejo",query="Viej",from="recientes",relaunch=true},
            (s,r)=>s.Desk.OpenThread=="viejo"&&s.Desk.Threads[1].State=="Abierta"&&r.Contains("texto previo"),
            new{query="Ausente"},"Reabre el hilo archivado y selecciona el destino local.","Búsqueda sin coincidencias.",HistorySeed,LocalThread);
        await Case("manus_model",new{profile="fast"},(s,r)=>s.Desk.DefaultPreset=="rapido"&&r.Contains("320")&&LocalDesk.TokenBudget(s.Desk.DefaultPreset)==320,
            new{profile="otro-servicio"},"Cambia el presupuesto que consume el motor local.","Perfil externo no configurado.",null,"Ajusta tokens. No cambia de modelo remoto.");
        await Case("manus_compose",new{prompt="Usa esto",embed=true,ref_task_id="hilo",ref_title="Ideas"},
            (s,r)=>s.Desk.LocalDraft.Contains("Resultado A")&&s.Desk.LocalDraft.Contains("Usa esto")&&r.Contains("content"),
            new{ref_task_id="hilo",ref_title="Otro"},"Guarda un borrador con referencia validada.","Título de referencia incorrecto.");
        await Case("manus_result",new{task_id="hilo"},(s,r)=>r=="tercero",
            new{task_id="sin-id"},"Obtiene la última respuesta del hilo y excluye entradas de usuario.","Hilo inexistente.",HistorySeed);
        await Case("manus_attach",new{source="guia.txt",prompt="Analiza",task_id="hilo"},
            (s,r)=>s.Desk.Threads.Single().Entries[^2].Files.Single()=="guia.txt"&&s.Model.Single().Data.Contains("Texto adjunto"),
            new{source="secreto.txt"},"Vincula el archivo elegido al hilo y lo usa en el contexto.","Archivo no adjuntado.",WithFile,LocalModel);
        await Case("manus_creations",new{type="document",embed=true},(s,r)=>r.Contains("segundo")&&!r.Contains("tercero")&&!r.Contains("texto previo"),
            new{embed="otro"},"Devuelve solo creaciones del tipo pedido.","Formato de salida inválido.",HistorySeed);
        await Case("manus_projects",new{limit=1},(s,r)=>r.Contains("Nuevo")&&!r.Contains("Serie"),
            new{limit=0},"Limita resultados a los proyectos más recientes.","Límite inválido.",s=>s.Desk.Projects.Add(new("p2","Nuevo","Guía")));
        await Case("manus_new_project",new{name="Video",instruction="Vertical"},(s,r)=>s.Desk.Projects.Last() is {Title:"Video",Guide:"Vertical"},
            new{name="Serie"},"Crea un proyecto con su instrucción.","Nombre ya ocupado.");
        await Case("manus_files",new{type="image",embed=true},(s,r)=>r.Contains("imagen.png")&&!r.Contains("nota.md")&&!r.Contains("viejo.csv"),
            new{embed="valor"},"Selecciona únicamente imágenes en los archivos de los hilos.","Indicador de salida inválido.",HistorySeed);
        await Case("manus_rename",new{task_id="viejo",query="viejo",title="Guion"},(s,r)=>s.Desk.Threads[1].Title=="Guion"&&s.Desk.Threads[0].Title=="Ideas",
            new{query="ideas",title=""},"Edita el título del hilo exacto.","Título vacío.",HistorySeed);
        await Case("manus_delete",new{task_id="viejo",query="viejo",confirm=true},(s,r)=>s.Desk.Threads.Single().Id=="hilo"&&!s.Desk.Snapshots.ContainsKey("viejo")&&s.Reviews.Count==1,
            null,"Quita el hilo elegido y su instantánea tras revisión reforzada.","Rechazo conserva las dos conversaciones.",
            s=>{HistorySeed(s);s.Desk.Snapshots["viejo"]="copia";},LocalThread);
    }
}
