namespace Orbita;

// Sessions stay in the provider's own Windows client. Only the selected identity lives here.
internal sealed class PersonalAgent
{
    internal Func<string[],string?,bool,(int Code,string Output)>? Simulate {private get;init;}
    internal string Name=>"Claude";
    internal string Client=>"Claude Code";
    internal string Install=>"https://code.claude.com/docs/en/setup";
    internal string Prefix=>"Anthropic:";
    internal string? Executable()
    {
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string file="claude.exe";
        var candidates=new List<string>{
            Path.Combine(AppContext.BaseDirectory,"runtime",file),
            Path.Combine(home,@".local\bin",file),
            Path.Combine(local,@"Microsoft\WinGet\Links",file)
        };
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,@"..\ClaudeCode\2.1.357\claude.exe")));
        foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            if(Path.IsPathFullyQualified(dir))candidates.Add(Path.Combine(dir,file));
        return candidates.FirstOrDefault(File.Exists);
    }

    internal static ProcessStartInfo StartInfo(string exe,string folder,bool interactive,string[] args)
    {
        var p=new ProcessStartInfo(exe){
            WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=!interactive,
            RedirectStandardInput=!interactive,RedirectStandardOutput=!interactive,RedirectStandardError=!interactive
        };
        if(!interactive)p.StandardInputEncoding=p.StandardOutputEncoding=p.StandardErrorEncoding=new UTF8Encoding(false);
        foreach(var key in p.Environment.Keys.ToArray())
            if(Regex.IsMatch(key,@"^(ANTHROPIC_|CLAUDE_|CLAUDECODE|GEMINI_|GOOGLE_|AGY_|ANTIGRAVITY_|OPENAI_|CLOUD_ML_|NODE_OPTIONS$)",RegexOptions.IgnoreCase))
                p.Environment.Remove(key);
        foreach(string arg in args)p.ArgumentList.Add(arg);
        return p;
    }

    private string path="";
    private long verifiedAt;
    private async Task VerifyClient(CancellationToken ct)
    {
        var exe=Executable()??throw new InvalidOperationException("Instala "+Client+" para continuar.");
        long stamp=File.GetLastWriteTimeUtc(exe).Ticks;
        if(path==exe&&stamp==verifiedAt)return;
        var ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var psi=StartInfo(ps,Environment.SystemDirectory,false,["-NoProfile","-NonInteractive","-Command",
            "$s=Get-AuthenticodeSignature -LiteralPath $env:ORBITA_CLIENT; if($s.Status -ne 'Valid' -or $s.SignerCertificate.GetNameInfo('SimpleName',$false) -ne $env:ORBITA_VENDOR){exit 1}"]);
        psi.Environment["PSModulePath"]=Path.Combine(Path.GetDirectoryName(ps)!,"Modules");
        psi.Environment["ORBITA_CLIENT"]=exe;
        psi.Environment["ORBITA_VENDOR"]="Anthropic, PBC";
        var result=await Execute(psi,null,ct);
        if(result.Code!=0)throw new InvalidOperationException("No se verificó la firma de "+Client+". Instálalo desde su sitio oficial.");
        path=exe;
        verifiedAt=stamp;
    }

    private static async Task<(int Code,string Output)> Execute(ProcessStartInfo start,string? input,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var p=Process.Start(start)??throw new InvalidOperationException("No se pudo abrir el cliente.");
        using var stop=ct.Register(()=>{try{p.Kill(true);}catch{}});
        if(!start.RedirectStandardOutput){await p.WaitForExitAsync(ct);return(p.ExitCode,"");}
        var output=p.StandardOutput.ReadToEndAsync(ct);
        var errors=p.StandardError.ReadToEndAsync(ct);
        try
        {
            if(input!=null)await p.StandardInput.WriteLineAsync(input.AsMemory(),ct);
            p.StandardInput.Close();
            await p.WaitForExitAsync(ct);
            await errors;
            var result=(await output).Trim();
            return (p.ExitCode,result);
        }
        finally{try{if(!p.HasExited)p.Kill(true);}catch{}}
    }
    private async Task<(int Code,string Output)> Run(string[] args,CancellationToken ct,string? input=null,bool interactive=false)
    {
        ct.ThrowIfCancellationRequested();
        if(Simulate!=null)return Simulate(args,input,interactive);
        await VerifyClient(ct);
        var temp=Directory.CreateTempSubdirectory("Orbita-");
        try
        {
            var info=StartInfo(path,temp.FullName,interactive,args);
            return await Execute(info,input,ct);
        }
        finally{try{temp.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    internal static string ClaudeIdentity(string status)
    {
        var info=JsonSerializer.Deserialize<JsonElement>(status);
        string Field(string key)=>info.TryGetProperty(key,out var v)?v.ToString():"";
        if(!info.GetProperty("loggedIn").GetBoolean())return "";
        if(Field("authMethod")!="claude.ai"||Field("apiProvider")!="firstParty"||
            string.IsNullOrWhiteSpace(Field("email"))||string.IsNullOrWhiteSpace(Field("subscriptionType"))||
            Field("subscriptionType").Equals("free",StringComparison.OrdinalIgnoreCase)||Field("apiKeySource") is not ("" or "none"))
            throw new InvalidOperationException("Claude requiere una suscripción compatible de Claude Code. Se bloqueó la conexión por API o sin plan confirmado.");
        return Field("email")+" · "+Field("subscriptionType")+" · "+Field("orgId");
    }
    private async Task<string> Identity(CancellationToken ct)
    {
        var (code,status)=await Run(["auth","status","--json"],ct);
        if(code!=0)return "";
        return ClaudeIdentity(status);
    }
    internal async Task Logout(CancellationToken ct)
    {
        var logout=await Run(["auth","logout"],ct);
        if(logout.Code!=0||await Identity(ct)!="")throw new InvalidOperationException("Comprueba el cierre de sesión en "+Client+".");
    }
    internal async Task<(string Id,string[] Models)> Connect(CancellationToken ct)
    {
        if(Simulate==null)throw new InvalidOperationException("Para integrar Claude utiliza la API de Anthropic.");
        string id=await Identity(ct);
        if(id=="")
        {
            var login=await Run(["auth","login","--claudeai"],ct,interactive:true);
            if(login.Code!=0||(id=await Identity(ct))=="")throw new InvalidOperationException("No se completó el acceso de "+Client+".");
        }
        return(id,["sonnet","opus","haiku"]);
    }
    internal static string Answer(string text)
    {
        foreach(string line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            var obj=JsonSerializer.Deserialize<JsonElement>(line);
            if(obj.GetProperty("type").GetString()=="result"&&!obj.GetProperty("is_error").GetBoolean())
                return obj.GetProperty("result").GetString()??"";
        }
        throw new InvalidOperationException("El cliente no devolvió una respuesta válida. Comprueba el modelo y la cuota.");
    }
    internal async Task<ModelAnswer> Ask(string expected,string model,string prompt,CancellationToken ct)
    {
        if(Simulate==null)throw new InvalidOperationException("Para integrar Claude utiliza la API de Anthropic.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var token=timeout.Token;
        if(expected==""||await Identity(token)!=expected)
            throw new InvalidOperationException("La sesión de "+Name+" cambió. Vuelve a conectarla en Modelos.");
        var reply=await Run(["-p","--safe-mode","--setting-sources","","--tools","","--strict-mcp-config","--no-session-persistence",
                "--disable-slash-commands","--permission-mode","dontAsk","--model",model,"--output-format","json"],token,prompt);
        if(reply.Code!=0)throw new InvalidOperationException(Client+" no completó la tarea. Revisa el acceso a ese modelo y tu cuota.");
        return new(Answer(reply.Output));
    }
}
