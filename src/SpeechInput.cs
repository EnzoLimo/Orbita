namespace Orbita;

// Owned by a single microphone session. Keep the model warm only while listening.
internal sealed class SpeechInput:IDisposable
{
    private static string Script=>Path.Combine(Engines.Root,"voz","escuchar.py");
    internal static bool Available=>File.Exists(NeuralVoice.Python)&&File.Exists(Script)&&
        File.Exists(Engines.Model(Path.Combine("parakeet","encoder-model.int8.onnx")))&&
        File.Exists(Engines.Model(Path.Combine("parakeet","decoder_joint-model.int8.onnx")));
    private readonly Process process;
    private readonly CancellationToken session;
    private readonly CancellationTokenRegistration stop;
    internal bool Uncertain {get;private set;}
    internal bool HeardName {get;private set;}
    internal SpeechInput(CancellationToken token)
    {
        session=token;
        token.ThrowIfCancellationRequested();
        var start=Engines.Info(NeuralVoice.Python,"-I","-B","-u",Script,Math.Clamp(Environment.ProcessorCount-1,1,5).ToString());
        start.RedirectStandardInput=true;
        process=Engines.Start(start);
        process.BeginErrorReadLine();
        stop=token.Register(()=>Engines.Stop(process));
    }
    internal async Task Start()
    {
        if(await process.StandardOutput.ReadLineAsync(session).AsTask().WaitAsync(TimeSpan.FromSeconds(35),session)!="ready")
            throw new IOException("No se pudo cargar el reconocimiento de voz.");
    }
    internal async Task<string> Read(byte[] pcm,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Uncertain=HeardName=false;
        if(pcm.Length is <6400 or >512000||pcm.Length%2!=0)return "";
        // A barge-in cancels a turn, not the session. Consume its matching reply before accepting more audio.
        var input=process.StandardInput.BaseStream;
        await input.WriteAsync(BitConverter.GetBytes(pcm.Length),session);
        await input.WriteAsync(pcm,session);
        await input.FlushAsync(session);
        var reply=await process.StandardOutput.ReadLineAsync(session).AsTask().WaitAsync(TimeSpan.FromSeconds(15),session);
        token.ThrowIfCancellationRequested();
        using var doc=JsonDocument.Parse(reply??throw new IOException("Se cerró el reconocimiento de voz."));
        var root=doc.RootElement;
        string text=root.GetProperty("text").GetString()??"";
        var confidence=root.GetProperty("confidence").GetDouble();
        HeardName=confidence>=.65&&LocalConversation.WithoutName(text)!=text.Trim();
        string filtered=Filter(text,confidence,root.TryGetProperty("tail",out var end)?end.GetDouble():0);
        Uncertain=filtered.Length==0&&text.Length>1&&confidence>=.40;
        return filtered;
    }
    internal static string Filter(string text,double confidence,double tail=1)
    {
        text=Regex.Replace(text,@"\s+"," ").Trim();
        if(!double.IsFinite(confidence)||confidence<.68||text.Length is <2 or >1200||
            !Regex.IsMatch(text,@"\p{L}{2}|\d{2}")||
            Regex.IsMatch(text,@"(?i)(?:\b\p{L}\b[ ,.-]+){3}|(.)\1{5,}|\b(\w+)(?:[, ]+\2){3,}\b"))return "";
        if(Regex.IsMatch(text,@"(?i)\b(?:abre|abrir|busca|crea|pulsa|cierra|guarda|escribe|envía|ejecuta|elimina|borra|controla|open|search)\b")&&
            (confidence<.78||!double.IsFinite(tail)||tail<.42))return "";
        // A weak final name after "busca a" can turn a product into a person's name.
        if(tail<.90&&Regex.IsMatch(text,@"(?i)\bbusca a \p{L}+[.!?]?$")&&
            BrowserSearch.Parse(HandsOrder.Transcript(LocalConversation.WithoutName(text))) is {Value:var query}&&
            query.StartsWith("a ",StringComparison.OrdinalIgnoreCase))return "";
        return text;
    }
    public void Dispose()
    {
        stop.Dispose();
        Engines.Stop(process);
        process.Dispose();
    }
}
