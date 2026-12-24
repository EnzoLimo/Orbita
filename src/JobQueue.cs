using System.Security.Cryptography;

namespace Orbita;

internal enum JobStage { Pending, Executing, Review, Done, Skipped, Cancelled }
internal record QueueItem(string Id,string Request,JobStage Stage=JobStage.Pending,string Result="")
{
    internal bool Finished=>Stage is JobStage.Done or JobStage.Skipped or JobStage.Cancelled;
    internal bool ReadOnly=>Request.StartsWith("análisis local: ",StringComparison.OrdinalIgnoreCase)
        ||ExtensionCommand.Parse(Request) is {Route:"local",Id:"googletasks_read" or "googletasks_next" or "googletasks_show"
            or "googledocs_read" or "googledocs_find" or "circleback_meetings" or "circleback_action_items"};
    internal string Caption=>Stage switch{
        JobStage.Done=>"Completado",JobStage.Cancelled=>"Cancelado",JobStage.Executing=>"En curso",
        JobStage.Review=>"Efecto por revisar",JobStage.Skipped=>"Omitido",_=>"Pendiente"};
}
internal interface IQueueStorage
{
    Task<QueueItem[]> Load();
    Task Save(QueueItem[] data);
}

internal sealed class QueueStorage(string folder,bool synthetic=false):IQueueStorage
{
    private readonly string file=Path.Combine(folder,synthetic?"cola-prueba.dat":"cola.dat");
    private const int MaxBytes=4_000_000;
    public Task<QueueItem[]> Load()=>Task.Run(()=>
    {
        if(!File.Exists(file))return Array.Empty<QueueItem>();
        if(new FileInfo(file).Length>MaxBytes)throw new InvalidDataException("Cola demasiado grande.");
        byte[] bytes=File.ReadAllBytes(file);
        if(!synthetic)bytes=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
        try{return JsonSerializer.Deserialize<QueueItem[]>(bytes)??throw new InvalidDataException("Cola vacía o dañada.");}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    });
    public Task Save(QueueItem[] data)=>Task.Run(()=>
    {
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(data);
        if(!synthetic)
        {
            byte[] plain=bytes;
            try{bytes=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(plain);}
        }
        if(bytes.Length>MaxBytes)throw new InvalidDataException("La cola supera el límite local.");
        string temp=file+".next";
        using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None,16384,FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        File.Move(temp,file,true);
    });
}

// A single dispatcher owns the journal. Reservations are durable before dispatch.
// Recovering never starts work and never rewinds a possibly visible side effect.
internal sealed class JobQueue(IQueueStorage storage)
{
    public const int Capacity=48,MaxRequest=3000,MaxResult=4500;
    private QueueItem[] items=[];
    public IReadOnlyList<QueueItem> Items=>items;
    private int busy;
    private Task? draining;
    public bool Busy=>Volatile.Read(ref busy)!=0||draining is {IsCompleted:false};
    public bool Ready {get;private set;}
    public int Completed=>items.Count(j=>j.Stage==JobStage.Done);
    public int Pending=>items.Count(j=>!j.Finished);
    public int ReplacedOnAdd(int count)=>Pending==0?items.Length:Math.Max(0,items.Length+count-Capacity);
    public string Summary=>$"{Completed} de {items.Length} completados · {Pending} por resolver"+
        (items.Any(x=>x.Stage==JobStage.Skipped)?$" · {items.Count(x=>x.Stage==JobStage.Skipped)} omitidos":"")+
        (items.Any(x=>x.Stage==JobStage.Cancelled)?$" · {items.Count(x=>x.Stage==JobStage.Cancelled)} cancelados":"")+
        (items.Any(x=>x.Stage==JobStage.Review)?" · revisar antes de seguir":"");
    private async Task Access(Func<Task> act,bool loading=false)
    {
        if(Interlocked.CompareExchange(ref busy,1,0)!=0)throw new InvalidOperationException("La cola está ocupada.");
        try
        {
            if(draining is {IsCompleted:false})throw new InvalidOperationException("El paso anterior todavía se está deteniendo.");
            if(!Ready&&!loading)throw new InvalidOperationException("No se pudo leer la cola. Se conserva sin cambios.");
            await act();
        }
        finally{Volatile.Write(ref busy,0);}
    }
    public Task Restore()=>Access(async()=>
    {
        Ready=false;
        var data=await storage.Load();
        if(data.Length>Capacity||data.Any(j=>j==null||j.Id==null||!Guid.TryParseExact(j.Id,"N",out _)||
            string.IsNullOrWhiteSpace(j.Request)||j.Request.Length>MaxRequest||!Enum.IsDefined(j.Stage)||j.Result==null||j.Result.Length>MaxResult)
            ||data.DistinctBy(j=>j.Id).Count()!=data.Length)
            throw new InvalidDataException("No se restauró la cola. Datos no válidos.");
        items=data.Select(j=>j.Stage==JobStage.Executing?Interrupted(j,"Cierre inesperado"):j).ToArray();
        Ready=true;
    },true);
    private static QueueItem Interrupted(QueueItem item,string why)=>item with {
        Stage=item.ReadOnly?JobStage.Pending:JobStage.Review,Result=why+(item.ReadOnly?".":" · comprueba el efecto, no se repetirá.")};
    private async Task Commit(QueueItem[] next)
    {
        try{await storage.Save(next);}
        catch{Ready=false;throw;}
        items=next;
    }
    private Task Change(int index,QueueItem row)
    {
        var next=(QueueItem[])items.Clone();
        next[index]=row;
        return Commit(next);
    }
    public Task Add(IEnumerable<string> lines)=>Access(async()=>
    {
        var incoming=lines.Take(Capacity+1).Select(s=>s.Trim()).ToArray();
        if(incoming.Length==0||incoming.Any(s=>s.Length is <1 or >MaxRequest))throw new InvalidOperationException("Cada entrada debe tener de 1 a 3000 caracteres.");
        if(incoming.Length+Pending>Capacity)throw new InvalidOperationException("Cola llena. Límite de 48 pendientes.");
        var next=items.ToList();
        if(Pending==0)next.Clear();
        while(next.Count+incoming.Length>Capacity)next.RemoveAt(next.FindIndex(j=>j.Finished));
        next.AddRange(incoming.Select(s=>new QueueItem(Guid.NewGuid().ToString("N"),s)));
        await Commit(next.ToArray());
    });
    public Task Resolve(string id)=>Access(()=>
    {
        int i=Array.FindIndex(items,j=>j.Id==id&&j.Stage==JobStage.Review);
        if(i<0)throw new InvalidOperationException("El paso ya no está en revisión.");
        return Change(i,items[i] with{Stage=JobStage.Skipped,Result="Revisado y omitido. Sin reenvío."});
    });
    public Task CancelPending()=>Access(()=>Commit(items.Select(j=>j.Stage==JobStage.Pending?
        j with{Stage=JobStage.Cancelled,Result="Cancelado antes de ejecutar."}:j).ToArray()));
    public Task Clear()=>Access(()=>
    {
        if(Pending>0)throw new InvalidOperationException("Todavía quedan pasos pendientes.");
        return Commit([]);
    });
    public Task Run(Func<QueueItem,CancellationToken,Task<string>> execute,Action<int,int>? progress,
        CancellationToken cancel,TimeSpan? limit=null)=>Access(async()=>
    {
        for(int i=0;i<items.Length;i++)
        {
            cancel.ThrowIfCancellationRequested();
            var job=items[i];
            if(job.Finished)continue;
            if(job.Stage!=JobStage.Pending)throw new InvalidOperationException("Verifica y omite el efecto pendiente antes de continuar.");
            await Change(i,job with{Stage=JobStage.Executing,Result=""});
            using var time=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            time.CancelAfter(limit??TimeSpan.FromMinutes(5));
            Task<string>? flight=null;
            string result;
            try
            {
                progress?.Invoke(i,items.Length);
                time.Token.ThrowIfCancellationRequested();
                flight=execute(job,time.Token);
                result=await flight.WaitAsync(time.Token);
            }
            catch(Exception ex)
            {
                bool timeout=!cancel.IsCancellationRequested&&time.IsCancellationRequested;
                if(flight is {IsCompleted:false})
                {
                    draining=flight.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                    // WaitAsync can observe cancellation before the worker gets its own callback.
                    // Give cooperative workers a short asynchronous unwind, keeping a stuck worker isolated.
                    await Task.WhenAny(draining,Task.Delay(150));
                }
                var recovery=flight==null&&ex is OperationCanceledException?job:
                    Interrupted(job,timeout?"Tiempo agotado":ex is OperationCanceledException?"Interrumpido":"Fallo al procesar");
                await Change(i,recovery);
                if(timeout)throw new TimeoutException("Paso detenido por tiempo. Revisa el estado de la cola.");
                throw;
            }
            // A completed result wins a late cancellation. Never start a second job on a failed commit.
            await Change(i,job with{Stage=JobStage.Done,Result=result.Limit(MaxResult)});
            progress?.Invoke(i+1,items.Length);
            await Task.Yield();
        }
    });
}
