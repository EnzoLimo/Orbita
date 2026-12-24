using System.Speech.Synthesis;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Orbita;

internal record Clip(byte[] Bytes, double Seconds, bool Audible);

internal sealed class Microphone : IDisposable
{
    public const int MaxMinutes = 20;
    private static readonly WaveFormat Format = new(16000, 16, 1);
    private readonly object gate = new();
    private readonly MemoryStream samples = new();
    private WaveInEvent? source;
    private TaskCompletionSource<bool> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long lastVoice;
    private int voiced;
    private float peak;
    public float Level => Volatile.Read(ref peak);
    public double Duration { get { lock (gate) return samples.Length / 32000d; } }
    public bool EndOfSentence { get { lock(gate) return voiced >= 3 && samples.Length - lastVoice > 41600; } }
    public static IReadOnlyList<string> Devices()
    {
        var names = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            var name = WaveInEvent.GetCapabilities(i).ProductName;
            string label = name;
            int duplicate = 1;
            while (names.Contains(label)) label = $"{name} ({++duplicate})";
            names.Add(label);
        }
        return names;
    }
    public void Begin(string preferred)
    {
        if (source != null) throw new InvalidOperationException("El micrófono ya está en uso.");
        var list = Devices().ToList();
        if (list.Count == 0) throw new InvalidOperationException("Windows no encontró un micrófono.");
        int index = list.IndexOf(preferred);
        if (preferred.Length > 0 && index < 0)
            throw new InvalidOperationException("El micrófono elegido se desconectó. Elige otro en Ajustes.");
        stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            samples.SetLength(0);
            samples.Position = 0;
            voiced = 0;
            lastVoice = 0;
            peak = 0;
        }
        source = new WaveInEvent { DeviceNumber = index, WaveFormat = Format, BufferMilliseconds = 60, NumberOfBuffers = 4 };
        source.DataAvailable += Read;
        source.RecordingStopped += Stopped;
        try { source.StartRecording(); }
        catch { Close(); throw; }
    }
    private void Read(object? sender, WaveInEventArgs e)
    {
        lock (gate)
        {
            if (source != sender || samples.Length >= MaxMinutes * 60 * 32000L) return;
            samples.Write(e.Buffer, 0, e.BytesRecorded);
            double square = 0;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                float s = BitConverter.ToInt16(e.Buffer, i) / 32768f;
                square += s * s;
            }
            var rms = (float)Math.Sqrt(square / Math.Max(1, e.BytesRecorded / 2));
            Volatile.Write(ref peak, Math.Min(1, rms * 12));
            if (rms > 0.008) { voiced++; lastVoice = samples.Length; }
        }
    }
    private void Stopped(object? sender, StoppedEventArgs e)
    {
        if (sender != source) return;
        if (e.Exception != null) stopped.TrySetException(e.Exception);
        else stopped.TrySetResult(true);
    }
    public bool Ended => stopped.Task.IsCompleted;
    public Clip Snapshot(int lastSeconds = 0)
    {
        lock (gate)
        {
            int bytes = (int)samples.Length;
            int first = lastSeconds > 0 ? Math.Max(0, bytes - lastSeconds * 32000) : 0;
            using var wave = new MemoryStream();
            using (var writer = new WaveFileWriter(wave, Format))
                writer.Write(samples.GetBuffer(), first, bytes - first);
            return new(wave.ToArray(), (bytes - first) / 32000.0, voiced >= 2);
        }
    }
    public async Task<Clip> EndAsync()
    {
        if (source == null) throw new InvalidOperationException("Ya terminó la captura.");
        try
        {
            if (!Ended) source.StopRecording();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(4));
            return Snapshot();
        }
        finally { Close(); }
    }
    public void Close()
    {
        var recorder = source;
        source = null;
        if (recorder != null)
        {
            recorder.DataAvailable -= Read;
            recorder.RecordingStopped -= Stopped;
            recorder.Dispose();
        }
        lock(gate) { samples.SetLength(0); peak = 0; }
    }
    public void Dispose() { Close(); samples.Dispose(); }
}

internal sealed class Speaker : IDisposable
{
    private readonly SemaphoreSlim serial=new(1);
    private CancellationTokenSource? current;
    private readonly Func<string,Preferences,CancellationToken,Task> play;
    private readonly TimeSpan startLimit;
    private int generation;
    internal Speaker(Func<string,Preferences,CancellationToken,Task>? transport=null,TimeSpan? timeout=null)
    {
        play=transport??Play;
        startLimit=timeout??TimeSpan.FromSeconds(3);
    }
    public static string[] Voices()=>LocalConversation.Voices();
    public static void Choose(SpeechSynthesizer voice,Preferences prefs){}
    private static async Task Play(string text,Preferences prefs,CancellationToken token)
    {
        var settings=LiveSettings.Read()??LiveSettings.Default;
        var choice=VoiceChoice.For(settings.Voice);
        string spoken=LocalConversation.SpokenText(choice,text);
        if(spoken.Length>0)await NeuralVoice.Render(choice.Id,spoken,true,token,speed:settings.Speed);
    }
    public async Task SayAsync(string text,Preferences prefs)
    {
        Stop();
        var copy=new Preferences{Voice=prefs.Voice,Language=prefs.Language};
        using var lifetime=new CancellationTokenSource();
        current=lifetime;
        int turn=++generation;
        var token=lifetime.Token;
        try
        {
            if(!await serial.WaitAsync(startLimit,token))throw new TimeoutException("La voz anterior aún se está deteniendo.");
            var playing=Task.Run(async()=>{
                try{await play(text.Limit(2500),copy,token).ConfigureAwait(false);}
                finally{serial.Release();}
            });
            _=playing.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted,TaskScheduler.Default);
            try{await playing.WaitAsync(TimeSpan.FromSeconds(Math.Clamp(text.Length/7+8,12,300)),token);}
            catch(TimeoutException){_=lifetime.CancelAsync();throw;}
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested){ }
        finally{if(turn==generation)current=null;}
    }
    public bool Speaking=>current!=null||serial.CurrentCount==0;
    public async Task FinishAsync(CancellationToken token)
    {
        var timer=Stopwatch.StartNew();
        do
        {
            await Task.Delay(120,token);
            if(timer.Elapsed.TotalSeconds>305)throw new TimeoutException("La síntesis no respondió.");
        }while(Speaking);
        await Task.Delay(240,token);
    }
    public void Stop()
    {
        var old=current;
        if(old!=null)try{_=old.CancelAsync();}catch(ObjectDisposedException){}
    }
    public void Dispose()=>Stop();
}

internal static class MediaControl
{
    public static int Volume(int? target = null, bool? muted = null)
    {
        using var devices = new MMDeviceEnumerator();
        using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var control = device.AudioEndpointVolume;
        if (target.HasValue) control.MasterVolumeLevelScalar = Math.Clamp(target.Value, 0, 100) / 100f;
        if (muted.HasValue) control.Mute = muted.Value;
        return (int)Math.Round(control.MasterVolumeLevelScalar * 100);
    }
}
