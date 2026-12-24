namespace Orbita;

// The query is always one escaped HTTPS argument. Speech cannot choose an executable or a switch.
internal static class BrowserSearch
{
    private static readonly Dictionary<string,string> paths=new(StringComparer.OrdinalIgnoreCase){
        ["Brave"]=@"BraveSoftware\Brave-Browser\Application\brave.exe",
        ["Chrome"]=@"Google\Chrome\Application\chrome.exe",
        ["Edge"]=@"Microsoft\Edge\Application\msedge.exe",
        ["Firefox"]=@"Mozilla Firefox\firefox.exe",
        ["Vivaldi"]=@"Vivaldi\Application\vivaldi.exe"
    };
    private const string Browser=@"(?<browser>Brave|Chrome|Edge|Firefox|Vivaldi)";
    private const string Open=@"(?:abre|ábreme|abrir|inicia|open|abra|ouvre|apri|öffne) (?:(?:el |o |il |le )?(?:navegador|browser) )?(?:el |o |le |il )?(?:Google |Microsoft )?";
    private const string Find=@"(?:busca(?:r|s)?|búscame|search(?: for)?|procure(?: por)?|pesquise(?: por)?|cherche|recherche|cerca|suche(?: nach)?)";
    private const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    internal static Step? Parse(string input)
    {
        if(input.Length>900)return null;
        var text=Regex.Replace(input,@"\s+"," ").Trim().TrimEnd('.','!','?');
        text=Regex.Replace(text,@"^(?:por favor|please)[, ]+|,? por favor$","",Flags);
        var match=Regex.Match(text,"^"+Open+@"[""“«]?"+Browser+@"[""”»]?[ ,.:]+(?:(?:y|and|e|et|und) )?(?:(?:luego|después|then) )?"+Find+@"(?: en internet| en la web)?(?:[ :]+(?<query>.+))?$",Flags);
        if(!match.Success)
            match=Regex.Match(text,"^"+Find+@" (?<query>.+?) (?:en|in|on|sur|no) "+Browser+"$",Flags);
        if(!match.Success)return null;
        var browser=paths.Keys.First(k=>k.Equals(match.Groups["browser"].Value,StringComparison.OrdinalIgnoreCase));
        var query=match.Groups["query"].Value.Trim(' ','«','»','"','“','”');
        if(query.Length>420||!Regex.IsMatch(query,@"[\p{L}\d]")||Regex.IsMatch(query,@"^\p{L}$")||
            Regex.IsMatch(TextUtil.Key(query),@"[;]|\b(?:y luego|y despues|and then|(?:y|and) (?:abre|busca|ejecuta|escribe|pulsa|cierra|borra|envia|descarga|instala|open|run|click))\b"))
            query="";
        return new("buscar_navegador",query,browser);
    }
    internal static string ProcessName(string browser)=>Path.GetFileNameWithoutExtension(paths[browser]);
    internal static ProcessStartInfo StartInfo(string browser,string query)
    {
        if(!paths.TryGetValue(browser,out var relative)||string.IsNullOrWhiteSpace(query))throw new InvalidOperationException("Indica el navegador y la búsqueda.");
        var exe=new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}
            .Select(Environment.GetFolderPath).Where(Path.IsPathFullyQualified).Select(root=>Path.Combine(root,relative)).FirstOrDefault(File.Exists);
        if(exe==null)throw new InvalidOperationException($"No encontré {browser} instalado.");
        var start=new ProcessStartInfo(exe){UseShellExecute=false};
        start.ArgumentList.Add((browser=="Brave"?"https://search.brave.com/search?q=":"https://www.google.com/search?q=")+Uri.EscapeDataString(query));
        return start;
    }
}
