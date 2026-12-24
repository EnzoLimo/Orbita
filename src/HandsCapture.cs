using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Threading.Channels;

namespace Orbita;

// Brief echo quarantine, including the lag between SpeakAsync and the actual playback.
internal sealed class PlaybackGate
{
    private long quietUntil,epoch;
    private int speaking;
    public long Epoch=>Interlocked.Read(ref epoch);
    public bool Blocked(long now)=>Volatile.Read(ref speaking)!=0||now<Interlocked.Read(ref quietUntil);
    public void Output(long now,bool synth=false)
    {
        if(synth)Volatile.Write(ref speaking,1);
        Interlocked.Exchange(ref quietUntil,now+950);
        Interlocked.Increment(ref epoch);
    }
    public void Finished(long now)
    {
        if(Volatile.Read(ref speaking)==0)return;
        Output(now);
        Volatile.Write(ref speaking,0);
    }
}

internal sealed class HandsCapture
{
    private readonly VoiceFrames frames=new();
    private readonly PlaybackGate gate=new();
    private sealed record Segment(byte[] Pcm,long Revision,long Epoch,long At,long Order);
    private static Channel<Segment> Buffer()=>Channel.CreateBounded<Segment>(
        new BoundedChannelOptions(1){SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.DropOldest},
        dropped=>Array.Clear(dropped.Pcm));
    private readonly Channel<Segment> audio=Buffer(),priority=Buffer();
    private static readonly SemaphoreSlim grammarWorker=new(1);
    private volatile bool controls;
    private long serial,discarded;
    private readonly object abort=new();
    private CancellationTokenSource? recognition;
    private long current;
    private volatile bool working;
    internal void WorkInProgress(bool value)=>working=value;
    internal bool LocalControlReady=>controls;
    private long revision;
    private long lastFrame;
    private long meterCheck;
    private long lastEpoch;
    public bool Muted=>gate.Blocked(Environment.TickCount64);
    public void Sync(long value)=>Interlocked.Exchange(ref revision,value);
    public void Speaking()=>gate.Output(Environment.TickCount64,true);
    public void Finished()=>gate.Finished(Environment.TickCount64);
    public void Media()=>gate.Output(Environment.TickCount64);
    public static bool MicrophoneAllowed(string name)=>!Regex.IsMatch(TextUtil.Key(name),
        @"loopback|stereo mix|mezcla estereo|what u hear|wave out|virtual|output|monitor of|cable |voicemeeter|captura de salida");
    private void Capture(object? sender,WaveInEventArgs e)
    {
        long now=Environment.TickCount64;
        Interlocked.Exchange(ref lastFrame,now);
        long epoch=gate.Epoch;
        bool blocked=gate.Blocked(now)||lastEpoch!=epoch||now-Interlocked.Read(ref meterCheck)>180;
        lastEpoch=epoch;
        Feed(e.Buffer.AsSpan(0,e.BytesRecorded),blocked,epoch,now);
    }
    internal void Feed(ReadOnlySpan<byte> buffer,bool blocked,long epoch,long now)
    {
        if(frames.Push(buffer,blocked||gate.Blocked(now),Interlocked.Read(ref revision)) is {} segment)
        {
            var part=new Segment(segment.Audio,segment.Revision,epoch,now,Interlocked.Increment(ref serial));
            // A short new utterance while working preempts stale transcription even on PCs without SAPI.
            // No second Whisper process or model is started until the first one releases its slot.
            if(working&&part.Pcm.Length<=32000*4)
            {
                lock(abort)
                {
                    if(recognition!=null&&current<part.Order)_=recognition.CancelAsync();
                }
            }
            if(controls&&part.Pcm.Length<=32000*5)
            {
                var copy=part with {Pcm=(byte[])part.Pcm.Clone()};
                if(!priority.Writer.TryWrite(copy))Array.Clear(copy.Pcm);
            }
            if(!audio.Writer.TryWrite(part))Array.Clear(part.Pcm);
        }
    }
    private bool Fresh(Segment part)=>!Muted&&part.Epoch==gate.Epoch&&part.Order>Interlocked.Read(ref discarded)&&
        Environment.TickCount64-part.At<14000;

    internal async Task Controls(Func<string,long,Task> deliver,CancellationToken stop,Func<byte[],string?>? isolated=null)
    {
        if(!await grammarWorker.WaitAsync(0,stop).ConfigureAwait(false))return;
        controls=true;
        try
        {
            using var grammar=isolated==null?new FastControls():null;
            await foreach(var part in priority.Reader.ReadAllAsync(stop).ConfigureAwait(false))
            {
                try
                {
                    if(!Fresh(part)||Environment.TickCount64-part.At>3200)continue;
                    string? phrase=isolated==null?grammar!.Read(part.Pcm):isolated(part.Pcm);
                    if(phrase==null||!FastControls.Permitted(phrase)||stop.IsCancellationRequested||!Fresh(part)||Environment.TickCount64-part.At>3200)continue;
                    Interlocked.Exchange(ref discarded,part.Order);
                    lock(abort)
                    {
                        if(current<=part.Order&&recognition!=null)_=recognition.CancelAsync();
                    }
                    await deliver(phrase,part.Revision).ConfigureAwait(false);
                }
                finally{Array.Clear(part.Pcm);}
            }
        }
        catch(Exception) when(isolated==null){ /* Local grammar is optional. Whisper keeps handling controls. */ }
        finally
        {
            controls=false;
            grammarWorker.Release();
        }
    }

    internal async Task Decode(Func<byte[],CancellationToken,Task<string>> transcribe,Func<string,long,Task> deliver,CancellationToken stop)
    {
        await foreach(var part in audio.Reader.ReadAllAsync(stop).ConfigureAwait(false))
        {
            if(stop.IsCancellationRequested||!Fresh(part)){Array.Clear(part.Pcm);continue;}
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(TimeSpan.FromSeconds(12));
            using var data=new MemoryStream();
            using(var wav=new WaveFileWriter(data,new WaveFormat(16000,16,1)))wav.Write(part.Pcm,0,part.Pcm.Length);
            Array.Clear(part.Pcm);
            byte[] bytes=data.ToArray();
            try
            {
                lock(abort){current=part.Order;recognition=limit;}
                if(!Fresh(part))continue;
                string text=await transcribe(bytes,limit.Token).ConfigureAwait(false);
                if(!limit.IsCancellationRequested&&Fresh(part)&&!string.IsNullOrWhiteSpace(text))await deliver(text,part.Revision).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(!stop.IsCancellationRequested){ }
            catch(Exception) when(limit.IsCancellationRequested&&!stop.IsCancellationRequested){ }
            finally{lock(abort){recognition=null;}Array.Clear(bytes);}
        }
    }
    public async Task Run(string preferred,int threads,Func<string,long,Task> receive,CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var devices=new MMDeviceEnumerator();
        var inputs=Microphone.Devices().ToList();
        int index=preferred==""?0:inputs.IndexOf(preferred);
        if(index<0||index>=inputs.Count||!MicrophoneAllowed(inputs[index]))
            throw new InvalidOperationException("Para manos libres selecciona un micrófono físico disponible.");
        var outputs=new List<MMDevice>();
        using var source=new WaveInEvent{DeviceNumber=index,WaveFormat=new(16000,16,1),BufferMilliseconds=40,NumberOfBuffers=4};
        var ended=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        source.DataAvailable+=Capture;
        source.RecordingStopped+=(_,_)=>ended.TrySetResult(true);
        var options=new Preferences{Language="es",Precise=false,Threads=Math.Clamp(threads,1,2)};
        var decode=Decode((data,token)=>VoiceModel.RecognizeAsync(data,options,token),receive,scope.Token);
        var priorityTask=Task.Run(()=>Controls(receive,scope.Token),scope.Token);
        long refresh=0;
        lastFrame=Environment.TickCount64;
        try
        {
            stop.ThrowIfCancellationRequested();
            source.StartRecording();
            while(!stop.IsCancellationRequested)
            {
                long now=Environment.TickCount64;
                if(now>=refresh)
                {
                    foreach(var device in outputs)device.Dispose();
                    outputs.Clear();
                    foreach(var device in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))outputs.Add(device);
                    refresh=now+2000;
                }
                if(outputs.Any(x=>x.AudioMeterInformation.MasterPeakValue>.0005f))Media();
                Interlocked.Exchange(ref meterCheck,now);
                if(ended.Task.IsCompleted||now-Interlocked.Read(ref lastFrame)>5000)
                    throw new InvalidOperationException("El micrófono dejó de entregar audio.");
                if(decode.IsCompleted){await decode.ConfigureAwait(false);break;}
                await Task.Delay(30,stop).ConfigureAwait(false);
            }
        }
        finally
        {
            source.DataAvailable-=Capture;
            scope.Cancel();
            try{source.StopRecording();}catch(NAudio.MmException){ }
            foreach(var device in outputs)device.Dispose();
            audio.Writer.TryComplete();
            priority.Writer.TryComplete();
            try{await priorityTask.WaitAsync(TimeSpan.FromMilliseconds(350)).ConfigureAwait(false);}
            catch(Exception error) when(error is OperationCanceledException or TimeoutException){ }
            try{await decode.ConfigureAwait(false);}catch(OperationCanceledException){ }
            frames.Reset();
        }
    }
}
