using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static Orbita.OrbitGlyph;

namespace Orbita;

// Separate from the main window so voice and task events never take keyboard focus.
internal sealed partial class Pill : Overlay
{
    private readonly StackPanel body=new();
    private readonly StackPanel details=new();
    private readonly IslandSurface face=new();
    private readonly IslandSignal signal=new(){Width=82,Height=26};
    private readonly TextBlock label=Line(13,"#FAFAFF");
    private readonly TextBlock hearing=Line(12,"#B9C2D6");
    private readonly TextBlock reply=Line(15,"#FAFAFF");
    private readonly TextBlock work=Line(12,"#C6D7FF");
    private readonly TextBlock hint=Line(14,"#A4ACBC");
    private readonly TextBox edit;
    private readonly Button mic,stop,send,fold,panel,dismiss,account;
    private readonly Border taskLine,composer;
    private readonly Grid speech;
    private readonly OrbitGlyph logo=new(){Width=25,Height=25,Compact=true,Cursor=Cursors.SizeAll,ToolTip="Arrastra para mover · Doble clic para centrar"};
    private readonly DispatcherTimer hover=new(){Interval=TimeSpan.FromMilliseconds(150)};
    private readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(38)};
    private readonly Action open;
    private bool moved,over,pinned,onTop=true,compact,folded,connected,waiting,speaking,needsPlan;
    private long showUntil;
    private Phase phase;
    private string voice="",message="";
    private bool reduced;
    internal bool ReducedMotion
    {
        get=>reduced||!Motion.Enabled;
        set{reduced=value;if(reduced)FinishResize();Refresh();}
    }
    private Size fromSize,targetSize;
    private long? resizing;
    private bool thinking;
    private long shrinkAfter;
    internal Func<string,bool>? Submit;
    internal Action? Account;
    internal Action? Mute;
    internal Action? OnFocus;
    internal Func<float>? Meter;
    internal bool Expanded=>details.Visibility==Visibility.Visible;
    internal bool HasDraft=>edit.Text.Length!=0;

    private static TextBlock Line(double size,string color)=>new(){
        FontSize=size,Foreground=ColorBrush(color),VerticalAlignment=VerticalAlignment.Center,
        TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap
    };
    private static Button ControlButton(string glyph,string title,Action press,string tint="#DEE4F3")
    {
        var button=new Button{
            Content=glyph,ToolTip=title,Width=31,Height=31,Padding=new(0),Cursor=Cursors.Hand,
            FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=14,
            Foreground=ColorBrush(tint),Background=Brushes.Transparent,BorderThickness=new(0),
            VerticalAlignment=VerticalAlignment.Center,Focusable=false
        };
        AutomationProperties.SetName(button,title);
        var round=new FrameworkElementFactory(typeof(Border));
        round.SetValue(Border.CornerRadiusProperty,new CornerRadius(16));
        round.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        round.AppendChild(content);
        button.Template=new ControlTemplate(typeof(Button)){VisualTree=round};
        button.MouseEnter+=(_,_)=>button.Background=ColorBrush("#405D6B86");
        button.MouseLeave+=(_,_)=>button.Background=Brushes.Transparent;
        button.Click+=(_,_)=>press();
        return button;
    }
    private static void Side(DockPanel dock,UIElement element,Dock side)
    {
        DockPanel.SetDock(element,side);
        dock.Children.Add(element);
    }
    private static Visibility V(bool show)=>show?Visibility.Visible:Visibility.Collapsed;
    public Pill(Action open,Action voice,Action cancel,Action hide):base(false)
    {
        this.open=open;
        Title="Órbita · Isla";
        ShowActivated=false;
        FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding=true;
        var header=new DockPanel{Height=42,Margin=new(24,0,24,0),Background=Brushes.Transparent};
        logo.MouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            if(e.ClickCount>1){Position(onTop,true);return;}
            if(e.LeftButton==MouseButtonState.Pressed){moved=true;face.Docked=false;DragMove();Position(onTop);}
        };
        Side(header,logo,Dock.Left);
        dismiss=ControlButton("\uE8BB","Ocultar isla",hide);
        panel=ControlButton("\uE8A7","Abrir panel",open);
        fold=ControlButton("\uE70E","Contraer isla",()=>{folded=true;pinned=false;Keyboard.ClearFocus();Refresh();});
        mic=ControlButton("\uE720","Conversar en vivo",()=>{if(connected&&!waiting)(Mute??voice)();else voice();},"#78F5D4");
        Side(header,dismiss,Dock.Right);
        Side(header,panel,Dock.Right);
        Side(header,fold,Dock.Right);
        Side(header,mic,Dock.Right);
        var center=new DockPanel{Margin=new(9,0,3,0),Background=Brushes.Transparent,Cursor=Cursors.Hand};
        Side(center,signal,Dock.Right);
        label.FontWeight=FontWeights.SemiBold;
        center.Children.Add(label);
        center.MouseLeftButtonUp+=(_,e)=>{
            e.Handled=true;
            if(phase==Phase.Reviewing){open();return;}
            if(!Expanded||!pinned){Expand(true);return;}
            pinned=false;folded=true;Keyboard.ClearFocus();Refresh();
        };
        signal.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;if(connected&&!waiting)(Mute??voice)();else voice();};
        header.Children.Add(center);
        body.Children.Add(header);

        speech=new Grid{Margin=new(34,3,34,8)};
        speech.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        speech.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        speech.Children.Add(hearing);
        reply.TextWrapping=TextWrapping.Wrap;
        reply.LineHeight=21;reply.MaxHeight=84;
        reply.Margin=new(0,3,0,0);
        Grid.SetRow(reply,1);speech.Children.Add(reply);
        details.Children.Add(speech);
        var taskDock=new DockPanel();
        stop=ControlButton("\uE71A","Detener tarea",cancel,"#FF999D");
        Side(taskDock,stop,Dock.Right);
        work.Margin=new(9,0,4,0);
        taskDock.Children.Add(work);
        taskLine=new Border{CornerRadius=new(12),Margin=new(26,0,26,8),Background=ColorBrush("#FF1D2537"),Child=taskDock,Cursor=Cursors.Hand};
        taskLine.MouseLeftButtonUp+=(_,e)=>{if(!e.Handled)open();};
        details.Children.Add(taskLine);
        account=new Button{Content="Configurar cuota de ChatGPT  ›",Background=Brushes.Transparent,BorderThickness=new(0),
            Foreground=ColorBrush("#8FEBDD"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(31,0,0,8),
            FontSize=13,Cursor=Cursors.Hand};
        account.Click+=(_,_)=>Account?.Invoke();
        details.Children.Add(account);
        var row=new DockPanel();
        send=ControlButton("\uE74A","Enviar · Entrar",Send,"#9AF3DE");
        Side(row,send,Dock.Right);
        var input=new Grid{Margin=new(9,0,4,0)};
        edit=new TextBox{FontSize=14,Foreground=Brushes.White,CaretBrush=Brushes.White,Background=Brushes.Transparent,
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new(0),BorderThickness=new(0),MaxLength=12000,
            SelectionBrush=ColorBrush("#405D8F"),AcceptsReturn=false};
        AutomationProperties.SetName(edit,"Escribir a Órbita");
        hint.IsHitTestVisible=false;
        hint.Margin=new(2,0,0,0);
        input.Children.Add(edit);input.Children.Add(hint);
        row.Children.Add(input);
        edit.TextChanged+=(_,_)=>{hint.Visibility=V(!HasDraft);send.IsEnabled=HasDraft;send.Opacity=HasDraft?1:.48;};
        send.IsEnabled=false;send.Opacity=.48;
        edit.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Send();}};
        edit.GotKeyboardFocus+=(_,_)=>{pinned=true;folded=false;Refresh();};
        composer=new Border{Child=row,Margin=new(23,0,23,12),Padding=new(5,3,4,3),CornerRadius=new(19),
            Background=ColorBrush("#23252E"),BorderThickness=new(1),BorderBrush=ColorBrush("#424551")};
        details.Children.Add(composer);
        body.Children.Add(details);
        face.Child=body;
        face.HorizontalAlignment=HorizontalAlignment.Center;
        face.ClipToBounds=true;
        Content=new Grid{Children={face}};
        MouseEnter+=(_,_)=>{over=true;if(!folded)hover.Start();};
        hover.Tick+=(_,_)=>{hover.Stop();if(over&&!folded)Expand(false);};
        MouseLeave+=(_,_)=>{hover.Stop();over=false;folded=false;Refresh();};
        Deactivated+=(_,_)=>{pinned=false;Refresh();};
        PreviewMouseDown+=(_,_)=>OnFocus?.Invoke();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            if(phase!=Phase.Idle)cancel();
            else {pinned=false;folded=true;Keyboard.ClearFocus();Refresh();}
        };
        tick.Tick+=(_,_)=>{
            if(shrinkAfter>0&&Environment.TickCount64>=shrinkAfter){shrinkAfter=0;Refresh();}
            if(resizing is {} start)
            {
                double t=(Environment.TickCount64-start)/(double)Transitions.Resize;
                if(t>=1||ReducedMotion){FinishResize();SetTimer();}
                else DrawSize(t);
            }
            if(showUntil>0&&showUntil<=Environment.TickCount64){showUntil=0;Refresh();}
            if(!ReducedMotion&&(connected&&!waiting||thinking))
            {
                signal.Frame(Meter?.Invoke()??0,speaking);
                if(thinking)face.Scan=(Environment.TickCount64%1400)/1400d;
                logo.Shift=(Environment.TickCount64%18000)*.001;logo.InvalidateVisual();
            }
        };
        IsVisibleChanged+=(_,_)=>{
            if(IsVisible)
            {
                Refresh();
                if(!ReducedMotion)
                {
                    if(Expanded)
                    {
                        fromSize=new Size(Math.Min(targetSize.Width,282),42);
                        resizing=Environment.TickCount64;
                        DrawSize(0);
                        Motion.Enter(details,y:onTop?-8:8,delay:80);
                        SetTimer();
                    }
                    Motion.Enter(face,scale:Transitions.ModalScale,origin:new Point(.5,onTop?0:1));
                }
                return;
            }
            shrinkAfter=0;FinishResize();
            tick.Stop();hover.Stop();over=pinned=folded=false;
        };
        Closed+=(_,_)=>{tick.Stop();hover.Stop();};
        Refresh();
    }
    internal void Send()
    {
        var text=edit.Text.Trim();
        if(text==""||Submit?.Invoke(text)!=true)return;
        edit.Clear();pinned=false;folded=false;Refresh();
    }
    public void Compact(bool value)
    {
        compact=value;
        if(value){folded=false;if(reply.Text==""&&hearing.Text=="")showUntil=0;}
        else {pinned=false;showUntil=0;}
        Refresh();
    }
    internal void Expand(bool focus)
    {
        folded=false;pinned|=focus;
        Refresh(true);
        if(focus&&IsVisible){Activate();edit.Focus();}
    }
    internal void SpeakState(string status,bool plan)
    {
        bool changed=voice!=status;
        voice=status;connected=status.Length>0;
        bool wasWaiting=waiting;
        waiting=status==LocalConversation.Standby;
        speaking=status=="Hablando";
        needsPlan=plan;
        if(waiting||!connected){hearing.Text="";reply.Text="";if(!compact)showUntil=0;}
        if(wasWaiting&&!waiting)folded=false;
        Refresh();
        if(changed&&IsVisible&&!ReducedMotion)
        {
            Motion.Changed(label);
            if(wasWaiting!=waiting)Motion.Enter(signal,scale:.75);
        }
    }
    internal void Caption(string question,string answer)
    {
        if(!ReducedMotion&&IsVisible)
        {
            if(question!=""&&hearing.Text!=question)Motion.Changed(hearing);
            if(answer!=""&&reply.Text=="")Motion.Changed(reply);
        }
        hearing.Text=question.Limit(140);
        reply.Text=answer.Limit(360);
        showUntil=Environment.TickCount64+5000;
        Refresh();
    }
    public void Update(string text,Phase state,bool top)
    {
        if(phase!=state&&IsVisible&&!ReducedMotion)Motion.Changed(work);
        phase=state;
        message=text is "Órbita" or "Listo"?"":text;
        if(state==Phase.Idle&&message!=""){showUntil=Environment.TickCount64+7000;folded=false;}
        if(state==Phase.Reviewing)folded=false;
        if(!compact)onTop=top;
        Refresh();
    }
    public void Level(float current)=>signal.Frame(current,speaking);
    private void Refresh(bool force=false)
    {
        bool busy=phase!=Phase.Idle;
        bool live=connected&&!waiting;
        thinking=voice=="Pensando"||phase==Phase.Thinking;
        if(!thinking||ReducedMotion)face.Scan=-1;
        bool wide=!folded&&(force||pinned||over||HasDraft||busy||needsPlan&&(live||compact)||showUntil>Environment.TickCount64);
        if(!wide&&Expanded&&IsVisible&&!ReducedMotion&&details.Opacity>0&&shrinkAfter==0)
        {
            shrinkAfter=Environment.TickCount64+120;
            details.Opacity=0;details.BeginAnimation(OpacityProperty,Motion.Tween(1,0,120));
            SetTimer();return;
        }
        if(!wide&&shrinkAfter>0&&!ReducedMotion)return;
        if(wide&&shrinkAfter>0){details.BeginAnimation(OpacityProperty,null);details.Opacity=1;}
        shrinkAfter=0;
        if(wide)details.Opacity=1;
        bool isNew=wide!=Expanded;
        details.Visibility=panel.Visibility=dismiss.Visibility=fold.Visibility=V(wide);
        label.Text=phase==Phase.Reviewing?"Revisar solicitud":busy&&!wide?"Trabajando":connected?voice:"Órbita";
        label.Foreground=ColorBrush(live?"#BDF9ED":"#F4F5FA");
        hint.Text=live?"Habla o escribe aquí…":"Pregunta o pide una acción…";
        mic.Content=live||waiting?"\uE720":"\uE74F";
        mic.Foreground=ColorBrush(live?"#7BFFD5":waiting?"#E5E6F7":"#B5B7C6");
        var tip=live?"Silenciar micrófono":waiting?"Conversar sin decir Órbita":"Iniciar voz";
        mic.ToolTip=signal.ToolTip=tip;
        AutomationProperties.SetName(mic,tip);
        signal.Active=live;
        signal.Listening=connected;
        speech.Visibility=V(reply.Text!=""||hearing.Text!="");
        reply.Visibility=V(reply.Text!="");
        hearing.Visibility=V(hearing.Text!="");
        taskLine.Visibility=V(busy||message!="");
        stop.Visibility=V(busy);
        work.Text=phase==Phase.Reviewing?"Revisar en el panel  ›":message;
        account.Visibility=V(needsPlan&&(live||compact||over));
        var area=SystemParameters.WorkArea;
        var width=Math.Min(Math.Max(268,area.Width-8),wide?464:busy?298:282);
        // WPF normally invalidates ancestors on the next layout pass. The island sizes its
        // own native window now, before that pass and before it may have a presentation source.
        speech.InvalidateMeasure();
        taskLine.InvalidateMeasure();
        details.InvalidateMeasure();
        body.InvalidateMeasure();
        body.Measure(new Size(width,double.PositiveInfinity));
        double height=Math.Ceiling(body.DesiredSize.Height);
        ResizeTo(new Size(width,height),IsVisible&&!ReducedMotion);
        if(IsVisible&&isNew&&wide&&!ReducedMotion)
            Motion.Enter(details,y:onTop?-8:8,ms:Transitions.Fast,delay:80);
        SetTimer();
    }
    private void SetTimer()
    {
        bool wave=(connected&&!waiting||thinking)&&!ReducedMotion;
        if(IsVisible&&(resizing!=null||wave||showUntil>0||shrinkAfter>0))
        {tick.Interval=TimeSpan.FromMilliseconds(resizing!=null||shrinkAfter>0?16:wave?25:250);tick.Start();}
        else tick.Stop();
    }
    // Keep the native window still between endpoints. Only the clipped island resizes
    // each frame. A reversed gesture resumes at the currently displayed dimensions.
    private void FrameSize(double w,double h)
    {
        if(moved){Left+=(Width-w)/2;if(!onTop)Top+=Height-h;}
        Width=w;Height=h;Position(onTop);
    }
    private void ResizeTo(Size target,bool animate)
    {
        if(targetSize==target)return;
        targetSize=target;
        if(!animate||double.IsNaN(face.Width)){FinishResize();return;}
        fromSize=new Size(face.Width,face.Height);
        double extra=target.Width>fromSize.Width&&!ReducedMotion?8:0;
        FrameSize(Math.Max(fromSize.Width,target.Width)+extra,Math.Max(fromSize.Height,target.Height)+extra);
        resizing=Environment.TickCount64;
        DrawSize(0);
    }
    private void DrawSize(double time)
    {
        double t=Transitions.Smooth(time);
        if(!ReducedMotion&&targetSize.Width>fromSize.Width)
            t+=.036*Math.Sin(Math.PI*time)*Math.Sin(Math.PI*time*3);
        face.Width=fromSize.Width+(targetSize.Width-fromSize.Width)*t;
        face.Height=fromSize.Height+(targetSize.Height-fromSize.Height)*t;
        // Keep the label readable until there is room for all three secondary actions.
        if(Expanded)panel.Visibility=dismiss.Visibility=fold.Visibility=V(face.Width>=Math.Min(365,targetSize.Width));
    }
    private void FinishResize()
    {
        resizing=null;
        if(targetSize.Width<=0)return;
        if(Expanded)panel.Visibility=dismiss.Visibility=fold.Visibility=Visibility.Visible;
        face.Width=targetSize.Width;face.Height=targetSize.Height;
        FrameSize(targetSize.Width,targetSize.Height);
    }
    public void Position(bool top,bool reset=false)
    {
        onTop=top;
        face.VerticalAlignment=top?VerticalAlignment.Top:VerticalAlignment.Bottom;
        if(reset)moved=false;
        var area=SystemParameters.WorkArea;
        if(moved)
        {
            var scale=VisualTreeHelper.GetDpi(this);
            var at=new System.Drawing.Point((int)((Left+Width/2)*scale.DpiScaleX),(int)((Top+Height/2)*scale.DpiScaleY));
            var screen=System.Windows.Forms.Screen.FromPoint(at).WorkingArea;
            area=new Rect(screen.Left/scale.DpiScaleX,screen.Top/scale.DpiScaleY,screen.Width/scale.DpiScaleX,screen.Height/scale.DpiScaleY);
            Left=Math.Clamp(Left,area.Left,Math.Max(area.Left,area.Right-Width));
            Top=Math.Clamp(Top,area.Top,Math.Max(area.Top,area.Bottom-Height));
        }
        else{Left=area.Left+(area.Width-Width)/2;Top=top?area.Top:area.Bottom-Height-10;}
        face.Docked=top&&Math.Abs(Top-area.Top)<1;
    }
}

internal sealed class IslandSurface : Decorator
{
    private bool docked;
    private double scan=-1;
    internal double Scan{set{if(value!=scan){scan=value;InvalidateVisual();}}}
    protected override Size ArrangeOverride(Size size)
    {
        var arranged=base.ArrangeOverride(size);
        if(Child!=null&&size.Width>22&&size.Height>=36)
            Child.Clip=new RectangleGeometry(new Rect(11,0,size.Width-22,size.Height-1),20,20);
        return arranged;
    }
    internal bool Docked{set{if(docked!=value){docked=value;InvalidateVisual();}}}
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<70||h<36)return;
        var fill=ColorBrush("#0D0F13");
        var edge=new Pen(ColorBrush("#444651"),1);
        if(!docked){dc.DrawRoundedRectangle(fill,edge,new(10,.5,w-20,h-1),21,21);return;} 
        var shape=new StreamGeometry();
        using(var g=shape.Open())
        {
            g.BeginFigure(new(0,0),true,true);
            g.LineTo(new(w,0),false,false);
            g.BezierTo(new(w-9,0),new(w-11,4),new(w-11,13),false,false);
            g.LineTo(new(w-11,h-21),true,false);
            g.BezierTo(new(w-11,h-8),new(w-18,h-.5),new(w-33,h-.5),true,false);
            g.LineTo(new(33,h-.5),true,false);
            g.BezierTo(new(18,h-.5),new(11,h-8),new(11,h-21),true,false);
            g.LineTo(new(11,13),true,false);
            g.BezierTo(new(11,4),new(9,0),new(0,0),false,false);
        }
        shape.Freeze();
        dc.DrawGeometry(fill,edge,shape);
        if(scan>=0)
        {
            var highlight=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new(scan*(w+160)-160,0),EndPoint=new(scan*(w+160),0)};
            highlight.GradientStops.Add(new(Colors.Transparent,0));
            highlight.GradientStops.Add(new(ColorOf("#99FFF0"),.48));
            highlight.GradientStops.Add(new(ColorOf("#B19AFF"),.7));
            highlight.GradientStops.Add(new(Colors.Transparent,1));
            dc.PushClip(new RectangleGeometry(new Rect(0,h-12,w,13)));
            dc.DrawGeometry(null,new Pen(highlight,1.8),shape);dc.Pop();
        }
    }
}

internal sealed class IslandSignal:FrameworkElement
{
    private readonly double[] bars=new double[27];
    private bool active,listening;
    internal bool Active{set{active=value;if(!value)Array.Clear(bars);InvalidateVisual();}}
    internal bool Listening{set{listening=value;InvalidateVisual();}}
    internal void Frame(float level,bool playback)
    {
        Array.Copy(bars,1,bars,0,bars.Length-1);
        bars[^1]=Math.Min(1,Math.Sqrt(Math.Clamp(level,0,1))*(playback?1.8:2.1));
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var spectrum=new LinearGradientBrush();
        spectrum.StartPoint=new Point(0,0);spectrum.EndPoint=new Point(75,0);
        spectrum.MappingMode=BrushMappingMode.Absolute;
        spectrum.GradientStops.Add(new(ColorOf("#88FFDC"),0));
        spectrum.GradientStops.Add(new(ColorOf("#73D7FF"),.31));
        spectrum.GradientStops.Add(new(ColorOf("#B7A3FF"),.7));
        spectrum.GradientStops.Add(new(ColorOf("#61F4DA"),1));
        var mid=ActualHeight/2;
        dc.DrawRectangle(Brushes.Transparent,null,new(0,0,ActualWidth,ActualHeight));
        double x=2;
        for(int i=0;i<bars.Length;i++,x+=3)
        {
            double k=Math.Sin(Math.PI*i/(bars.Length-1));
            double h=active?1+k*(.8+bars[i]*9):.65+k*(listening?1.3:.35);
            dc.DrawRoundedRectangle(active||listening?spectrum:ColorBrush("#777C8D"),null,new(x,mid-h,1.9,h*2),1,1);
        }
    }
}
