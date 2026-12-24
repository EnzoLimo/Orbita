using System.Runtime.InteropServices;
using System.Xml;
using System.IO.Compression;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Orbita;

internal record Installed(string Name, string Path, string Process = "", bool Packaged = false)
{
    public override string ToString() => Name;
}
internal static class Catalog
{
    private static readonly Dictionary<string,string> Aliases = new(StringComparer.OrdinalIgnoreCase) {
        ["bloc de notas"]="notepad", ["el bloc de notas"]="notepad", ["bloc"]="notepad",
        ["la calculadora"]="calc", ["calculadora"]="calc", ["calculator"]="calc",
        ["explorador de archivos"]="explorer", ["el explorador"]="explorer", ["explorador"]="explorer",
        ["el navegador"]="navegador", ["google chrome"]="chrome", ["microsoft edge"]="msedge",
        ["edge"]="msedge", ["microsoft word"]="winword", ["word"]="winword", ["paint"]="mspaint",
        ["la configuracion"]="configuracion", ["visual studio code"]="code",
        ["reproductor multimedia"]="mediaplayer"
    };
    private static readonly Regex UnsafeApp = new(@"(?i)\b(uninstall|desinstala\w*|eliminar|remove|setup|installer|install|instalar|cmd|powershell|terminal|bash|prompt|símbolo del sistema|regedit|script host|reset|restablecer|configuración de seguridad|administrador de tareas)\b");
    public static string Normalize(string query)
    {
        var key = TextUtil.Key(query).Trim('.', '!', '"', '«', '»');
        if (key.EndsWith(".exe")) key = key[..^4];
        return Aliases.GetValueOrDefault(key, key);
    }
    public static bool Web(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        !uri.IsLoopback && uri.UserInfo.Length == 0 && !string.IsNullOrWhiteSpace(uri.Host);
    public static List<Installed> Discover()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var apps = new List<Installed> {
            new("Bloc de notas", Path.Combine(system,"notepad.exe"),"Notepad"),
            new("Calculadora", Path.Combine(system,"calc.exe"),"CalculatorApp"),
            new("Explorador de archivos", Path.Combine(windows,"explorer.exe"),"explorer"),
            new("Paint",Path.Combine(system,"mspaint.exe"),"mspaint"),
            new("Configuración","ms-settings:","SystemSettings")
        };
        apps.RemoveAll(a => a.Path.EndsWith(".exe") && !File.Exists(a.Path));
        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            dynamic? folder = ((dynamic)shell!).NameSpace("shell:AppsFolder");
            if (folder != null)
            {
                foreach (dynamic item in folder.Items())
                {
                    string name = item.Name;
                    string path = item.Path;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path) ||
                        UnsafeApp.IsMatch(name) || !Windows.Allowed(name, name, new())) continue;
                    if (path.Contains('!') && !path.Contains('\\') && !path.Contains('"'))
                        apps.Add(new(name,path,"",true));
                    else if ((path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
                             path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) && File.Exists(path))
                        apps.Add(new(name,path,Path.GetFileNameWithoutExtension(path)));
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
        foreach (var area in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
        {
            string root = Environment.GetFolderPath(area);
            if (!Directory.Exists(root)) continue;
            foreach (string link in Directory.EnumerateFiles(root,"*.lnk",new EnumerationOptions {
                RecurseSubdirectories=true, IgnoreInaccessible=true, AttributesToSkip=FileAttributes.ReparsePoint
            }))
            {
                string name = Path.GetFileNameWithoutExtension(link);
                if (!UnsafeApp.IsMatch(name)) apps.Add(new(name,link));
            }
        }
        return apps.DistinctBy(x=>Normalize(x.Name)).OrderBy(x=>x.Name).ToList();
    }
    public static Installed Resolve(string name, IEnumerable<Installed> available, Profile profile)
    {
        var key = Normalize(name);
        if (key.Length == 0 || UnsafeApp.IsMatch(name)) throw new InvalidOperationException("Elige una aplicación de la lista.");
        var apps = profile.Apps.Select(x=>new Installed(x.Name,x.Location)).Concat(available)
            .Where(x => Windows.Allowed(x.Process.Length == 0 ? Path.GetFileNameWithoutExtension(x.Path) : x.Process, x.Name, profile.Options))
            .DistinctBy(x=>Normalize(x.Name)).ToList();
        var exact = apps.FirstOrDefault(x => Normalize(x.Name)==key || Normalize(x.Process)==key);
        if (exact != null) return exact;
        var partial = apps.Where(x => TextUtil.Key(x.Name).Contains(key)).Take(4).ToList();
        if (partial.Count == 1) return partial[0];
        if (partial.Count > 1) throw new InvalidOperationException("Elige una aplicación concreta entre " + string.Join(", ",partial.Select(x=>x.Name)));
        throw new InvalidOperationException("No encontré «" + name + "». Puedes registrarla en Conexiones.");
    }
    public static bool Matches(WindowRef window, string name, string? process = null)
    {
        var key = Normalize(name);
        if (process?.Length > 0 && window.ProcessName.Equals(process,StringComparison.OrdinalIgnoreCase)) return true;
        if (key == Normalize(window.ProcessName)) return true;
        if (key == "calc" && window.ProcessName is "CalculatorApp" or "Calculator") return true;
        if (key == "navegador" && IsBrowser(window)) return true;
        return key.Length >= 2 && (TextUtil.Key(window.Title)==key || TextUtil.Key(window.Title).EndsWith(" - " + key));
    }
    public static bool IsBrowser(WindowRef target) => target.ProcessName.ToLowerInvariant() is
        "chrome" or "msedge" or "brave" or "firefox" or "opera" or "vivaldi";
    public static async Task<WindowRef?> OpenAsync(Installed app, Preferences prefs, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo { UseShellExecute = true };
        if (app.Packaged)
        {
            start.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
            start.ArgumentList.Add(@"shell:AppsFolder\" + app.Path);
        }
        else start.FileName = app.Path;
        using var launched = Process.Start(start);
        int pid = launched?.Id ?? -1;
        for(int attempt=0;attempt<28;attempt++)
        {
            await Task.Delay(180,token);
            var current = Windows.Current(prefs);
            if (current == null) continue;
            if (current.Pid == pid || Matches(current,app.Name,app.Process) || Web(app.Path) && IsBrowser(current))
                return current;
        }
        return null;
    }
}

internal static class Library
{
    private static readonly string[] TextExtensions = [".txt",".md",".csv",".json",".log",".xml",".srt",".vtt",".py",".cs",".js",".ts",".lua",".luau"];
    public static bool Supported(string path) => TextExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) ||
        Path.GetExtension(path).ToLowerInvariant() is ".docx" or ".pdf";
    public static string Read(string path, int max = 15000)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 25_000_000) throw new InvalidOperationException("Elige un documento de hasta 25 MB.");
        var result = new StringBuilder();
        switch(file.Extension.ToLowerInvariant())
        {
            case ".pdf":
                using (var document = PdfDocument.Open(path))
                {
                    foreach(var page in document.GetPages().Take(45))
                    {
                        result.AppendLine(ContentOrderTextExtractor.GetText(page));
                        if(result.Length>=max) break;
                    }
                }
                break;
            case ".docx":
                using (var zip = ZipFile.OpenRead(path))
                {
                    var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("Documento incompatible.");
                    using var stream = entry.Open();
                    using var reader = XmlReader.Create(stream,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, MaxCharactersInDocument=10000000, XmlResolver=null });
                    while(reader.Read() && result.Length<max)
                    {
                        if (reader.NodeType==XmlNodeType.Text) result.Append(reader.Value);
                        if (reader.NodeType==XmlNodeType.EndElement && reader.LocalName=="p") result.AppendLine();
                    }
                }
                break;
            default:
                if(!Supported(path)) throw new InvalidOperationException("Elige PDF, DOCX, Markdown o texto.");
                using (var sr = new StreamReader(path,Encoding.UTF8,true))
                {
                    var chars = new char[max+1];
                    int count = sr.ReadBlock(chars,0,chars.Length);
                    result.Append(chars,0,count);
                }
                break;
        }
        if (string.IsNullOrWhiteSpace(result.ToString()))
            throw new InvalidOperationException("El documento no contiene texto legible. Prueba adjuntar una imagen de la página.");
        return result.ToString().Limit(max);
    }
    public static List<FileInfo> Search(IReadOnlyList<string> roots, string term, bool content, CancellationToken token)
    {
        var results = new List<FileInfo>();
        string needle = TextUtil.Key(term).Trim('\"',' ','.');
        var options = new EnumerationOptions { IgnoreInaccessible=true, RecurseSubdirectories=true, MaxRecursionDepth=10,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        int inspected = 0;
        foreach(var folder in roots.Where(Directory.Exists))
        {
            foreach(var file in Directory.EnumerateFiles(folder,"*",options))
            {
                if(++inspected>30000) break;
                token.ThrowIfCancellationRequested();
                var info = new FileInfo(file);
                bool match = TextUtil.Key(info.Name).Contains(needle);
                if (!match && content && TextExtensions.Contains(info.Extension.ToLowerInvariant()))
                {
                    try { match = TextUtil.Key(Read(file,35000)).Contains(needle); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                    catch(InvalidOperationException) { }
                }
                if (match) results.Add(info);
            }
        }
        return results.DistinctBy(f=>f.FullName,StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(x=>x.LastWriteTimeUtc).Take(20).ToList();
    }
}
