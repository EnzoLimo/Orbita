using NAudio.Wave;
namespace Orbita;

internal static class NeuralVoice
{
    private static readonly SemaphoreSlim gate=new(1,1);
    private static Process? worker;
    private static string current="";
    internal static void Release()
    {
        if(!gate.Wait(0))return;
        try{Engines.Stop(worker);worker?.Dispose();worker=null;current="";}
        finally{gate.Release();}
    }
    private static string Folder=>Path.Combine(Engines.Root,"voz");
    internal static string Python=>Path.Combine(Folder,File.Exists(Path.Combine(Folder,"runtime","python.exe"))?"runtime":"Scripts","python.exe");
    internal static bool Available(VoiceChoice choice)=>File.Exists(Python)&&File.Exists(Path.Combine(Folder,"hablar.py"))&&
        File.Exists(Path.Combine(Folder,choice.Id+".onnx"))&&File.Exists(Path.Combine(Folder,choice.Id+".onnx.json"));

    // Previews and live turns share one worker. Never mix their audio frames.
    internal static async Task<int> Render(string model,string text,bool play,CancellationToken ct,Action<byte[],int>? emit=null,int speed=100)
    {
        if(!VoiceChoice.All.Any(v=>v.Id==model))throw new ArgumentException(nameof(model));
        await gate.WaitAsync(ct);
        try{return await Synthesize(model,text,play,ct,emit,Math.Clamp(speed,85,115));}
        finally{gate.Release();}
    }
    private static async Task<int> Synthesize(string model,string text,bool play,CancellationToken ct,Action<byte[],int>? emit,int speed)
    {
        if(worker==null||worker.HasExited||current!=model)
        {
            Engines.Stop(worker);
            worker?.Dispose();
            var psi=Engines.Info(Python,"-I","-B","-u",Path.Combine(Folder,"hablar.py"),model);
            psi.RedirectStandardInput=true;
            psi.StandardInputEncoding=new UTF8Encoding(false);
            worker=Engines.Start(psi);
            worker.BeginErrorReadLine();
            current=model;
        }
        var process=worker;
        using var stop=ct.Register(()=>Engines.Stop(process));
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{text,speed}));
            var stream=process.StandardOutput.BaseStream;
            byte[] header=new byte[8];
            int total=0;
            using var device=play?new WaveOutEvent{DesiredLatency=120}:null;
            BufferedWaveProvider? audio=null;
            while(true)
            {
                await stream.ReadExactlyAsync(header,ct);
                int size=BitConverter.ToInt32(header),rate=BitConverter.ToInt32(header,4);
                if(size==0)break;
                if(size<0||size>16777216||rate is <8000 or >48000)throw new InvalidDataException();
                byte[] data=new byte[size];
                await stream.ReadExactlyAsync(data,ct);
                total+=size;
                emit?.Invoke(data,rate);
                if(device==null)continue;
                if(audio==null)
                {
                    audio=new BufferedWaveProvider(new WaveFormat(rate,16,1)){BufferDuration=TimeSpan.FromSeconds(8)};
                    device.Init(audio);
                    device.Play();
                }
                for(int i=0;i<size;i+=8192)
                {
                    while(audio.BufferedBytes>audio.BufferLength-8192)await Task.Delay(40,ct);
                    audio.AddSamples(data,i,Math.Min(size-i,8192));
                }
            }
            if(total==0)throw new InvalidDataException();
            if(audio!=null)
            {
                while(audio.BufferedBytes>0)await Task.Delay(40,ct);
                await Task.Delay(150,ct);
            }
            return total;
        }
        catch{Engines.Stop(process);ct.ThrowIfCancellationRequested();throw;}
    }
}
