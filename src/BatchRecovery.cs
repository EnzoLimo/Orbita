namespace Orbita;

internal static partial class Diagnostics
{
    // Only the deliberately isolated test process exits. The second invocation opens
    // the same DPAPI files without replaying the operation that was between commits.
    private static async Task BatchRecovery(string output,bool first)
    {
        var clock=Stopwatch.StartNew();
        string run=Path.Combine(output,"lote.id");
        string id=first?Guid.NewGuid().ToString("N"):Guid.ParseExact(File.ReadAllText(run),"N").ToString("N");
        string isolated=Path.Combine(output,"prueba-"+id);
        string prior=Path.Combine(output,"lote-corte.txt");
        if(first)File.WriteAllText(run,id);
        else if(!Directory.Exists(isolated))throw new InvalidOperationException("Falta la prueba de corte.");
        var vault=new Vault(isolated);
        var storage=new QueueStorage(vault.Folder);
        var queue=new JobQueue(storage);
        await queue.Restore();
        var p=vault.Data;
        var desk=p.Desk;
        using var transport=new ModelTransport();
        using var brain=new Brain(transport);
        var ui=new Simulation{SaveTo=vault.SaveAsync};
        var desktop=new PracticeDesktop();
        var agent=new Agent(ui,p,brain,Task.FromResult(new List<Installed>()),desktop);
        var voice=new VoiceDialog();
        if(voice.On)throw new InvalidOperationException("La escucha se restauró sola.");
        voice.Start();voice.SetReview(VoicePermit.SessionRequest);
        voice.Hear("Órbita revisar",voice.Revision);
        bool permitted=voice.Hear("Órbita confirmar "+voice.Challenge,voice.Revision).Intent==VoiceIntent.Confirm;
        voice.SetReview(null);
        int approvals=0,reads=0;
        string grant="";
        ui.OnReview=proposal=>{
            if(!VoicePermit.Consume(ref grant,proposal,voice.On,permitted,voice.Paused))
                throw new InvalidOperationException("No corresponde a la sesión autorizada · "+proposal.LocalOperation);
            approvals++;
        };
        async Task<string> Execute(QueueItem item,CancellationToken ct)
        {
            var decision=voice.Hear("Órbita orden "+item.Request,voice.Revision);
            if(decision.Intent!=VoiceIntent.Command||decision.Text!=item.Request)
                throw new InvalidOperationException("El reconocimiento sintético alteró la petición.");
            grant=VoicePermit.Grant(decision.Text,permitted,desk);
            if(item.ReadOnly)reads++;
            string reply=await agent.Run(decision.Text,Mode.Agent,null,null,"",ct);
            if(!agent.PrivateResult||desktop.Events.Count!=0||transport.Posts!=0||grant!="")
                throw new InvalidOperationException("El paso no terminó en la ruta local esperada.");
            if(first&&queue.Items[18].Id==item.Id)
            {
                bool applied=desk.Papers.Single(x=>x.Title=="Ficha 05").Body=="Parte 05\nFinal 05";
                if(!applied||queue.Completed!=18||queue.Items[18].Stage!=JobStage.Executing||approvals!=15||reads!=4)
                    throw new InvalidDataException("El punto de corte no coincide con el efecto local esperado.");
                File.WriteAllLines(prior,new[]{
                    "OK 48 trabajos cifrados y 1 permiso reversible de sesión, sin confirmaciones por paso.",
                    "OK Pausa en el quinto resultado guardado, restauración de cola y reanudación.",
                    $"OK Corte deliberado después de guardar el cambio 19 en el perfil y antes de confirmar el paso en la cola · {clock.Elapsed.TotalMilliseconds:F1} ms.",
                    "Salida prevista 74"
                });
                Environment.Exit(74);
            }
            return reply;
        }
        if(first)
        {
            await queue.Add(Enumerable.Range(1,12).SelectMany(i=>new[]{
                $"Crea tarea Verificar {i:D2}",$"Crea documento Ficha {i:D2}: Parte {i:D2}",
                $"Añade al documento Ficha {i:D2}: Final {i:D2}","mis tareas"
            }));
            using var pause=new CancellationTokenSource();
            bool stopped=await Fails<OperationCanceledException>(()=>queue.Run(Execute,(done,_)=>{
                if(done==5&&voice.Hear("Órbita pausar cola",voice.Revision,true).Intent==VoiceIntent.PauseJobs)pause.Cancel();
            },pause.Token));
            queue=new JobQueue(storage);await queue.Restore();
            if(!stopped||queue.Completed!=5||queue.Pending!=43||desk.Items.Count!=2||desk.Papers.Count!=1)
                throw new InvalidDataException("La pausa alteró el lote.");
            await queue.Run(Execute,null,default);
            throw new InvalidDataException("Faltó el corte solicitado.");
        }
        Check("Lote cifrado · 18 confirmados, cambio 19 ya aplicado y pendiente de revisión, permiso de sesión renovado",
            permitted&&queue.Items.Count==48&&queue.Completed==18&&queue.Items[18].Stage==JobStage.Review&&desk.Papers.Count==5&&
            desk.Items.Count==5&&desk.Papers[4].Body=="Parte 05\nFinal 05");
        bool prevented=await Fails<InvalidOperationException>(()=>queue.Run(Execute,null,default));
        if(!prevented||approvals!=0||reads!=0)throw new InvalidOperationException("Se intentó repetir el paso incierto.");
        await queue.Resolve(queue.Items[18].Id);
        await queue.Run(Execute,null,default);
        var saved=new Vault(isolated);
        var last=new JobQueue(new QueueStorage(saved.Folder));await last.Restore();
        var final=saved.Data.Desk;
        Check("Lote cifrado · 12 tareas y 12 documentos con sus 12 apéndices, sin duplicados en disco",final.Items.Count==12&&
            final.Papers.Count==12&&Enumerable.Range(1,12).All(i=>
                final.Items.Count(x=>x.Title==$"Verificar {i:D2}")==1&&
                final.Papers.Count(x=>x.Title==$"Ficha {i:D2}"&&x.Body==$"Parte {i:D2}\nFinal {i:D2}")==1));
        Check("Lote cifrado · una omisión revisada y 47 confirmaciones de diario. Ninguna operación externa",
            last.Pending==0&&last.Completed==47&&last.Summary.Contains("1 omitid")&&last.Items[18].Stage==JobStage.Skipped&&approvals==21&&reads==8&&
            last.Items.All(j=>j.Result!="")&&!brain.Loaded&&!desktop.Events.Any()&&transport.Posts==0);
        results.Add($"Perfil DPAPI {new FileInfo(Path.Combine(saved.Folder,"perfil.dat")).Length} bytes · cola DPAPI {new FileInfo(Path.Combine(saved.Folder,"cola.dat")).Length} bytes.");
    }
}
