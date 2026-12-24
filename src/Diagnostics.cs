using System.Drawing;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Threading;
using NAudio.Wave;

namespace Orbita;

// Offline diagnostic entry point. It never registers hotkeys, opens apps, listens or sends input.
internal static partial class Diagnostics
{
    private static readonly List<string> results = [];
    private static int failures;
    private static void Check(string test, bool passed)
    {
        results.Add((passed ? "OK " : "FALLO ")+test);
        if(!passed)failures++;
    }

    public static int Run(string[] args)
    {
        string output=Path.Combine(Path.GetTempPath(),"OrbitaTests",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        var app = new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(_,e)=>{
            results.Add(e.Exception.ToString());
            e.Handled=true;
            failures++;
            app.Shutdown(1);
        };
        app.Dispatcher.InvokeAsync(async ()=>{
            try
            {
                TestCore(output);
                if(args.Contains("vistas")) await RenderPages(output);
                if(args.Contains("modelos")) await TestModels(output);
                if(args.Contains("pruebas"))
                {
                    await TestAgents(output);
                    await DesktopTests();
                    await ConnectorTests();
                    await TestWorkspace(output);
                    await FlowTests();
                    await TestGoogle();
                }
            }
            catch(Exception error)
            {
                failures++;
                results.Add(error.ToString());
            }
            finally { app.Shutdown(failures==0?0:1); }
        });
        app.Run();
        using(var appProcess=Process.GetCurrentProcess())
            results.Add($"Memoria máxima · aplicación {appProcess.PeakWorkingSet64/(1024*1024)} MiB · voz {Engines.SpeechPeak/(1024*1024)} MiB · modelo de texto y visión {Engines.BrainPeak/(1024*1024)} MiB");
        File.WriteAllLines(Path.Combine(output,"resultado.txt"),results.Append("Fallos "+failures));
        return failures==0?0:1;
    }
    private static void TestCore(string output)
    {
        Check("Atajo válido",Keys.ForShortcut("Ctrl+Alt+D")==((uint)0x4003,(uint)'D'));
        var ticket=new CopyTicket("texto",271,1030);
        Check("Prompt · invalidar al copiar otra cosa",ticket.Valid(271,2000) && !ticket.Valid(272,2020));
        Check("Prompt · caducidad",!ticket.Valid(271,92000));
        Check("Dictado · descartar toque accidental",MainWindow.ReleaseTiming(Mode.Dictate,147)==(500L,true));
        Check("Dictado · esperar doble toque",MainWindow.ReleaseTiming(Mode.Dictate,211)==(500L,false));
        Check("Dictado · tolerancia tras soltar",MainWindow.ReleaseTiming(Mode.Dictate,800)==(875L,false));
        Check("Agente · pulsación mantenida",MainWindow.ReleaseTiming(Mode.Agent,750)==(950L,false));
        Check("Liberar solo teclas pendientes",Keys.Releases(Keys.Chord([17,16,65]).Take(4)).Select(k=>k.Key).SequenceEqual(new ushort[]{16,17}));
        Check("Soltar ratón tras envío parcial",Keys.Releases([new(){MouseFlags=2},new(){MouseFlags=4},new(){MouseFlags=8}]) is [{MouseFlags:16}]);
        Check("Bloqueo de ventana privada",!Windows.Allowed("navegador","Iniciar sesión",new()));
        Check("Exclusión configurada",!Windows.Allowed("prueba","Documento",new(){Excluded="demo, prueba.exe"}));
        Check("Soltar modificadores",Keys.Chord([17,16,65]).Select(x=>x.Key).SequenceEqual(new ushort[]{17,16,65,65,16,17}));
        Check("Texto Unicode",Keys.Characters("¡Perú 🇵🇪!").Length=="¡Perú 🇵🇪!".Length*2);
        var coordinate=Input.Absolute(new System.Drawing.Point(-1280,0),new Rectangle(-1280,0,3200,1080));
        Check("Monitor izquierdo",coordinate.X<32 && coordinate.Y<64);
        var instant=new DateTime(2026,12,20,8,10,0);
        var alarm=Scheduling.Parse("Recuérdame en diez minutos revisar el horno",instant);
        Check("Alarma con hora relativa",alarm?.Due==instant.AddMinutes(10) && alarm.Text=="revisar el horno");
        Check("Alarma diaria",Scheduling.Parse("Recuérdame todos los días a las 9:30 llamar",instant)?.Minutes==1440);
        Check("Aviso semanal",Scheduling.Parse("Recuérdame cada martes a las 5 pm ensayar",instant) is {Minutes:10080,Text:"ensayar",Due.Day:22,Due.Hour:17});
        Check("Aviso de hoy ya vencido",Scheduling.Parse("Recuérdame hoy a las 7 llamar",instant)==null);
        Check("Tarea diferida sin ejecutar",Scheduling.Parse("Programa una tarea en diez minutos: abre la calculadora",instant) is {IsAction:true,Text:"abre la calculadora"});
        Check("Evitar redondear frecuencias",Scheduling.Parse("Avísame cada 20 segundos moverme",instant)==null);
        var store=new Vault(Path.Combine(output,"perfil"));
        store.Data.Words.Add(new("orbita","Órbita",false));
        store.Data.Words.Add(new("firma larga","Enviado por $1",true));
        Check("Diccionario literal",store.Data.ReplaceWords("orbita, corbita y firma larga")=="Órbita, corbita y Enviado por $1");
        if(alarm!=null)store.Data.Alarms.Add(alarm);
        Check("Entrega única",store.Data.Tick(instant.AddHours(1)).Count()==1 && !store.Data.Tick(instant.AddHours(1)).Any());
        store.Save();
        var reopened=new Vault(Path.Combine(output,"perfil"));
        var legacy=Path.Combine(output,"anterior");
        Directory.CreateDirectory(legacy);
        string oldFile=Path.Combine(legacy,"perfil.dat");
        File.Copy(Path.Combine(store.Folder,"perfil.dat"),oldFile);
        byte[] beforeMigration=File.ReadAllBytes(oldFile);
        var migrated=new Vault(legacy);
        migrated.Data.Desk.Flows.Add(migrated.Data.Desk.NewFlow("Migración","Mis tareas",false));
        migrated.Save();
        Check("Perfil · migración separada de la versión anterior",migrated.Notice!=null&&new Vault(legacy).Data.Desk.Flows.Count==1&&
            File.ReadAllBytes(oldFile).SequenceEqual(beforeMigration));
        Check("Recuperación de perfil",reopened.Data.Words.Count==2);
        Check("Cifrado de datos",!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(store.Folder,"perfil.dat"))).Contains("firma larga"));
        Check("Cálculo porcentual",QuickTools.Calculate("18 % de 250")=="45");
        Check("Control de destino",!new WindowRef(27,210,70,"demo","Panel","D").Same(new WindowRef(27,210,73,"demo","Panel","D")));
        bool refused=false;
        try { Accessibility.CheckField(new(1,"campo",true,true,""),null); }
        catch(InvalidOperationException){refused=true;}
        Check("Campo privado",refused);
        refused=false;
        try {Accessibility.CheckField(new(1,"a",true,false,"A"),new(1,"b",true,false,"A"));}
        catch(InvalidOperationException){refused=true;}
        Check("Campo cambiado",refused);
        Check("Comprobar párrafos pegados",Accessibility.AtCaret("Nota\r\nPrimera\r\nSegunda","Primera\nSegunda"));
        Check("No confirmar texto diferente",!Accessibility.AtCaret("Nota incorrecta","Nota correcta"));
        var route=Planning.Direct("Abre el Bloc de notas y escribe Hola, Perú",Mode.Agent);
        Check("Plan encadenado",route is [{Action:"abrir",Value:"Bloc de notas"},{Action:"escribir",Value:"Hola, Perú"}]);
        Check("Texto con conjunción",Planning.Direct("Escribe hoy y abre mañana",Mode.Agent) is [{Action:"escribir",Value:"hoy y abre mañana"}]);
        Check("Plan sin órdenes inventadas",!Planning.Grounded("Abre la calculadora", [new("abrir","calculadora"),new("teclas","8")]));
        Check("Plan de guía",Planning.Direct("Señálame el botón Guardar",Mode.Guide) is [{Action:"guiar",Value:"Guardar"}]);
        Check("Clic derecho",Planning.Direct("Haz clic derecho en Archivo",Mode.Agent) is [{Action:"derecho",Value:"Archivo"}]);
        Check("Entrada de teclado",Planning.Direct("Pulsa Control más F",Mode.Agent) is [{Action:"teclas",Value:"Control+F"}]);
        Check("Activación de aplicación",Catalog.Resolve("bloc de notas",[new("Notepad","local")],new()).Path=="local");
        Check("Controles por nombre",Accessibility.Find([new("Guardar como","Button",new(20,20,120,30),"Windows"),
            new("Guardar","Button",new(50,80,120,30),"Windows")],"Guardar")?.Area.Top==80);
        Check("Panel de pantalla",Planning.Direct("¿Qué ves en mi pantalla?",Mode.Agent) is [{Action:"mirar"}]);
        Check("Resumir pantalla sin tocar la selección",Planning.Direct("Resume lo que ves en esta pantalla.",Mode.Agent) is [{Action:"mirar"}]);
        Check("Orden con cortesía",Planning.Direct("¿Puedes abrir la Calculadora?",Mode.Agent) is [{Action:"abrir",Value:"Calculadora"}]);
        var timer=Stopwatch.StartNew();
        var frequent=Planning.Direct("Me gustaría ir a la calculadora, por favor",Mode.Agent);
        Check($"Orden frecuente sin cargar el modelo · {timer.Elapsed.TotalMilliseconds:F2} ms",frequent is [{Action:"abrir",Value:"calculadora"}]);
        Check("Abrir por voz con petición indirecta",Planning.Direct("¿Podrías ayudarme a abrir el Bloc de notas?",Mode.Agent) is [{Action:"abrir",Value:"Bloc de notas"}]);
        Check("Solicitud indirecta de pausa",Planning.Direct("Necesito que pongas la música en pausa.",Mode.Agent) is [{Action:"musica",Value:"pausa"}]);
        Check("Desplazar por pasos",Planning.Direct("Baja 7 pasos",Mode.Agent) is [{Action:"desplazar",Value:"-7"}]);
        Check("Reanudar no alterna la reproducción",Planning.Direct("Reanuda la música",Mode.Agent) is [{Action:"musica",Value:"reanuda"}]);
        Check("MCP fuera del equipo bloqueado",BlockedEndpoint("https://example.org/mcp"));
        Check("MCP de bucle local",!BlockedEndpoint("http://127.0.0.1:3100/mcp"));
        var textFile=Path.Combine(output,"datos.txt");
        File.WriteAllText(textFile,"tres pájaros");
        Check("Buscar texto",Library.Search([output],"pajaros",true,CancellationToken.None).Count==1);
        Check("Leer texto",Library.Read(textFile)=="tres pájaros");
        var image=TestImage();
        using var empty=new Bitmap(image.Width,image.Height);
        using(var g=Graphics.FromImage(empty))g.Clear(System.Drawing.Color.MidnightBlue);
        var alternate=Vision.Encode(empty,image.Area);
        Check("Confirmar punto sin cambios",PointerPreview.SamePoint(image,image,new(112,119)));
        Check("Detectar cambio bajo el puntero",!PointerPreview.SamePoint(image,alternate,new(112,119)));
        Check("Detectar desplazamiento de la ventana",!PointerPreview.SamePoint(image,image with{Area=new(30,0,660,260)},new(112,119)));
        var pack=Path.Combine(output,"referencias.zip");
        Resource.WritePackage(pack,"Resume las dos referencias",[new("Cuadro","",image),new("Texto","prueba")]);
        using(var zip=System.IO.Compression.ZipFile.OpenRead(pack))
        {
            using var info=new StreamReader(zip.GetEntry("prompt.txt")!.Open());
            Check("Exportación · prompt y referencias",zip.Entries.Count==3 && zip.GetEntry("referencia-1.png")?.Length==image.Png.Length &&
                zip.GetEntry("referencia-2.txt")?.Length==6 && info.ReadToEnd().Contains("Cuadro"));
        }
    }
    private static bool BlockedEndpoint(string value)
    {
        try {using var session=new ToolSession(new("prueba",value));return false;}
        catch(InvalidOperationException){return true;}
    }
    private static async Task RenderPages(string output)
    {
        OrbitGlyph.Icon(Path.Combine(output,"Orbita.ico"));
        var store=new Vault(Path.Combine(output,"perfil"));
        using var window=new MainWindow(store,true);
        window.RenderExamples(output);
        await window.TestInteraction(output,Check);
        var capsule=new Pill(()=>{},()=>{},()=>{},()=>{});
        capsule.Update("Escuchando · 00:04",Phase.Listening,false);
        capsule.Level(.45f);
        OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)capsule.Content,375,57),Path.Combine(output,"capsula.png"));
        Check("Cápsula de escucha fuera de pantalla",!capsule.IsVisible && !capsule.ShowActivated);
        capsule.Close();
        Check("Render WPF sin mostrar ventana",!window.IsVisible);
    }
    private static byte[] TestAudio(Preferences options,string message)
    {
        using var raw = new MemoryStream();
        using var wave = new MemoryStream();
        using (var speech = new SpeechSynthesizer())
        {
            Speaker.Choose(speech, options);
            speech.SetOutputToAudioStream(raw, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            speech.Speak(message);
            speech.SetOutputToNull();
        }
        using (var writer = new WaveFileWriter(wave,new WaveFormat(16000,16,1)))
        {
            var bytes=raw.ToArray();
            writer.Write(bytes,0,bytes.Length);
        }
        return wave.ToArray();
    }
    internal static Shot TestImage()
    {
        using var bitmap=new Bitmap(660,260);
        using var g=Graphics.FromImage(bitmap);
        g.Clear(System.Drawing.Color.MidnightBlue);
        using var font=new Font("Segoe UI",34);
        g.DrawString("Proyecto Lima 458",font,Brushes.White,55,80);
        return Vision.Encode(bitmap,new(0,0,660,260));
    }
    private static async Task TestModels(string output)
    {
        var token=CancellationToken.None;
        var watch=Stopwatch.StartNew();
        Check("Motores incluidos",Engines.Required.All(File.Exists));
        var options=new Preferences();
        var wave=TestAudio(options,"Buenos días. Quiero comprar cinco manzanas para María.");
        foreach(bool precise in new[]{false,true})
        {
            options.Precise=precise;
            watch.Restart();
            var heard=await VoiceModel.RecognizeAsync(wave,options,token);
            Check($"Voz {(precise?"precisa":"rápida")} · {watch.Elapsed.TotalSeconds:F2} s · {heard}",TextUtil.Key(heard).Contains("manzanas para maria"));
        }
        using var brain=new Brain();
        watch.Restart();
        var reply=await brain.AskAsync("Responde en español con una sola palabra.","¿Cuál es la capital del Perú?",token,null,25);
        Check($"Texto local · {watch.Elapsed.TotalSeconds:F2} s · {reply}",reply.Contains("Lima",StringComparison.OrdinalIgnoreCase));
        var shot=await Vision.ReadAsync(TestImage(),token);
        results.Add("OCR de Windows · "+shot.Text);
        Check("OCR local sobre imagen sintética",shot.Text.Contains("458") && shot.Text.Contains("Lima"));
        watch.Restart();
        var read=await brain.AskAsync("Eres un lector de pantalla.","Transcribe la imagen.",token,shot.Png,45);
        Check($"Visión · {watch.Elapsed.TotalSeconds:F2} s · {read}",read.Contains("458")&&read.Contains("Lima",StringComparison.OrdinalIgnoreCase));
        watch.Restart();
        var plan=await Planning.FromModel("Me gustaría ir a la calculadora, por favor",brain,4,token);
        Check($"Plan libre · {watch.Elapsed.TotalSeconds:F2} s · {string.Join(" / ",plan)}",plan.Count==1 && plan[0].Action is "activar" or "abrir" && TextUtil.Key(plan[0].Value)=="calculadora");
        using var stop=new CancellationTokenSource(300);
        bool halted=false;
        try { await brain.AskAsync("Contesta en español.","Cuenta hasta mil, de uno en uno.",stop.Token); }
        catch(OperationCanceledException){halted=true;}
        Check("Detención durante inferencia",halted);
        var recovery=await brain.AskAsync("Responde con un solo número.","Calcula 2+3.",token,null,12);
        Check("Recuperar después de detener · "+recovery,recovery.Contains("5"));
        var desk=new PracticeDesktop();
        var assistant=new Agent(new Simulation(),new Profile(),brain,Task.FromResult(new List<Installed>()),desk);
        var spoken=TestAudio(options,"Abre la calculadora.");
        string recognized=await VoiceModel.RecognizeAsync(spoken,new Preferences(),token);
        results.Add("Orden sintética · "+recognized);
        if(TextUtil.Key(recognized).Contains("calculadora"))
            await assistant.Run(recognized,Mode.Agent,null,null,"",token);
        Check("Voz sintética a agente y calculadora simulada",desk.Active==desk.Calc);
        watch.Restart();
        var prompt=await assistant.Run("Crea un prompt en una sola oración para reproducir esta imagen, incluyendo su título literal y el número.", Mode.Agent,null,new("Cartel",shot.Text,shot),"",token);
        Check($"Generar prompt con imagen · {watch.Elapsed.TotalSeconds:F2} s · {prompt.Limit(190)}",assistant.PromptFiles?.Count==1&&prompt.Contains("Proyecto Lima 458")&&!Regex.IsMatch(prompt,@"(?i)\b(?:prompt|1|uno)\b"));
        var ocr=await assistant.Run("Transcribe la imagen",Mode.Look,null,new("Cartel","",shot),"",token);
        Check("OCR de adjunto sin ejecutar su texto",ocr==shot.Text && assistant.PromptFiles==null && desk.Events.Count==1);
        await File.WriteAllTextAsync(Path.Combine(output,"prompt-ejemplo.txt"),prompt);
        var profile=new Profile();
        var workspace=new Agent(new Simulation(),profile,brain,Task.FromResult(new List<Installed>()),desk);
        Task<string> Local(string line)=>workspace.Run(line,Mode.Agent,null,null,"",token);
        profile.Desk.Meetings.Add(new("ejemplo","Mayo","El código de reserva es 458.",DateTime.Now));
        var answer=await Local("""local circleback_ask {"meeting":"Mayo","question":"¿Cuál es el código de reserva? Responde solo con el número."}""");
        Check("Reunión con modelo local · "+answer.Limit(50),answer.Contains("458"));
        await Local("Crea flujo de código Suma: Devuelve únicamente el número que devuelve return 5 + 4. | Devuelve únicamente el número que devuelve return 4 + 8.");
        string response=await Local("Ejecuta flujo Suma");
        Check("Flujo con modelo local · dos turnos de código",profile.Desk.Threads.Single().Entries.Count==4&&
            profile.Desk.Flows.Single().Next==2&&response.Contains("9")&&response.Contains("12"));
    }
    private static async Task TestAgents(string output)
    {
        var view=new Simulation();
        var profile=new Profile();
        using var brain=new Brain();
        var assistant=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()));
        Task<string> Ask(string text)=>assistant.Run(text,Mode.Agent,null,null,"",CancellationToken.None);
        Check("Agente · cálculo",await Ask("Calcula 18% de 250")=="45");
        await Ask("Recuérdame en quince minutos buscar el libro");
        Check("Agente · revisión",view.Count==1 && profile.Alarms.Count==1);
        view.Accept=false;
        try {await Ask("Recuérdame en cinco minutos cocinar");}catch(OperationCanceledException){}
        Check("Agente · cancelación",view.Count==2 && profile.Alarms.Count==1);
        profile.Options.Remember=true;
        view.Accept=true;
        await Ask("Recuerda que prefiero respuestas cortas");
        Check("Agente · guardar memoria",profile.Memories.Count==1);
        await Ask("Olvida que prefiero respuestas cortas");
        Check("Agente · olvidar",profile.Memories.Count==0);
        profile.Options.Control=false;
        bool blocked=false;
        try{await Ask("Pulsa Ctrl+F");}catch(InvalidOperationException){blocked=true;}
        Check("Agente · permiso denegado",blocked);
        await Ask("Pausa el recordatorio de buscar el libro");
        Check("Agente · pausar aviso",profile.Alarms[0].Paused);
        await Ask("Reanuda el recordatorio de buscar el libro");
        Check("Agente · reanudar aviso",!profile.Alarms[0].Paused);
        await Ask("Pospón el recordatorio de buscar el libro");
        Check("Agente · posponer aviso",Math.Abs((profile.Alarms[0].Due-DateTime.Now).TotalMinutes-10)<.1);
        await Ask("Cancela el recordatorio de buscar el libro");
        Check("Agente · borrar aviso",profile.Alarms.Count==0);
        await Ask("Programa una tarea en seis minutos: abre la calculadora y pulsa Ctrl+F");
        Check("Agente · preparar tarea sin ejecutar",profile.Alarms is [{IsAction:true,Text:"abre la calculadora y pulsa Ctrl+F"}] && assistant.Target==null);
        await Ask("Actualiza el recordatorio de calculadora: en cinco minutos abre el editor");
        Check("Agente · editar hora y título",profile.Alarms is [{IsAction:true,Text:"abre el editor"}]);
        var folder=Path.Combine(output,"notas");
        profile.Notebook=Directory.CreateDirectory(folder).FullName;
        await Ask("Crea nota Ideas: Tres tomas");
        Check("Notas · creación tras revisión",File.Exists(Path.Combine(folder,"Ideas.md")));
        await Ask("Añade a la nota Ideas: Grabar audio");
        Check("Notas · lectura y anexado",(await Ask("Lee la nota Ideas")).Trim()=="Tres tomas"+Environment.NewLine+Environment.NewLine+"Grabar audio" && assistant.PrivateResult);
        Check("Notas · búsqueda por contenido",await Ask("Busca en mis notas audio")=="Ideas");
        Check("Notas · lista",await Ask("Mis notas")=="Ideas");
        try {await Ask("Crea nota Ideas: Sobrescribir");}catch(InvalidOperationException){}
        Check("Notas · evitar sobrescritura",!(await Ask("Lee la nota Ideas")).Contains("Sobrescribir"));
        blocked=false;
        try {await Ask("Crea nota ..\\Fuera: texto");}catch(InvalidOperationException){blocked=true;}
        Check("Notas · ruta fuera de carpeta bloqueada",blocked && !File.Exists(Path.Combine(output,"Fuera.md")));
        view.Accept=false;
        try {await Ask("Crea nota Cancelada: contenido");}catch(OperationCanceledException){}
        Check("Notas · cancelar sin archivo",!File.Exists(Path.Combine(folder,"Cancelada.md")));
    }
    private sealed class Simulation : IAssistantView
    {
        public int Count;
        public Action<Proposal>? OnReview;
        public bool HoldReview;
        public Spot? Point;
        public bool Accept=true;
        public Task<string> Review(Proposal proposal,CancellationToken token)
        {
            Count++;
            OnReview?.Invoke(proposal);
            token.ThrowIfCancellationRequested();
            if(!Accept)throw new OperationCanceledException();
            if(HoldReview)return Held(token);
            return Task.FromResult(proposal.Content);
            static async Task<string> Held(CancellationToken ct)
            {
                await Task.Delay(TimeSpan.FromSeconds(3),ct);
                throw new TimeoutException("No llegó la orden de parada.");
            }
        }
        public void Status(string text,Phase phase=Phase.Thinking){}
        public void Highlight(Spot? spot,WindowRef? target=null)=>Point=spot;
        public void ReadAloud(string text)=>throw new NotSupportedException();
        public Task SaveDocument(string text,CancellationToken token)=>throw new NotSupportedException();
        public byte[]? Saved;
        public int Captures;
        public string ViewerLabel="";
        public int FrameWidth;
        public bool BlockFrames=false;
        public async Task<int> WatchWindow(string title,Func<Task<Shot>> capture,CancellationToken token)
        {
            ViewerLabel=title;
            if(BlockFrames)await Task.Delay(TimeSpan.FromSeconds(3),token);
            for(int i=0;i<2;i++){token.ThrowIfCancellationRequested();var frame=await capture();FrameWidth=frame.Width;if(frame.Png.Length>0)Captures++;}
            return Captures;
        }
        public string ExportRoot {get;set;}="";
        public string SavedFormat="",SavedName="",SavedFolder="";
        public Task ExportFile(string name,string type,byte[] bytes,CancellationToken token,string folder="")
        {token.ThrowIfCancellationRequested();Saved=bytes;SavedFormat=type;SavedName=name;SavedFolder=folder;return Task.CompletedTask;}
        public Func<bool,Task>? SaveTo;
        public Task PersistAsync(bool forget=false)=>SaveTo?.Invoke(forget)??Task.CompletedTask;
        public void Persist(bool forget=false){}
    }
}

internal partial class MainWindow
{
    internal async Task TestInteraction(string output,Action<string,bool> check)
    {
        if(!testing)throw new InvalidOperationException();
        Options.Light=false;
        ApplyColors();
        ShowPage("Asistente");
        void Fire(System.Windows.Controls.Button button)=>button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Fire(switches[Mode.Look]);
        check("Botones · ver pantalla",mode==Mode.Look && labels[(int)mode]=="Ver pantalla" && Greeting.Text.Contains("revisar"));
        Fire(switches[Mode.Guide]);
        check("Botones · guía",mode==Mode.Guide && labels[(int)mode]=="Guía" && Greeting.Text.Contains("encontrar"));
        Fire(switches[Mode.Agent]);
        ComposerText.Text="Calcula 18 % de 250";
        Fire(Send);
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
        check("Botón Enviar · resultado y retorno a reposo",Answer.Text=="45" && phase==Phase.Idle && work==null && Send.IsEnabled);
        await BeginText("Calcula 13+4",Mode.Agent,null);
        check("Segunda orden consecutiva",Answer.Text=="17" && Profile.History.Count>=2 && phase==Phase.Idle);
        int count=Profile.Alarms.Count;
        var first=BeginText("Recuérdame en cinco minutos revisar el guion",Mode.Agent,null);
        check("Revisión · esperar sin efectos",phase==Phase.Reviewing && approval!=null && !first.IsCompleted && Profile.Alarms.Count==count);
        OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)Content,1080,746),Path.Combine(output,"confirmar.png"));
        Fire(CancelWork);
        await first.WaitAsync(TimeSpan.FromSeconds(2));
        check("Revisión · cancelación desde interfaz",phase==Phase.Idle && approval==null && Profile.Alarms.Count==count);
        var second=BeginText("Recuérdame en cinco minutos revisar el guion",Mode.Agent,null);
        Fire(Approve);
        await second.WaitAsync(TimeSpan.FromSeconds(2));
        check("Revisión · confirmar una sola vez",phase==Phase.Idle && Profile.Alarms.Count==count+1 && ReviewLayer.Visibility==Visibility.Collapsed);
        var preview=PointerPreview.Mark(Diagnostics.TestImage(),new(123,120),new(426,122));
        var inspect=Review(new("Arrastrar a «458»","Documento de ejemplo","Origen turquesa · Destino naranja",false,"Ejecutar",preview),CancellationToken.None);
        OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)Content,880,620),Path.Combine(output,"arrastrar.png"));
        check("Vista previa · origen y destino visibles",ReviewImage.Source!=null && !inspect.IsCompleted);
        Cancel();
        try{await inspect;}catch(OperationCanceledException){}
        check("Vista previa · liberar imagen al cancelar",ReviewImage.Source==null && phase==Phase.Idle);
        ShowAttachment(new("Uno","Documento de prueba"));
        ShowAttachment(new("Dos","",Diagnostics.TestImage()));
        check("Adjuntos · mantener orden",attachment?.Sources.Count==2 && attachment.Sources[0].Name=="Uno");
        RemoveLast(this,new RoutedEventArgs());
        check("Adjuntos · quitar último",attachment?.Name=="Uno");
        RemoveAttachment(this,new RoutedEventArgs());
        Options.Prompts=false;
        await BeginText("Crea un prompt para una postal",Mode.Agent,null);
        check("Permisos · revocar creación de prompts",phase==Phase.Idle && lastAnswerFailed && Answer.Text.Contains("Crear prompts"));
        Options.Prompts=true;
        Options.SaveHistory=false;
        int before=Profile.History.Count;
        await BeginText("orbita",Mode.Dictate,null);
        check("Dictado escrito · diccionario sin historial",phase==Phase.Idle && Answer.Text.Contains("Órbita") && Profile.History.Count==before);
        NewChat(this,new RoutedEventArgs());
        check("Nueva conversación vacía",previous=="" && Answer.Text=="" && lastRequest=="" && draft==null && attachment==null);
    }

    internal void RenderExamples(string output)
    {
        if(!testing)throw new InvalidOperationException();
        void Render(string name,int w=1080,int h=746)
        {
            var root=(FrameworkElement)Content;
            OrbitGlyph.Export(OrbitGlyph.Render(root,w,h),Path.Combine(output,name+".png"));
        }
        foreach(string page in menus.Keys)
        {
            ShowPage(page);
            Render(page);
        }
        for(int i=1;i<6;i++)
        {
            localTab=i;ShowPage("Espacio local");
            Render(new[]{"","Tareas","Reuniones","Equipo","Catálogo","Flujos"}[i]);
        }
        localTab=0;
        ShowPage("Asistente");
        Render("compacta",870,610);
        ShowResult("¿Qué muestra el documento?","El proyecto tiene tres entregas. La próxima revisión es el viernes.\n\nEl documento también incluye un presupuesto de materiales.");
        Render("respuesta");
        NewChat(this,new RoutedEventArgs());
        Options.Light=true;
        ApplyColors();
        BuildNav();
        BuildModes();
        SetMode(Mode.Agent);
        ShowPage("Asistente");
        Render("clara");
    }
}
