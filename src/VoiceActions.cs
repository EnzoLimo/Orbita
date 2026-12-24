using System.Text.Json.Nodes;

namespace Orbita;

// Voice slots mirror the same reviewed command path as the local action editor.
internal sealed class VoiceActions
{
    internal static readonly Dictionary<string,string> Titles=new()
    {
        ["circleback_ask"]="Consultar reunión",
        ["circleback_recap"]="Resumir reunión",
        ["circleback_action_items"]="Listar acuerdos",
        ["circleback_meetings"]="Buscar reuniones",
        ["circleback_prep"]="Preparar reunión",
        ["circleback_add_action_item"]="Crear acuerdo",
        ["circleback_complete_action_item"]="Completar acuerdo",
        ["circleback_card_open"]="Abrir reunión",
        ["circleback_card_transcript"]="Leer transcripción",
        ["circleback_card_connect"]="Importar reunión",
        ["circleback_card_toggle"]="Marcar acuerdo",
        ["circleback_card_run"]="Acción de reuniones",
        ["claude_start"]="Iniciar sesión de código",
        ["claude_thread"]="Leer sesión de código",
        ["claude_answer"]="Responder en código",
        ["claude_stop"]="Detener sesión de código",
        ["claude_inbox"]="Bandeja de código",
        ["claude_recents"]="Sesiones recientes",
        ["claude_home"]="Borrador de código",
        ["claude_usage"]="Uso local de código",
        ["claude_session"]="Gestionar sesión de código",
        ["claude_create_agent"]="Crear asistente de código",
        ["claude_skills"]="Habilidades de código",
        ["claude_help"]="Ayuda de código",
        ["claude_send"]="Enviar a sesión de código",
        ["claude_sync"]="Sincronizar código",
        ["claude_ctl"]="Controlar sesión de código",
        ["claude_task_status"]="Estado de tarea de código",
        ["claude_open_session"]="Abrir sesión de código",
        ["claude_issues"]="Incidencias de repositorio",
        ["claude_connectors"]="Conectores de código",
        ["claude_prs"]="Propuestas de repositorio",
        ["cue_ask"]="Preguntar a asistente",
        ["cue_agents"]="Listar asistentes",
        ["cue_agent"]="Usar asistente",
        ["cue_activity"]="Actividad de asistentes",
        ["cue_stop"]="Detener asistente",
        ["cue_edit_agent"]="Editar asistente",
        ["cue_decide"]="Decidir en asistente",
        ["cue_inbox"]="Bandeja de asistentes",
        ["cue_recent"]="Asistentes recientes",
        ["cue_rename_task"]="Renombrar tarea de asistente",
        ["cue_help"]="Ayuda de asistentes",
        ["cue_reply"]="Responder a asistente",
        ["cue_approve"]="Aprobar en asistente",
        ["cue_open"]="Preparar enlace",
        ["cue_open_task"]="Abrir tarea de asistente",
        ["cue_poll"]="Consultar respuesta de asistente",
        ["cue_connectors"]="Conectores de asistentes",
        ["cue_profile"]="Perfil de asistente",
        ["cue_computer"]="Equipo de asistente",
        ["cue_create_agent"]="Crear asistente",
        ["cue_create_group"]="Crear grupo de asistentes",
        ["cue_screen"]="Visor de asistente",
        ["cue_status"]="Estado de asistentes",
        ["googledocs_open"]="Abrir documento",
        ["googledocs_new"]="Crear documento",
        ["googledocs_find"]="Buscar documentos",
        ["googledocs_read"]="Leer documento",
        ["googledocs_polish"]="Mejorar documento",
        ["googledocs_insert"]="Insertar texto",
        ["googledocs_delete"]="Eliminar pasaje",
        ["googledocs_format"]="Dar formato",
        ["googledocs_download"]="Exportar documento",
        ["googledocs_rename"]="Renombrar documento",
        ["googledocs_undo"]="Deshacer edición",
        ["googledocs_card_open"]="Ficha de documento",
        ["googledocs_card_undo"]="Deshacer por edición",
        ["googledocs_card_file"]="Archivo de documento",
        ["googletasks_show"]="Mostrar tareas",
        ["googletasks_next"]="Siguiente tarea",
        ["googletasks_complete"]="Completar tarea",
        ["googletasks_add"]="Crear tarea",
        ["googletasks_update"]="Actualizar tarea",
        ["googletasks_delete"]="Eliminar tarea",
        ["googletasks_new_list"]="Crear lista de tareas",
        ["googletasks_undo"]="Deshacer tarea",
        ["googletasks_read"]="Leer lista",
        ["googletasks_card_sync"]="Actualizar vista de tareas",
        ["googletasks_card_toggle"]="Marcar tarea en ficha",
        ["googletasks_card_add"]="Añadir tarea en ficha",
        ["googletasks_card_undo"]="Deshacer tarea en ficha",
        ["googletasks_card_sort"]="Ordenar tareas",
        ["view_bot_desktop_live"]="Escritorio de bot",
        ["grokbot_show"]="Mostrar bot",
        ["grokbot_list"]="Listar bots",
        ["get_grokbots"]="Obtener bots",
        ["grokbot_help"]="Ayuda de bots",
        ["grokbot_thread"]="Leer hilo de bot",
        ["grokbot_send"]="Enviar a bot",
        ["grokbot_card_send"]="Enviar desde ficha de bot",
        ["grokbot_card_upload"]="Adjuntar a bot",
        ["grokbot_create"]="Crear bot",
        ["grokbot_card_snapshot"]="Resumen de bot",
        ["grokbot_card_seen"]="Marcar bot leído",
        ["grokbot_card_image"]="Imagen de bot",
        ["grokbot_card_action"]="Decidir en bot",
        ["grokbot_card_group_edit"]="Editar grupo de bots",
        ["grokbot_card_group_create"]="Crear grupo de bots",
        ["grokbot_card_entry"]="Entrada de bot",
        ["grokbot_open_computer_window"]="Equipo de bot",
        ["grokbot_card_screen"]="Pantalla de bot",
        ["grokbot_reconnect"]="Reconectar bot",
        ["grokbot_reply_check"]="Consultar respuesta de bot",
        ["manus_dispatch"]="Iniciar trabajo de proyecto",
        ["manus_task"]="Detalle de trabajo",
        ["manus_send"]="Enviar a proyecto",
        ["manus_stop"]="Detener proyecto",
        ["manus_confirm"]="Confirmar en proyecto",
        ["manus_inbox"]="Bandeja de proyectos",
        ["manus_history"]="Historial de proyectos",
        ["manus_computer"]="Equipo de proyecto",
        ["manus_open"]="Abrir proyecto",
        ["manus_model"]="Modelo de proyecto",
        ["manus_compose"]="Borrador de proyecto",
        ["manus_result"]="Resultado de proyecto",
        ["manus_attach"]="Adjuntar a proyecto",
        ["manus_creations"]="Creaciones de proyecto",
        ["manus_publish"]="Exportar sitio privado",
        ["manus_skills"]="Habilidades de proyecto",
        ["manus_connectors"]="Conectores de proyecto",
        ["manus_projects"]="Listar proyectos",
        ["manus_new_project"]="Crear proyecto",
        ["manus_files"]="Archivos de proyecto",
        ["manus_rename"]="Renombrar trabajo",
        ["manus_share"]="Exportar conversación",
        ["manus_delete"]="Eliminar trabajo",
        ["manus_status"]="Estado de proyectos",
    };
    private static readonly Dictionary<string,string> Labels=new()
    {
        ["question"]="pregunta", ["search_terms"]="términos de búsqueda", ["person"]="persona",
        ["meeting"]="reunión", ["since"]="desde", ["until"]="hasta",
        ["date"]="fecha", ["status"]="estado", ["search"]="búsqueda",
        ["query"]="consulta", ["title"]="título", ["assignee"]="responsable",
        ["description"]="descripción", ["item"]="elemento", ["done"]="hecho",
        ["meeting_id"]="reunión", ["tab"]="pestaña", ["around"]="alrededor de",
        ["from"]="origen", ["highlight"]="resaltar", ["action"]="acción",
        ["id"]="identificador", ["tool"]="herramienta", ["args"]="argumentos",
        ["prompt"]="instrucción", ["intent"]="intención", ["session"]="sesión",
        ["sessions"]="sesiones", ["name"]="nombre", ["reference"]="referencia",
        ["folder"]="carpeta", ["model"]="modelo", ["effort"]="esfuerzo",
        ["ultracode"]="código avanzado", ["mode"]="modo", ["confirm"]="confirmación",
        ["token"]="credencial", ["files"]="archivos", ["add_dirs"]="carpetas adicionales",
        ["disabled_mcp"]="conectores desactivados", ["disabled_plugins"]="complementos desactivados", ["background"]="segundo plano",
        ["worktree"]="rama local", ["agent"]="asistente", ["style"]="estilo",
        ["cid"]="referencia de cliente", ["where"]="destino", ["session_id"]="identificador de sesión",
        ["show"]="mostrar", ["said"]="respuesta", ["sid"]="sesión corta",
        ["choice"]="elección", ["picks"]="selecciones", ["answers"]="respuestas",
        ["text"]="texto", ["rid"]="referencia de respuesta", ["day"]="día",
        ["draft"]="borrador", ["value"]="valor", ["scope"]="alcance",
        ["page"]="página", ["cursor"]="cursor", ["before"]="antes",
        ["offset"]="desplazamiento", ["img"]="imagen", ["op"]="operación",
        ["poll"]="consulta de estado", ["set"]="asignar", ["on"]="activo",
        ["open"]="abrir", ["message"]="mensaje", ["review"]="revisión",
        ["route"]="ruta", ["task_id"]="identificador de tarea", ["agent_id"]="identificador de asistente",
        ["about"]="presentación", ["decision"]="decisión", ["event_id"]="evento",
        ["tap"]="pulsación", ["url"]="enlace", ["copy"]="copiar",
        ["skip_role"]="omitir rol", ["shape"]="forma", ["face"]="cara",
        ["agents"]="asistentes", ["member_ids"]="identificadores de miembros", ["wake"]="activar",
        ["viewer_part"]="parte del visor", ["stop"]="detener", ["probe"]="comprobar",
        ["document"]="documento", ["content"]="contenido", ["days"]="días",
        ["original"]="original", ["replacement"]="reemplazo", ["instruction"]="indicación",
        ["after"]="después", ["position"]="posición", ["inline"]="en línea",
        ["label"]="etiqueta", ["passage"]="pasaje", ["changes"]="cambios",
        ["summary"]="resumen", ["font"]="fuente", ["font_size"]="tamaño",
        ["line_spacing"]="interlineado", ["first_line_indent"]="sangría", ["tidy"]="limpiar",
        ["blank_lines"]="líneas en blanco", ["format"]="formato", ["new_title"]="nuevo título",
        ["doc_id"]="identificador de documento", ["edit_id"]="identificador de edición", ["file_id"]="identificador de archivo",
        ["view"]="vista", ["list"]="lista", ["task"]="tarea",
        ["tasks"]="tareas", ["due"]="vencimiento", ["notes"]="notas",
        ["priority"]="prioridad", ["append_notes"]="añadir notas", ["clear_notes"]="vaciar notas",
        ["move_to"]="mover a", ["include_completed"]="incluir completadas", ["list_id"]="identificador de lista",
        ["undo_id"]="identificador de cambio", ["sort"]="orden", ["move"]="mover",
        ["bot"]="bot", ["limit"]="límite", ["addressedAs"]="destinatario",
        ["recipientIds"]="destinatarios", ["newGroup"]="grupo nuevo", ["groupName"]="nombre de grupo",
        ["group"]="grupo", ["members"]="miembros", ["attachments"]="adjuntos",
        ["heldFiles"]="archivos preparados", ["uploadId"]="identificador de carga", ["type"]="tipo",
        ["total"]="total", ["chunk"]="fragmento", ["notifications"]="notificaciones",
        ["color"]="color", ["beforeSeq"]="secuencia anterior", ["entryId"]="entrada",
        ["index"]="índice", ["values"]="valores", ["custom"]="personalizado",
        ["version"]="versión", ["profile"]="perfil", ["new_chat"]="conversación nueva",
        ["project_id"]="identificador de proyecto", ["project"]="proyecto", ["attach"]="adjuntar",
        ["route_project"]="ruta de proyecto", ["embed"]="incrustar", ["snap"]="instantánea",
        ["reopen_snap"]="recuperar instantánea", ["z"]="ampliación", ["thread_before"]="mensajes anteriores",
        ["thread_turn"]="turno", ["task_references"]="tareas de referencia", ["skills"]="habilidades",
        ["connectors"]="conectores", ["send_id"]="identificador de envío", ["recent"]="reciente",
        ["relaunch"]="relanzar", ["reopen_token"]="credencial de reapertura", ["ref_task_id"]="referencia de tarea",
        ["ref_title"]="título de referencia", ["source"]="fuente de datos", ["website_id"]="sitio",
        ["visibility"]="visibilidad"
    };
    private static readonly Operation[] actions=Operation.All.Values.ToArray();
    // Keep the original spoken numbers. Retired commands must never select another action.
    private static readonly int[] slots=Enumerable.Range(1,134).Except(new[]{25,44,52,58,124,134}).ToArray();
    private static readonly string[] numbers=Enumerable.Range(0,135).Select(Spanish).ToArray();
    private static Operation? ByNumber(int n)=>Array.IndexOf(slots,n) is int i&&i>=0?actions[i]:null;
    private static string Spanish(int n)
    {
        string[] names=["cero","uno","dos","tres","cuatro","cinco","seis","siete","ocho","nueve","diez","once","doce","trece","catorce","quince","dieciseis","diecisiete","dieciocho","diecinueve","veinte"];
        string[] tens=["","","","treinta","cuarenta","cincuenta","sesenta","setenta","ochenta","noventa"];
        if(n<=20)return names[n];
        if(n<30)return "veinti"+names[n%10];
        if(n>=100)return n==100?"cien":"ciento "+Spanish(n-100);
        return tens[n/10]+(n%10==0?"":" y "+names[n%10]);
    }
    private static int Number(string words)=>int.TryParse(words,NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:Array.IndexOf(numbers,words);
    internal static int Index(Operation op)=>slots[Array.IndexOf(actions,op)];
    internal static string Title(Operation op)=>Titles.GetValueOrDefault(op.Id,op.Id);
    private Operation? selected;
    private readonly JsonObject values=new();
    private string route="";
    private readonly HashSet<string> rejected=[];
    private int offset;
    private Operation[]? browsing;
    internal bool Active=>selected!=null||browsing!=null;
    internal string Label=>selected==null?"Catálogo":$"Acción {Index(selected)} · {Title(selected)}";
    public void Reset(){selected=null;browsing=null;values.Clear();rejected.Clear();route="";offset=0;}
    private static bool Forbidden(string field)=>field is "token" or "reopen_token" or "chunk";
    private string FieldName(string key)=>key=="from"&&selected?.Id=="circleback_card_transcript"?"desde":Labels.GetValueOrDefault(key,key);
    private static VoiceDecision Say(string text)=>new(VoiceIntent.Say,text);
    private VoiceDecision Page()
    {
        if(selected is {} op)
        {
            string fields=string.Join(". ",op.Fields.Select((f,i)=>(i+1)+" "+FieldName(f)+(Forbidden(f)?" bloqueado":values.ContainsKey(f)?" listo":"")).Skip(offset).Take(5));
            return Say(Label+". "+(route==""?"Elige una ruta. ":route=="mcp"?"Adaptador con revisión. ":route=="google"?"Google con revisión. ":"Local. ")+
                (fields==""?"Sin campos.":fields+". Di Órbita campo, número y valor.")+
                (offset+5<op.Fields.Length?" Di Órbita más campos.":" Di Órbita ejecutar acción."));
        }
        if(browsing is not {Length:>0})return Say("Indica una familia o el número de acción.");
        return Say(string.Join(". ",browsing.Skip(offset).Take(5).Select(o=>Index(o)+" "+Title(o)))+
            ". Di Órbita acción y el número."+(offset+5<browsing.Length?" O di Órbita más acciones.":""));
    }
    private VoiceDecision Select(string name)
    {
        int n=Number(name);
        var op=n>0?ByNumber(n):actions.FirstOrDefault(o=>TextUtil.Key(Title(o))==name||o.Id.Replace('_',' ')==name);
        Reset();
        if(op==null)return Say("No encontré esa acción. Di Órbita catálogo.");
        selected=op;
        route=op.Local?"local":"mcp";
        return Page();
    }
    private VoiceDecision Field(string body,bool remove)
    {
        var op=selected!;
        var words=body.TrimEnd('.','!','?').Split(' ',StringSplitOptions.RemoveEmptyEntries);
        for(int j=Math.Min(words.Length,6);j>0;j--)
        {
            string label=TextUtil.Key(string.Join(" ",words.Take(j))).TrimEnd(':',',');
            int n=Number(label);
            if(n<0)n=Array.FindIndex(op.Fields,f=>TextUtil.Key(FieldName(f))==label||f.Replace('_',' ')==label)+1;
            if(n<1||n>op.Fields.Length)continue;
            string field=op.Fields[n-1];
            rejected.Add(field);
            if(Forbidden(field))return Say("Ese dato no se admite por voz. Descarta la acción.");
            if(remove)
            {
                if(j!=words.Length)break;
                rejected.Remove(field);values.Remove(field);return Say("Campo retirado.");
            }
            string value=string.Join(" ",words.Skip(j)).TrimStart(':',',',' ');
            if(value.Length is <1 or >800)break;
            if(!VoiceDialog.CanSpeak(new("Campo","Local",value,VoiceAllowed:true)))return Say("Utiliza el panel para datos privados o largos.");
            string key=TextUtil.Key(value);
            if(field=="tool"&&key.StartsWith("accion ")&&ByNumber(Number(key[7..])) is {} action)
                value=action.Id;
            if(field=="format"&&op.Id=="googledocs_download")value=key switch{"word"=>"docx","texto"=>"txt","markdown"=>"md",_=>value};
            if(field is "done" or "clear_notes" or "include_completed" or "stop" or "inline" or "new_chat" or "background" or "tap" or "confirm" or "wake" or "copy" or "newGroup" or "tidy")
                {
                if(key is not ("si" or "verdadero" or "no" or "falso"))return Say("Indica sí o no para ese campo.");
                values[field]=key is "si" or "verdadero";
            }
            else if(field is "limit" or "offset" or "total" or "index" or "font_size" or "blank_lines")
            {
                int number=Number(key);
                if(number<0)return Say("Indica un número entero para ese campo.");
                values[field]=number;
            }
            else if(field is "members" or "agents" or "recipientIds" or "member_ids" or "search_terms" or "skills" or "sessions" or "task_references")
                values[field]=JsonSerializer.SerializeToNode(value.Split([","," y "],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries));
            else values[field]=value;
            rejected.Remove(field);
            return Say("Guardé "+FieldName(field)+". Di otro campo o di Órbita ejecutar acción.");
        }
        rejected.Add("");
        return Say("Campo no reconocido. Vuelve a seleccionar la acción.");
    }
    internal VoiceDecision? Hear(string key,string body)
    {
        if(key is "descartar accion" or "salir del catalogo"){Reset();return Say("Acción descartada.");}
        if(key.StartsWith("accion ",StringComparison.Ordinal))return Select(key[7..].TrimStart(' ',':'));
        if(key=="catalogo"||key.StartsWith("catalogo ",StringComparison.Ordinal))
        {
            Reset();
            string filter=key.Length>8?key[9..]:"";
            browsing=actions.Where(o=>filter==""||TextUtil.Key(o.Owner).Contains(filter)||o.Group==filter||TextUtil.Key(Title(o)).Contains(filter)).ToArray();
            return Page();
        }
        if(!Active)return null;
        if(key is "mas campos" or "mas acciones" or "campos anteriores" or "acciones anteriores" or "campos" or "repetir campos")
        {
            int length=selected?.Fields.Length??browsing!.Length;
            offset=key.StartsWith("mas ")?(offset+5<length?offset+5:0):key.EndsWith("anteriores")?Math.Max(0,offset-5):0;
            return Page();
        }
        if(selected==null)return null;
        if(key.StartsWith("campo "))return Field(body[6..],false);
        if(key.StartsWith("quitar campo "))return Field(body[13..],true);
        if(key is "usar adaptador" or "usar google" or "usar local")
        {
            if(key=="usar google"&&!selected.Cloud||key=="usar local"&&!selected.Local)
            {
                route="";
                return Say("Esa ruta no está disponible para la acción. Selecciona otra ruta.");
            }
            route=key=="usar local"?"local":key=="usar google"?"google":"mcp";
            return Page();
        }
        if(key is "ejecutar accion" or "preparar accion")
        {
            if(route=="")return Say("Elige una ruta válida antes de ejecutar.");
            if(rejected.Count>0)return Say("Corrige o quita el campo rechazado o vuelve a seleccionar la acción.");
            string command=route+" "+selected.Id+" "+values.ToJsonString(new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
            if(command.Length>1200)return Say("Acorta los campos o completa la acción en el panel.");
            Reset();
            return new(VoiceIntent.Command,command);
        }
        return null;
    }
}
