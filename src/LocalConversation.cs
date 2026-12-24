using System.Threading.Channels;
using NAudio.Wave;

namespace Orbita;

internal static class LocalConversation
{
    internal const int SilenceMs=460;
    internal const string Standby="Di «Órbita»";
    internal static bool IsDesktopRequest(string text)
    {
        try
        {
            return Planning.Direct(text,Mode.Agent) is {Count:>0} steps&&
                steps.All(s=>s.Action is not ("responder" or "borrador" or "leer"));
        }
        catch(InvalidOperationException){return false;}
    }
    internal static string WithoutName(string text)=>Regex.Replace(text.Trim(),@"(?i)^[¡¿\s]*h?[oó]r[bv]ita\b[.,:!?\s]*","").Trim();
    internal static int NamePause(byte[] audio)
    {
        // Find a short breath between the name and the question, including microphone pre-roll.
        int run=0,longest=0,split=0;
        for(int i=320*64;i+320<=Math.Min(audio.Length-9600,320*143);i+=320)
        {
            long power=0;
            for(int j=i;j<i+320;j+=2){int s=BitConverter.ToInt16(audio,j);power+=s*s;}
            run=power<160*295*295?run+320:0;
            if(run>longest){longest=run;split=i+320-run/2;}
            // A longer silence later may be the end of a short question.
            if(run==0&&longest>=1920)break;
        }
        return longest>=1920?split:0;
    }
    internal static async Task<string?> WakeTurn(byte[] audio,SpeechInput input,CancellationToken token)
    {
        // Only inspect the beginning locally until the name is actually heard.
        bool isolatedName=false;
        int split=0;
        if(audio.Length>49600)
        {
            split=NamePause(audio);
            var prefix=await input.Read(audio[..(split>0?split:43200)],token);
            isolatedName=split>0&&input.HeardName&&prefix.Length>0&&WithoutName(prefix)=="";
            if(!input.HeardName&&split>0)await input.Read(audio[..43200],token);
            if(!input.HeardName)return null;
        }
        var heard=await input.Read(audio,token);
        var rest=WithoutName(heard);
        if(rest!=heard.Trim())return rest;
        // A full sentence can pluralize the name, even when its isolated prefix was exact.
        if(isolatedName&&Regex.IsMatch(heard,@"(?i)^[oó]r[bv]itas\b"))
            return ConfirmTail(heard,await input.Read(audio[split..],token));
        return input.HeardName||isolatedName?"":null;
    }
    internal static string ConfirmTail(string full,string tail)
    {
        var expected=Regex.Replace(full,@"(?i)^[oó]r[bv]itas[,.:!\s]+","");
        string Key(string s)=>TextUtil.Key(s).Trim('¿','?','!','¡','.',',',' ');
        return tail.Length>1&&Key(expected)==Key(tail)?tail:"";
    }
    internal static string[] Voices()=>VoiceChoice.All.Where(NeuralVoice.Available).Select(v=>v.Name).ToArray();

    internal static string SpokenText(VoiceChoice choice,string text)
    {
        text=Regex.Replace(text,@"\[(.*?)\]\(https?://[^)]+\)","$1");
        text=Regex.Replace(text,@"[*#\x60]+|https?://\S+"," ").Trim();
        text=Regex.Replace(text,@"[ \t]{2,}"," ");
        if(choice.Language=="es")
        {
            text=Regex.Replace(text,@"(?i)\bBrave\b","Bréiv");
            text=Regex.Replace(text,@"(?i)\bSteam\b","Estím");
            text=Regex.Replace(text,@"(?i)\bChatGPT\b","Chat ge pe te");
        }
        return text;
    }
    internal static async Task Speak(string voice,string text,Action<byte[],int> output,CancellationToken token,int speed=100)
    {
        token.ThrowIfCancellationRequested();
        var choice=VoiceChoice.For(voice);
        text=SpokenText(choice,text);
        if(text.Length>0)await NeuralVoice.Render(choice.Id,text,false,token,output,speed);
    }

    internal static async Task<string?> Quick(string text,Func<Task<string>> progress,Personalization? personal=null)
    {
        string key=Regex.Replace(TextUtil.Key(text),@"[^\p{L}0-9 ]","").Trim();
        key=Regex.Replace(key,@"^orbita +| por favor$","");
        var language=personal?.ReplyLanguage;
        var phrases=VoicePhrases.For(language);
        if(key is "stop listening" or "turn off the microphone" or "desligue o microfone" or "coupe le micro" or
            "spegni il microfono" or "mikrofon ausschalten")return "";
        if(Regex.IsMatch(key,@"^(apaga el microfono|termina( la)? conversacion|terminar( la)? conversacion|finaliza la conversacion|deja de escuchar|parada de emergencia)$"))return "";
        if(Regex.IsMatch(key,@"^(como van|como estan|que hacen|estado de|como van trabajando)( mis| los)? (agentes|tareas)$"))return await progress();
        if(key is "que hora es" or "dime la hora" or "que hora tienes" or "what time is it" or "que horas sao" or "quelle heure est il" or "quelle heure estil" or "che ore sono" or "wie spat ist es")
        {
            var now=personal?.Now??DateTime.Now;
            if(language is "en" or "pt" or "fr" or "it" or "de")
                return phrases.Clock+" "+now.ToString("t",CultureInfo.GetCultureInfo(language));
            return now.ToString("'Son las' h:mm tt",CultureInfo.GetCultureInfo("es-PE"));
        }
        if(key is "hola" or "hola orbita" or "hola me escuchas" or "me escuchas" or "escuchas" or "estas ahi" or
            "hello" or "hi" or "can you hear me" or "ola" or "oi" or "bonjour" or "ciao" or "hallo")return phrases.Listening;
        if(key is "gracias" or "muchas gracias" or "thank you" or "thanks" or "obrigado" or "obrigada" or "merci" or "grazie" or "danke")return phrases.Thanks;
        return null;
    }

    // A single output queue keeps the player running between clauses. Only the live turn owns it.
    private sealed class Output(LiveLink link):IDisposable
    {
        private WaveOutEvent? player;
        private VoiceMonitor? monitor;
        internal bool Echo(ReadOnlySpan<byte> data)=>Volatile.Read(ref monitor)?.Match(data)==true;
        private BufferedWaveProvider? buffer;
        internal void Push(byte[] pcm,int rate)
        {
            if(buffer==null)
            {
                buffer=new BufferedWaveProvider(new WaveFormat(rate,16,1)){BufferDuration=TimeSpan.FromSeconds(90)};
                player=new WaveOutEvent{DesiredLatency=60,NumberOfBuffers=3};
                var monitored=new VoiceMonitor(buffer,link);
                Volatile.Write(ref monitor,monitored);
                player.Init(monitored);
                player.Play();
            }
            buffer.AddSamples(pcm,0,pcm.Length);
        }
        internal void Clear()=>buffer?.ClearBuffer();
        internal async Task MakeRoom(CancellationToken token)
        {
            while(buffer?.BufferedDuration.TotalSeconds>8)await Task.Delay(50,token);
        }
        internal async Task Drain(CancellationToken token)
        {
            while(buffer?.BufferedBytes>0)await Task.Delay(20,token);
        }
        public void Dispose()=>player?.Dispose();
    }

    private static Task<string> Chat(string id,string? model,string input,string voice,int speed,Personalization personal,
        Action<byte[],int> output,Action<string> caption,CancellationToken token)
    {
        string spoken="";
        return Stream(async (delta,ct)=>{
            var result=await ChatAccount.Call(new{op="ask",id,model,voice=true,effort="low",input,
                instructions=personal.Instructions()+" Eres Órbita. Empieza con una frase breve y útil. Máximo dos frases, sin listas ni formato. No puedes ejecutar órdenes ni ver la pantalla. El historial es contexto, responde solo al último turno."},ct,delta);
            return result.GetProperty("text").GetString()?.Trim()??"";
        },(text,ct)=>{
            ct.ThrowIfCancellationRequested();
            spoken=(spoken+" "+text).Trim();
            caption(spoken);
            return Speak(voice,text,output,ct,speed);
        },()=>id==ChatAccount.Approved,token);
    }

    internal static async Task<string> Stream(Func<Action<string>,CancellationToken,Task<string>> ask,
        Func<string,CancellationToken,Task> say,Func<bool> authorized,CancellationToken token)
    {
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(token);
        scope.CancelAfter(TimeSpan.FromSeconds(45));
        var pieces=Channel.CreateUnbounded<string>();
        var pending=new StringBuilder();
        bool streamed=false;
        void Delta(string delta)
        {
            if(!authorized())throw new OperationCanceledException();
            pending.Append(delta);
            var s=pending.ToString();
            if(Regex.IsMatch(s,@"(?:[!?…]|(?<!\d)\.)\s*$")&&!Regex.IsMatch(s,@"(?i)\b(?:sr|sra|dr|dra|ej|etc)\.\s*$")||
                s.Length>=110&&Regex.IsMatch(s,@"[,;:]\s*$")||s.Length>=215&&s.EndsWith(' '))
            {
                pieces.Writer.TryWrite(s.Trim());pending.Clear();streamed=true;
            }
        }
        async Task Render()
        {
            await foreach(var piece in pieces.Reader.ReadAllAsync(scope.Token))
            {
                if(!authorized())throw new OperationCanceledException();
                if(piece.Length>0)await say(piece,scope.Token);
            }
        }
        var speaking=Render();
        try
        {
            string answer=await ask(Delta,scope.Token);
            if(answer.Length==0||!authorized())throw new InvalidOperationException();
            pieces.Writer.TryWrite(streamed?pending.ToString().Trim():answer);
            pieces.Writer.TryComplete();
            await speaking;
            return answer;
        }
        finally
        {
            scope.Cancel();pieces.Writer.TryComplete();
            try{await speaking;}catch{}
        }
    }

    private static int MicrophoneIndex(string preferred)
    {
        var names=Microphone.Devices().ToList();
        int index=preferred==""?names.FindIndex(HandsCapture.MicrophoneAllowed):names.IndexOf(preferred);
        if(preferred==""&&names.Count>1)
        {
            try{
                using var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator();
                using var device=devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture,NAudio.CoreAudioApi.Role.Multimedia);
                int match=names.FindIndex(n=>device.FriendlyName.StartsWith(n,StringComparison.OrdinalIgnoreCase));
                if(match>=0)index=match;
            }catch(InvalidOperationException){}
            catch(System.Runtime.InteropServices.COMException){}
        }
        return index>=0&&index<names.Count&&HandsCapture.MicrophoneAllowed(names[index])?index:-1;
    }
    private static WaveInEvent OpenMicrophone(int index)=>new(){DeviceNumber=index,WaveFormat=new(16000,16,1),BufferMilliseconds=20,NumberOfBuffers=4};
    internal static string CheckWake(string preferred)
    {
        try
        {
            if(!SpeechInput.Available)
                return "Falta el reconocimiento local. Completa la instalación de Órbita.";
            int index=MicrophoneIndex(preferred);
            if(index<0)return "No se encontró un micrófono disponible. Comprueba la entrada de audio.";
            var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var source=OpenMicrophone(index);
            source.DataAvailable+=(_,e)=>{if(e.BytesRecorded>0)ready.TrySetResult(true);};
            source.StartRecording();
            bool ok=ready.Task.Wait(1500);
            source.StopRecording();
            return ok?"":"El micrófono no entregó audio. Revisa la entrada y los permisos.";
        }
        catch{return "No se pudo abrir el micrófono. Revisa los permisos de Windows.";}
    }

    internal static async Task<int> Run(string voice,string preferred,Func<Task<string>> progress,
        Action<string> state,CancellationToken token,LiveLink link,bool wake=false,int speed=100)
    {
        int index=MicrophoneIndex(preferred);
        if(index<0)return 27;
        if(!SpeechInput.Available)return 31;
        var choice=VoiceChoice.For(voice);
        if(!NeuralVoice.Available(choice))return 31;
        var phrases=VoicePhrases.For(choice.Language);
        using var input=new SpeechInput(token);
        using var output=new Output(link);
        bool waiting=wake;
        var greeting=new List<(byte[] Audio,int Rate)>();
        try{await Task.WhenAll(input.Start(),Speak(voice,phrases.Listening,(pcm,hz)=>greeting.Add((pcm,hz)),token,speed));}
        catch when(!token.IsCancellationRequested){return 31;}
        using var source=OpenMicrophone(index);
        var frames=new VoiceFrames(SilenceMs*32);
        var turns=Channel.CreateBounded<(byte[] Audio,long Id,string? Typed,bool ReadOnly)>(new BoundedChannelOptions(1){FullMode=BoundedChannelFullMode.DropOldest});
        var gate=new object();
        long revision=0;
        CancellationTokenSource? active=null;
        void Interrupt()
        {
            revision++;
            if(active!=null)_=active.CancelAsync();
            output.Clear();
        }
        void Submit(string text,bool readOnly)
        {
            lock(gate)
            {
                if(token.IsCancellationRequested)return;
                frames.Reset();
                Interrupt();
                turns.Writer.TryWrite(([],revision,text,readOnly));
            }
        }
        source.DataAvailable+=(_,e)=>{
            if(token.IsCancellationRequested)return;
            var data=e.Buffer.AsSpan(0,e.BytesRecorded);
            if(output.Echo(data))data.Clear();
            Volatile.Write(ref link.Input,VoiceMonitor.Energy(data));
            lock(gate)
            {
                bool started=frames.Started;
                var part=frames.Push(data,false,0);
                if(!started&&frames.Started)
                {
                    Interrupt();
                    if(!waiting)state("Escuchando");
                }
                if(part!=null)turns.Writer.TryWrite((part.Value.Audio,revision,null,false));
            }
        };
        source.RecordingStopped+=(_,e)=>turns.Writer.TryComplete(e.Exception);
        var history=new Queue<string>();
        string previousId="";
        token.ThrowIfCancellationRequested();
        source.StartRecording();
        Volatile.Write(ref link.Send,text=>Submit(text,false));
        Volatile.Write(ref link.Narrate,text=>Submit(text,true));
        state(waiting?Standby:"Escuchando");
        long lastVoice=Environment.TickCount64;
        long nextRetry=0;
        using var idle=new Timer(_=>{
            lock(gate)
            {
                if(wake&&!waiting&&active==null&&!frames.Started&&Environment.TickCount64-lastVoice>=90000)
                {
                    waiting=true;
                    history.Clear();
                    state(Standby);
                }
            }
        },null,1000,1000);
        try
        {
            await foreach(var turn in turns.Reader.ReadAllAsync(token))
            {
                using var scope=CancellationTokenSource.CreateLinkedTokenSource(token);
                lock(gate){if(turn.Id!=revision)continue;active=scope;}
                var ct=scope.Token;
                void Play(byte[] audio,int rate)
                {
                    lock(gate){
                        ct.ThrowIfCancellationRequested();
                        state("Hablando");output.Push(audio,rate);
                    }
                }
                try
                {
                    if(turn.ReadOnly)
                    {
                        // Reading a response or a selection must never run its text as a command.
                        if(turn.Typed is {Length:>0} selection)
                        {
                            link.Reading=true;
                            foreach(Match part in Regex.Matches(selection.Limit(2500),@"(?s).{1,360}(?=\s|$)|.{1,360}"))
                            {
                                await output.MakeRoom(ct);
                                await Speak(voice,part.Value,Play,ct,speed);
                            }
                            await output.Drain(ct);
                        }
                        continue;
                    }
                    string? recognized=turn.Typed;
                    if(waiting&&recognized==null)
                    {
                        recognized=await WakeTurn(turn.Audio,input,ct);
                        if(recognized==null)continue;
                    }
                    ct.ThrowIfCancellationRequested();
                    Volatile.Write(ref waiting,false);
                    if(recognized=="")
                    {
                        link.Caption("",phrases.Listening);
                        foreach(var part in greeting)Play(part.Audio,part.Rate);
                        await output.Drain(ct);
                        continue;
                    }
                    state("Entendiendo");
                    var raw=WithoutName(recognized??await input.Read(turn.Audio,ct));
                    var text=turn.Typed==null?HandsOrder.Transcript(raw):raw;
                    if(text.Length<2)
                    {
                        link.Caption("",phrases.Retry);
                        if(turn.Typed==null&&(raw.Length>1||input.Uncertain)&&Environment.TickCount64>=nextRetry)
                        {
                            nextRetry=Environment.TickCount64+6000;
                            await Speak(voice,phrases.Retry,Play,ct,speed);
                            await output.Drain(ct);
                        }
                        continue;
                    }
                    ct.ThrowIfCancellationRequested();
                    link.Caption(text,"");
                    if(link.Hands&&TextUtil.Key(text).TrimEnd('!','.') is "parada de emergencia" or "alto total")
                    {
                        await link.Action(text,ct);
                        return 0;
                    }
                    var personal=link.Personal();
                    var response=await Quick(text,progress,personal);
                    ct.ThrowIfCancellationRequested();
                    if(response=="")
                    {
                        if(!wake||!TextUtil.Key(text).Contains("conversacion"))return 0;
                        history.Clear();
                        Volatile.Write(ref waiting,true);
                        continue;
                    }
                    var id=ChatAccount.Approved;
                    if(id!=previousId){history.Clear();previousId=id;}
                    response??=await link.Action(text,ct);
                    ct.ThrowIfCancellationRequested();
                    if(response==null&&id=="")response=phrases.Account;
                    if(response!=null)
                    {
                        response=phrases.ActionReply(response);
                        link.Caption(text,response);
                        await Speak(voice,response,Play,ct,speed);
                    }
                    else
                    {
                        state("Pensando");
                        var conversation=string.Join("\n",history)+"\nUsuario: "+text;
                        if(id!=ChatAccount.Approved)continue;
                        var answer=await Chat(id,link.Model(),conversation,voice,speed,personal,Play,
                            partial=>{if(!ct.IsCancellationRequested)link.Caption(text,partial);},ct);
                        ct.ThrowIfCancellationRequested();
                        history.Enqueue("Usuario: "+text+"\nÓrbita: "+answer.Limit(600));
                        while(history.Count>5)history.Dequeue();
                    }
                    await output.Drain(ct);
                }
                catch when(ct.IsCancellationRequested){}
                catch(Exception e) when(e is InvalidOperationException or OperationCanceledException)
                {
                    link.Caption("No se completó el turno",phrases.Account);
                    try{await Speak(voice,phrases.Account,Play,ct,speed);}
                    catch when(ct.IsCancellationRequested){}
                }
                finally
                {
                    link.Reading=false;
                    lock(gate){active=null;lastVoice=Environment.TickCount64;}
                    state(waiting?Standby:"Escuchando");
                }
            }
            return 27;
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){return 0;}
        catch(Exception ex) when(ex is IOException or TimeoutException or JsonException){return 31;}
        finally{Volatile.Write(ref link.Send,null);Volatile.Write(ref link.Narrate,null);source.StopRecording();}
    }
}
