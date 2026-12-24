using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Orbita;

internal static class LocalVoiceProbe
{
    internal static async Task CheckStream()
    {
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var spoken=new List<string>();
        var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task Say(string line,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            spoken.Add(line);first.TrySetResult();return Task.CompletedTask;
        }
        await LocalConversation.Stream(async (delta,ct)=>{
            delta("Primera");delta(" frase.");
            await first.Task.WaitAsync(ct);
            delta(" Segunda");
            return "Primera frase. Segunda";
        },Say,()=>true,stop.Token);
        if(!spoken.SequenceEqual(["Primera frase.","Segunda"]))throw new InvalidDataException("Lectura por frases");
        using var barge=new CancellationTokenSource();
        try
        {
            await LocalConversation.Stream((delta,ct)=>{
                barge.Cancel();ct.ThrowIfCancellationRequested();return Task.FromResult("Obsoleta.");
            },Say,()=>true,barge.Token);
            throw new InvalidDataException("No interrumpió la respuesta");
        }
        catch(OperationCanceledException) when(barge.IsCancellationRequested){}
        if(spoken.Count!=2||stop.IsCancellationRequested)throw new InvalidDataException("Cancelación cruzada");
    }

    internal static async Task<int> Test()
    {
        var log=new List<string>();
        try
        {
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(65));
            var ct=stop.Token;
            var voice=LocalConversation.Voices().First();
            using var recognizer=new SpeechInput(ct);
            await recognizer.Start();
            log.Add(voice+" · reconocimiento local");
            int valid=0,missed=0;
            string[] cases=["Órbita.","Órbita, ¿qué hora es?","¿Cómo van los agentes?","Hola, ¿me escuchas?","¿Me escuchas?","Abre Brave y busca Steam.","¿Qué hora es?","Termina la conversación.","¿Cuál es la capital de Francia?","Órbita, ¿cuál es la capital de Francia?"];
            foreach(string phrase in cases)
            {
                using var audio=new MemoryStream();
                int rate=0;
                await LocalConversation.Speak(voice,phrase,(pcm,hz)=>{rate=hz;audio.Write(pcm);},ct);
                audio.Position=0;
                using var input=new RawSourceWaveStream(audio,new WaveFormat(rate,16,1));
                var resampled=new WdlResamplingSampleProvider(input.ToSampleProvider(),16000).ToWaveProvider16();
                var frames=new VoiceFrames(LocalConversation.SilenceMs*32);
                byte[] block=new byte[640];
                for(int i=0;i<13;i++)frames.Push(block,false,0);
                byte[]? segment=null;
                int onset=0;
                for(int t=20;t<8000;t+=20)
                {
                    Array.Clear(block);
                    resampled.Read(block,0,block.Length);
                    var part=frames.Push(block,false,0);
                    if(onset==0&&frames.Started)onset=t;
                    if(part!=null){segment=part.Value.Audio;break;}
                }
                if(segment==null||onset==0)return 3;
                var sw=Stopwatch.StartNew();
                var activated=await LocalConversation.WakeTurn(segment,recognizer,ct);
                if((activated!=null)!=phrase.StartsWith("Órbita")||(activated=="")!=(phrase=="Órbita."))
                {
                    log.Add("Activación incorrecta: "+phrase+" ("+segment.Length/32+" ms)");
                    log.Add("Dictado de prueba: "+await recognizer.Read(segment,ct));
                    var split=LocalConversation.NamePause(segment);
                    if(split>0)log.Add($"Pausa {split/32} ms · "+await recognizer.Read(segment[split..],ct));
                    missed++;
                    continue;
                }
                if(activated=="")
                {
                    await LocalConversation.Speak(voice,"Te escucho.",(_,_)=>{},ct);
                    log.Add("Activación local: "+(LocalConversation.SilenceMs+sw.ElapsedMilliseconds)+" ms");
                    valid++;
                    continue;
                }
                var text=activated??await recognizer.Read(segment,ct);
                var stt=sw.ElapsedMilliseconds;
                if(BrowserSearch.Parse(phrase) is {} search)
                {
                    var command=BrowserSearch.Parse(HandsOrder.Transcript(text));
                    bool match=command?.Detail==search.Detail&&string.Equals(command?.Value,search.Value,StringComparison.OrdinalIgnoreCase);
                    if(match)valid++;
                    log.Add($"{text} | STT {stt} ms, búsqueda sin abrir navegador, {(match?"ok":"repetir")}");
                    continue;
                }
                var reply=await LocalConversation.Quick(text,()=>Task.FromResult("Dos de tres agentes terminaron."));
                long first=0;
                if(!string.IsNullOrEmpty(reply))
                    await LocalConversation.Speak(voice,reply,(pcm,_)=>{if(first==0&&pcm.Length>0)first=sw.ElapsedMilliseconds;},ct);
                var expected=await LocalConversation.Quick(phrase,()=>Task.FromResult("Dos de tres agentes terminaron."));
                if(expected==reply&&(reply!=null||TextUtil.Key(text).Contains("cual es la capital de francia")))valid++;
                log.Add($"{text} | onset {onset} ms, STT {stt} ms, total {LocalConversation.SilenceMs+(first==0?stt:first)} ms, {(reply==null?"open":reply==""?"stop":"ok")}");
            }
            log.Add($"Correctas {valid}/{cases.Length}, errores de activación {missed}");
            return missed>0?8:valid==cases.Length?0:4;
        }
        catch(Exception e){log.Add(e.GetType().Name+" "+e.Message.Limit(140));return 1;}
        finally
        {
            var folder=Path.Combine(AppContext.BaseDirectory,"Verificacion");
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder,"VozLocal.txt"),log);
        }
    }
}
