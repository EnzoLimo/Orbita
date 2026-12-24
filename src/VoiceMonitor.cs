using NAudio.Wave;

namespace Orbita;

// Compare the last 400 ms of the actual playback stream with the microphone.
// Only matching frames are suppressed, so the mic stays open for interruptions.
internal sealed class VoiceMonitor(IWaveProvider source,LiveLink link):IWaveProvider
{
    private readonly float[] history=new float[1600];
    private int cursor;
    private long lastSound;
    private double phase;
    private float sum;
    private int samples;
    public WaveFormat WaveFormat=>source.WaveFormat;

    public int Read(byte[] data,int offset,int count)
    {
        int bytes=source.Read(data,offset,count);
        var pcm=data.AsSpan(offset,bytes);
        float level=Energy(pcm);
        Volatile.Write(ref link.Playback,level);
        lock(history)
        {
            if(level>.006f)lastSound=Environment.TickCount64;
            for(int i=0;i+1<bytes;i+=2)
            {
                sum+=BitConverter.ToInt16(pcm[i..])/32768f;
                samples++;
                phase+=4000;
                if(phase<WaveFormat.SampleRate)continue;
                phase-=WaveFormat.SampleRate;
                history[cursor]=sum/samples;
                cursor=(cursor+1)%history.Length;
                sum=0;samples=0;
            }
        }
        return bytes;
    }
    internal static float Energy(ReadOnlySpan<byte> pcm)
    {
        double total=0;
        for(int i=0;i+1<pcm.Length;i+=2)
        {
            float s=BitConverter.ToInt16(pcm[i..])/32768f;
            total+=s*s;
        }
        return pcm.Length<2?0:(float)Math.Sqrt(total*2/pcm.Length);
    }
    internal bool Match(ReadOnlySpan<byte> input)
    {
        if(input.Length<320||Environment.TickCount64-Volatile.Read(ref lastSound)>360)return false;
        Span<float> values=stackalloc float[Math.Min(input.Length/8,80)];
        double power=0;
        for(int i=0;i<values.Length;i++)
        {
            float value=0;
            for(int j=0;j<8;j+=2)value+=BitConverter.ToInt16(input[(i*8+j)..])/131072f;
            values[i]=value;
            power+=value*value;
        }
        if(power<1e-5)return false;
        Span<float> sample=stackalloc float[1600];
        lock(history)
        {
            history.AsSpan(cursor).CopyTo(sample);
            history.AsSpan(0,cursor).CopyTo(sample[(history.Length-cursor)..]);
        }
        double refPower=0;
        for(int i=0;i<values.Length-1;i++)refPower+=sample[i]*sample[i];
        for(int i=0;i<=sample.Length-values.Length;i++)
        {
            var end=sample[i+values.Length-1];
            refPower+=end*end;
            if(refPower>1e-5)
            {
                double dot=0;
                for(int j=0;j<values.Length;j++)dot+=values[j]*sample[i+j];
                if(dot*dot>power*refPower*.36)return true;
            }
            refPower-=sample[i]*sample[i];
        }
        return false;
    }
}
