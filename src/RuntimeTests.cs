namespace Orbita;

internal static partial class Diagnostics
{
    public static int Verify13(string block,string output)
    {
        if(block is not ("isla" or "cuenta" or "equipo" or "nucleo" or "sostenida" or "sostenida-final" or "acciones" or "todo" or "corte" or "restaurar" or "voz-local" or "gramatica" or "lote-corte" or "lote-restaurar"))return 2;
        Directory.CreateDirectory(output);
        using var process=Process.GetCurrentProcess();
        var elapsed=Stopwatch.StartNew();
        var start=process.TotalProcessorTime;
        async Task RunBlock()
        {
            if(block=="isla")await CheckIsland(output);
            if(block is "nucleo" or "todo"){await VoiceChecks();await VoiceActionChecks();await ReviewChecks();await SpeakerChecks();await PriorityControlChecks();await FallbackControlChecks();await JournalChecks(output);await HeavyJobs(output);await WorkflowRecovery();await ActiveStops();await StorageRecovery(output);await ModelPressure();}
            if(block=="equipo")await CheckMovie(output);
            if(block=="cuenta")
            {
                using(var sample=new MainWindow(new Vault(Path.Combine(output,"demo")),true))
                    sample.TestSelectors(output,Check);
                await CheckRouting();
                Check("Catálogo sin adaptadores",Operation.All.Count==128&&!Operation.Removed.Overlaps(Operation.All.Keys));
                var status=await ChatAccount.Call(new{op="status"},default);
                Check("Estado de la cuenta",status.TryGetProperty("profiles",out _));
                using var brain=new Brain();
                bool denied=false;
                try{await brain.AskAsync("test","test",default);}catch(InvalidOperationException){denied=true;}
                Check("Bloqueo sin confirmar cuota",denied);
                var desktop=new PracticeDesktop();
                var agent=new Agent(new Simulation(),new Profile(),brain,Task.FromResult(new List<Installed>()),desktop);
                await agent.Run("abre la calculadora",Mode.Agent,null,null,"",default);
                Check("Orden directa sin IA en escritorio simulado",desktop.Active==desktop.Calc);            }
            if(block=="voz-local")await RealDecoder(output);
            if(block=="gramatica")await GrammarCheck();
            if(block is "sostenida" or "sostenida-final")await Soak(output,block=="sostenida-final");
            if(block is "lote-corte" or "lote-restaurar")await BatchRecovery(output,block=="lote-corte");
            if(block is "corte" or "restaurar")await RecoveryProcess(output,block);
            
            if(block is "acciones" or "todo")
            {
                await MeetingsCases();await DocumentCases(output);await TaskCases();
                await CompanionCases(output);await AssistantCases();await CueCases();await BotCases();await ManusCases();await AlternateInputs();
                await TestGoogle();await ConnectorTests();
                var missing=Operation.All.Keys.Where(id=>!evidence.ContainsKey(id)&&(block=="todo"||Operation.All[id].Local)).ToArray();
                Check("Cobertura de efectos · "+evidence.Count+" · faltantes "+string.Join(", ",missing),missing.Length==0);
            }
        }
        try{RunBlock().GetAwaiter().GetResult();}
        catch(Exception e){Check(e.ToString().ReplaceLineEndings(" "),false);}
        if(evidence.Count>0)WriteProofs(output);
        process.Refresh();
        results.Add($"Proceso · {elapsed.Elapsed.TotalSeconds:F3} s · CPU {(process.TotalProcessorTime-start).TotalSeconds:F3} s · pico {process.PeakWorkingSet64/1048576d:F1} MiB · hilos finales {process.Threads.Count}");
        File.WriteAllLines(Path.Combine(output,block+".txt"),results.Append("Fallos "+failures));
        return failures==0?0:1;
    }

    private static async Task VoiceChecks()
    {
        long now=110;
        var voice=new VoiceDialog(()=>now);
        VoiceDecision Say(string text,bool busy=false)=>voice.Hear(text,voice.Revision,busy);
        string Key()=>Say("Órbita revisar").Text.TrimEnd('.').Split(". ").Last();
        Check("Voz · inicio sin escucha",!voice.On&&Say("Órbita orden crea tarea A")==default);
        voice.Start();
        Check("Voz · palabra de activación y verbo obligatorios",Say("Crea una tarea")==default&&Say("Órbita crea tarea")==default);
        Check("Voz · orden con puntuación",Say("Órbita, orden: crea una tarea Perú.")==new VoiceDecision(VoiceIntent.Command,"crea una tarea Perú."));
        Check("Voz · dictado en español",Say("Órbita dicta: Qué tal, Perú.").Text=="Qué tal, Perú.");
        Say("Órbita modo dictado");
        Check("Voz · cambio de modo",Say("Órbita ejemplo").Intent==VoiceIntent.Dictate&&Say("ejemplo")==default);
        Say("Órbita modo órdenes");
        Say("Órbita acción crear tarea");
        Say("Órbita campo uno anterior");
        now+=180001;
        Check("Voz · no reutiliza una acción caducada",Say("Órbita ejecutar acción").Intent==VoiceIntent.Say&&
            Say("Órbita ejecutar acción").Intent==VoiceIntent.None);
        Say("Órbita acción crear tarea");
        Say("Órbita campo uno privada");
        Say("Órbita pausa");
        Check("Voz · pausa restringida",voice.Paused&&Say("Órbita orden abre algo")==default&&Say("Órbita estado").Intent==VoiceIntent.Status);
        Say("Órbita reanudar");
        Check("Voz · la pausa descarta el borrador de acción",Say("Órbita ejecutar acción").Intent==VoiceIntent.None);
        Check("Voz · cancelar durante carga",!voice.Paused&&Say("detener",true).Intent==VoiceIntent.Cancel&&Say("Órbita orden hola",true)==default);
        Check("Voz · cancelar cola durante una operación interrumpe de inmediato",Say("Órbita cancelar cola",true).Intent==VoiceIntent.Cancel);
        var p=new Proposal("Añadir tarea","Local","Repasar",VoiceAllowed:true,LocalOperation:"googletasks_add");
        voice.SetReview(p);
        Check("Voz · ni silencio ni asentimiento genérico",Say("")==default&&Say("sí")==default&&Say("Órbita confirmar").Intent!=VoiceIntent.Confirm);
        string first=Key();
        long previous=voice.Revision;
        voice.SetReview(p with{Content="Distinto"});
        Check("Voz · grabación de otra revisión",voice.Hear("Órbita confirmar "+first,previous)==default&&Say("Órbita confirmar "+first).Intent!=VoiceIntent.Confirm);
        string expired=Key();now+=75001;
        Check("Voz · vence la clave",Say("Órbita confirmar "+expired).Intent!=VoiceIntent.Confirm);
        string chance=Key();
        Check("Voz · intento erróneo invalida",Say("Órbita confirmar otra").Intent!=VoiceIntent.Confirm&&Say("Órbita confirmar "+chance).Intent!=VoiceIntent.Confirm);
        string valid=Key();
        Check("Voz · aprobación tras revisión, una sola vez",Say("Órbita confirmar "+valid,true).Intent==VoiceIntent.Confirm&&Say("Órbita confirmar "+valid).Intent!=VoiceIntent.Confirm);
        voice.SetReview(p with{VoiceAllowed=false});
        Check("Voz · privado queda en el panel",!Say("Órbita revisar").Text.Contains("Repasar")&&Say("Órbita confirmar "+valid).Intent!=VoiceIntent.Confirm);
        string auth=VoicePermit.Grant("Crea una tarea Repasar",true);
        Check("Auto · ligado a operación y sesión",VoicePermit.Applies(auth,p)&&!VoicePermit.Applies("",p)&&
            !VoicePermit.Applies(auth,p with{LocalOperation="googledocs_new"})&&VoicePermit.Grant("Crea una tarea Repasar",false)=="");
        Check("Auto · denegación sensible y externa",new[]{"elimina tarea urgente","conector prueba","google googletasks_add {}",
            "crea tarea contraseña xyz","crea tarea 2345 6789 0123 4567","local manus_publish {}","local cue_signin {}","local googledocs_rename {\"new_title\":\"nuevo\"}","local googletasks_add {\"tasks\":[\"uno\",\"dos\"]}"}.
            All(x=>VoicePermit.Grant(x,true)=="")&&!VoicePermit.Applies(auth,p with{Content="token administrativo"}));
        voice.SetReview(null);
        Check("Voz · parada de emergencia",Say("Parada de emergencia",true).Intent==VoiceIntent.Off);
        voice.Stop();
        Check("Voz · apagada no se reactiva por audio",Say("Órbita reanudar")==default&&!voice.On);

        var gate=new PlaybackGate();
        gate.Output(60,true);bool locked=gate.Blocked(30000);
        gate.Finished(30000);
        Check("Voz · supresión durante síntesis y cola de eco",locked&&gate.Blocked(30949)&&!gate.Blocked(30951));
        Check("Voz · rechaza fuentes de reproducción",!HandsCapture.MicrophoneAllowed("Mezcla estéreo")&&!HandsCapture.MicrophoneAllowed("Virtual Cable Output"));
        var silence=new byte[1280];var sound=new byte[1280];
        for(int n=0;n<sound.Length;n+=2)BitConverter.TryWriteBytes(sound.AsSpan(n), (short)(3500*Math.Sin(n*.1)));
        var detector=new VoiceFrames();
        bool noFalse=true;
        for(int i=0;i<16000;i++)
        {
            var eventData=i%3==0?sound:silence;
            noFalse&=detector.Push(eventData,i%3==0,1)==null;
        }
        Check("Voz · 16000 tramas de silencio y salida multimedia sin ejecución",noFalse);
        for(int n=0;n<460;n++)detector.Push(sound,false,1);
        bool truncated=false;
        for(int n=0;n<20;n++)truncated|=detector.Push(silence,false,1)!=null;
        Check("Voz · descarta en lugar de cortar una frase larga",!truncated);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var capture=new HandsCapture();
        voice.Start();capture.Sync(voice.Revision);
        var d=new Profile();
        var v=new Simulation();int matches=0;
        using var brain=new Brain();
        var runner=new Agent(v,d,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var read=capture.Decode((bytes,ct)=>
        {
            Check("Voz · entrega WAV PCM sintético",bytes.Length>12000&&Encoding.ASCII.GetString(bytes,0,4)=="RIFF");
            return Task.FromResult("Órbita orden crea una tarea Redactar");
        },async (text,turn)=>
        {
            var cmd=voice.Hear(text,turn);
            string permission=VoicePermit.Grant(cmd.Text,true);
            v.OnReview=pro=>{if(!VoicePermit.Applies(permission,pro))throw new InvalidOperationException();matches++;};
            if(cmd.Intent==VoiceIntent.Command)await runner.Run(cmd.Text,Mode.Agent,null,null,"",stop.Token);
            done.TrySetResult(true);
        },stop.Token);
        for(int n=0;n<10;n++)capture.Feed(sound,false,0,Environment.TickCount64);
        for(int n=0;n<14;n++)capture.Feed(silence,false,0,Environment.TickCount64);
        await done.Task.WaitAsync(stop.Token);
        stop.Cancel();
        try{await read;}catch(OperationCanceledException){ }
        Check("Auto · PCM → transcriptor simulado → autorización → tarea real en memoria",matches==1&&d.Desk.Items.Single().Title=="Redactar");
        v.OnReview=null;
        await runner.Run("deshacer cambio de tarea",Mode.Agent,null,null,"",CancellationToken.None);
        Check("Auto · deshacer revierte el efecto",d.Desk.Items.Count==0);
    }

    private sealed class MemoryJournal:IQueueStorage
    {
        public QueueItem[] Data=[];
        public int Writes;
        public int FailAt=-1;
        public Task<QueueItem[]> Load()=>Task.FromResult(Data);
        public Task Save(QueueItem[] items)
        {
            if(++Writes==FailAt)throw new IOException("Disco bloqueado de prueba");
            Data=items;return Task.CompletedTask;
        }
    }
    private static async Task<bool> Fails<T>(Func<Task> call) where T:Exception
    {
        try{await call();return false;}catch(T){return true;}
    }
    private static async Task JournalChecks(string output)
    {
        var mem=new MemoryJournal();var queue=new JobQueue(mem);await queue.Restore();
        await queue.Add(Enumerable.Repeat("mis tareas",JobQueue.Capacity));
        int rejected=0;
        for(int i=0;i<2000;i++)if(await Fails<InvalidOperationException>(()=>queue.Add(["otro"])))rejected++;
        Check("Cola · 2000 rechazos bajo presión sin perder pedidos",rejected==2000&&queue.Pending==48&&mem.Writes==1);
        using var cancel=new CancellationTokenSource();
        int ran=0;
        await queue.CancelPending();
        Check("Cola · anticipa la sustitución de 48 resultados y comunica cancelaciones",queue.ReplacedOnAdd(3)==48&&queue.Summary.Contains("48 cancelados"));
        await queue.Add(["mis tareas","mis tareas","mis tareas"]);
        var steps=new List<int>();
        await Fails<OperationCanceledException>(()=>queue.Run(async (j,c)=>
        {
            if(++ran==2){cancel.Cancel();await Task.Delay(500,c);}
            return "uno";
        },(n,_)=>steps.Add(n),cancel.Token));
        Check("Cola · pausa comprobada en el segundo paso",ran==2&&queue.Pending==2&&queue.Completed==1&&steps.SequenceEqual([0,1,1]));
        Check("Cola · conserva resultados si caben y avisa si se necesita expulsar uno",queue.ReplacedOnAdd(45)==0&&queue.ReplacedOnAdd(46)==1);
        var resumed=new JobQueue(mem);await resumed.Restore();
        await resumed.Run((j,c)=>{ran++;return Task.FromResult("dos");},null,default);
        Check("Cola · reinicio y progreso sin repetir el primero",ran==4&&resumed.Completed==3);
        var hangs=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await resumed.Add(["efecto","mis tareas"]);
        bool timeout=await Fails<TimeoutException>(()=>resumed.Run((j,c)=>hangs.Task,null,default,TimeSpan.FromMilliseconds(65)));
        Check("Cola · tiempo agotado y bloqueo de solapamiento",timeout&&resumed.Busy&&resumed.Items[0].Stage==JobStage.Review
            &&await Fails<InvalidOperationException>(()=>resumed.Add(["otro"])));
        hangs.SetResult("tardío");
        for(int k=0;k<50&&resumed.Busy;k++)await Task.Delay(5);
        int attempts=0;
        Check("Cola · efecto incierto no se reenvía",await Fails<InvalidOperationException>(()=>resumed.Run((j,c)=>{attempts++;return Task.FromResult("");},null,default))&&attempts==0);
        await resumed.Resolve(resumed.Items[0].Id);
        await resumed.CancelPending();
        Check("Cola · omisión y cancelación durable",mem.Data[0].Stage==JobStage.Skipped&&mem.Data[1].Stage==JobStage.Cancelled);
        await resumed.Add(["efecto"]);mem.FailAt=mem.Writes+2;
        bool disk=await Fails<IOException>(()=>resumed.Run((j,c)=>{attempts++;return Task.FromResult("ok");},null,default));
        var recovered=new JobQueue(mem);await recovered.Restore();
        Check("Cola · error al guardar después del efecto",disk&&!resumed.Ready&&recovered.Items.Single().Stage==JobStage.Review&&attempts==1);
        await recovered.Resolve(recovered.Items[0].Id);await recovered.Add(["efecto"]);mem.FailAt=mem.Writes+1;
        Check("Cola · error al guardar antes del efecto",await Fails<IOException>(()=>recovered.Run((j,c)=>{attempts++;return Task.FromResult("");},null,default))&&attempts==1);
        var storage=new QueueStorage(output,true);
        await storage.Save([]);
        var file=new JobQueue(storage);await file.Restore();
        await file.Add(["mis tareas","mis tareas"]);
        await file.Run((j,c)=>Task.FromResult(new string('x',12000)),null,default);
        var restart=new JobQueue(storage);await restart.Restore();
        Check("Cola · archivo real, reinicio y resultados acotados",restart.Completed==2&&restart.Items.All(x=>x.Result.Length==JobQueue.MaxResult));
        await storage.Save([new("invalido","x")]);
        Check("Cola · restauración dañada bloqueada",await Fails<InvalidDataException>(()=>restart.Restore())&&!restart.Ready);
        await storage.Save([]);
    }
    private static async Task RecoveryProcess(string output,string block)
    {
        string folder=Path.Combine(output,"diario");
        Directory.CreateDirectory(folder);
        var storage=new QueueStorage(folder);
        string marker=Path.Combine(output,"efectos.txt");
        if(block=="corte")
        {
            await storage.Save([]);
            File.WriteAllText(marker,"");
        }
        var q=new JobQueue(storage);await q.Restore();
        if(block=="corte")await q.Add(["primero","segundo","tercero"]);
        if(block=="restaurar")
        {
            Check("Reinicio · reservado sin reenvío",q.Completed==1&&q.Items[1].Stage==JobStage.Review&&File.ReadAllText(marker)=="primero segundo ");
            await q.Resolve(q.Items[1].Id);
        }
        await q.Run((job,ct)=>
        {
            File.AppendAllText(marker,job.Request+" ");
            if(block=="corte"&&job.Request=="segundo")Environment.Exit(73);
            return Task.FromResult(job.Request);
        },null,default);
        Check("Reinicio · cada efecto una vez en dos procesos",File.ReadAllText(marker)=="primero segundo tercero "&&q.Completed==2&&q.Pending==0);
    }
    private static async Task Soak(string output,bool brief)
    {
        using var process=Process.GetCurrentProcess();
        var timer=Stopwatch.StartNew();
        var memory=new MemoryJournal();
        var q=new JobQueue(memory);await q.Restore();
        var detector=new VoiceDialog();detector.Start();
        var view=new Simulation();
        int events=0,executed=0,restarts=0,paused=0,bad=0,peakThreads=0;
        using var modelTransport=new ModelTransport();
        using var simulated=new Brain(modelTransport);
        var pressure=new MemoryJournal();
        var heavy=new JobQueue(pressure);
        await heavy.Restore();
        int batches=0;
        long input=0;
        long cpu=0,heap=0;int next=0;
        string path=Path.Combine(output,"muestras.tsv");
        File.WriteAllText(path,"segundos\teventos\tpasos\treinicios\tpausas\tcpu_ms\tmemoria_MiB\theap_MiB\thilos\tmensajes_modelo_simulado\tcaracteres_procesados\n");
        for(int i=0;timer.Elapsed<TimeSpan.FromMinutes(brief?4:20);i++)
        {
            var desk=new LocalDesk();
            await q.Add(["crea una tarea ejercicio","mis tareas","completa tarea ejercicio","mis tareas"]);
            using var stop=new CancellationTokenSource();
            async Task<string> Job(QueueItem job,CancellationToken ct)
            {
                ct.ThrowIfCancellationRequested();
                var call=ExtensionCommand.Parse(job.Request)!;
                var args=Args.Parse(Operation.All[call.Id],call.Payload);
                var text=await desk.TasksAsync(call.Id,args,(t,v)=>Task.CompletedTask);
                executed++;return text;
            }
            if(i%4==0)
            {
                await Fails<OperationCanceledException>(()=>q.Run(Job,(n,_)=>{if(n==1)stop.Cancel();},stop.Token));
                paused++;
                q=new JobQueue(memory);await q.Restore();restarts++;
            }
            await q.Run(Job,null,default);
            if(q.Completed!=4||desk.Items.Count!=1||!desk.Items.Single().Done)bad++;
            for(int k=0;k<32;k++)
            {
                string phrase=k switch{0=>"detener",1=>"Órbita estado",2=>"Órbita pausa",3=>"Órbita reanudar",_=>k%2==0?"":"ruido ambiente"};
                var decision=detector.Hear(phrase,detector.Revision,true);
                if(k==0&&decision.Intent!=VoiceIntent.Cancel||k>3&&decision.Intent!=VoiceIntent.None)bad++;
                events++;
            }
            if(timer.Elapsed.TotalSeconds>=next)
            {
                // Full queue every 30 seconds. The injected handler processes the actual serialized request in memory.
                await heavy.Add(Enumerable.Range(0,48).Select(n=>"análisis local: "+n+" "+new string('p',2750)));
                await heavy.Run(async (job,ct)=>{
                    var text=job.Request[16..];
                    var answer=await simulated.AskAsync("Prueba",text,ct,tokens:900,cores:2);
                    if(modelTransport.Prompt!=text||modelTransport.Tokens!=900||answer.Length<100)bad++;
                    input+=text.Length;
                    return answer;
                },null,default);
                batches++;
                heavy=new JobQueue(pressure);await heavy.Restore();
                if(heavy.Completed!=48||modelTransport.Peak!=1||modelTransport.Posts!=48*batches)bad++;
                process.Refresh();cpu=(long)process.TotalProcessorTime.TotalMilliseconds;heap=GC.GetTotalMemory(false);
                peakThreads=Math.Max(peakThreads,process.Threads.Count);
                File.AppendAllText(path,FormattableString.Invariant($"{timer.Elapsed.TotalSeconds:F2}\t{events}\t{executed}\t{restarts}\t{paused}\t{cpu}\t{process.WorkingSet64/1048576d:F2}\t{heap/1048576d:F2}\t{process.Threads.Count}\t{modelTransport.Posts}\t{input}\n"));
                next+=brief?10:30;
            }
            await Task.Delay(180);
        }
        Check($"Carga sostenida · {batches} colas llenas, {modelTransport.Posts} peticiones al modelo simulado, {input} caracteres, concurrencia máxima {modelTransport.Peak}",batches>=(brief?23:39)&&modelTransport.Peak==1&&modelTransport.Posts==48*batches);
        Check($"Sostenida · {events} eventos, {executed} operaciones, {restarts} restauraciones, {paused} pausas, {peakThreads} hilos máximos muestreados, {bad} discrepancias",bad==0&&executed>4000);
    }
}

