using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using NAudio.Wave;

namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task CheckIsland(string output)
    {
        int voice=0,mute=0,stops=0,open=0;
        string sent="";
        var island=new Pill(()=>open++,()=>voice++,()=>stops++,()=>{}){ReducedMotion=true,
            Submit=s=>{sent=s;return true;},Mute=()=>mute++};
        FrameworkElement content=(FrameworkElement)island.Content;
        void Render(string name)
        {
            var image=OrbitGlyph.Render(content,(int)island.Width,(int)island.Height);
            OrbitGlyph.Export(image,Path.Combine(output,name+".png"));
        }
        static IEnumerable<T> Find<T>(DependencyObject root)
        {
            if(root is T element)yield return element;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
        }
        void Tap(string button)=>Find<Button>(content).Single(x=>AutomationProperties.GetName(x)==button)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            island.SpeakState(LocalConversation.Standby,false);
            Render("Espera");
            Check("Isla en reposo sin robar foco",!island.ShowActivated&&!island.IsVisible&&!island.Expanded&&island.Height<=45);
            Tap("Conversar sin decir Órbita");
            Check("Pulsar al esperar inicia voz",voice==1&&mute==0);
            island.Compact(true);
            island.SpeakState("Escuchando",false);
            island.Caption("¿Cómo va la revisión?","Dos de tres agentes terminaron. Te aviso cuando acabe el último.");
            island.Update("Revisando el informe · 2 de 3",Phase.Thinking,true);
            for(int i=0;i<25;i++)island.Level((float)(.08+.16*Math.Sin(i*.4)*Math.Sin(i*.4)));
            Render("Conversando");
            island.CheckResize(output,Check);
            Check("Voz y progreso simultáneos",island.Expanded&&island.Height>=135&&island.Width>=400);
            Tap("Silenciar micrófono");
            Check("Silenciar conserva la tarea",mute==1&&stops==0);
            Tap("Detener tarea");
            Check("Detener conserva la voz",mute==1&&stops==1);
            var box=Find<TextBox>(content).Single();
            box.Text="  Ahora resume el resultado  ";
            island.Send();
            Check("Texto en la isla",sent=="Ahora resume el resultado"&&!island.HasDraft);
            island.SpeakState("",true);
            island.Update("Órbita",Phase.Idle,false);
            Render("Compacta");
            Tap("Contraer isla");
            Check("Contraer conserva modo compacto",!island.Expanded&&open==0);
            island.Update("Confirma el destino",Phase.Reviewing,true);
            Tap("Abrir panel");
            Check("Revisión desde la isla",open==1&&island.Expanded);
        }
        finally{island.Close();}
        using(var window=new MainWindow(new Vault(Path.Combine(output,"movimiento-perfil")),true))
            window.CheckTransitions(output,Check);
        Check("Nombre y solicitud juntos",LocalConversation.WithoutName("¡Órbita, abre la calculadora!")=="abre la calculadora!");
        Check("Acción explícita y conversación",LocalConversation.IsDesktopRequest("abre la calculadora")&&
            !LocalConversation.IsDesktopRequest("¿Cómo se abre la calculadora?"));
        var mock=new LiveLink{Caption=(_,_)=>{},Action=(_,_)=>Task.FromResult<string?>(null),Model=()=>null};
        var wave=new BufferedWaveProvider(new WaveFormat(16000,16,1));
        var monitor=new VoiceMonitor(wave,mock);
        var noise=new byte[640];var other=new byte[640];
        var rng=new Random(777);
        rng.NextBytes(noise);rng.NextBytes(other);
        wave.AddSamples(noise,0,noise.Length);
        monitor.Read(new byte[640],0,640);
        Check("Se rechaza eco y pasa otra señal",monitor.Match(noise)&&!monitor.Match(other)&&mock.Playback>0);
        var blocked=new ProviderAccess{Service="Gemini",Key=""};
        try{await blocked.Discover(default);Check("Gemini bloqueado",false);}
        catch(InvalidOperationException e){Check("Gemini no llama la API",e.Message.Contains("desactivada"));}
        Check("Gemini solo en su origen y ruta",GeminiWeb.PathOf(GeminiWeb.Home)=="/app"&&
            GeminiWeb.PathOf("https://gemini.google.com/u/1/app/abcd")=="/u/1/app/abcd"&&
            new[]{"http://gemini.google.com/app","https://gemini.google.com.example.org/app","https://example.org@gemini.google.com/app",
                "https://gemini.google.com:8443/app","https://gemini.google.com/login","https://gemini.google.com/app?authuser=2"}
                .All(address=>GeminiWeb.PathOf(address)==null));
        Check("Gemini rechaza cambios de chat y cuenta",GeminiWeb.SameChat("/app","/app/1",0)&&
            !GeminiWeb.SameChat("/app/1","/app/2",1)&&!GeminiWeb.SameChat("/app","/u/2/app/1",0));
        Check("Gemini requiere elección explícita",Routing.Resolve(new(),"hola",["GPT:x",GeminiWeb.Id],new()).Id=="GPT:x"&&
            Routing.Resolve(new(GeminiWeb.Id),"hola",["GPT:x",GeminiWeb.Id],new()).Id==GeminiWeb.Id);
        Check("Delegación por voz reconocida",Team.Explicit("Trabaja en equipo. Revisa el informe."));
        await LocalVoiceProbe.CheckStream();
        Check("Lectura progresiva, interrupción y descarte",true);
    }
}

internal sealed partial class Pill
{
    internal void CheckResize(string output,Action<string,bool> check)
    {
        var large=targetSize;
        var small=new Size(282,42);
        ResizeTo(small,true);
        DrawSize(.15);
        var middle=face.Width;
        ResizeTo(large,true);
        DrawSize(0);
        check("Inversión sin salto",middle>small.Width&&middle<large.Width&&Math.Abs(face.Width-middle)<.01);
        ResizeTo(small,false);
        ResizeTo(large,true);
        double last=face.Height;
        bool grows=true;
        for(int i=0;i<=10;i++)
        {
            DrawSize(i/10d);
            grows&=face.Height>=last&&face.Height<=large.Height;
            last=face.Height;
            var image=OrbitGlyph.Render((FrameworkElement)Content,(int)Width,(int)Height);
            OrbitGlyph.Export(image,Path.Combine(output,$"Apertura-{i:00}.png"));
        }
        FinishResize();
        check("Isla centrada y expansión monotónica",grows&&Height==large.Height&&face.Width==Width&&resizing==null);
    }
}

internal partial class MainWindow
{
    internal void CheckTransitions(string output,Action<string,bool> check)
    {
        if(!testing)throw new InvalidOperationException();
        var sample=new Border();
        Motion.Enter(sample,y:8);
        check("Reducir movimiento omite las animaciones",!sample.HasAnimatedProperties&&sample.RenderTransform==Transform.Identity);
        Motion.Reduced=false;
        if(Motion.Enabled)
        {
            Motion.Menu(sample,true);
            check("Menú anclado a su botón",sample.RenderTransformOrigin.Y==1&&sample.HasAnimatedProperties);
        }
        var change=OpenTeam("Equipo en vivo",[("Investigación","Comparar los enfoques","Gemini"),("Redacción","Preparar el borrador","ChatGPT")]);
        change(0,WorkerState.Active);change(1,WorkerState.Done);
        check("Animación solo en agentes activos",lanes[0].Pointer.HasAnimatedProperties==Motion.Enabled&&!lanes[1].Pointer.HasAnimatedProperties);
        Motion.Reduced=true;RefreshPointers();
        check("Detener movimiento durante la tarea",!lanes.Any(l=>l.Pointer.HasAnimatedProperties)&&teamDone==1);
        CloseTeam();
        ShowPage("Modelos");
        OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)Content,1080,746),Path.Combine(output,"Modelos.png"));
        check("Navegación sin abrir ventanas ni cuentas",!IsVisible&&section=="Modelos"&&Page.Children.Count>0);
    }
}
