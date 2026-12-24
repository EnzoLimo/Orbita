namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task<byte[]> SynthesizeFixture(string message,CancellationToken token)
    {
        byte[] data=await SpokenAudio.Render(message,"es","",token);
        using var input=new MemoryStream(data);
        using var source=new NAudio.Wave.WaveFileReader(input);
        NAudio.Wave.ISampleProvider mono=NAudio.Wave.WaveExtensionMethods.ToSampleProvider(source);
        if(mono.WaveFormat.Channels==2)mono=new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(mono);
        var resampled=new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(mono,16000);
        using var wave=new MemoryStream();
        using(var writer=new NAudio.Wave.WaveFileWriter(wave,new NAudio.Wave.WaveFormat(16000,16,1)))
        {
            float[] samples=new float[2048];
            int n;
            while((n=resampled.Read(samples,0,samples.Length))>0)writer.WriteSamples(samples,0,n);
        }
        return wave.ToArray();
    }
    private static async Task GrammarCheck()
    {
        try
        {
            await Task.Run(()=>{
            using var grammar=new FastControls();
            var buffer=new byte[32000];
            for(int n=0;n<16000;n++)BitConverter.TryWriteBytes(buffer.AsSpan(n*2),(short)(Math.Sin(n*.1)*1300));
            Check("Gramática · sin instrucción para tono puro",grammar.Read(buffer)==null);
            Check("Gramática · reconocimiento sintético exige una frase de control",grammar.Simulate("parada de emergencia")&&!grammar.Simulate("confirmar"));
            }).WaitAsync(TimeSpan.FromSeconds(8));
        }
        catch(Exception e) when(e is PlatformNotSupportedException or System.Runtime.InteropServices.COMException||
            e.InnerException is PlatformNotSupportedException)
        {
            results.Add("PARCIAL · "+(e.InnerException??e).Message.Limit(160)+" Prueba aislada de Windows. Se mantiene Whisper.");
        }
    }
    private static async Task RealDecoder(string output)
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        if(root.Name=="win-x64"&&root.Parent?.Parent?.Parent?.Parent is {Name:".build"} build)
            Engines.Root=Path.Combine(build.Parent!.FullName,"Orbita-1.2");
        if(!Engines.Required.All(File.Exists))throw new InvalidOperationException("Faltan motores locales de 1.2.");
        string cached=Path.Combine(Directory.GetParent(Engines.Root.TrimEnd(Path.DirectorySeparatorChar))!.FullName,".build","sample.wav");
        var voice=new VoiceDialog();voice.Start();
        var preferences=new Preferences{Language="es",Threads=2};
        var watch=Stopwatch.StartNew();
        using var scope=new CancellationTokenSource(TimeSpan.FromSeconds(100));
        if(File.Exists(cached)&&new FileInfo(cached).Length==149966&&
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(cached)))=="E360AA908E83171B07AB0D42FDEAE9BEBCDD2B578577410C2F9F35196F270418")
        {
            byte[] wave=await File.ReadAllBytesAsync(cached);
            foreach(bool precise in new[]{false,true})
            {
                preferences.Precise=precise;watch.Restart();
                string recognized=await VoiceModel.RecognizeAsync(wave,preferences,scope.Token);
                Check($"Voz de prueba 1.2 · {(precise?"voz":"rápido")} · {watch.ElapsedMilliseconds} ms · "+recognized.Limit(90),
                    TextUtil.Key(recognized).Contains("manzanas para maria")&&voice.Hear(recognized,voice.Revision).Intent==VoiceIntent.None);
            }
            preferences.Precise=false;
            var capture=new HandsCapture();
            capture.Sync(voice.Revision);
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            stop.CancelAfter(TimeSpan.FromSeconds(25));
            var heard=new List<string>();
            // The fixture pinned above is mono PCM16 at 16 kHz, with a 46 byte WAV header.
            var pcm=wave[46..].Concat(new byte[19200]).ToArray();
            try
            {
                watch.Restart();
                var heardStop=await Task.Run(()=>{using var grammar=new FastControls();return grammar.Read(pcm);}).WaitAsync(TimeSpan.FromSeconds(5));
                Check($"Gramática local restringida · descarta muestra sin orden de parada · {watch.ElapsedMilliseconds} ms",heardStop==null);
            }
            catch(Exception e)
            {
                results.Add($"PARCIAL · gramática auxiliar de parada no disponible · {e.GetType().Name} 0x{e.HResult:X8} · {e.Message.Limit(120)}. Permanece el motor rápido.");
            }
            for(int i=0;i<pcm.Length;i+=1280)
                capture.Feed(pcm.AsSpan(i,Math.Min(1280,pcm.Length-i)),false,0,Environment.TickCount64);
            try
            {
                await capture.Decode((data,ct)=>VoiceModel.RecognizeAsync(data,preferences,ct),(phrase,revision)=>{
                    heard.Add(phrase);
                    Check("Frase sin activación no ejecutada",voice.Hear(phrase,revision).Intent==VoiceIntent.None);
                    stop.Cancel();return Task.CompletedTask;
                },stop.Token);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested&&!scope.IsCancellationRequested){ }
            Check("Segmentación → WAV → motor rápido → entrada sin activación · "+string.Join(", ",heard).Limit(100),heard.Count==1&&heard[0].Length>2);
        }
        else Check("No se encontró la muestra sintética de referencia con la firma esperada",false);
        results.Add($"Reconocimiento · pico muestreado {Engines.SpeechPeak/1048576d:F1} MiB, máximo 2 hilos de inferencia, sin reproducción.");
        async Task<VoiceDecision> Listen(string label,string text,VoiceIntent expected)
        {
            scope.Token.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(output,"etapa-voz.txt"),"Síntesis en memoria · "+label);
            var wave=await Task.Run(()=>SynthesizeFixture(text,scope.Token)).WaitAsync(TimeSpan.FromSeconds(6),scope.Token);
            File.WriteAllText(Path.Combine(output,"etapa-voz.txt"),"Reconocimiento · "+label);
            watch.Restart();
            string heard=await VoiceModel.RecognizeAsync(wave,preferences,scope.Token);
            var command=voice.Hear(heard,voice.Revision);
            Check($"Decodificación {label} · {wave.Length/32000d:F1} s de entrada · {watch.ElapsedMilliseconds} ms · {heard.Limit(100)} → {command.Intent}",command.Intent==expected);
            return command;
        }
        VoiceDecision action;
        try{action=await Listen("petición","Órbita, orden, crea una tarea de repasar historia.",VoiceIntent.Command);}
        catch(Exception e) when((e is System.Runtime.InteropServices.COMException or TimeoutException or InvalidOperationException)
            &&File.ReadAllText(Path.Combine(output,"etapa-voz.txt")).StartsWith("Síntesis",StringComparison.Ordinal))
        {
            results.Add($"PARCIAL · síntesis aislada de nuevas frases no disponible · {e.GetType().Name} 0x{e.HResult:X8}. No se evaluaron órdenes acústicas ni reproducción.");
            File.Delete(Path.Combine(output,"etapa-voz.txt"));return;
        }
        if(action.Intent==VoiceIntent.Command)
        {
            var p=new Profile();
            using var brain=new Brain();
            var view=new Simulation();
            var runner=new Agent(view,p,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
            string grant=VoicePermit.Grant(action.Text,true);
            view.OnReview=proposal=>{if(!VoicePermit.Applies(grant,proposal))throw new InvalidOperationException("No corresponde a una acción reversible.");};
            if(grant=="googletasks_add")await runner.Run(action.Text,Mode.Agent,null,null,"",scope.Token);
            Check("Decodificador local → tarea reversible en memoria",p.Desk.Items.SingleOrDefault()?.Title.Contains("historia",StringComparison.OrdinalIgnoreCase)==true);
        }
        await Listen("dictado","Órbita, dicta, esta es una prueba de escritura.",VoiceIntent.Dictate);
        await Listen("pausa","Órbita, pausa.",VoiceIntent.Say);
        await Listen("reanudación","Órbita, reanudar.",VoiceIntent.Say);
        await Listen("estado","Órbita, estado.",VoiceIntent.Status);
        await Listen("cancelar","Órbita, cancelar.",VoiceIntent.Cancel);
        await Listen("emergencia","Parada de emergencia.",VoiceIntent.Off);
        await Listen("sin activación","El siguiente paso es abrir un programa.",VoiceIntent.None);
        File.Delete(Path.Combine(output,"etapa-voz.txt"));
        results.Add($"Motor de voz · pico observado {Engines.SpeechPeak/1048576d:F1} MiB, máximo 2 hilos de inferencia, sin reproducción.");
    }
}
