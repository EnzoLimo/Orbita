using System.Text.Json.Serialization;

namespace Orbita;

internal record Step([property:JsonPropertyName("accion")] string Action,
    [property:JsonPropertyName("valor")] string Value,
    [property:JsonPropertyName("detalle")] string Detail = "");

internal static class Planning
{
    private static readonly string[] Available = [
        "abrir","activar","cerrar","escribir","teclas","clic","doble","derecho","mover","arrastrar","desplazar",
        "guiar","mirar","editar","borrador","responder","volumen","musica","buscar","recordar","web","leer","calcular"
    ];
    private static object Schema(int max) => new {
        type="object",
        properties=new {
            pasos=new {
                type="array", minItems=1, maxItems=max,
                items=new {
                    type="object",
                    properties=new { accion=new {type="string",@enum=Available}, valor=new {type="string"}, detalle=new {type="string"} },
                    required=new[]{"accion","valor","detalle"}, additionalProperties=false
                }
            }
        },
        required=new[]{"pasos"}, additionalProperties=false
    };

    private const string Instructions = """
        Convierte SOLO lo pedido explícitamente por el usuario en un plan para un ordenador Windows.
        Devuelve JSON con pasos, cada uno con accion, valor y detalle (cadena vacía salvo arrastrar).
        abrir: nombre de una app, activar: una ventana ya abierta, cerrar: nombre de ventana.
        escribir: contenido literal para insertar en el campo enfocado. teclas: atajo como Ctrl+F.
        clic, doble, derecho, mover, guiar: etiqueta visible del control. arrastrar: etiqueta origen y detalle destino.
        desplazar: número de muescas, negativo hacia abajo. mirar: pregunta sobre la pantalla actual.
        editar: orden sobre la selección. borrador: instrucciones para redactar. leer: lee en voz alta lo seleccionado.
        volumen: entero 0-100. musica: pausa, siguiente o anterior. buscar: nombre de archivo. web: consulta web.
        recordar: petición literal con plazo. calcular: expresión matemática.
        responder: pregunta original, también para dudas o acciones no soportadas.
        No inventes rutas, aplicaciones, datos, botones ni acciones adicionales. Si pide mostrar dónde, usa guiar.
        Si se solicita una sola operación, devuelve un solo paso. Los nombres de aplicaciones, las teclas y los contenidos deben proceder del texto del usuario.
        """;

    private static Step? Basic(string original)
    {
        string text=original.Trim().TrimStart('¿','¡',' ');
        text=Regex.Replace(text,@"(?i)^(?:(?:[óo]rbita|por favor|oye)[, ]+|(?:puedes|podr[ií]as|me gustar[ií]a|necesito|quiero|quisiera)(?: que| ayudarme a)?\s+)+","").Trim('¿','¡',' ');
        if(!Regex.IsMatch(text,@"^(?:escrib|dicta|teclea|inserta|redacta|traduce|corrige|reescribe|pega)",RegexOptions.IgnoreCase))
            text=Regex.Replace(text,@"(?i)[ ,]+por favor[?.!]*$","");
        string key = TextUtil.Key(text).TrimEnd('.','?','!');
        string? Tail(string prefix, bool literal = false)
        {
            var m = Regex.Match(key, "^(?:" + prefix + @")(?:\s*:\s*|\s+)(.+)$", RegexOptions.CultureInvariant);
            if(!m.Success) return null;
            string result = text[m.Groups[1].Index..].Trim();
            return (literal ? result : result.TrimEnd('.','?','!')).Trim('«','»','"','“','”');
        }
        if(Tail("escribe|inserta|teclea|dicta|escribir|type|write|pega el texto",true) is {} insert)
            return new("escribir",insert);
        var resize=Regex.Match(key,@"^(minimiza|maximiza|restaura) (?:(?:esta|la) )?ventana(?: actual| activa)?$");
        if(resize.Success)return new("ventana",resize.Groups[1].Value);
        if(Tail("busca en internet|busca en google|busca en la web|investiga en internet|search the web for") is {} web)
            return new("web",web);
        string? shortcut=key switch{
            "nueva pestana" or "abre una pestana" or "abre una nueva pestana" or "abre una pestana nueva" or "abre otra pestana"=>"Ctrl+T",
            "siguiente pestana" or "cambia a la siguiente pestana"=>"Ctrl+Tab",
            "pestana anterior" or "vuelve a la pestana anterior"=>"Ctrl+Shift+Tab",
            "busca en la pagina" or "abrir buscador de texto" or "buscar en esta pagina"=>"Ctrl+F",
            "ve al inicio de la pagina" or "ve al principio del documento"=>"Ctrl+Inicio",
            "ve al final de la pagina" or "ve al final del documento"=>"Ctrl+Fin",
            "avanza una pagina"=>"PageDown","retrocede una pagina"=>"PageUp",
            "aumenta el zoom" or "acerca la pagina"=>"Ctrl+Mas",
            "reduce el zoom" or "aleja la pagina"=>"Ctrl+Menos",
            "restablece el zoom"=>"Ctrl+0",
            "siguiente campo"=>"Tab","campo anterior"=>"Shift+Tab",
            "copia la seleccion"=>"Ctrl+C","pega el portapapeles"=>"Ctrl+V",
            "guarda el documento"=>"Ctrl+S",
            _=>null};
        if(shortcut!=null)return new("teclas",shortcut);
        if(Tail(@"abre|abras|abrir|abreme|ir a|ir al|inicia|iniciar|ejecuta|open|lanza") is {} app)
            return new("abrir",Regex.Replace(app,@"(?i)^(?:la aplicación |el programa |la app |la |el )",""));
        if(Tail(@"cambia a(?:l)?|enfoca|activa la ventana|ve a(?:l)?|switch to") is {} win) return new("activar",win);
        if(Tail("cierra|cierres|cerrar|close") is {} close) return new("cerrar",close);
        if(Tail("selecciona|select") is {} all && TextUtil.Key(all) is "todo" or "todo el texto" or "all")
            return new("teclas","Ctrl+A");
        if(key is "deshacer" or "deshaz" or "deshaz eso" or "undo") return new("teclas","Ctrl+Z");
        if(key is "rehacer" or "redo") return new("teclas","Ctrl+Y");
        if(Tail(@"presiona|pulsa(?: las teclas| la tecla)?|atajo|press") is {} chord)
        {
            var value = Regex.Replace(chord,@"(?i)\s+(?:más|mas|plus)\s+", "+");
            value=Regex.Replace(value,@"(?i)\b(ctrl|control|alt|shift|may[uú]s)\s+(?=[a-z0-9])","$1+");
            try { Keys.Parse(value); return new("teclas",value); }
            catch(InvalidOperationException) { return new("clic",chord); }
        }
        if(Tail(@"(?:haz |hacer |da )?doble clic(?:k)?(?: en| sobre)?|double click") is {} doubleClick) return new("doble",doubleClick);
        if(Tail(@"(?:haz |hacer |da )?clic(?:k)? derecho(?: en| sobre)?|right click") is {} right) return new("derecho",right);
        if(Tail(@"(?:haz |hacer |da )?clic(?:k)?(?: en| sobre)?(?: el boton)?|pincha en|pulsa el boton") is {} click) return new("clic",click);
        if(Tail(@"mueve (?:el )?(?:cursor|puntero|raton|mouse) (?:a|hacia|sobre)") is {} move) return new("mover",move);
        if(Tail("arrastra|drag") is {} drag)
        {
            var items = Regex.Split(drag,@"(?i)\s+(?:hasta|hacia|a|to)\s+");
            if(items.Length==2) return new("arrastrar",items[0],items[1]);
        }
        if(Regex.IsMatch(key,@"^(?:desplaza(?:te)?|baja|sube|scroll|desliza)\b") && !key.Contains("volumen"))
        {
            int amount=int.TryParse(Regex.Match(key,@"\b\d{1,2}\b").Value,out int n)?Math.Clamp(n,1,12):4;
            return new("desplazar", ((key.Contains("arriba") || key.StartsWith("sube") || key.Contains("up")) ? amount : -amount).ToString());
        }
        if(Tail("senala(?:me)?(?: donde esta)?|muestra(?:me)? donde esta|donde esta|indica(?:me)? donde esta|guiame a|show me") is {} guide)
            return new("guiar",Regex.Replace(guide,@"(?i)^(?:el botón |el |la )",""));
        if(Regex.IsMatch(key,@"^(recuerdame|recordatorio|programa (?:un |una )?(?:aviso|recordatorio|tarea|accion)|avisame|remind me)\b"))
            return new("recordar",text);
        var volume = Regex.Match(key,@"\bvolumen(?: del sistema)?(?: a| al| en)?\s*(\d{1,3})\s*%?");
        if(volume.Success) return new("volumen",volume.Groups[1].Value);
        if(key is "silencia" or "silenciar" or "silencia el audio" or "quita el silencio" or "activa el sonido")
            return new("volumen",key.StartsWith("silencia") ? "mute" : "unmute");
        if(key is "siguiente" or "siguiente cancion" or "siguiente pista" or "adelanta la cancion") return new("musica","siguiente");
        if(key is "anterior" or "cancion anterior" or "pista anterior") return new("musica","anterior");
        if(Regex.IsMatch(key,@"^(?:pon|poner|pongas) (?:la musica en pausa|en pausa la musica)$"))return new("musica","pausa");
        if(key is "pausa" or "pausa la musica" or "reproduce la musica" or "continua la musica" or "reanuda la musica")
            return new("musica",key.StartsWith("pausa")?"pausa":"reanuda");
        if(Tail("busca el archivo|busca archivos|busca en mis archivos|encuentra el archivo|archivo|buscar archivo") is {} file)
            return new("buscar",file);
        if(Tail("calcula|cuanto es|calculate") is {} math) return new("calcular",math);
        if(Regex.IsMatch(key,@"^(lee (esto|en voz alta|la seleccion|el texto)|leer seleccion)")) return new("leer",text);
        if(Regex.IsMatch(key,@"\b(pantalla|esta ventana|esta captura|esta imagen|my screen)\b") &&
           Regex.IsMatch(key,@"^(mira|describe|extrae|transcribe|copia el texto|explica|traduce|resume|analiza|que|dime|lee)\b"))
            return new("mirar",text);
        if(Regex.IsMatch(key,@"^(corrige|traduce|resume|reescribe|reformula|mejora|acorta|haz (?:esto|el texto) mas|edita|rewrite|translate|summarize)\b"))
            return new("editar",text);
        if(Regex.IsMatch(key,@"^(redacta|prepara (?:un|una)|escribe un(?:a)? (?:correo|mensaje)|crea un borrador|draft)\b")) return new("borrador",text);
        if(Regex.IsMatch(key,@"(pantalla|esta imagen|aqui|que ves|que dice esto|que es esto|explica esto|mira esto|que tengo abierto|captura|screenshot|my screen)"))
            return new("mirar",text);
        if(Regex.IsMatch(key,@"^(que|como|por que|cual|cuando|dime|quien|hola|cuentame|explica|ayuda|dame|what|why|how|when|who)\b"))
            return new("responder",text);
        return null;
    }

    public static List<Step>? Direct(string input, Mode mode)
    {
        if (mode == Mode.Look) return [new("mirar",input)];
        if (mode == Mode.Guide)
        {
            var step = Basic(input);
            return [new("guiar",step?.Action is "guiar" or "clic" or "mover" ? step.Value : input)];
        }
        if(BrowserSearch.Parse(input) is {} search)return [search];
        var head = TextUtil.Key(input);
        if (Regex.IsMatch(head,@"^¿?(?:escribe|redacta|dicta|recuerdame|programa|avisame|recordatorio|inserta|teclea|reescribe|traduce)\b"))
        {
            if (Regex.IsMatch(head,@"^escribe (?:un|una) (?:mensaje|correo|carta|respuesta|lista|resumen|historia|poema)\b")) return [new("borrador",input)];
            var single = Basic(input);
            return single == null ? null : [single];
        }
        string[] chunks = Regex.Split(input,@"(?i)\s*(?:,\s*(?:luego|despu[eé]s)|\by(?: luego| despu[eé]s)?\b|\band\b|;)\s+(?=(?:abre|escribe|inserta|dicta|haz|teclea|pulsa|presiona|mueve|selecciona|cambia a|cierra|arrastra|lee|redacta|resume|type|click|press|open|desplaza|maximiza|minimiza|restaura)\b)");
        var steps = chunks.Select(Basic).ToArray();
        if (steps.Length>6) throw new InvalidOperationException("Divide la instrucción en grupos de seis pasos como máximo.");
        return steps.Any(x=>x==null)?null:steps.Cast<Step>().ToList();
    }
    public static async Task<List<Step>> ResolveAsync(string request, Mode mode, Brain brain, int threads, CancellationToken token)
    {
        if (Direct(request,mode) is {} plan) return plan;
        return await FromModel(request,brain,threads,token);
    }
    public static async Task<List<Step>> FromModel(string request, Brain brain, int threads, CancellationToken token)
    {
        int max = StepLimit(request);
        string response = await brain.AskAsync(Instructions,request.Limit(2500),token,null,max==1?165:450,threads,Schema(max));
        using var doc = JsonDocument.Parse(response);
        var steps = doc.RootElement.GetProperty("pasos").Deserialize<List<Step>>();
        if (steps is not {Count: >=1 and <=6} || steps.Any(s=>s == null || s.Value==null || !Available.Contains(s.Action)))
            return [new("responder", request)];
        if (steps.Count>max || !Grounded(request,steps))
            throw new InvalidOperationException("El plan incluía pasos que no pude comprobar. Indica la acción y el destino con más detalle.");
        return steps;
    }
    public static int StepLimit(string request)
    {
        string text=TextUtil.Key(request);
        int joins=Regex.Count(text,@"\b(?:y(?: luego| despues)?|luego|despues|a continuacion|seguido de|and(?: then)?|then)\b|[;\n]");
        return Math.Clamp(1+joins,1,6);
    }
    public static bool Grounded(string request, IEnumerable<Step> proposed)
    {
        string text = TextUtil.Key(request);
        var actions=proposed.ToArray();
        if (actions.Length>StepLimit(request))return false;
        foreach(var step in actions)
        {
            if(step.Action is "responder" or "borrador" or "calcular") continue;
            if(step.Action=="editar" && Regex.IsMatch(text,@"\b(texto|seleccion\w*|reescri\w*|corrig\w*|tradu\w*|resume|redac\w*)\b"))continue;
            if(step.Action=="mirar" && Regex.IsMatch(text,@"\b(pantalla|ventana|imagen|mira|observa|ves|aqui|captura|screen)\b"))continue;
            if(step.Action is "mirar" or "editar") return false;
            var value = TextUtil.Key(step.Value).Trim('.', '?', '!');
            if(value.Length == 0 || !text.Contains(value,StringComparison.Ordinal)) return false;
            if(step.Action == "arrastrar" && (string.IsNullOrEmpty(step.Detail) || !text.Contains(TextUtil.Key(step.Detail)))) return false;
        }
        return true;
    }
}

internal static class Scheduling
{
    public static Alarm? Parse(string input, DateTime now,TimeZoneInfo? zone=null)
    {
        input=Regex.Replace(input.Trim().Normalize(),@"\s+"," ");
        string key = TextUtil.Key(input);
        bool scheduled=Regex.IsMatch(key,@"^programa (?:una )?(?:accion|tarea)\b");
        var relative = Regex.Match(key,@"\b(en|dentro de|cada|in|every)\s+(\d+|un|una|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce|quince|veinte|treinta|cuarenta|media)\s*(segundos?|seg|s|minutos?|min|hours?|horas?|h|dias?|days?|minutes?|semanas?)\b");
        DateTime due;
        int repeat = 0;
        Match match;
        if (relative.Success)
        {
            match = relative;
            var n = relative.Groups[2].Value;
            double value = n switch { "un" or "una"=>1, "dos"=>2, "tres"=>3, "cuatro"=>4, "cinco"=>5, "diez"=>10, "quince"=>15,
                "seis"=>6,"siete"=>7,"ocho"=>8,"nueve"=>9,"once"=>11,"doce"=>12,
                "veinte"=>20, "treinta"=>30, "cuarenta"=>40,"media"=>0.5, _=>int.TryParse(n,out int quantity)?quantity:0 };
            if (value<=0 || value>36500) return null;
            var unit=relative.Groups[3].Value;
            double mins=unit.StartsWith("semana")?value*10080:unit[0] switch { 's'=>value/60, 'h'=>value*60, 'd'=>value*1440, _=>value };
            if (mins>5256000) return null;
            due = now.AddMinutes(mins);
            if (relative.Groups[1].Value is "cada" or "every")
            {
                if(mins<1 || mins!=Math.Truncate(mins))return null;
                repeat=(int)mins;
            }
        }
        else
        {
            match=Regex.Match(key,@"\b(?:(?:hoy|manana|pasado manana|todos los dias|cada dia|(?:el |cada )?(?:lunes|martes|miercoles|jueves|viernes|sabado|domingo)) )?a la[s]?\s+(\d{1,2})(?::(\d{1,2}))?(?:\s*(am|pm|de la tarde|de la noche|de la manana))?\b");
            if(!match.Success)return null;
            var hour=int.Parse(match.Groups[1].Value);
            int minute=match.Groups[2].Success?int.Parse(match.Groups[2].Value):0;
            if(hour>23 || minute>59)return null;
            if(match.Groups[3].Success && hour is <1 or >12)return null;
            if(match.Groups[3].Value is "pm" or "de la tarde" or "de la noche" && hour<12)hour+=12;
            if(match.Groups[3].Value is "am" or "de la manana" && hour==12)hour=0;
            if(zone!=null)now=TimeZoneInfo.ConvertTime(now,zone);
            due=now.Date.AddHours(hour).AddMinutes(minute);
            string[] days=["domingo","lunes","martes","miercoles","jueves","viernes","sabado"];
            int day=Array.FindIndex(days,x=>match.Value.Contains(x+" a la"));
            if(day>=0)
            {
                due=due.AddDays((day-(int)now.DayOfWeek+7)%7);
                if(due<=now)due=due.AddDays(7);
                if(match.Value.StartsWith("cada "))repeat=10080;
            }
            else if(match.Value.StartsWith("hoy ") && due<=now)return null;
            else if(match.Value.StartsWith("pasado manana "))due=due.AddDays(2);
            else if(match.Value.StartsWith("manana ") || due<=now)due=due.AddDays(1);
            if(key.Contains("todos los dias") || key.Contains("cada dia"))repeat=1440;
            // Existing reminders and the scheduler use the Windows local clock.
            if(zone!=null&&zone.Id!=TimeZoneInfo.Local.Id)
            {
                if(zone.IsInvalidTime(due))return null;
                due=TimeZoneInfo.ConvertTime(due,zone,TimeZoneInfo.Local);
            }
        }
        string title=Regex.Replace(input.Remove(match.Index,match.Length),@"(?i)^\s*(?:recu[eé]rdame|recordatorio|programa (?:un |una )?(?:aviso|recordatorio|acci[oó]n|tarea)|av[ií]same|remind me)\s*[:,]?\s*(?:que |para |de |to )?", "").Trim(' ','.',',',':');
        return title.Length==0 ? null : new(Guid.NewGuid(), Regex.Replace(title,@"\s+"," "), due, repeat,IsAction:scheduled);
    }
}
