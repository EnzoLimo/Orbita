using Synth=Windows.Media.SpeechSynthesis.SpeechSynthesizer;
using Windows.Storage.Streams;

namespace Orbita;

// Render speech offline, with no player or output device attached.
internal static class SpokenAudio
{
    private static readonly SemaphoreSlim rendering=new(1);
    internal static async Task<byte[]> Render(string text,string language,string voice,CancellationToken token)
    {
        await rendering.WaitAsync(token).ConfigureAwait(false);
        try
        {
            try{return await Modern(text,language,voice,token).ConfigureAwait(false);}
            catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                token.ThrowIfCancellationRequested();
                return await Task.Run(()=>DesktopVoice(text,language,voice,token),token).ConfigureAwait(false);
            }
        }
        finally{rendering.Release();}
    }
    private static byte[] DesktopVoice(string text,string language,string preferred,CancellationToken token)
    {
        static dynamic Create(string id)=>Activator.CreateInstance(Type.GetTypeFromProgID(id,true)!)!;
        dynamic speaker=Create("SAPI.SpVoice");
        dynamic stream=Create("SAPI.SpMemoryStream");
        try
        {
            dynamic format=Create("SAPI.SpAudioFormat");
            format.Type=22;
            stream.Format=format;
            speaker.AudioOutputStream=stream;
            dynamic tokens=speaker.GetVoices("","");
            int selected=-1;
            for(int i=0;i<tokens.Count;i++)
            {
                dynamic candidate=tokens.Item(i);
                string lang=candidate.GetAttribute("Language");
                string description=candidate.GetDescription();
                if(preferred!=""&&description==preferred){selected=i;break;}
                if(int.TryParse(lang.Split(';')[0],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int lcid)
                    &&(lcid&1023)==(language=="en"?9:10))selected=i;
            }
            if(selected<0)throw new InvalidOperationException("Sin voz instalada.");
            speaker.Voice=tokens.Item(selected);
            token.ThrowIfCancellationRequested();
            if(!ReferenceEquals(stream,speaker.AudioOutputStream))throw new InvalidOperationException("No se pudo aislar el flujo de voz.");
            speaker.Speak(text,16);
            var rate=(int)stream.Format.GetWaveFormatEx().SamplesPerSec;
            var pcm=(byte[])stream.GetData();
            if(rate is <8000 or >48000||pcm.Length is 0 or >12000000)throw new InvalidDataException("Voz sin datos utilizables.");
            using var wave=new MemoryStream();
            using(var writer=new NAudio.Wave.WaveFileWriter(wave,new NAudio.Wave.WaveFormat(rate,16,1)))writer.Write(pcm,0,pcm.Length);
            return wave.ToArray();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(speaker);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(stream);
        }
    }
    private static async Task<byte[]> Modern(string text,string language,string voice,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var synth=new Synth();
        var chosen=Synth.AllVoices.FirstOrDefault(v=>v.DisplayName==voice||v.Id==voice)??
                   Synth.AllVoices.FirstOrDefault(v=>v.Language.StartsWith(language+"-",StringComparison.OrdinalIgnoreCase));
        if(chosen==null)throw new InvalidOperationException("No se encontró una voz instalada para "+language+".");
        synth.Voice=chosen;
        using var stream=await synth.SynthesizeTextToStreamAsync(text).AsTask(token).ConfigureAwait(false);
        if(stream.Size is 0 or >12000000)throw new InvalidDataException("Tamaño de síntesis fuera de rango.");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        uint size=checked((uint)stream.Size);
        if(await reader.LoadAsync(size).AsTask(token).ConfigureAwait(false)!=size)throw new InvalidDataException("Síntesis incompleta.");
        var result=new byte[size];reader.ReadBytes(result);return result;
    }
}
