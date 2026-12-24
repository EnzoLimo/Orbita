using System.Security.Cryptography;

namespace Orbita;

internal enum VoiceIntent { None, Chat, Say, Command, Dictate, Cancel, Off, Status, Confirm, PauseJobs, ResumeJobs, DropJobs, EnableAuto, DisableAuto }
internal readonly record struct VoiceDecision(VoiceIntent Intent,string Text="");

// Only final, fresh utterances reach this state machine. No audio or transcript is persisted here.
internal sealed class VoiceDialog
{
    private static readonly string[] Words=["luna","azul","verde","nube","sol","rojo","plata","pino","cobre","mar","gato","mesa","campo","torre","rosa","libro","puerta","casa","viaje","reloj","barco","tren","radio","perla","cielo","playa","fuego","bosque","llave","monte","rio","roca"];
    private readonly Func<long> now;
    private readonly VoiceActions actions=new();
    public void DiscardAction()
    {
        actions.Reset();
        Revision++;
    }
    private string challenge="";
    private long expires,actionExpiry;
    internal bool ExpireAction()
    {
        if(!actions.Active||now()<actionExpiry)return false;
        DiscardAction();
        return true;
    }
    private Proposal? pending;
    private bool dictation;
    private bool paused;
    public bool On {get;private set;}
    public bool Paused=>paused;
    public string Challenge=>On&&!paused&&now()<expires?challenge:"";
    public long Revision {get;private set;}
    public string Label=>!On?"Micrófono apagado":paused?"Pausa · oye controles":pending!=null?
        CanSpeak(pending)?"Escucha · revisión":"Escucha · solo control":actions.Active?"Escucha · "+actions.Label:dictation?"Escucha · dictado":"Escucha · órdenes";
    public VoiceDialog(Func<long>? clock=null)=>now=clock??(()=>Environment.TickCount64);
    public void Start(){ actions.Reset();On=true;paused=dictation=false;SetReview(null); }
    public void Stop(){actions.Reset();On=paused=dictation=false;SetReview(null);}
    public void SetReview(Proposal? proposal)
    {
        pending=proposal;
        challenge="";
        expires=0;
        Revision++;
    }
    public static bool CanSpeak(Proposal p)=>p.VoiceAllowed && p.Preview==null && p.Content.Length is >0 and <=420 &&
        p.Destination.Length<=110 && p.Title.Length<=100 &&
        !Regex.IsMatch(TextUtil.Key(p.Title+" "+p.Destination+" "+p.Content),
            @"\b(contrasena|password|clave|token|credencial\w*|api.key|secreto|tarjeta|pin|cuenta bancaria|pagar|compra\w*|borra(?!dor(?:es)?\b)\w*|elimin\w*|public\w*|enviar|envi[aá]|autoriz\w*|permiso\w*|sesion privada|https?|www)\b|(?:\d[ -]?){12,}|[\w.-]+@[\w.-]+|[\w-]{35,}");
    private static VoiceDecision Say(string text)=>new(VoiceIntent.Say,text);
    internal VoiceDecision Live(string phrase,long turn,bool busy)
    {
        string text=phrase.Trim();
        if(!On||turn!=Revision||text.Length is 0 or >1200)return default;
        var wake=Regex.Match(text,@"(?i)^[¡¿]?(?:[bv]?o|ó|bó)r[bv]ita\b[,:.!? ]*");
        if(wake.Success)text="Órbita "+text[wake.Length..];
        var heard=Hear(text,turn,busy);
        if(heard.Intent!=VoiceIntent.None||busy||paused||pending!=null||turn!=Revision||dictation||actions.Active)return heard;
        if(wake.Success)
        {
            string order=text[7..].Trim();
            if(order.Length==0)return Say("Te escucho.");
            if(Regex.IsMatch(TextUtil.Key(order),@"^(confirm|revisar|aceptar|si$|no$)"))return default;
            return new(VoiceIntent.Command,order);
        }
        if(!text.Any(char.IsLetter)||text.StartsWith('[')||text.StartsWith('('))return default;
        return new(VoiceIntent.Chat,text);
    }
    public VoiceDecision Hear(string phrase,long revision,bool busy=false)
    {
        if(!On||string.IsNullOrWhiteSpace(phrase)||phrase.Length>1600)return default;
        string raw=Regex.Replace(phrase.Trim(),@"\s+"," ");
        string key=TextUtil.Key(raw).TrimEnd('.','!','?',' ').TrimStart('¡','¿');
        if(key is "parada de emergencia" or "alto total" or "apaga orbita")return new(VoiceIntent.Off);
        if(key is "detener" or "detente" or "cancelar" or "stop")return new(VoiceIntent.Cancel);
        var start=Regex.Match(raw,@"(?i)^[¡¿]?[\u00f3o]r[bv]ita[,:. ]+");
        if(!start.Success)return default;
        string body=raw[start.Length..].Trim();
        if(!dictation)body=Regex.Replace(body,@"(?i)^(acci[oó]n|cat[aá]logo|campo|quitar campo)[,:.]+\s*","$1 ");
        key=TextUtil.Key(body).TrimEnd('.','!','?',' ');
        if(key is "parada de emergencia" or "alto total" or "apaga orbita" or "deja de escuchar" or "apagar microfono" or "apaga el microfono" or "desactivar manos libres" or "para de escuchar")
            return new(VoiceIntent.Off);
        if(key is "detente" or "detener" or "cancelar" or "cancela" or "alto" or "cancelar trabajo" or "para")
            return new(VoiceIntent.Cancel);
        if(busy&&key is ("cancelar cola" or "cancela la cola" or "detener cola" or "detener la cola"))
            return new(VoiceIntent.Cancel);
        if(revision!=Revision)return default;
        if(key is "desactivar automatico" or "desactiva automatico" or "quitar modo automatico" or "modo manual")
            return new(VoiceIntent.DisableAuto);
        if(key is "estado" or "lee el estado" or "estado de la cola")return new(VoiceIntent.Status);
        if(key is "reanudar" or "reanuda" or "continua escuchando")
        {
            paused=false;
            SetReview(pending);
            return Say("Escucha reanudada.");
        }
        if(key is "pausa" or "pausar" or "pausa la escucha")
        {
            paused=true;
            actions.Reset();
            SetReview(pending);
            return Say("Pausa. Solo oigo reanudar, estado o detener.");
        }
        if(paused)return default;
        if(key is "pausar cola" or "pausa la cola" or "pausar trabajo")return new(VoiceIntent.PauseJobs);
        if(key is "ayuda" or "ayuda de voz")return Say("Di Órbita y luego orden o dicta, seguido del texto. Para elegir una acción, di Órbita catálogo. Para aprobar, pide revisar y confirma con las tres palabras. Di activar automático para tareas y documentos, modo manual para revocar, detener, estado, pausa, reanudar o apagar micrófono.");
        if(pending!=null)
        {
            if(key is "revisa" or "revisar" or "lee la propuesta" or "repite")
            {
                if(!CanSpeak(pending))return Say("Revisión privada. Confirma en el panel o di cancelar.");
                string old=challenge;
                do
                {
                    challenge=string.Join(" ",Enumerable.Range(0,3).Select(_=>Words[RandomNumberGenerator.GetInt32(Words.Length)]));
                }while(old==challenge);
                expires=now()+75000;
                Revision++;
                return Say($"{pending.Title}. {pending.Destination}. {pending.Content}. Di Órbita confirmar y estas tres palabras. {challenge}.");
            }
            if(key.StartsWith("confirm",StringComparison.Ordinal))
            {
                bool match=CanSpeak(pending)&&challenge!=""&&now()<expires&&
                    Regex.Replace(key,@"[,:. ]+"," ")=="confirmar "+challenge;
                SetReview(pending);
                return match?new(VoiceIntent.Confirm):Say("No confirmado. Di Órbita revisar.");
            }
            return default;
        }
        if(busy)return default;
        if(!dictation&&key is ("activar automatico" or "activa automatico" or "activar modo automatico"))
            return new(VoiceIntent.EnableAuto);
        if(ExpireAction()&&key is "ejecutar accion" or "preparar accion")return Say("Acción caducada. Selecciónala de nuevo.");
        if(!dictation&&actions.Hear(key,body) is {} choice)
        {
            actionExpiry=now()+180000;
            Revision++;
            return choice;
        }
        if(key is "reanudar cola" or "reanuda la cola" or "continuar trabajo")return new(VoiceIntent.ResumeJobs);
        if(key is "cancelar cola" or "cancela la cola")return new(VoiceIntent.DropJobs);
        if(key is "dictado" or "modo dictado" or "iniciar dictado" or "modo ordenes" or "ordenes" or "terminar dictado")
        {
            actions.Reset();
            dictation=key is "dictado" or "modo dictado" or "iniciar dictado";
            Revision++;
            return Say(dictation?"Dictado. Di Órbita y el texto.":"Modo órdenes.");
        }
        if(key.StartsWith("confirm")||key is "si" or "no" or "revisa" or "revisar" or "aceptar")return default;
        var prefix=Regex.Match(body,@"(?i)^(dicta(?:do)?|orden|ordena|comando|ejecuta)[,:. ]+");
        if(!prefix.Success&&!dictation)return default;
        string text=body[prefix.Length..].Trim();
        if(!text.Any(char.IsLetterOrDigit)||text.Length>1200)return default;
        DiscardAction();
        return new((prefix.Success?prefix.Groups[1].Value.StartsWith("dict",StringComparison.OrdinalIgnoreCase):dictation)?
            VoiceIntent.Dictate:VoiceIntent.Command,text);
    }
}

// Discard a whole utterance on playback, silence, excessive length or a change of review.
internal sealed class VoiceFrames(int silenceBytes=14400)
{
    private readonly byte[] pcm=new byte[32000*16];
    private const int Lead=32000/4;
    private int count,voiced,quiet;
    private double background=.0025;
    internal bool Started=>voiced>=3200;
    private bool clipped;
    private long revision;
    public void Reset()
    {
        Array.Clear(pcm,0,count);
        count=voiced=quiet=0;
        clipped=false;
    }
    internal (byte[] Audio,long Revision)? Push(ReadOnlySpan<byte> data,bool blocked,long turn)
    {
        if(blocked||revision!=turn){Reset();revision=turn;}
        if(blocked||data.Length==0||data.Length>Lead||(data.Length&1)==1)return null;
        double power=0,sum=0;
        for(int i=0;i<data.Length;i+=2)
        {
            double sample=BitConverter.ToInt16(data[i..])/32768d;
            sum+=sample;power+=sample*sample;
        }
        double mean=sum*2/data.Length;
        double level=Math.Sqrt(Math.Max(0,power*2/data.Length-mean*mean));
        // Follow room noise only between phrases. Keep quiet syllables once speech has begun.
        double threshold=Math.Clamp(background*(Started?1.75:2.6),Started?.0035:.005,.035);
        bool sound=level>threshold;
        if(!sound&&voiced==0)background+=(level-background)*.075;
        if(sound){voiced=Math.Min(pcm.Length,voiced+data.Length);quiet=0;}
        else quiet=Math.Min(pcm.Length,quiet+data.Length);
        if(count+data.Length>pcm.Length)clipped=true;
        if(!clipped){data.CopyTo(pcm.AsSpan(count));count+=data.Length;}
        if(voiced==0&&count>Lead)
        {
            pcm.AsSpan(count-Lead,Lead).CopyTo(pcm);
            count=Lead;
        }
        if(quiet<silenceBytes||voiced==0)return null;
        var output=voiced>=6400&&!clipped?pcm[..count]:null;
        Reset();
        return output==null?null:(output,turn);
    }
}
