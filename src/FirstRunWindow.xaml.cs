using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Orbita;

internal partial class FirstRunWindow : Window
{
    private readonly MainWindow host;
    private readonly Preferences options;
    private readonly FirstRunDraft draft;
    private readonly bool testing;
    private Personalization Values=>draft.Values;
    private int Step=>draft.LastStep;
    private readonly bool repeat;
    private readonly bool initialWake;
    private readonly bool? initialStartup;
    private bool wakeVerified,busy,closed;
    private string chatError="",webError="",notice="";
    private Action? confirm;
    private IInputElement? returnFocus;
    internal bool Finished {get;private set;}
    internal bool Skipped {get;private set;}
    internal bool WakeRequested=>!Skipped&&(draft.Wake??initialWake);

    internal FirstRunWindow(MainWindow host,Preferences options,bool testing=false)
    {
        this.host=host;this.options=options;this.testing=testing;
        repeat=options.OnboardingStatus!=FirstRunStatus.Pending;
        draft=FirstRunDraft.Begin(options);
        initialWake=!testing&&LiveSettings.WakeEnabled;
        initialStartup=testing?false:LoginStartup.Read();
        InitializeComponent();
        Language=System.Windows.Markup.XmlLanguage.GetLanguage("es-PE");
        if(SystemParameters.HighContrast||repeat&&options.Light)SetPalette(SystemParameters.HighContrast);
        AddOrbits();
        if(!testing)
        {
            SourceInitialized+=(_,_)=>ResizeToWorkArea();
            DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(()=>ResizeToWorkArea());
            if(!repeat&&Environment.GetEnvironmentVariable("ORBITA_SETUP_CENTER")?.Split(',') is [var left,var top]&&
                int.TryParse(left,out int x)&&int.TryParse(top,out int y))
            {
                WindowStartupLocation=WindowStartupLocation.Manual;
                Loaded+=(_,_)=>ResizeToWorkArea(new(x,y));
                Environment.SetEnvironmentVariable("ORBITA_SETUP_CENTER",null);
            }
        }
        RenderStep(Math.Clamp(Step,1,5),false);
        Loaded+=(_,_)=>Headline.Focus();
        Activated+=async (_,_)=>{
            if(testing||!host.WebLinked||busy)return;
            await host.CheckGemini();
            if(!host.WebLinked&&!closed&&Step==4)
            {
                webError="Pestaña cerrada o distinta. Abre otro chat nuevo y vincúlalo.";
                Connections();
            }
        };
    }
    private void ResizeToWorkArea(System.Drawing.Point? center=null)
    {
        var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var screen=center.HasValue?System.Windows.Forms.Screen.FromPoint(center.Value):System.Windows.Forms.Screen.FromHandle(handle);
        var area=screen.WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        Width=Math.Min(656,area.Width/dpi.DpiScaleX-8);
        Height=Math.Min(516,area.Height/dpi.DpiScaleY-8);
        if(center is not {} at)return;
        int w=(int)Math.Round(Width*dpi.DpiScaleX),h=(int)Math.Round(Height*dpi.DpiScaleY);
        Native.SetWindowPos(handle,0,Math.Clamp(at.X-w/2,area.Left,area.Right-w),
            Math.Clamp(at.Y-h/2,area.Top,area.Bottom-h),0,0,0x15);
    }
    private void SetPalette(bool high)
    {
        Artwork.Visibility=Visibility.Collapsed;
        void Set(string key,Brush brush,string light)=>Resources[key]=high?brush:OrbitGlyph.ColorBrush(light);
        Set("Base",SystemColors.WindowBrush,"#F1F6FA");
        Set("Field",SystemColors.WindowBrush,"#FFFFFF");
        Set("Line",SystemColors.WindowTextBrush,"#A3B5C0");
        Set("Ink",SystemColors.WindowTextBrush,"#111820");
        Set("Muted",SystemColors.WindowTextBrush,"#354956");
        Set("OnAccent",SystemColors.HighlightTextBrush,"#FFFFFF");
        Set("Accent",SystemColors.HighlightBrush,"#00665A");
        Set("Selected",SystemColors.WindowBrush,"#CEEEE8");
        Set("Hover",SystemColors.WindowBrush,"#E3EAF0");
        Set("Focus",SystemColors.WindowTextBrush,"#5939A4");
        Set("Primary",SystemColors.HighlightBrush,"#00665A");
        Set("Lens",SystemColors.WindowBrush,"#DBE6ED");
        Set("Error",SystemColors.WindowTextBrush,"#A91D40");
    }
    private void AddOrbits()
    {
        var spectrum=new LinearGradientBrush(Color.FromRgb(134,247,220),Color.FromRgb(180,159,255),0);
        var line=OrbitGlyph.ColorBrush("#1AA5C1CE");
        bool animate=Motion.Enabled&&!testing&&!SystemParameters.HighContrast;
        void Ring(Grid parent,int i,double diameter,bool small)
        {
            double w=small?2:2.4+i*.32;
            var arc=new Ellipse{Width=diameter,Height=diameter,Margin=new(small?0:-140),StrokeThickness=w,Stroke=spectrum,
                Opacity=small?.55:.73,StrokeDashCap=PenLineCap.Round,StrokeDashOffset=i*39/w,
                StrokeDashArray=new DoubleCollection((small?new double[]{3,20,4,34,2,19}:
                    [5,47,3,53,8,30,5,78,8,37]).Select(n=>n/w))};
            parent.Children.Add(arc);
            if(animate)
            {
                double length=arc.StrokeDashArray.Sum();
                arc.BeginAnimation(Shape.StrokeDashOffsetProperty,new DoubleAnimation(arc.StrokeDashOffset,
                    arc.StrokeDashOffset+(i%2==0?length:-length),TimeSpan.FromSeconds(length*w/(small?16:12)))
                    {RepeatBehavior=RepeatBehavior.Forever});
            }
        }
        if(Artwork.Visibility==Visibility.Visible)
            for(int i=0;i<6;i++)
            {
                int d=504+46*i;
                Rings.Children.Add(new Ellipse{Width=d,Height=d,Margin=new(-140),Stroke=line,StrokeThickness=.7});
                Ring(Rings,i,d,false);
            }
        for(int i=0;i<3;i++)Ring(Symbol,i,108+14*i,true);
        for(int i=0;i<2;i++)
            LogoOrbit.Children.Add(new Ellipse{Width=86,Height=48,Stroke=SystemParameters.HighContrast?SystemColors.WindowTextBrush:spectrum,
                StrokeThickness=6,RenderTransformOrigin=new(.5,.5),RenderTransform=new RotateTransform(i*90)});
        if(animate)Spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(28,388,TimeSpan.FromSeconds(35))
            {RepeatBehavior=RepeatBehavior.Forever});
        for(int i=0;i<5;i++)Steps.Children.Add(new Border{Width=16,Height=3,CornerRadius=new(2),Margin=new(3,0,3,0)});
    }

    private static readonly (string Heading,string Intro)[] Pages=[
        ("Bienvenido a Órbita","Elige cómo quieres que me dirija a ti."),
        ("¿Para qué usarás Órbita?","Elige una o varias opciones para personalizar tus sugerencias."),
        ("¿Cómo prefieres las respuestas?","Prueba un estilo y elige cómo quieres empezar."),
        ("Conecta tus cuentas","Puedes empezar con un servicio y añadir otros más tarde."),
        ("Órbita en Windows","Activa solo las funciones que quieras utilizar.")];

    internal void RenderStep(int step,bool move=true)
    {
        int before=Step;
        draft.LastStep=step;
        for(int i=0;i<5;i++)((Border)Steps.Children[i]).SetResourceReference(BackgroundProperty,i<step?"Accent":"Line");
        Progress.Text=step+" de 5";
        bool welcome=step==1;
        double size=welcome?.69:.43;
        double old=LogoScale.ScaleX;
        LogoScale.ScaleX=LogoScale.ScaleY=size;
        double height=LogoSpace.Height;
        LogoSpace.Height=welcome?113:72;
        if(move&&Motion.Enabled&&old!=size)
        {
            LogoScale.BeginAnimation(ScaleTransform.ScaleXProperty,Motion.Tween(old,size,250));
            LogoScale.BeginAnimation(ScaleTransform.ScaleYProperty,Motion.Tween(old,size,250));
            LogoSpace.BeginAnimation(HeightProperty,Motion.Tween(height,LogoSpace.Height,250));
        }
        Headline.FontSize=welcome?30:26;
        Headline.Text=Pages[step-1].Heading;
        Lead.Text=Pages[step-1].Intro;
        Lead.Margin=new(0,4,0,welcome||step is 2 or 4?18:10);
        Back.Visibility=welcome?Visibility.Collapsed:Visibility.Visible;
        Skip.Visibility=welcome?Visibility.Visible:Visibility.Collapsed;
        Skip.Content=repeat?"Cancelar":"Omitir configuración";
        Next.Content=step==5?"Entrar a Órbita":"Continuar";
        Fields.Children.Clear();
        switch(step)
        {
            case 1: ProfilePage();break;
            case 2: GoalsPage();break;
            case 3: Responses();break;
            case 4: Connections();break;
            case 5: WindowsPage();break;
        }
        Scroll.ScrollToTop();
        if(move)
        {
            Motion.Enter(Body,y:before>step?-8:8);
            Headline.Focus();
        }
    }

    private static TextBlock Label(string text,string color="Ink",double size=13,bool bold=false)
    {
        var label=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
        label.SetResourceReference(TextBlock.ForegroundProperty,color);
        return label;
    }
    private static void Add(Panel panel,FrameworkElement item,double bottom=0)
    {
        item.Margin=new(0,0,0,bottom);
        panel.Children.Add(item);
    }
    private static ComboBox Picker(string title,string[] labels,int index,Action<int> change)
    {
        var box=new ComboBox{ItemsSource=labels,SelectedIndex=Math.Max(0,index)};
        AutomationProperties.SetName(box,title);
        box.ToolTip=box.SelectedItem;
        box.SelectionChanged+=(_,_)=>{if(box.SelectedIndex>=0){box.ToolTip=box.SelectedItem;change(box.SelectedIndex);}};
        return box;
    }
    private static string ZoneLabel(TimeZoneInfo zone,bool local)
    {
        var offset=zone.GetUtcOffset(DateTimeOffset.UtcNow);
        string utc="UTC"+(offset<TimeSpan.Zero?"−":"+")+Math.Abs(offset.Hours)+(offset.Minutes==0?"":":"+Math.Abs(offset.Minutes).ToString("00"));
        string place=Regex.Replace(zone.DisplayName,@"^\(UTC[^)]*\)\s*","");
        if(local&&place.Contains("Lima")&&RegionInfo.CurrentRegion.TwoLetterISORegionName=="PE")place="Lima";
        return local?$"{place} · {utc} (Windows)":$"{utc} · {place}";
    }
    private void ProfilePage()
    {
        var title=Label("¿Cómo quieres que te llame? ","Ink",13,true);
        title.Inlines.Add(new System.Windows.Documents.Run("· Opcional"){Foreground=(Brush)Resources["Muted"],FontWeight=FontWeights.Normal});
        Add(Fields,title,7);
        var name=new TextBox{Text=Values.DisplayName};
        var hint=Label("Nombre o apodo","Muted",14);
        hint.Margin=new(13,0,0,0);hint.VerticalAlignment=VerticalAlignment.Center;hint.IsHitTestVisible=false;
        hint.Visibility=name.Text==""?Visibility.Visible:Visibility.Hidden;
        AutomationProperties.SetName(name,"Nombre o apodo opcional");
        name.TextChanged+=(_,_)=>{Values.DisplayName=name.Text;hint.Visibility=name.Text==""?Visibility.Visible:Visibility.Hidden;};
        Add(Fields,new Grid{Children={name,hint}},15);
        var row=new Grid();
        row.ColumnDefinitions.Add(new(){Width=new(47,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new(){Width=new(53,GridUnitType.Star)});
        void Put(int index,string text,ComboBox box)
        {
            var group=new StackPanel{Margin=index==0?new(0,0,6,0):new(6,0,0,0)};
            Add(group,Label(text,"Ink",13,true),7);
            group.Children.Add(box);Grid.SetColumn(group,index);row.Children.Add(group);
        }
        string[] ids=["auto","es","en","pt","fr","it","de","ja","zh"];
        var labels=ids.Select(id=>{
            string name=Personalization.LanguageName(id);
            return CultureInfo.CurrentUICulture.TextInfo.ToTitleCase(name)+(id=="auto"?" · Windows":"");
        }).ToArray();
        Put(0,"Idioma de respuesta",Picker("Idioma de respuesta",labels,Array.IndexOf(ids,Values.ReplyLanguage),i=>Values.ReplyLanguage=ids[i]));
        var zones=TimeZoneInfo.GetSystemTimeZones();
        var names=zones.Select(z=>ZoneLabel(z,false)).Prepend(ZoneLabel(TimeZoneInfo.Local,true)).ToArray();
        int selected=zones.ToList().FindIndex(z=>z.Id==Values.TimeZoneId)+1;
        Put(1,"Zona horaria",Picker("Zona horaria",names,selected,i=>Values.TimeZoneId=i==0?"":zones[i-1].Id));
        Add(Fields,row,12);
        Add(Fields,Label("Puedes cambiar estas preferencias después en Ajustes.","Muted",12));
    }
    private void Choices(string[] labels,bool many,Func<string,bool> chosen,Action<string> change)
    {
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new());
        var buttons=new List<ToggleButton>();
        for(int i=0;i<labels.Length;i++)
        {
            string text=labels[i];
            if(i%2==0)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            bool span=i==labels.Length-1&&i%2==0;
            ToggleButton b=many?new CheckBox():new RadioButton{Tag="Single",GroupName="Estilo"};
            b.Template=(ControlTemplate)Resources["Choice"];b.Content=text;b.FontSize=14;
            b.IsChecked=chosen(text);b.MinHeight=many?46:41;
            b.Margin=new(i%2==1?4:0,0,i%2==0&&!span?4:0,many?9:8);
            Grid.SetColumn(b,i%2);Grid.SetRow(b,i/2);if(span)Grid.SetColumnSpan(b,2);
            b.Click+=(_,_)=>{
                change(text);
                foreach(var other in buttons)other.IsChecked=chosen((string)other.Content);
            };
            buttons.Add(b);grid.Children.Add(b);
        }
        Add(Fields,grid);
    }
    private void GoalsPage()
    {
        var sample=Label("","Muted",12);
        void Preview()
        {
            sample.Inlines.Clear();
            sample.Inlines.Add(new System.Windows.Documents.Run("Primera sugerencia   "){Foreground=(Brush)Resources["Accent"],FontWeight=FontWeights.SemiBold});
            sample.Inlines.Add(Values.Suggestions().FirstOrDefault().Prompt??Personalization.Topics[^1].Prompt);
        }
        Choices(Personalization.Topics.Select(t=>t.Name).ToArray(),true,Values.Goals.Contains,name=>{Values.ToggleGoal(name);Preview();});
        Preview();Add(Fields,sample);
    }
    private void Responses()
    {
        var sample=Label("");
        void Example(string name)
        {
            Values.ResponseStyle=name;
            sample.Text=Personalization.Styles.First(s=>s.Name==name).Example;
        }
        Choices(Personalization.Styles.Select(s=>s.Name).ToArray(),false,n=>n==Values.ResponseStyle,Example);
        Example(Values.ResponseStyle);
        var tip=new Border{Child=sample,CornerRadius=new(0,9,9,0),BorderThickness=new(2,0,0,0),Padding=new(10,6,8,6),MinHeight=50};
        tip.SetResourceReference(Border.BorderBrushProperty,"Accent");
        tip.SetResourceReference(Border.BackgroundProperty,"Field");
        sample.VerticalAlignment=VerticalAlignment.Center;
        Add(Fields,tip,7);Add(Fields,Label("Modo inicial","Ink",13,true),4);
        var group=new UniformGrid{Rows=1};
        var help=Label("","Muted",12);
        (Mode Id,string Name,string Help)[] modes=[
            (Mode.Agent,"Agente","Haz preguntas o pide ayuda con una tarea."),
            (Mode.Look,"Ver pantalla","Elige una ventana o un recorte cuando quieras consultarlo."),
            (Mode.Guide,"Guía","Localiza un control y decide cuándo pulsarlo.")];
        foreach(var item in modes)
        {
            var radio=new RadioButton{Content=item.Name,GroupName="Modo",Template=(ControlTemplate)Resources["Mode"]};
            radio.Checked+=(_,_)=>{Values.InitialMode=item.Id;help.Text=item.Help;};
            radio.IsChecked=item.Id==Values.InitialMode;
            group.Children.Add(radio);
        }
        var lens=new Border{Child=group,CornerRadius=new(21),Padding=new(4),MinHeight=42,BorderThickness=new(1)};
        lens.SetResourceReference(Border.BorderBrushProperty,"Line");lens.SetResourceReference(Border.BackgroundProperty,"Lens");
        Add(Fields,lens,7);Add(Fields,help);
    }

    private static StackPanel TextPair(string title,string detail,bool error=false)
    {
        var panel=new StackPanel();
        Add(panel,Label(title,"Ink",14,true),2);Add(panel,Label(detail,error?"Error":"Muted",12));
        return panel;
    }
    private Button ActionButton(string text,Action action)
    {
        var b=new Button{Content=text,FontSize=12,Padding=new(12,4,12,4)};
        b.SetResourceReference(BorderBrushProperty,"Line");
        b.Click+=(_,_)=>action();
        return b;
    }
    private void Connections()
    {
        Fields.Children.Clear();
        bool waiting=host.Connecting;
        void Row(string name,string message,string caption,Action action,bool active=false,bool error=false)
        {
            var button=ActionButton(caption,action);
            button.IsEnabled=!active&&(!waiting||name=="ChatGPT")&&!busy;
            AutomationProperties.SetName(button,caption+" · "+name);
            button.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(button,Dock.Right);
            var text=TextPair(name,message,error);
            text.Margin=new(0,0,8,0);
            var card=new Border{MinHeight=59,Padding=new(12,7,12,7),BorderThickness=new(1),CornerRadius=new(11),
                Child=new DockPanel{VerticalAlignment=VerticalAlignment.Center,Children={button,text}}};
            card.SetResourceReference(Border.BackgroundProperty,"Field");
            card.SetResourceReference(Border.BorderBrushProperty,active?"Accent":"Line");
            Add(Fields,card,8);
        }
        if(waiting)Row("ChatGPT","Esperando al navegador…","Cancelar",host.CancelLogin);
        else if(host.ChatReady)Row("ChatGPT","Plan confirmado para esta sesión.","Activo",()=>{},true);
        else if(host.CanApprove)Row("ChatGPT","Sesión iniciada · falta confirmar uso.","Confirmar uso",()=>
            Ask("Solo cuota incluida","Órbita no puede verificar tus límites. Comprueba en ChatGPT que los créditos adicionales estén desactivados. En Business, pide al administrador que desactive el uso de créditos. Al confirmar, activarás esta cuenta durante la sesión.",
                "Confirmo que están desactivados",()=>{host.ApproveChat();Connections();}));
        else Row("ChatGPT",chatError==""?"Autoriza tu cuenta en el navegador.":chatError,
            host.ChatSignedIn?"Reintentar":"Iniciar sesión",async ()=>{
                if(testing)return;
                var login=host.SignIn();
                Connections();
                chatError=await login;
                if(!closed&&Step==4)Connections();
            },error:chatError!="");
        Row("Gemini web",host.WebLinked?"Elige Gemini web en el selector y mantén visible la pestaña.":busy?"Comprobando la pestaña…":
            webError==""?"Experimental · Requiere una pestaña visible.":webError,
            host.WebLinked?"Vinculado":"Vincular",()=>Ask("Vincular Gemini web",
            "Abre un chat nuevo de Gemini en Chrome o Edge y deja la pestaña visible. Órbita podrá enviar texto y leer las respuestas de esa pestaña mediante accesibilidad.",
            "Vincular",async ()=>{
                if(testing)return;
                busy=true;Connections();
                await host.LinkGemini(true);
                busy=false;
                webError=host.WebLinked?"":"Abre un chat nuevo en Chrome o Edge y pulsa Vincular.";
                if(!closed&&Step==4)Connections();
            }),host.WebLinked,webError!="");
        Row("Claude API",host.ClaudeReady?"Activa durante esta sesión. Elige su modelo en el selector.":"Clave de Anthropic · Puede generar cargos.",
            host.ClaudeReady?"Activa":"Conectar API",()=>{if(!testing)host.AddApi("Claude",setup:this);Connections();},host.ClaudeReady);
        Add(Fields,Label("Gemini API · Pendiente de habilitación. "+(host.HasModel?"Gestiona tus conexiones en Modelos.":
            "Sin cuenta puedes crear listas y organizar tareas en Espacio local."),"Muted",12));
        Next.Content=host.HasModel?"Continuar":"Continuar sin cuenta";
        Next.IsEnabled=Back.IsEnabled=!waiting;
    }
    private void WindowsPage()
    {
        Fields.Children.Clear();
        CheckBox Switch(string title,string detail,bool value)
        {
            var check=new CheckBox{Content=TextPair(title,detail),IsChecked=value,Template=(ControlTemplate)Resources["Switch"],MinHeight=53};
            AutomationProperties.SetName(check,title);AutomationProperties.SetHelpText(check,detail);
            Add(Fields,check,6);
            return check;
        }
        var wake=Switch("Di «Órbita»","Escucha local al abrir el panel. Di «Apaga el micrófono» para parar.",draft.Wake??initialWake);
        wake.Click+=(_,_)=>{
            if(wake.IsChecked!=true){draft.Wake=false;wakeVerified=false;return;}
            wake.IsChecked=false;
            ExplainWake();
        };
        var login=Switch("Iniciar con Windows","Al iniciar sesión, Órbita queda en la bandeja.",draft.WindowsStartup??initialStartup==true);
        login.IsEnabled=initialStartup.HasValue;
        login.Click+=(_,_)=>draft.WindowsStartup=login.IsChecked==true;
        var compact=Switch("Empezar en modo compacto","Muestra una cápsula flotante al terminar el tutorial.",Values.StartCompact);
        compact.Click+=(_,_)=>Values.StartCompact=compact.IsChecked==true;
        string[] channels=["Elegir canal","YouTube","TikTok","Instagram","X (Twitter)","Reddit","Discord","Buscador",
            "Microsoft Store","GitHub","Recomendación","Otro","Prefiero no responder"];
        var other=new TextBox{Text=Values.OtherChannel??"",MaxLength=64,Height=30};
        var hint=Label("Especifica el canal, si quieres","Muted",12);
        hint.VerticalAlignment=VerticalAlignment.Center;hint.Margin=new(12,0,0,0);hint.IsHitTestVisible=false;
        var extra=new Grid{Children={other,hint}};
        AutomationProperties.SetName(other,"Otro canal opcional");
        void Extra()
        {
            extra.Visibility=Values.Channel=="Otro"?Visibility.Visible:Visibility.Collapsed;
            hint.Visibility=other.Text==""?Visibility.Visible:Visibility.Hidden;
        }
        other.TextChanged+=(_,_)=>{Values.OtherChannel=other.Text.Trim();Extra();};
        var channel=Picker("¿Cómo conociste Órbita? Opcional",channels,Array.IndexOf(channels,Values.Channel),i=>{
            Values.Channel=i==0?null:channels[i];
            if(Values.Channel!="Otro")other.Clear();
            Extra();
        });
        channel.Width=156;channel.Height=34;DockPanel.SetDock(channel,Dock.Right);
        var row=new DockPanel{Children={channel,TextPair("¿Cómo conociste Órbita?","Opcional · Se guarda solo en este equipo.")}};
        Add(Fields,new Border{Child=row,Padding=new(0,6,0,0),BorderThickness=new(0,1,0,0),BorderBrush=(Brush)Resources["Line"]},4);
        Extra();Add(Fields,extra);
        if(!initialStartup.HasValue)Add(Fields,Label("Windows no permitió consultar el inicio automático.","Error",12));
    }
    private void ExplainWake()=>Ask("Activación por voz",
        "El micrófono quedará escuchando en este equipo al abrir Órbita. La detección es local. Las preguntas pueden enviarse como texto a ChatGPT o a Gemini web, según tu configuración. Di “Apaga el micrófono” para detener la escucha.",
        "Activar",async ()=>{
            if(testing)return;
            SetBusy(true);
            string error=await Task.Run(()=>LocalConversation.CheckWake(options.Microphone));
            if(closed)return;
            SetBusy(false);
            draft.Wake=wakeVerified=error=="";
            WindowsPage();
            if(error!="")Ask("La voz sigue apagada",error+" Puedes seguir sin micrófono.","Abrir ajustes",()=>{
                try{Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone"){UseShellExecute=true});}
                catch{Error("Abre Configuración → Privacidad y seguridad → Micrófono en Windows.");}
            },"Continuar");
        });
    private void SetBusy(bool state)
    {
        busy=state;
        Next.IsEnabled=Back.IsEnabled=Fields.IsEnabled=!state;
        Lead.Text=state?"Comprobando el micrófono…":Pages[Step-1].Intro;
    }
    private void Ask(string title,string text,string action,Action confirmed,string cancel="Ahora no")
    {
        confirm=confirmed;
        returnFocus=Keyboard.FocusedElement;
        Question.Text=title;Explanation.Text=text;
        Accept.Content=new TextBlock{Text=action,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,FontSize=12};
        AutomationProperties.SetName(Accept,action);
        Decline.Content=cancel;
        Next.IsDefault=false;
        Scroll.IsEnabled=Back.IsEnabled=Skip.IsEnabled=Next.IsEnabled=false;
        Shade.Visibility=Visibility.Visible;Motion.Enter(Shade,ms:Transitions.Quick);
        Decline.Focus();
    }
    private void Error(string text)=>Ask("No se pudo guardar",text,"Entendido",()=>{});
    private void CloseQuestion(object sender,RoutedEventArgs e)
    {
        confirm=null;Shade.Visibility=Visibility.Collapsed;
        Scroll.IsEnabled=Back.IsEnabled=Skip.IsEnabled=Next.IsEnabled=Next.IsDefault=true;
        returnFocus?.Focus();
    }
    private void Confirm(object sender,RoutedEventArgs e)
    {
        var action=confirm;
        CloseQuestion(sender,e);
        action?.Invoke();
    }
    private void GoBack(object sender,RoutedEventArgs e)=>RenderStep(Step-1);
    private void SkipSetup(object sender,RoutedEventArgs e)
    {
        if(repeat){Skipped=true;Close();}
        else Finish(true);
    }
    private void Forward(object sender,RoutedEventArgs e)
    {
        if(Step<5){RenderStep(Step+1);return;}
        // A saved draft is not microphone consent for this process.
        if(draft.Wake==true&&!initialWake&&!wakeVerified)
        {
            draft.Wake=false;WindowsPage();ExplainWake();return;
        }
        Finish(false);
    }
    private void ApplyWindows()
    {
        if(draft.WindowsStartup is bool login&&login!=initialStartup&&!LoginStartup.Set(login))
        {
            draft.WindowsStartup=LoginStartup.Read()??false;
            notice="Windows no permitió cambiar el inicio automático. Revisa Ajustes.";
        }
        if(draft.Wake is not bool wake||wake==initialWake)return;
        try{LiveSettings.SetWake(wake);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {notice+=" No se pudo cambiar la activación por voz. Revisa los permisos de Órbita.";}
    }
    private void Finish(bool skip)
    {
        var old=options.Personal;
        var status=options.OnboardingStatus;
        var tutorial=options.TutorialStatus;
        int version=options.OnboardingVersion;
        draft.Complete(options,skip);
        if(!Save())
        {
            options.Personal=old;options.OnboardingStatus=status;
            options.TutorialStatus=tutorial;options.OnboardingVersion=version;
            options.OnboardingDraft=draft;
            return;
        }
        if(!testing&&!skip)ApplyWindows();
        Finished=true;Skipped=skip;Close();
    }
    internal string Notice=>notice;
    private bool Save()
    {
        try{host.Persist();return true;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {Error("Comprueba el espacio y los permisos de la carpeta del perfil y vuelve a intentarlo.");return false;}
    }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if(!Finished)
        {
            options.OnboardingDraft=Skipped?null:draft;
            if(!Save()){e.Cancel=true;return;}
        }
        closed=true;
        if(!testing&&host.Connecting)host.CancelLogin();
        base.OnClosing(e);
    }
    private void WindowKey(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Escape||Keyboard.FocusedElement is ComboBox{IsDropDownOpen:true})return;
        e.Handled=true;
        if(confirm!=null)CloseQuestion(this,e);
        else Close();
    }
    private void DragTitle(object sender,MouseButtonEventArgs e)
    {
        if(e.LeftButton==MouseButtonState.Pressed&&e.OriginalSource is DockPanel or TextBlock or Border)DragMove();
    }
    private void MinimizeWindow(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void CloseWindow(object sender,RoutedEventArgs e)=>Close();
}
