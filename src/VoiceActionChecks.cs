namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task VoiceActionChecks()
    {
        Check("Voz · español latino al instalar y seis idiomas",
            LiveSettings.Default.Voice=="Daniela · Argentina"&&VoiceChoice.All.Count(v=>v.Language=="es")>=4&&
            VoiceChoice.All.Select(v=>v.Language).Distinct().Count()==6);
        Check("Voz · no ejecutar letras sueltas ni hipótesis dudosas",
            SpeechInput.Filter("Abre Brave y busca Steam",.43)==""&&
            SpeechInput.Filter("Abre Brave y busca Steve.",.90,.17)==""&&
            SpeechInput.Filter("Abre b y c u a letras",.98)==""&&SpeechInput.Filter("Aaaahhhhhhh",.98)==""&&
            SpeechInput.Filter("Abre Brave y busca Steam",.96)=="Abre Brave y busca Steam");
        Check("Voz · corregir marcas sin modificar el dictado",
            HandsOrder.Transcript("Abre Bréiv y busca Estím.")=="Abre Brave y busca Steam."&&
            HandsOrder.Transcript("Abre Brave y busca Steve.")=="Abre Brave y busca Steve."&&
            HandsOrder.Transcript("Abre Brave y busca personas en Lima.")=="Abre Brave y busca personas en Lima."&&
            HandsOrder.Transcript("Escribe Abre Bréiv y busca Estím.")=="Escribe Abre Bréiv y busca Estím."&&
            HandsOrder.Transcript("Abre Brave y Us Casting.")==""&&HandsOrder.Transcript("Abre otra app y busca Steam.")=="");
        Check("Voz · repetir un nombre dudoso en lugar de buscar a otra persona",
            SpeechInput.Filter("Órbita, abre Brave y busca a Steen.",.95,.82)==""&&
            SpeechInput.Filter("Abre Brave y busca a Steam.",.95,.82)!=""&&
            SpeechInput.Filter("Abre Brave y busca a Clara.",.98,.97)!=""&&
            SpeechInput.Filter("Escribe que busca a Clara.",.94,.74)!="");
        Check("Voz · distinguir palabras parecidas al nombre",
            LocalConversation.WithoutName("Ahorita abre Brave")=="Ahorita abre Brave"&&
            LocalConversation.WithoutName("Orvita.")==""&&LocalConversation.WithoutName("Órvita, dime la hora")=="dime la hora"&&
            LocalConversation.WithoutName("Bonita")=="Bonita"&&LocalConversation.WithoutName("Orbital")=="Orbital"&&
            LocalConversation.WithoutName("Órbita, abre Brave y busca Steam.")=="abre Brave y busca Steam.");
        var twoPauses=Enumerable.Repeat((byte)32,64000).ToArray();
        Array.Clear(twoPauses,22400,3200);
        Array.Clear(twoPauses,38400,6720);
        Check("Voz · separar el nombre antes del silencio final",LocalConversation.NamePause(twoPauses)==24000);
        Check("Voz · comprobar la frase tras el nombre aislado",
            LocalConversation.ConfirmTail("Orbitas que hora es.","¿Qué hora es?")=="¿Qué hora es?"&&
            LocalConversation.ConfirmTail("Orbitas, no abras Brave.","Abre Brave.")==""&&
            LocalConversation.WithoutName("Órbitas, abre Brave.")=="Órbitas, abre Brave.");
        Check("Voz · marcas y enlaces solo para lectura",
            LocalConversation.SpokenText(VoiceChoice.All[0],"**Brave** y [Steam](https://example.org)").Contains("Bréiv y Estím"));
        Check("Voz · búsqueda en el navegador elegido",
            Planning.Direct("Abre Brave y busca Steam.",Mode.Agent) is [{Action:"buscar_navegador",Value:"Steam",Detail:"Brave"}]&&
            Planning.Direct("Abre Chrome, busca conciertos de jazz.",Mode.Agent) is [{Action:"buscar_navegador",Value:"conciertos de jazz",Detail:"Chrome"}]&&
            Planning.Direct("Escribe: Abre Brave y busca Steam",Mode.Agent) is [{Action:"escribir"}]&&
            BrowserSearch.Parse("No abras Brave y busca Steam")==null&&BrowserSearch.Parse("Busca en Brave")==null);
        Check("Voz · saludos y búsqueda multilingües",
            await LocalConversation.Quick("Hello!",()=>Task.FromResult(""),new(){ReplyLanguage="en"})=="I'm listening."&&
            new[]{"Open Brave and search for Steam","Abra Brave e pesquise Steam","Ouvre Brave et cherche Steam",
                "Apri Brave e cerca Steam","Öffne Brave und suche Steam"}.All(t=>BrowserSearch.Parse(t) is {Value:"Steam",Detail:"Brave"}));
        Check("Manos libres · activar el agente por petición explícita",
            HandsOrder.PcRequest("Controla mi PC, abre Paint y pulsa Ctrl+F")=="abre Paint y pulsa Ctrl+F"&&
            HandsOrder.PcRequest("Explica cómo controla mi PC una aplicación")==null);
        Check("Manos libres · notas de la carpeta elegida",
            HandsOrder.PcRequest("Crea una nota llamada Boceto que diga Primer paso")=="Crea una nota Boceto: Primer paso");
        var handsProfile=new Profile();
        handsProfile.Desk.Papers.Add(new("p","Ideas","",DateTime.Now));
        string Permit(string text)=>HandsOrder.Parse(HandsOrder.Transcript(text)) is {} order?
            VoicePermit.Grant(order.Command,true,handsProfile.Desk):"";
        Check("Manos libres · dictado y coincidencia exacta",
            Permit("Agrega al inicio del documento Ideas el texto Portada.")=="googledocs_insert"&&
            Permit("Añade al documento Ide el texto Inicio")==""&&
            Permit("Cambia la fuente del documento Ideas a Arial")=="googledocs_format"&&
            Permit("Elimina el documento Ideas")==""&&Permit("Envía el documento Ideas")=="");
        Check("Manos libres · no repetir una frase de reconocimiento",
            HandsOrder.Transcript("Completa la tarea Estudiar. Completa la tarea Estudiar.")=="Completa la tarea Estudiar");
        Check("Manos libres · cálculo local",HandsOrder.Quick("¿Cuánto es 20 por ciento de 150?",handsProfile)=="30");
        Check("Manos libres · borrador es un título, borrar requiere revisión manual",
            VoiceDialog.CanSpeak(new("Crear nota Markdown","Borrador.md","Capítulo uno",VoiceAllowed:true))&&
            !VoiceDialog.CanSpeak(new("Borrar nota","Borrador.md","Capítulo uno",VoiceAllowed:true))&&
            !VoiceDialog.CanSpeak(new("Orden","Local","Borra los borradores",VoiceAllowed:true)));
        Check("Voz · activación de inicio explícita y solo visible",
            !Program.ExplicitVoice([])&&!Program.ExplicitVoice(["--bandeja","--manos-libres"])&&!Program.ExplicitVoice(["--verificar-13","--manos-libres"])&&
            !Program.ExplicitVoice(["--sin-atajos"])&&Program.ExplicitVoice(["--manos-libres","--sin-atajos"]));
        var state=new VoiceDialog();state.Start();
        VoiceDecision Hear(string text)=>state.Hear("Órbita "+text,state.Revision);
        Check("Auto · petición por voz exige revisión, rechaza sí y admite una sola respuesta específica",
            Hear("activar automático").Intent==VoiceIntent.EnableAuto&&VoiceDialog.CanSpeak(VoicePermit.SessionRequest));
        state.SetReview(VoicePermit.SessionRequest);
        var words=Hear("revisar").Text.TrimEnd('.').Split(". ").Last();
        Check("Auto · autorización de sesión y revocación durante trabajo",
            Hear("sí")==default&&Hear("confirmar: "+words.Replace(" ",", ")).Intent==VoiceIntent.Confirm&&
            Hear("confirmar "+words).Intent!=VoiceIntent.Confirm&&
            state.Hear("Órbita modo manual",state.Revision,true).Intent==VoiceIntent.DisableAuto);
        state.SetReview(null);
        var routed=new HashSet<string>();
        bool safe=true;
        foreach(var op in Operation.All.Values)
        {
            var start=Hear("acción "+VoiceActions.Index(op));
            var prepare=Hear("ejecutar acción");
            safe&=start.Intent==VoiceIntent.Say&&prepare.Intent==VoiceIntent.Command&&
                ExtensionCommand.Parse(prepare.Text) is {} call&&call.Route==(op.Local?"local":"mcp")&&call.Id==op.Id&&routed.Add(op.Id);
            safe&=Hear("acción "+VoiceActions.Title(op)).Intent==VoiceIntent.Say&&ExtensionCommand.Parse(Hear("preparar acción").Text)?.Id==op.Id;
        }
        Check($"Voz · selección por número y nombre en {routed.Count} acciones, sin despacho al seleccionar",safe&&routed.Count==128);
        Check("Voz · catálogo filtrado y paginado",Hear("catálogo tareas").Text.Contains("tarea")&&Hear("más acciones").Text.Contains("tarea"));
        Hear("acción, setenta y siete.");
        Hear("campo: uno, Repasar geografía.");
        Hear("campo prioridad alta");
        Hear("campo tres texto anterior");
        Hear("campo tres contraseña importante");
        Check("Voz · un campo rechazado bloquea el valor anterior",Hear("ejecutar acción").Intent==VoiceIntent.Say);
        Hear("quitar campo tres");
        var add=Hear("ejecutar acción");
        var args=Args.Parse(Operation.All["googletasks_add"],ExtensionCommand.Parse(add.Text)!.Payload);
        Check("Voz · campos por índice y por nombre, secreto descartado",args.Get("title")=="Repasar geografía"&&args.Get("priority")=="alta"&&!args.Has("notes"));
        Check("Voz · ningún despacho al repetir ejecutar",Hear("ejecutar acción").Intent==VoiceIntent.None);
        Hear("acción ciento treinta y cuatro");
        Check("Voz · números retirados sin ejecución",Hear("ejecutar acción").Intent!=VoiceIntent.Command);
        Hear("acción sesenta y siete");
        Hear("campo cuatro diecisiete");
        var format=ExtensionCommand.Parse(Hear("ejecutar acción").Text);
        Check("Voz · tamaño hablado como entero",format?.Id=="googledocs_format"&&format.Payload=="{\"font_size\":17}");
        Hear("acción exportar documento");
        Hear("campo uno Ensayo");
        Hear("campo dos Word");
        Hear("campo tres Órbita");
        var copy=ExtensionCommand.Parse(Hear("ejecutar acción").Text);
        Check("Voz · prepara copia local sin permiso automático",copy?.Id=="googledocs_download"&&copy.Route=="local"&&
            copy.Payload=="{\"document\":\"Ensayo\",\"format\":\"docx\",\"folder\":\"Órbita\"}"&&
            VoicePermit.Grant("local "+copy.Id+" "+copy.Payload,true,ExampleDesk())=="");
        Hear("acción crear tarea");
        Hear("campo título borrador");
        Hear("quitar campo uno");
        Hear("usar google");
        var remote=Hear("ejecutar acción").Text;
        Check("Voz · ruta explícita sin saltar revisión externa",remote=="google googletasks_add {}"&&VoicePermit.Grant(remote,true)=="");
        Hear("acción sesenta y uno");
        Hear("campo uno documento sin terminar");
        state.Stop();state.Start();
        Check("Voz · apagar descarta campos",Hear("ejecutar acción").Intent==VoiceIntent.None);
        var actual=ExampleDesk();
        Check("Auto · una coincidencia parcial requiere revisión aunque sea única",
            VoicePermit.Grant("completa tarea ensa",true,actual)==""&&VoicePermit.Grant("completa tarea ENSAYAR",true,actual)=="googletasks_complete"&&
            VoicePermit.Grant("local googledocs_rename {\"document\":\"Ens\",\"new_title\":\"X\"}",true,actual)=="");
        actual.Items.Add(new("dos","principal","Ensayar","","",""));
        Check("Auto · títulos duplicados no se autorizan por aproximación",
            VoicePermit.Grant("completa tarea Ensayar",true,actual)==""&&VoicePermit.Grant("completa tarea uno",true,actual)=="googletasks_complete");
        var effects=new (string Id,object Arguments)[]{
            ("googletasks_add",new{title="Repasar geografía",priority="alta"}),
            ("googletasks_new_list",new{title="Prácticas"}),
            ("googletasks_card_add",new{list_id="principal",title="Repasar geografía"}),
            ("googletasks_complete",new{task="uno",done=true}),
            ("googletasks_card_toggle",new{list_id="principal",task_id="uno",done=true}),
            ("googletasks_update",new{task="uno",notes="Nuevas notas"}),
            ("googledocs_new",new{title="Notas",content="Repaso de hoy"}),
            ("googledocs_insert",new{document="doc",text=" Nuevo",after="Hola",inline=true}),
            ("googledocs_rename",new{document="doc",new_title="Lista de ideas"}),
            ("googledocs_format",new{document="doc",font="Calibri",font_size=17})
        };
        foreach(var (id,payload) in effects)
        {
            var p=new Profile{Desk=ExampleDesk()};
            var v=new Simulation();using var brain=new Brain();
            var agent=new Agent(v,p,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
            string command=id=="googletasks_add"?add.Text:"local "+id+" "+JsonSerializer.Serialize(payload);
            string grant=VoicePermit.Grant(command,true,p.Desk);
            string State()=>JsonSerializer.Serialize(new{p.Desk.Lists,p.Desk.Items,p.Desk.Papers});
            string before=State();int allowed=0;
            v.OnReview=proposal=>{
                if(VoicePermit.Consume(ref grant,proposal,true,true,true)||VoicePermit.Consume(ref grant,proposal,true,false,false)||
                    !VoicePermit.Consume(ref grant,proposal,true,true,false)||VoicePermit.Consume(ref grant,proposal,true,true,false))
                    throw new InvalidOperationException("Fallo de autorización para "+id);
                allowed++;
            };
            await agent.Run(command,Mode.Agent,null,null,"",default);
            bool once=allowed==1&&grant==""&&before!=State();
            v.OnReview=null;
            await agent.Run(id.StartsWith("googletasks")?"local googletasks_undo {}":"local googledocs_undo {}",Mode.Agent,null,null,"",default);
            bool restored=State()==before;
            Check("Auto · un permiso, efecto y deshacer · "+id,once&&restored);
            if(once&&restored)Exercised(id,payload);
        }
    }
    private static async Task ReviewChecks()
    {
        var voice=new VoiceDialog();voice.Start();
        using var brain=new Brain();
        var profile=new Profile();
        var v=new Simulation();
        var runner=new Agent(v,profile,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        VoiceDecision Say(string text)=>voice.Hear("Órbita "+text,voice.Revision,true);
        bool leaked=false;
        int reviews=0;
        v.OnReview=p=>{
            voice.SetReview(p);
            var answer=Say("revisar");
            if(!p.VoiceAllowed)leaked|=answer.Text.Contains(p.Content)||voice.Challenge!="";
            string code=voice.Challenge;
            v.Accept=Say("confirmar "+code).Intent==VoiceIntent.Confirm;
            if(v.Accept)reviews++;
            voice.SetReview(null);
        };
        Task<string> Call(string order)
        {
            var result=voice.Hear("Órbita orden "+order,voice.Revision);
            if(result.Intent!=VoiceIntent.Command)throw new InvalidOperationException("No se reconoció la orden.");
            return runner.Run(result.Text,Mode.Agent,null,null,"",default);
        }
        await Call("crea una tarea Redactar");
        var saved=profile.Desk.Items.Single();
        bool denied=await Fails<OperationCanceledException>(()=>Call("elimina tarea Redactar"));
        Check("Voz · propuesta ordinaria aprobada por clave, borrado denegado, sin lectura privada",
            denied&&!leaked&&reviews==1&&v.Count==2&&profile.Desk.Items.Single()==saved);
        Check("Voz · rechazo de aprobación por voz de contenido sensible",await Fails<OperationCanceledException>(()=>Call("crea tarea clave bancaria"))&&
            reviews==1&&profile.Desk.Items.Count==1);
    }
    private static async Task FallbackControlChecks()
    {
        using var end=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var capture=new HandsCapture();
        capture.WorkInProgress(true);
        var state=new VoiceDialog();state.Start();capture.Sync(state.Revision);
        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts=0,cancelled=0,deliveries=0;
        var worker=capture.Decode(async(data,ct)=>{
            if(++attempts==1)
            {
                started.SetResult(true);
                try{await Task.Delay(4000,ct);}
                catch(OperationCanceledException){cancelled++;throw;}
                return "Órbita orden crea tarea antigua";
            }
            return "Parada de emergencia";
        },(phrase,revision)=>{
            deliveries++;
            if(state.Hear(phrase,revision,true).Intent==VoiceIntent.Off)ended.TrySetResult(true);
            return Task.CompletedTask;
        },end.Token);
        void Feed()
        {
            var pcm=new byte[1280];
            for(int i=0;i<pcm.Length;i+=2)BitConverter.TryWriteBytes(pcm.AsSpan(i),(short)(2500*Math.Sin(i*.1)));
            for(int i=0;i<10;i++)capture.Feed(pcm,false,0,Environment.TickCount64);
            Array.Clear(pcm);
            for(int i=0;i<16;i++)capture.Feed(pcm,false,0,Environment.TickCount64);
        }
        Feed();await started.Task.WaitAsync(end.Token);
        var timer=Stopwatch.StartNew();Feed();
        await ended.Task.WaitAsync(end.Token);
        var delay=timer.Elapsed.TotalMilliseconds;
        end.Cancel();
        try{await worker;}catch(OperationCanceledException){ }
        Check($"Voz · sin SAPI, reemplaza transcripción bloqueada y entrega solo parada · {delay:F2} ms con transcriptor simulado",
            cancelled==1&&attempts==2&&deliveries==1&&delay<2000);
    }
    private static async Task PriorityControlChecks()
    {
        using var end=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var capture=new HandsCapture();
        var state=new VoiceDialog();state.Start();capture.Sync(state.Revision);
        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rejected=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered=new List<string>();int turn=0;
        var gate=Stopwatch.StartNew();
        Task Deliver(string phrase,long rev)
        {
            delivered.Add(phrase);
            if(state.Hear(phrase,rev,true).Intent==VoiceIntent.Off)ended.TrySetResult(true);
            return Task.CompletedTask;
        }
        var priority=capture.Controls(Deliver,end.Token,pcm=>{
            if(++turn==1){rejected.SetResult(true);return "Órbita confirmar uno dos tres";}
            return "parada de emergencia";
        });
        var slow=capture.Decode(async(data,ct)=>{
            started.TrySetResult(true);await Task.Delay(5000,ct);return "Órbita orden crea tarea nunca";
        },Deliver,end.Token);
        void Feed()
        {
            var pcm=new byte[1280];
            for(int i=0;i<pcm.Length;i+=2)BitConverter.TryWriteBytes(pcm.AsSpan(i),(short)(3200*Math.Sin(i*.042)));
            for(int i=0;i<11;i++)capture.Feed(pcm,false,0,Environment.TickCount64);
            Array.Clear(pcm);
            for(int i=0;i<15;i++)capture.Feed(pcm,false,0,Environment.TickCount64);
        }
        Feed();await Task.WhenAll(started.Task,rejected.Task).WaitAsync(end.Token);
        bool safe=delivered.Count==0;
        gate.Restart();Feed();await ended.Task.WaitAsync(end.Token);
        double ms=gate.Elapsed.TotalMilliseconds;
        await Task.Delay(60);
        end.Cancel();
        try{await Task.WhenAll(slow,priority);}catch(OperationCanceledException){ }
        Check($"Voz · vía prioritaria con gramática simulada frente a transcripción de 5 s · {ms:F2} ms tras inyectar PCM",
            safe&&delivered.SequenceEqual(["parada de emergencia"])&&ms<2000&&!FastControls.Permitted("Órbita confirmar")&&!FastControls.Permitted("Órbita orden tarea"));
    }
    private static async Task SpeakerChecks()
    {
        var first=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int active=0,max=0,cancelled=0;
        using var speaker=new Speaker(async (words,prefs,ct)=>{
            int n=Interlocked.Increment(ref active);max=Math.Max(max,n);
            try
            {
                if(words=="uno"){first.TrySetResult(true);await Task.Delay(5000,ct);}
                else second.TrySetResult(true);
            }
            catch(OperationCanceledException){Interlocked.Increment(ref cancelled);throw;}
            finally{Interlocked.Decrement(ref active);}
        });
        var one=speaker.SayAsync("uno",new());
        await first.Task.WaitAsync(TimeSpan.FromSeconds(3));
        bool speaking=speaker.Speaking;
        var two=speaker.SayAsync("dos",new());
        await Task.WhenAll(one,two).WaitAsync(TimeSpan.FromSeconds(4));
        Check("Síntesis simulada · interrumpir y reemplazar sin solapar reproducción",speaking&&cancelled==1&&max==1&&second.Task.IsCompleted&&!speaker.Speaking);
        var stuck=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var delayed=new Speaker((_,_,_)=>stuck.Task,TimeSpan.FromMilliseconds(50));
        var old=delayed.SayAsync("primera",new());
        bool timeout=await Fails<TimeoutException>(()=>delayed.SayAsync("segunda",new()));
        bool gate=delayed.Speaking;
        stuck.TrySetResult(true);
        await old;
        await delayed.FinishAsync(default);
        Check("Síntesis simulada · límite de espera y bloqueo de eco al no responder",timeout&&gate&&!delayed.Speaking);
    }
}
