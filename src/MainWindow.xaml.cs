using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Orbita;

internal partial class MainWindow : Window, IAssistantView, IDisposable
{
    private readonly Vault vault;
    private Profile Profile => vault.Data;
    private Preferences Options => Profile.Options;
    private readonly Brain brain=new();
    private readonly Speaker speech=new();
    private readonly Microphone recorder=new();
    private readonly Task<List<Installed>> apps;
    private readonly Agent agent;
    private readonly bool testing;
    private readonly DispatcherTimer pulse=new() { Interval=TimeSpan.FromMilliseconds(75) };
    private readonly DispatcherTimer upkeep=new() { Interval=TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer notification=new() { Interval=TimeSpan.FromSeconds(5) };
    private readonly Dictionary<string,Button> menus=[];
    private readonly Dictionary<Mode,Button> switches=[];
    private readonly Dictionary<int,(string Name,int Key)> shortcuts=[];
    private HwndSource? source;
    private Forms.NotifyIcon? tray;
    private Pill? pill;
    private Marker? marker;
    private WindowRef? latest, pinned, lastTarget;
    private bool destinationLoading, quitting, disposed, compactMode;
    private Mode mode=Mode.Agent;
    private Phase phase;
    private string section="Asistente";
    private string latestStatus="";
    private readonly System.Windows.Media.FontFamily icons=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private string? draft;
    private string recentText="";
    private string previous="";
    private string lastRequest="";
    private string[] labels=["Agente","Dictado","Ver pantalla","Guía"];
    private long lastPillMessage;
    private CancellationTokenSource? work;
    private TaskCompletionSource<string>? approval;
    private bool wentBack;
    private Clip? retryAudio;
    private Mode recordingMode;
    private WindowRef? voiceWindow;
    private Field? voiceField;
    private Task<Field?>? readingField;
    private int heldKey;
    private bool pushHold, awaitingDouble, previewBusy, ending;
    private long startTicks,nextPreview;
    private string transcript="";
    private string pageFilter="";

    public MainWindow(Vault storage,bool diagnostics)
    {
        testing=diagnostics;
        vault=storage;
        Motion.Reduced=testing||Options.ReducedMotion;
        Motion.Install();
        InitializeComponent();
        ConnectGlass();
        DataObject.AddPastingHandler(ComposerText,PasteReference);
        Language=System.Windows.Markup.XmlLanguage.GetLanguage("es-PE");
        apps=testing?Task.FromResult(new List<Installed>()):Task.Run(Catalog.Discover);
        agent=new Agent(this,Profile,brain,apps);
        Destination.Items.Add("Última ventana activa");
        Destination.SelectedIndex=0;
        ApplyColors();
        BuildNav();
        BuildModes();
        if(!testing)apis.AddRange(ProviderAccess.Saved());
        DrawModels();
        ShowPage("Asistente");
        SetMode(Options.Personal.InitialMode);
        PlaceModes();
        pulse.Tick+=Pulse;
        upkeep.Tick+=Upkeep;
        notification.Tick+=(_,_)=>ClearNotice();
    }

    private bool quietSession;
    public void Start(bool hidden,bool quiet=false)
    {
        if(testing) return;
        quietSession=quiet;
        Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChange;
        Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChange;
        _=RestoreQueue();
        Title="Órbita · ChatGPT";
        Options.Speak=false;
        brain.CheckPicture=async (img,ct)=>{await Dispatcher.InvokeAsync(()=>Review(new("Enviar imagen a ChatGPT","Cuenta conectada","Esta captura saldrá del equipo.",false,"Enviar",img),ct)).Task.Unwrap();};
        if(quiet)ShowActivated=false;
        nint hwnd=new WindowInteropHelper(this).EnsureHandle();
        source=HwndSource.FromHwnd(hwnd);
        source?.AddHook(HandleMessage);
        latest=Windows.Current(Options);
        var area=SystemParameters.WorkArea;
        MinWidth=Math.Min(MinWidth,area.Width-16);
        MinHeight=Math.Min(MinHeight,area.Height-16);
        Width=Math.Min(Width,area.Width-16);
        Height=Math.Min(Height,area.Height-16);
        MaxHeight=area.Height;
        SetupTray();
        pill=new Pill(ShowPanel,ToggleLive,CancelWorkOnly,()=>{
            if(phase==Phase.Reviewing){ShowPanel();return;}
            compactMode=false;
            pill?.Compact(false);
            pill?.Hide();
        }){
            Mute=StopLive,Submit=IslandText,ReducedMotion=Options.ReducedMotion,
            Account=()=>{ShowPanel();ShowPage("ChatGPT");},
            Meter=()=>liveLink==null?0:liveStatus=="Hablando"?Volatile.Read(ref liveLink.Playback):Volatile.Read(ref liveLink.Input),
            OnFocus=()=>{if(!Windows.InOrbita())latest=Windows.Current(Options)??latest;}
        };
        VoiceControls();
        pill.Position(Options.TopPill);
        Activated+=async (_,_)=>{
            if(phase==Phase.Idle&&!compactMode&&!Talking&&!pill.HasDraft)pill.Hide();
            if(WebLinked&&firstRun==null)await CheckGemini();
        };
        Deactivated+=(_,_)=>{
            if (!quitting && (Options.AlwaysPill||handsFree) && !ReviewLayer.IsVisible && phase==Phase.Idle && !Windows.InOrbita())
                ShowPill();
        };
        StateChanged+=(_,_)=>{
            if(WindowState==WindowState.Minimized && (Options.AlwaysPill||handsFree)) ShowPill();
        };
        RegisterKeys();
        upkeep.Start();
        pulse.Start();
        if(quiet&&!hidden)
        {
            openedManually=true;
            ShowPage("Espacio local");Show();
            Notice("Órbita 1.3 · Atajos y avisos en pausa durante esta sesión.");
        }
        else OpenSession(false,hidden:hidden);
    }

    private void SetupTray()
    {
        var menu=new Forms.ContextMenuStrip();
        void Item(string caption,Action action)=>menu.Items.Add(caption,null,(_,_)=>Dispatcher.InvokeAsync(()=>{
            if(action!=Quit&&(firstRun!=null||!openedManually&&NeedsSetup)){OpenApplication();return;}
            action();
        }));
        Item("Mostrar Órbita",ShowPanel);
        Item("Conversar en vivo",()=>{if(!openedManually)ShowPanel();if(liveVoice==null||liveStatus==LocalConversation.Standby)ToggleLive();else ShowPill();});
        Item("Apagar micrófono",StopLive);
        Item("Configurar voz",()=>{if(!openedManually)ShowPanel();ConfigureLive();});
        Item("Modo compacto",()=>{if(!openedManually)OpenSession(true);UseCompact();});
        Item("Cuenta de ChatGPT",()=>{ShowPanel();ShowPage("ChatGPT");});
        Item("Cuentas y modelos",()=>{ShowPanel();ShowPage("Modelos");});
        Item("Detener",Cancel);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Item("Salir de Órbita",Quit);
        tray=new Forms.NotifyIcon { Text="Órbita · ChatGPT",ContextMenuStrip=menu,
            Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,
            Visible=true };
        tray.DoubleClick+=(_,_)=>Dispatcher.InvokeAsync(ShowPanel);
        tray.BalloonTipClicked+=(_,_)=>Dispatcher.InvokeAsync(()=>{ShowPanel(); ShowPage("Recordatorios");});
    }

    public void ShowPanel()
    {
        if(testing||quitting)return;
        if(firstRun!=null){FocusSetup();return;}
        if(!openedManually){OpenSession(true);return;}
        if (phase!=Phase.Reviewing && workingHidden) workingHidden=false;
        var current=Windows.Current(Options);
        if(current!=null)latest=current;
        bool restore=compactMode&&pill!=null&&!IsVisible;
        compactMode=false;
        pill?.Compact(false);
        if (!IsVisible) Show();
        if (WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
        if(restore)
        {
            if(!quietSession&&!Talking)Transitions.Sound("click");
            ReturnFromIsland();
        }
        pill?.Hide();
        if(phase==Phase.Idle && section=="Asistente") ComposerText.Focus();
    }
    private void ShowPill()
    {
        if(testing||quitting||firstRun!=null||!openedManually||pill==null || pill.IsVisible)return;
        pill.Position(compactMode||Talking||Options.TopPill);
        pill.Show();
    }
    private void UseCompact()
    {
        if(!openedManually){OpenSession(true);return;}
        if(firstRun!=null){FocusSetup();return;}
        if(ReviewLayer.Visibility==Visibility.Visible)return;
        if(testing||quitting||pill==null)return;
        if(TutorialActive)EndTutorial(false);
        compactMode=true;
        if(!quietSession&&!Talking)Transitions.Sound("click");
        pill.Compact(true);
        pill.Position(true,true);
        FoldToIsland();
        ShowPill();
        Hide();
    }
    private void Quit()
    {
        gemini?.Disconnect();
        loginWork?.Cancel(); quitting=true;
        StopLive();
        Cancel();
        Application.Current.Shutdown();
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        gemini?.Disconnect();
        loginWork?.Cancel(); quitting=true;
        StopHands();
        StopGlass();
        CloseSnapshot();
        pulse.Stop();
        upkeep.Stop();
        notification.Stop();
        work?.Cancel();
        connecting?.Cancel();
        approval?.TrySetCanceled();
        if(source!=null)
        {
            foreach(int id in shortcuts.Keys)Native.UnregisterHotKey(source.Handle,id);
            source.RemoveHook(HandleMessage);
        }
        if(tray!=null){tray.Visible=false; tray.ContextMenuStrip?.Dispose(); tray.Icon?.Dispose();tray.Dispose();}
        marker?.Close();
        pill?.Close();
        recorder.Dispose();
        Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChange;
        Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChange;
        speech.Dispose();
        brain.Dispose();
    }

    private void DragTitle(object sender,MouseButtonEventArgs e)
    {
        if(ToolsSlot.IsMouseOver)return;
        if(e.OriginalSource is not (Grid or StackPanel or TextBlock or OrbitGlyph) || e.LeftButton!=MouseButtonState.Pressed)return;
        if(e.ClickCount>1) MaxClick(sender,e);
        else DragMove();
    }
    private void MinClick(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void MaxClick(object sender,RoutedEventArgs e)=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    private void HideClick(object sender,RoutedEventArgs e)
    {
        if(approval!=null) { Cancel(); return; }
        Hide();
        if(handsFree||Options.AlwaysPill||phase!=Phase.Idle)ShowPill();
    }
    private void FloatClick(object sender,RoutedEventArgs e)=>UseCompact();
    private void WindowClosing(object? sender,CancelEventArgs e)
    {
        if(quitting||testing)return;
        e.Cancel=true;
        HideClick(this,new RoutedEventArgs());
    }
    private void DestinationOpened(object sender,EventArgs e)
    {
        if(testing)return;
        destinationLoading=true;
        var windows=Windows.List(Options);
        Destination.Items.Clear();
        Destination.Items.Add("Última ventana activa");
        foreach(var item in windows) Destination.Items.Add(item);
        int index=windows.FindIndex(x=>x.Same(pinned));
        if(pinned!=null && index<0)
        {
            Destination.Items.Add(pinned);
            Destination.SelectedIndex=Destination.Items.Count-1;
        }
        else Destination.SelectedIndex=index+1;
        destinationLoading=false;
    }
    private void DestinationChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!destinationLoading)pinned=Destination.SelectedItem as WindowRef;
    }
    private WindowRef? Target()
    {
        if(testing)return null;
        if(pinned!=null)return Windows.Describe(pinned.Handle,Options) is {} found && found.Same(pinned) ? found:null;
        if(!Windows.InOrbita())return Windows.Current(Options);
        return latest!=null && Windows.Describe(latest.Handle,Options) is {} current && current.Same(latest)?current:null;
    }
    private void RegisterKeys()
    {
        if(source==null||testing||quietSession)return;
        foreach(int id in shortcuts.Keys)Native.UnregisterHotKey(source.Handle,id);
        shortcuts.Clear();
        var conflicts=new List<string>();
        foreach(var pair in Options.Keys)
        {
            try
            {
                var (mods,key)=Keys.ForShortcut(pair.Value);
                int id=4700+shortcuts.Count;
                if(Native.RegisterHotKey(source.Handle,id,mods,key))shortcuts[id]=(pair.Key,(int)key);
                else conflicts.Add(pair.Value);
            }
            catch(InvalidOperationException){conflicts.Add(pair.Value);}
        }
        if(conflicts.Count>0) Notice("Atajos ocupados. Cámbialos en Ajustes · "+string.Join(", ",conflicts),true);
        UpdateShortcuts();
    }
    private nint HandleMessage(nint hwnd,int message,nint wp,nint lp,ref bool handled)
    {
        if(message!=0x0312 || !shortcuts.TryGetValue((int)wp,out var hot))return 0;
        handled=true;
        if(firstRun!=null||!openedManually&&NeedsSetup){OpenApplication();return 0;}
        switch(hot.Name)
        {
            case "Panel": ShowPanel(); break;
            case "Dictado": ToggleVoice(Mode.Dictate,hot.Key); break;
            case "Voz": ToggleVoice(Mode.Agent,hot.Key); break;
            case "Detener": Cancel(); break;
            case "Último texto": _=InsertLast(); break;
            case "Recorte": CropClick(this,new RoutedEventArgs()); break;
        }
        return 0;
    }
    private void Upkeep(object? sender,EventArgs e)
    {
        if(quitting)return;
        if(phase==Phase.Idle && !Windows.InOrbita())
        {
            latest=Windows.Current(Options);
            if(pinned==null) Destination.ToolTip=latest?.Label??"Usa un atajo desde una aplicación.";
        }
        if (!handsFree && phase==Phase.Idle && Environment.TickCount64-lastPillMessage>7000 && lastPillMessage!=0)
        {
            lastPillMessage=0;
            if(compactMode||Talking||pill?.HasDraft==true||Options.AlwaysPill&&!IsActive)pill?.Update("Órbita",Phase.Idle,Options.TopPill);
            else pill?.Hide();
        }
        if(!handsFree)brain.ReleaseIfIdle();
        if(quietSession||!Options.Scheduling)return;
        var due=Profile.Tick(DateTime.Now).ToList();
        if(due.Count==0)return;
        Persist();
        string reminder=string.Join("\n",due.Select(x=>x.Text));
        tray?.ShowBalloonTip(12000,"Órbita · Recordatorio",reminder.Limit(220),Forms.ToolTipIcon.Info);
        Notice(reminder.Limit(160));
        if(section=="Recordatorios" && phase==Phase.Idle) ShowPage(section);
    }
    private void KeyPreview(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape&&TutorialActive){EndTutorial();e.Handled=true;return;}
        if(e.Key==Key.Escape) { Cancel(); e.Handled=true; }
        else if(e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control && phase==Phase.Idle)
        { ShowPage("Asistente");NewChat(this,e);e.Handled=true; }
    }
    private void ComposerKey(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None)
        {
            e.Handled=true;
            SendClick(sender,e);
        }
    }
    private void ComposerChanged(object sender,TextChangedEventArgs e)
    {
        if(Placeholder!=null)Placeholder.Visibility=ComposerText.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
    }
    private void NewChat(object sender,RoutedEventArgs e)
    {
        if (phase!=Phase.Idle)return;
        lastRequest=previous="";
        retryAudio=null;
        lastAttempt=lastTarget=null;
        savedField=null;
        agent.ClearResult(true);
        copiedPrompt=null;
        ExportControls();
        Answer.Clear();
        draft=null;
        ComposerText.Clear();
        Welcome.Visibility=Visibility.Visible;
        Dialog.Visibility=Visibility.Collapsed;
        Suggestions.Visibility=Visibility.Visible;
        PlaceModes();
        RemoveAttachment(this,e);
        Highlight(null);
        ComposerText.Focus();
    }
    public void Status(string text,Phase state=Phase.Thinking)
    {
        if(runningQueue)text=queuePosition+text;
        phase=state;
        if(state!=Phase.Idle&&TutorialActive)EndTutorial(false);
        latestStatus=text;
        bool busy=state!=Phase.Idle;
        listener?.WorkInProgress(busy);
        if(busy&&Working.Visibility!=Visibility.Visible)Motion.Enter(Working,y:8);
        else if(busy&&text!=StatusLine.Text&&!text.Contains('%'))Motion.Changed(StatusLine);
        Working.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        StatusLine.Text=text;
        FinishVoice.Visibility=state==Phase.Listening?Visibility.Visible:Visibility.Collapsed;
        Micro.Content=Talking?"\uE720":"\uE74F";
        Micro.IsEnabled=liveStatus is not ("Conectando" or "Cerrando");
        Send.IsEnabled=!busy||state is Phase.Thinking or Phase.Acting;
        Modes.IsEnabled=AnswerActions.IsEnabled=Suggestions.IsEnabled=Destination.IsEnabled=!busy;
        if(handsFree)VoiceFeedback();
        else VoiceToggle.IsEnabled=listening==null&&state is not (Phase.Listening or Phase.Transcribing);
        if(!busy) { Orb.Energy=0; Orb.InvalidateVisual(); }
        if(!handsFree)pill?.Update(text,state,Talking||Options.TopPill);
        if(busy && (!IsVisible||!IsActive||WindowState==WindowState.Minimized)&&state!=Phase.Reviewing)ShowPill();
    }
    private void Notice(string message,bool error=false)
    {
        ToastLabel.Text=message;
        ToastLabel.Foreground=Brush(error?"Error":"Teal");
        Motion.Notify(Toast,error);
        notification.Stop();
        notification.Start();
        if(!handsFree&&(!IsVisible||!IsActive)&&phase==Phase.Idle)
        {
            pill?.Update(message,Phase.Idle,Options.TopPill);
            lastPillMessage=Environment.TickCount64;
        }
    }
    private void ClearNotice() { Motion.Dismiss(Toast);notification.Stop(); }
    private void DismissToast(object s,MouseButtonEventArgs e)=>ClearNotice();
    public void ReportError(Exception ex)
    {
        Cancel();
        Notice(ex.Message.Limit(250),true);
    }
    public void Persist(bool forget=false)=>vault.Save(forget);
    public Task PersistAsync(bool forget=false)=>vault.SaveAsync(forget);

    public async Task<string> Review(Proposal proposal,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(approval!=null)throw new InvalidOperationException("Hay otra acción por confirmar.");
        if(AutoApprove(proposal))return proposal.Content;
        if(liveGrant!="")throw new InvalidOperationException("La orden necesita revisión manual. Repite la operación en el panel.");
        if(proposal.Preview is {} png)
        {
            using var content=new MemoryStream(png);
            var image=new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource=content;
            image.EndInit();
            image.Freeze();
            ReviewImage.Source=image;
            ReviewImage.Visibility=Visibility.Visible;
        }
        var pending=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        approval=pending;
        spokenProposal=proposal;
        if(handsPc&&liveLink?.Hands==true&&VoiceDialog.CanSpeak(proposal))
        {
            liveReview.Start();
            liveReview.SetReview(proposal);
            VoiceReview.Text="Di «revisar» y luego «confirmar» con las tres palabras, o di «cancelar».";
            VoiceReview.Visibility=Visibility.Visible;
        }
        dialogue.SetReview(proposal);
        listener?.Sync(dialogue.Revision);
        bool wasHidden=!IsVisible || WindowState==WindowState.Minimized;
        wentBack=wasHidden||!IsActive;
        ClearNotice();
        Status("Revisa la acción antes de continuar",Phase.Reviewing);
        ReviewTitle.Text=proposal.Title;
        ReviewTarget.Text=proposal.Destination;
        ReviewBody.Text=proposal.Content;
        ReviewBody.TextChanged+=ReviewChanged;
        ReviewBody.IsReadOnly=!proposal.Editable;
        Approve.Content=proposal.Accept;
        ReviewLayer.Visibility=Visibility.Visible;
        Motion.Enter(ReviewLayer,ms:Transitions.Quick);
        Motion.Enter(ReviewCard,scale:Transitions.ModalScale);
        if(testing || IsActive || work==null)
        {
            ShowPanel();
            if(proposal.Editable) ReviewBody.Focus();
            else ReviewLayer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
        else
        {
            pill?.Update((liveReview.On?"Di «revisar» o «cancelar» · ":"Pulsa para revisar · ")+proposal.Title,Phase.Reviewing,Options.TopPill);
            ShowPill();
        }
        try
        {
            if(handsFree&&!dialogue.Paused)ReadAloud(VoiceDialog.CanSpeak(proposal)?"Di Órbita revisar para escuchar la propuesta.":"Revisión privada. Confirma en el panel o di cancelar.");
            using var cancel=token.Register(()=>pending.TrySetCanceled(token));
            string response=await pending.Task;
            token.ThrowIfCancellationRequested();
            return response;
        }
        finally
        {
            ReviewLayer.Visibility=Visibility.Collapsed;
            ReviewImage.Visibility=Visibility.Collapsed;
            ReviewImage.Source=null;
            ReviewBody.TextChanged-=ReviewChanged;
            ReviewBody.Clear();
            approval=null;
            liveReview.Stop();
            if(!handsFree)VoiceReview.Visibility=Visibility.Collapsed;
            spokenProposal=null;
            dialogue.SetReview(null);
            listener?.Sync(dialogue.Revision);
            if(!quitting)
            {
                Status("Continuando",work==null?Phase.Idle:Phase.Thinking);
                if(wasHidden && work==null) Hide();
            }
        }
    }
    private void ApproveClick(object sender,RoutedEventArgs e)
    {
        if(!ReviewBody.IsReadOnly && string.IsNullOrWhiteSpace(ReviewBody.Text))return;
        approval?.TrySetResult(ReviewBody.Text);
    }
    private void RejectClick(object sender,RoutedEventArgs e)=>Cancel();
    public void Highlight(Spot? spot,WindowRef? target=null)
    {
        marker?.Close();
        marker=null;
        if(spot==null || target==null||testing)return;
        var popup=new Marker(spot,target);
        marker=popup;
        popup.Closed+=(_,_)=>{ if(marker==popup)marker=null; };
        popup.Show();
    }
    public async void ReadAloud(string text)
    {
        if(testing||quitting||string.IsNullOrWhiteSpace(text))return;
        if(liveLink is {} link)
        {
            if(Volatile.Read(ref link.Narrate) is {} narrate)narrate(text);
            else Notice("Espera a que se conecte la voz.");
            return;
        }
        ListenAnswer.Content="Detener lectura";
        try{await speech.SayAsync(text,Options);}
        catch(OperationCanceledException){}
        catch{if(!quitting)Notice("No se pudo leer el texto. Revisa la voz y la salida de audio.",true);}
        finally{if(!quitting&&!speech.Speaking)ListenAnswer.Content="Escuchar";}
    }
}
