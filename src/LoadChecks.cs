namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task HeavyJobs(string output)
    {
        using var process=Process.GetCurrentProcess();
        var clock=Stopwatch.StartNew();
        var cpu=process.TotalProcessorTime;
        var app=new Profile{Desk=ExampleDesk()};
        var d=app.Desk;
        // Large, but finite enough to run without a model, external I/O or multiple workers.
        for(int n=0;n<44;n++)d.Papers.Add(new("D"+n,"Papel "+n,new string('A',38000)+" fin "+n,DateTime.Today));
        for(int n=0;n<36;n++)d.Meetings.Add(new("M"+n,"Sesión "+n,new string('m',47000)+" clave "+n,DateTime.Today));
        for(int n=0;n<1700;n++)d.Items.Add(new("T"+n,"principal","Paso "+n,new string('x',260),"2027-01-01","media"));
        var t0=Stopwatch.GetTimestamp();
        var snapshot=app.Snapshot();
        var copyMs=Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        d.Papers.RemoveAt(1);d.Items.RemoveAt(1);d.Meetings.RemoveAt(1);
        byte[] data=await Task.Run(()=>JsonSerializer.SerializeToUtf8Bytes(snapshot));
        var copy=await Task.Run(()=>JsonSerializer.Deserialize<Profile>(data))??throw new InvalidDataException();
        Check($"Carga · {data.Length} bytes · instantánea en {copyMs:F2} ms · cambios posteriores aislados",copy.Desk.Items.Count==1701&&
            copy.Desk.Papers.Count==45&&copy.Desk.Meetings.Count==37&&copy.Desk.Papers[1].Body.EndsWith("fin 0"));
        var journal=new MemoryJournal();var q=new JobQueue(journal);await q.Restore();
        var jobs=Enumerable.Range(0,48).Select(i=>(i%3) switch{
            0=>"local googledocs_read {\"document\":\"D"+(i%44)+"\"}",
            1=>"local googletasks_read {\"list\":\"principal\"}",
            _=>"local circleback_card_transcript {\"meeting_id\":\"M"+(i%36)+"\",\"from\":46500}"
        });
        await q.Add(jobs);
        using var brain=new Brain();
        var agent=new Agent(new Simulation(),copy,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        int flights=0,maxFlights=0;
        long chars=0;
        async Task<string> Execute(QueueItem item,CancellationToken ct)
        {
            int n=Interlocked.Increment(ref flights);maxFlights=Math.Max(maxFlights,n);
            try
            {
                var reply=await agent.Run(item.Request,Mode.Agent,null,null,"",ct);
                if(reply.Length<490)throw new InvalidOperationException("Lectura incompleta de prueba");
                chars+=reply.Length;return reply;
            }
            finally{Interlocked.Decrement(ref flights);}
        }
        await q.Run(Execute,null,default);
        Check($"Carga · 48 pasos sobre documentos, reuniones y 1701 tareas · {chars} caracteres leídos · concurrencia máxima {maxFlights}",
            q.Completed==48&&maxFlights==1&&!brain.Loaded&&chars>1000000&&q.Items.Sum(x=>x.Result.Length)<=48*JobQueue.MaxResult);
        var start=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop=new CancellationTokenSource();
        await q.Add(["mis tareas"]);
        var run=q.Run(async(j,ct)=>{start.SetResult(true);await Task.Delay(5000,ct);return "nunca";},null,stop.Token);
        await start.Task;
        bool exclusive=await Fails<InvalidOperationException>(()=>q.Run(Execute,null,default));
        var voice=new VoiceDialog();voice.Start();
        var elapsed=Stopwatch.StartNew();
        if(voice.Hear("Parada de emergencia",voice.Revision,true).Intent==VoiceIntent.Off)stop.Cancel();
        bool halted=await Fails<OperationCanceledException>(()=>run);
        Check($"Carga · parada desde texto reconocido hasta interrupción en {elapsed.Elapsed.TotalMilliseconds:F2} ms",exclusive&&halted&&q.Pending==1&&q.Items[0].Stage==JobStage.Pending);
        await q.Run(Execute,null,default);
        Check("Carga · reanuda una sola lectura tras detener",q.Completed==1);
        var pressure=new MemoryJournal();var bounded=new JobQueue(pressure);await bounded.Restore();
        await bounded.Add(Enumerable.Repeat(new string('s',JobQueue.MaxRequest),JobQueue.Capacity));
        await bounded.Run((j,t)=>Task.FromResult(new string('r',12000)),null,default);
        Check("Carga · solicitudes y respuestas al límite de capacidad",pressure.Data.Sum(x=>x.Result.Length)==JobQueue.Capacity*JobQueue.MaxResult&&pressure.Writes==97);
        var storage=new QueueStorage(output,true);
        await storage.Save(pressure.Data);
        var loaded=await storage.Load();
        Check("Carga · ida y vuelta al almacenamiento de la cola máxima",loaded.SequenceEqual(pressure.Data));
        await storage.Save([]);
        process.Refresh();
        results.Add($"Carga aislada · {clock.Elapsed.TotalSeconds:F2} s · CPU {(process.TotalProcessorTime-cpu).TotalSeconds:F2} s · pico del proceso {process.PeakWorkingSet64/1048576d:F1} MiB");
    }
    private static async Task ActiveStops()
    {
        foreach(string family in new[]{"claude","cue","manus","claude_ctl"})
        {
            var profile=new Profile{Desk=ExampleDesk()};
            var view=new Simulation{HoldReview=true};
            using var brain=new Brain();
            var agent=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
            string command=family switch{
                "cue"=>"cue_reply {\"text\":\"Ampliar\",\"task_id\":\"hilo\",\"agent\":\"general\"}",
                "manus"=>"manus_send {\"prompt\":\"Ampliar\",\"task_id\":\"hilo\"}",
                _=>"claude_send {\"text\":\"Ampliar\",\"sid\":\"hilo\"}"
            };
            string cancel=family switch{
                "cue"=>"cue_stop {\"task_id\":\"hilo\",\"agent\":\"general\"}",
                "manus"=>"manus_stop {\"task_id\":\"hilo\"}",
                "claude_ctl"=>"claude_ctl {\"op\":\"stop\",\"sid\":\"hilo\"}",
                _=>"claude_stop {\"sid\":\"hilo\"}"
            };
            Task<string> Run(string text)=>agent.Run("local "+text,Mode.Agent,null,null,"",default);
            string before=JsonSerializer.Serialize(profile.Desk);
            var processing=Run(command);
            bool correct=view.Count==1&&!processing.IsCompleted&&Agent.IsStopExtension("local "+cancel)&&
                await Fails<InvalidOperationException>(()=>Run(cancel.Replace("hilo","otro")))&&!processing.IsCompleted;
            if(correct)await Run(cancel);
            bool cancelled=await Fails<OperationCanceledException>(()=>processing);
            Check("Control · "+family+" detiene el destino correcto con revisión abierta y sin cambios",correct&&cancelled&&
                !brain.Loaded&&before==JsonSerializer.Serialize(profile.Desk)&&!agent.TryStopExtension("local "+cancel));
        }
    }
    private static async Task StorageRecovery(string output)
    {
        string path=Path.Combine(output,"estado-prueba-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            string marker="prueba-"+Guid.NewGuid().ToString("N");
            var vault=new Vault(path);
            var queue=new JobQueue(new QueueStorage(vault.Folder));
            await queue.Restore();await queue.Add([marker]);
            var restored=new JobQueue(new QueueStorage(vault.Folder));
            await restored.Restore();
            var bytes=await File.ReadAllBytesAsync(Path.Combine(vault.Folder,"cola.dat"));
            Check("Cola · cifrado DPAPI real y restauración explícita",restored.Items.Single().Request==marker&&
                restored.Pending==1&&bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker))<0);
            var tasks=new List<Task>();
            for(int n=0;n<10;n++)
            {
                vault.Data.Desk.Items.Add(new("task"+n,"principal",marker,"","",""));
                tasks.Add(vault.SaveAsync(n==9));
            }
            await Task.WhenAll(tasks);
            var recovered=new Vault(path);
            Check("Perfil · diez instantáneas asíncronas y recuperación de la última sin conservar el estado revocado",
                recovered.Data.Desk.Items.Count==10&&recovered.Data.Desk.Items.All(t=>t.Title==marker)
                &&!File.Exists(Path.Combine(vault.Folder,"perfil.dat.respaldo")));
            var q=restored;
            await q.Run((job,t)=>Task.FromResult(marker),null,default);
            var last=new JobQueue(new QueueStorage(vault.Folder));await last.Restore();
            Check("Cola · estado final en disco cifrado, sin repetición",last.Completed==1&&last.Items.Single().Result==marker);
        }
        catch(System.Security.Cryptography.CryptographicException ex)
        {
            results.Add($"PARCIAL · Windows no permitió DPAPI para el proceso aislado · 0x{ex.HResult:X8}. Sin degradar el almacenamiento real.");
        }
        finally
        {
            string folder=Path.Combine(path,"1.3");
            foreach(string name in new[]{"cola.dat","cola.dat.next","perfil.dat","perfil.dat.migrado","perfil.dat.respaldo","perfil.dat.tmp"})
                if(File.Exists(Path.Combine(folder,name)))File.Delete(Path.Combine(folder,name));
            if(Directory.Exists(folder))Directory.Delete(folder);
            Directory.Delete(path);
        }
    }
    private static async Task WorkflowRecovery()
    {
        await FlowTests();
        var p=new Profile();using var brain=new Brain();
        var v=new Simulation();var desk=new PracticeDesktop();
        var runner=new Agent(v,p,brain,Task.FromResult(new List<Installed>()),desk);
        var flow=p.Desk.NewFlow("Interrumpido","crea una tarea Duplicada|crea una tarea Nueva",false);
        flow.Unresolved=true;p.Desk.Flows.Add(flow);
        p.Desk.Items.Add(new("uno","principal","Duplicada","","",""));
        Task<string> Send(string text)=>runner.Run(text,Mode.Agent,null,null,"",default);
        Check("Flujo · no reproduce una operación incierta",await Fails<InvalidOperationException>(()=>Send("reanuda flujo Interrumpido"))&&p.Desk.Items.Count==1);
        await Send("omite flujo Interrumpido");
        await Send("reanuda flujo Interrumpido");
        Check("Flujo · omisión explícita, paso siguiente ejecutado una vez",p.Desk.Items.Select(t=>t.Title).SequenceEqual(["Duplicada","Nueva"])&&!flow.Unresolved);
    }
}
