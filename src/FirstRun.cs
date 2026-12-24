using Microsoft.Win32;
using System.Text.Json.Serialization;

namespace Orbita;

internal enum FirstRunStatus { Existing, Pending, Offered, Completed, Skipped }
internal enum TutorialState { None, Pending, Seen }
internal enum LaunchTarget { Tray, Setup, Panel, Compact, Tutorial }

internal sealed record Personalization
{
    public string DisplayName {get;set;}="";
    public string ReplyLanguage {get;set;}="";
    public string TimeZoneId {get;set;}="";
    public List<string> Goals {get;set;}=[];
    public string ResponseStyle {get;set;}="Equilibrado";
    public Mode InitialMode {get;set;}
    public bool StartCompact {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Channel {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? OtherChannel {get;set;}

    internal static readonly (string Name,string Label,string Prompt)[] Topics=[
        ("Estudios","Organizar repaso","Organiza un repaso de 20 minutos sobre el sistema solar."),
        ("Trabajo y productividad","Priorizar tareas","Ayúdame a priorizar las tres tareas que tengo para hoy."),
        ("Programación","Revisar código","Explícame este error de código y propón una prueba."),
        ("Creatividad","Generar ideas","Dame tres formas de empezar un video sobre el océano."),
        ("Automatización","Planear rutina","Propón una rutina para ordenar mis archivos sin moverlos."),
        ("Asistencia personal","Preparar una lista","Ayúdame a preparar una lista para mañana."),
        ("Uso general","Explorar Órbita","Muéstrame tres cosas que puedo hacer con Órbita.")];
    internal static readonly (string Name,string Example,string Instruction)[] Styles=[
        ("Directo","Elige una tarea y trabaja 25 minutos.","Ve al punto en pocas palabras."),
        ("Equilibrado","Empieza por la tarea más importante. Reserva 25 minutos sin distracciones.","Combina una respuesta clara con una breve explicación."),
        ("Detallado","Primero, elige una tarea. Después, cierra lo que te distrae y reserva 25 minutos. Al terminar, revisa el avance.","Explica los pasos y añade ejemplos cuando sean útiles."),
        ("Técnico","Prioriza por impacto y urgencia. Define un resultado verificable para un bloque de 25 minutos.","Usa terminología precisa, criterios técnicos y comprobaciones.")];

    internal void ToggleGoal(string name)
    {
        if(Goals.Remove(name))return;
        if(name==Topics[^1].Name)Goals.Clear();
        else Goals.Remove(Topics[^1].Name);
        Goals.Add(name);
    }
    internal IEnumerable<(string Name,string Label,string Prompt)> Suggestions()=>
        Goals.SelectMany(name=>Topics.Where(t=>t.Name==name)).Take(3);

    internal static string LanguageName(string id)
    {
        var culture=id switch {
            "auto"=>CultureInfo.CurrentUICulture,
            "en" or "fr" or "pt" or "it" or "de" or "ja" or "zh" or "es"=>CultureInfo.GetCultureInfo(id),
            _=>CultureInfo.GetCultureInfo("es")
        };
        return culture.NativeName;
    }
    internal TimeZoneInfo Zone=>TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId,out var zone)?zone:TimeZoneInfo.Local;
    internal DateTime Now=>TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,Zone).DateTime;
    internal string Instructions()
    {
        string style=Styles.FirstOrDefault(s=>s.Name==ResponseStyle).Instruction??Styles[1].Instruction;
        var zone=Zone;
        var now=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,zone);
        return $"Responde en {LanguageName(ReplyLanguage)} salvo petición de otro idioma. {style} " +
            $"Fecha y hora del usuario: {now:yyyy-MM-dd HH:mm zzz} ({zone.Id}).";
    }
}

// No provider, credential or microphone data belongs in this resumable form.
internal sealed class FirstRunDraft
{
    internal static LaunchTarget Target(Preferences options,bool hidden=false,bool forcePanel=false)
    {
        if(hidden)return LaunchTarget.Tray;
        if(options.OnboardingStatus==FirstRunStatus.Pending||options.OnboardingDraft!=null)return LaunchTarget.Setup;
        if(options.TutorialStatus==TutorialState.Pending)return LaunchTarget.Tutorial;
        return options.Personal.StartCompact&&!forcePanel?LaunchTarget.Compact:LaunchTarget.Panel;
    }
    public int LastStep {get;set;}=1;
    public Personalization Values {get;set;}=new();
    public bool? Wake {get;set;}
    public bool? WindowsStartup {get;set;}

    internal static FirstRunDraft Begin(Preferences options)=>options.OnboardingDraft??new(){
        Values=options.Personal with {Goals=[..options.Personal.Goals],
            ReplyLanguage=options.Personal.ReplyLanguage==""?"auto":options.Personal.ReplyLanguage}
    };
    internal void Complete(Preferences options,bool skip)
    {
        if(!skip)
        {
            Values.DisplayName=Values.DisplayName.Trim().Limit(36);
            if(Values.Goals.Count==0)Values.Goals.Add(Personalization.Topics[^1].Name);
            if(Values.Channel!="Otro"||string.IsNullOrWhiteSpace(Values.OtherChannel))Values.OtherChannel=null;
            options.Personal=Values;
        }
        options.OnboardingDraft=null;
        options.OnboardingVersion=1;
        options.OnboardingStatus=skip?FirstRunStatus.Skipped:FirstRunStatus.Completed;
        options.TutorialStatus=skip?TutorialState.None:TutorialState.Pending;
    }
}

internal static class LoginStartup
{
    private const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static bool? Read()
    {
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(Run);
            return key?.GetValue("Orbita") is string command&&command.EndsWith(" --bandeja",StringComparison.OrdinalIgnoreCase);
        }
        catch(UnauthorizedAccessException){return null;}
        catch(System.Security.SecurityException){return null;}
        catch(IOException){return null;}
    }
    internal static bool Set(bool enabled)
    {
        try
        {
            using var key=Registry.CurrentUser.CreateSubKey(Run);
            if(enabled)key.SetValue("Orbita","\""+Environment.ProcessPath+"\" --bandeja");
            else key.DeleteValue("Orbita",false);
            return Read()==enabled;
        }
        catch(UnauthorizedAccessException){return false;}
        catch(System.Security.SecurityException){return false;}
        catch(IOException){return false;}
    }
}
