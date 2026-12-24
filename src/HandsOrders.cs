namespace Orbita;

// Only a closed set of spoken commands may request a single local approval.
internal sealed record HandsOrder(string Command,string Reply)
{
    internal static string Transcript(string text)
    {
        text=Regex.Replace(text,@"(?i)^(abre|abrir|activa|cambia a) (?:el )?(?:bloque|blog|block|bloc) (?:de )?notas\b","$1 el Bloc de notas");
        text=Regex.Replace(text,@"(?i)^(abre (?:el navegador )?)(?:br[eé]i[vf]|brive|bravi|borave|blave|bl[eé]i[vb])(?=[ ,]+(?:y )?busca\b)","$1Brave");
        text=Regex.Replace(text,@"(?i)^(abre (?:el navegador )?)(?:crom|krom|crome|crum)(?=[ ,]+(?:y )?busca\b)","$1Chrome");
        text=Regex.Replace(text,@"(?i)^(abre (?:el navegador )?(?:Brave|Chrome|Firefox|Edge|Vivaldi)[ ,]+(?:y )?busca)s? *(?:a )?(?:e?st[ií]m|e?steam|steem)([.!?]?)$","$1 Steam$2");
        if(Regex.IsMatch(text,@"(?i)^(?:abre|abrir|open)\b.*\b(?:busca\w*|search)\b")&&
            (BrowserSearch.Parse(text) is not {Value.Length:>0}||text.EndsWith("...")||text.EndsWith('…')))return "";
        if(Regex.IsMatch(text,@"(?i)^abre (?:el navegador )?(?:Brave|Chrome|Firefox|Edge|Vivaldi)\b[ ,]+(?:u[f]? |us |y [^ ]+[ ]+casting|y[.!]?$)"))return "";
        text=Regex.Replace(text,@"(?i)^cr[eé]\s+a (?=(?:un|una) )","Crea ");
        text=Regex.Replace(text,@"(?i)^reable (?=(?:la )?tarea )","Reabre ");
        text=Regex.Replace(text,@"(?i)^pu[nm] (?=prioridad )","Pon ");
        text=Regex.Replace(text,@"(?i)^((?:cambia|pon) (?:la )?fuente del documento .+ )ariel([.!]?)$","$1Arial$2");
        text=Regex.Replace(text,@"(?i)^(programa|renombra|reabre|completa|aplaza|agrega|añade), ","$1 ");
        text=Regex.Replace(text,@"(?i)^((?:programa|renombra|reabre|completa|aplaza) (?:la )?tarea), ","$1 ");
        // Whisper can repeat the same short utterance at the end of a segment.
        var value=text.Trim().TrimEnd('.','!');
        if(value.Length is <12 or >850)return text;
        int half=value.Length/2;
        var part=value[..half].TrimEnd(' ','.','!',',');
        if(part.Length>=5&&string.Equals(part,value[(value.Length-part.Length)..],StringComparison.OrdinalIgnoreCase)
            &&value[part.Length..(value.Length-part.Length)].Trim(' ','.','!',',').Length==0&&Parse(part)!=null)
            return part;
        return text;
    }
    internal static HandsOrder? Parse(string text)
    {
        if(text.Length>420)return null;
        var raw=Regex.Replace(LocalConversation.WithoutName(text),@"\s+"," ").TrimEnd(' ','.','!');
        raw=Regex.Replace(raw,@"^(?:orden[,:]? |por favor,? )|,? por favor$","",RegexOptions.IgnoreCase);
        if(Regex.IsMatch(TextUtil.Key(raw),@"\b(?:en|de) (?:google|onedrive|drive|dropbox|notion|word|excel)\b|\b(?:y luego|y despues|a continuacion)\b"))return null;
        const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        Match Find(string pattern)=>Regex.Match(raw,"^"+pattern+"$",flags);
        HandsOrder Local(string id,object args,string reply)=>new("local "+id+" "+JsonSerializer.Serialize(args),reply);
        string Field(Match m,int i=1)=>m.Groups[i].Value.Trim(' ','«','»','"','“','”');
        var m=Find(@"crea (?:un )?documento(?: local)?(?: llamado)? (.+?)(?:(?: con (?:el )?texto |: ?)(.+))?");
        if(m.Success)return Local("googledocs_new",new{title=Field(m),content=Field(m,2)},"Documento creado.");
        m=Find(@"(?:añade|agrega|anota) al (inicio del |final del )?documento (.+?)(?: el texto |: ?|, )(.+)");
        if(m.Success)return Local("googledocs_insert",new{document=Field(m,2),text=Field(m,3),
            position=TextUtil.Key(Field(m))=="inicio del"?"inicio":"fin"},"Texto añadido.");
        m=Find(@"(?:renombra (?:el )?|cambia el nombre (?:del |de ))documento (.+?) (?:a|por) (.+)");
        if(m.Success)return Local("googledocs_rename",new{document=Field(m),new_title=Field(m,2)},"Documento renombrado.");
        m=Find(@"(?:pon|cambia) (?:el )?tamaño (?:de )?(?:letra|fuente) de(?:l)? documento (.+?) a ([0-9]{1,2})(?: puntos)?");
        if(m.Success)return Local("googledocs_format",new{document=Field(m),font_size=int.Parse(Field(m,2))},"Tamaño actualizado.");
        m=Find(@"(?:pon|cambia) (?:la )?fuente de(?:l)? documento (.+?) (?:a )?(Arial|Calibri|Verdana|Georgia|Segoe UI|Times New Roman)");
        if(m.Success)return Local("googledocs_format",new{document=Field(m),font=Field(m,2)},"Fuente actualizada.");
        m=Find(@"(?:crea|añade|agrega) (?:una )?tarea(?: llamada)? (.+?)(?: para (hoy|mañana))?");
        if(m.Success)return Local("googletasks_add",new{title=Field(m),due=Field(m,2)},"Tarea creada.");
        m=Find(@"crea (?:una )?lista de tareas(?: llamada)? (.+)");
        if(m.Success)return Local("googletasks_new_list",new{title=Field(m)},"Lista creada.");
        m=Find(@"(completa|reabre|vuelve a abrir) (?:la )?tarea (.+)");
        if(m.Success)
        {
            bool done=TextUtil.Key(Field(m))=="completa";
            return Local("googletasks_complete",new{task=Field(m,2),done},done?"Tarea completada.":"Tarea reabierta.");
        }
        m=Find(@"(?:(?:pon|asigna) )?prioridad (alta|media|baja) (?:a |para )(?:la )?tarea (.+)");
        if(m.Success)return Local("googletasks_update",new{task=Field(m,2),priority=TextUtil.Key(Field(m))},"Prioridad actualizada.");
        m=Find(@"(?:programa|aplaza|pasa) (?:la )?tarea (.+?) para (hoy|mañana)");
        if(m.Success)return Local("googletasks_update",new{task=Field(m),due=Field(m,2)},"Fecha actualizada.");
        m=Find(@"renombra (?:la )?tarea (.+?) (?:a|por) (.+)");
        if(m.Success)return Local("googletasks_update",new{task=Field(m),title=Field(m,2)},"Tarea renombrada.");
        m=Find(@"(?:añade|agrega) (?:una )?nota a (?:la )?tarea (.+?)(?: que diga |: ?|, )(.+)");
        if(m.Success)return Local("googletasks_update",new{task=Field(m),append_notes=Field(m,2)},"Nota añadida.");
        return null;
    }

    internal static string? ExplicitPc(string text)
    {
        var explicitOrder=Regex.Match(text,@"(?i)^(?:controla (?:mi |el )?(?:p\.?\s?c|computadora|ordenador)|orden de windows|en mi pc)[ ,.:]+(.+)$");
        return explicitOrder.Success?explicitOrder.Groups[1].Value.Trim():null;
    }
    internal static string? PcRequest(string text)
    {
        if(ExplicitPc(text) is {} request)return request;
        if(ExtensionCommand.TaskOrder(text)!=null)return text;
        var note=Regex.Match(text,@"(?i)^(crea (?:una )?nota|agrega a la nota|añade a la nota) (?:llamada )?(.+?) (?:con el texto|que diga|el texto) (.+)$");
        if(note.Success)return $"{note.Groups[1].Value} {note.Groups[2].Value}: {note.Groups[3].Value}";
        if(Regex.IsMatch(TextUtil.Key(text).TrimEnd('.','!','?'),@"^(?:(?:mis notas|lista mis notas|mis recordatorios|mis tareas|mis documentos|siguiente tarea|muestra mis tareas)$|lee la nota |busca en mis notas |(?:crea (?:una )?nota|agrega a la nota|anade a la nota) [^:]+:)"))
            return text.TrimEnd('.','!','?');
        return null;
    }

    internal static bool CanNavigate(Step step,WindowRef window)
    {
        if(step.Action=="ventana")return true;
        bool browser=window.ProcessName.ToLowerInvariant() is "chrome" or "msedge" or "brave" or "firefox" or "opera" or "vivaldi";
        if(step.Action=="desplazar")return browser||window.ProcessName.ToLowerInvariant() is "notepad" or "winword" or "wordpad";
        return browser&&step.Action=="teclas"&&Keys.VoiceNavigation(step.Value);
    }

    internal static string? Quick(string text,Profile profile)
    {
        var desk=profile.Desk;
        string key=TextUtil.Key(text).Trim('¿','?','!','.',',',' ');
        if(key is "cuantas tareas tengo pendientes" or "cuantas tareas pendientes tengo")
            return $"Tareas pendientes: {desk.Items.Count(t=>!t.Done)}.";
        if(key=="cuantos documentos tengo")return $"Documentos locales: {desk.Papers.Count}.";
        if(key is "que dia es hoy" or "que fecha es hoy")return profile.Options.Personal.Now.ToString("'Hoy es' dddd d 'de' MMMM 'de' yyyy.",CultureInfo.GetCultureInfo("es-PE"));
        if(key=="cuantos recordatorios tengo")return $"Recordatorios activos: {profile.Alarms.Count(a=>!a.Paused&&!a.Fired)}.";
        var m=Regex.Match(key,@"^(?:calcula|cuanto es|cuanto son) (.+)$");
        return m.Success?QuickTools.Calculate(m.Groups[1].Value.Replace("dividido por","entre").Replace("dividido entre","entre")):null;
    }
}
