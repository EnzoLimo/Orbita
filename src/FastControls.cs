using System.Speech.AudioFormat;
using System.Speech.Recognition;

namespace Orbita;

// A closed grammar on the same in-memory frames. It cannot approve or start work.
internal sealed class FastControls:IDisposable
{
    private static readonly string[] phrases=["parada de emergencia","alto total","detener","cancelar","órbita detener",
        "órbita cancelar","órbita pausa","órbita pausar cola","órbita apagar micrófono"];
    private readonly SpeechRecognitionEngine engine;
    private readonly string[] vocabulary;
    internal float Confidence {get;private set;}
    internal FastControls(string[]? vocabulary=null)
    {
        this.vocabulary=vocabulary??phrases;
        var local=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(s=>s.Culture.TwoLetterISOLanguageName=="es")
            ??throw new InvalidOperationException("Sin gramática local en español.");
        engine=new SpeechRecognitionEngine(local);
        try
        {
            var grammar=new GrammarBuilder{Culture=local.Culture};
            grammar.Append(new Choices(this.vocabulary));
            engine.LoadGrammar(new Grammar(grammar));
            engine.BabbleTimeout=TimeSpan.FromSeconds(2);
            engine.EndSilenceTimeout=TimeSpan.FromMilliseconds(200);
            engine.EndSilenceTimeoutAmbiguous=TimeSpan.FromMilliseconds(300);
        }
        catch{engine.Dispose();throw;}
    }
    internal static bool Permitted(string phrase)=>phrases.Contains(phrase,StringComparer.OrdinalIgnoreCase);
    internal bool Simulate(string phrase)
    {
        engine.SetInputToNull();
        var result=engine.EmulateRecognize(phrase);
        return result!=null&&Permitted(result.Text);
    }
    internal string? Read(byte[] pcm)
    {
        bool conversation=vocabulary!=phrases;
        if(conversation&&vocabulary.Length==1&&pcm.Length>32000*1.55)return null;
        if(conversation)
        {
            // Supply the recognizer with silence in memory instead of waiting on the microphone.
            var framed=new byte[pcm.Length+16000];
            pcm.CopyTo(framed,6400);
            pcm=framed;
        }
        using var input=new MemoryStream(pcm,false);
        engine.SetInputToAudioStream(input,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
        try
        {
            var result=engine.Recognize(TimeSpan.FromSeconds(1));
            Confidence=result?.Confidence??0;
            if(conversation&&vocabulary.Length==1&&vocabulary[0]=="órbita")
                return result?.Text=="órbita"&&result.Confidence>=.25?"órbita":null;
            if(conversation)
                return result!=null&&result.Confidence>=.46&&vocabulary.Contains(result.Text,StringComparer.OrdinalIgnoreCase)?result.Text:null;
            return result!=null&&result.Confidence>=.90&&result.Words.All(w=>w.Confidence>=.75)&&vocabulary.Contains(result.Text,StringComparer.OrdinalIgnoreCase)?result.Text:null;
        }
        finally{engine.SetInputToNull();}
    }
    public void Dispose()=>engine.Dispose();
}
