using System.Security.Cryptography;

namespace Orbita;

internal static class ChatAccount
{
    internal static volatile string Approved="";
    internal static string Node
    {
        get
        {
            var embedded=Path.Combine(AppContext.BaseDirectory,"runtime","node.exe");
            return File.Exists(embedded)?embedded:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
        }
    }
    // Only an idle bridge can be borrowed. A new client checks the active
    // profile and sharing consent on every request, even on a warm socket.
    private sealed record Idle(Process Child);
    private static Idle? idle;
    private static void Close(Process child)
    {
        Engines.Stop(child);
        child.Dispose();
    }
    private static async Task Retire(Idle entry)
    {
        await Task.Delay(TimeSpan.FromSeconds(45)).ConfigureAwait(false);
        if(ReferenceEquals(Interlocked.CompareExchange(ref idle,null,entry),entry))
            Close(entry.Child);
    }
    private static Process Acquire(ProcessStartInfo info,bool reuse)
    {
        if(Interlocked.Exchange(ref idle,null) is {} previous)
        {
            if(reuse&&!previous.Child.HasExited)return previous.Child;
            Close(previous.Child);
        }
        var child=Engines.Start(info);
        child.BeginErrorReadLine();
        return child;
    }
    internal static async Task<JsonElement> Call(object payload,CancellationToken ct,Action<string>? delta=null)
    {
        var bridge=Path.Combine(AppContext.BaseDirectory,"chat","bridge.mjs");
        var info=Engines.Info(Node,bridge);
        var header=File.ReadLines(bridge).Take(2).ToArray();
        bool hosted=header.FirstOrDefault()=="// orbita-host-v1";
        byte[] request=JsonSerializer.SerializeToUtf8Bytes(payload);
        bool reuse=hosted&&header.LastOrDefault()=="// orbita-reuse-v1"&&CanReuse(request);
        if(hosted)info.ArgumentList.Add("--host-v1");
        if(reuse)info.ArgumentList.Add("--reuse");
        info.WorkingDirectory=AppContext.BaseDirectory;
        info.Environment["ORBITA_DATA_ROOT"]=OrbitaStorage.Data;
        info.RedirectStandardInput=true;
        info.StandardInputEncoding=new UTF8Encoding(false);
        foreach(var name in info.Environment.Keys.Where(k=>k.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("NODE_",StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(name);
        ct.ThrowIfCancellationRequested();
        var p=Acquire(info,reuse);
        bool success=false;
        try
        {
            using var stop=ct.Register(()=>Engines.Stop(p));
            async Task SendFrame(byte[] bytes)
            {
                var pipe=p.StandardInput.BaseStream;
                await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length),ct);
                await pipe.WriteAsync(bytes,ct);
                await pipe.FlushAsync(ct);
            }
            if(hosted)
            {
                await SendFrame(request);
            }
            else
            {
                await p.StandardInput.BaseStream.WriteAsync(request,ct);
                p.StandardInput.Close();
            }
            CryptographicOperations.ZeroMemory(request);
            while(await p.StandardOutput.ReadLineAsync(ct) is {} line)
            {
                using var json=JsonDocument.Parse(line);
                var root=json.RootElement;
                if(hosted&&root.TryGetProperty("dpapi",out var operation))
                {
                    var input=root.GetProperty("data").GetBytesFromBase64();
                    byte[]? output=null;
                    try
                    {
                        output=operation.GetString() switch{
                            "Protect"=>ProtectedData.Protect(input,null,DataProtectionScope.CurrentUser),
                            "Unprotect"=>ProtectedData.Unprotect(input,null,DataProtectionScope.CurrentUser),
                            _=>throw new InvalidDataException()};
                        await SendFrame(output);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(input);
                        if(output!=null)CryptographicOperations.ZeroMemory(output);
                    }
                    continue;
                }
                if(root.TryGetProperty("delta",out var part)){delta?.Invoke(part.GetString()??"");continue;}
                if(root.TryGetProperty("error",out var code))
                    throw new InvalidOperationException(code.GetString() switch{
                        "session"=>"Conecta tu plan desde ChatGPT en la barra lateral.",
                        "model"=>"Tu cuenta no ofrece ninguno de los modelos económicos configurados.",
                        "sharing_not_enabled"=>"El plan no permite usar la cuota. Comprueba el permiso de aplicaciones externas.",
                        "revocation_failed"=>"Sesión local eliminada. Revisa el acceso en ChatGPT para confirmar la revocación.",
                        _=>"ChatGPT no completó la solicitud ("+code.GetString()+"). Comprueba acceso y límites en ChatGPT."});
                ct.ThrowIfCancellationRequested();
                success=true;
                return root.Clone();
            }
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("No se recibió respuesta de la conexión de ChatGPT.");
        }
        finally
        {
            if(success&&reuse&&!ct.IsCancellationRequested&&!p.HasExited)
            {
                var entry=new Idle(p);
                if(Interlocked.CompareExchange(ref idle,entry,null)==null)_=Retire(entry);
                else Close(p);
            }
            else Close(p);
        }
    }
    private static bool CanReuse(byte[] request)
    {
        var reader=new Utf8JsonReader(request);
        while(reader.Read())
            if(reader.TokenType==JsonTokenType.PropertyName&&reader.CurrentDepth==1&&reader.ValueTextEquals("op")&&reader.Read())
                return reader.ValueTextEquals("models")||reader.ValueTextEquals("ask");
        return false;
    }
}

internal sealed class Brain(System.Net.Http.HttpMessageHandler? simulation=null,TimeSpan? requestLimit=null) : IDisposable
{
    private readonly SemaphoreSlim serial=new(1);
    public bool Loaded=>false;
    internal string? Selected;
    internal string Effort="low";
    public void ReleaseIfIdle(){}
    public void Dispose()=>simulation?.Dispose();
    internal Func<byte[],CancellationToken,Task>? CheckPicture;
    public async Task<string> AskAsync(string system,string input,CancellationToken cancel,
        byte[]? picture=null,int tokens=450,int cores=4,object? schema=null,Action<string>? onSentence=null)
    {
        if(simulation!=null)throw new InvalidOperationException("Prueba aislada sin red.");
        var id=ChatAccount.Approved;
        if(id=="")throw new InvalidOperationException("Abre ChatGPT en la barra lateral y habilita solo la cuota incluida.");
        if(input.Length+system.Length>22000||picture?.Length>8*1024*1024)throw new InvalidOperationException("Reduce el texto o la captura.");
        if(!await serial.WaitAsync(0,cancel))throw new InvalidOperationException("ChatGPT está ocupado.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(requestLimit??TimeSpan.FromMinutes(2));
        try
        {
            if(picture!=null)
            {
                if(CheckPicture==null)throw new InvalidOperationException("Revisa la imagen en el panel antes de enviarla.");
                await CheckPicture(picture,timeout.Token);
            }
            if(id!=ChatAccount.Approved)throw new OperationCanceledException();
            var result=await ChatAccount.Call(new{op="ask",id,model=Selected,effort=Effort,input,instructions=system+"\nSé conciso. Máximo "+Math.Clamp(tokens,40,800)+" tokens.",picture,schema},timeout.Token,onSentence);
            string answer=result.GetProperty("text").GetString()?.Trim()??"";
            if(answer=="")throw new InvalidOperationException("ChatGPT no devolvió texto.");
            return answer;
        }
        finally{serial.Release();}
    }
}
internal static class VoiceModel
{
    public static async Task<string> RecognizeAsync(byte[] wave, Preferences prefs,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var source=new NAudio.Wave.WaveFileReader(new MemoryStream(wave,false));
        if(source.WaveFormat is not {SampleRate:16000,Channels:1,BitsPerSample:16,Encoding:NAudio.Wave.WaveFormatEncoding.Pcm})
            throw new InvalidDataException("La entrada de voz debe ser PCM mono a 16 kHz.");
        if(source.Length>16*32000)throw new InvalidOperationException("Divide la orden en frases de hasta 16 segundos.");
        byte[] pcm=new byte[source.Length];
        source.ReadExactly(pcm);
        using var input=new SpeechInput(cancel);
        await input.Start();
        return await input.Read(pcm,cancel);
    }
}
