using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Orbita;

internal sealed partial class Setup
{
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action,uint param,out int value,uint change);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
    private static void EnableDpi()
    {
        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
    }
    private static bool Animated
    {
        get
        {
            int enabled;
            return SystemParametersInfo(0x1042,0,out enabled,0)&&enabled!=0&&!SystemInformation.HighContrast;
        }
    }
    private readonly Timer timer=new Timer{Interval=16};
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly ActionButton closeButton=new ActionButton(),minimize=new ActionButton();
    private readonly ActionButton keep=new ActionButton(),abort=new ActionButton();
    private readonly ActionButton[] links=new ActionButton[3];
    private readonly ComboBox language=new VoiceBox(),voice=new VoiceBox();
    private readonly ActionButton preview=new ActionButton{IsLink=true,Text="Escuchar",Visible=false,AccessibleName="Escuchar muestra de la voz"};
    private bool motion,started,failed,confirming;
    private double began,ended,last,phase,percent,target,changed,opened;
    private string step="",previousStep="",message="",quantity="";
    private float scale=1;
    private double Now {get{return clock.Elapsed.TotalSeconds;}}
    private static readonly Color Lilac=Color.FromArgb(180,159,255);
    private static readonly Color Coral=Color.FromArgb(255,112,136);
    private static readonly Color Ice=Color.FromArgb(134,247,220);
    private void Link(int index,string name,string url)
    {
        var button=links[index]=new ActionButton{Text=name,IsLink=true,AccessibleRole=AccessibleRole.Link};
        button.Click+=(s,e)=>{try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show(url);}};
        Controls.Add(button);
    }
    private sealed class VoiceBox:ComboBox
    {
        internal VoiceBox()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            SelectedIndexChanged+=(s,e)=>Invalidate();
            GotFocus+=(s,e)=>Invalidate();LostFocus+=(s,e)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Color.FromArgb(16,20,25));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float h=Height,u=h/32f;
            using(var shape=Round(new RectangleF(1,1,Width-2,h-2),9*u))
            using(var fill=new SolidBrush(BackColor))
            using(var rim=new Pen(Focused?Ice:Color.FromArgb(63,86,96),Math.Max(1,u)))
            {
                g.FillPath(fill,shape);g.DrawPath(rim,shape);
            }
            TextRenderer.DrawText(g,GetItemText(SelectedItem),Font,new Rectangle((int)(10*u),1,Width-(int)(42*u),Height-2),ForeColor,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using(var arrow=new Pen(Ice,1.4f*u))
            {
                float x=Width-17*u,y=h/2;
                g.DrawLines(arrow,new[]{new PointF(x-4*u,y-2*u),new PointF(x,y+2*u),new PointF(x+4*u,y-2*u)});
            }
        }
    }
    private void VoicePicker(ComboBox picker,string title)
    {
        picker.AccessibleName=title;
        picker.Visible=false;picker.FlatStyle=FlatStyle.Flat;
        picker.DropDownStyle=ComboBoxStyle.DropDownList;
        picker.BackColor=Color.FromArgb(31,42,52);picker.ForeColor=Color.White;
        picker.DrawMode=DrawMode.OwnerDrawFixed;
        picker.DrawItem+=(s,e)=>{
            if(e.Index<0)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var fill=new SolidBrush(selected?Color.FromArgb(35,74,73):picker.BackColor))
                e.Graphics.FillRectangle(fill,e.Bounds);
            var bounds=e.Bounds;bounds.Inflate(-(int)(7*scale),0);
            TextRenderer.DrawText(e.Graphics,picker.Items[e.Index].ToString(),picker.Font,bounds,selected?Ice:Color.White,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        Controls.Add(picker);
    }
    private void ConnectMotion()
    {
        motion=Animated;
        install.Primary=true;install.Text="Instalar Órbita";
        install.Click+=Install;
        AcceptButton=install;
        minimize.Text="–";minimize.AccessibleName="Minimizar";
        minimize.Click+=(s,e)=>WindowState=FormWindowState.Minimized;
        closeButton.Text="×";closeButton.AccessibleName="Cerrar";closeButton.Click+=(s,e)=>Close();
        keep.Text="Continuar";keep.Primary=true;keep.Visible=false;
        keep.Click+=(s,e)=>Confirm(false);
        abort.Text="Cancelar instalación";abort.Visible=false;
        abort.Click+=(s,e)=>{Confirm(false);CancelInstall();};
        Controls.AddRange(new Control[]{install,minimize,closeButton,keep,abort});
        Link(0,"Node.js","https://nodejs.org/en/about/previous-releases");
        Link(1,"Condiciones de Claude","https://code.claude.com/docs/en/legal-and-compliance");
        Link(2,"Gemini API","https://ai.google.dev/gemini-api/terms");
        VoicePicker(language,"Idioma de voz");VoicePicker(voice,"Voz");
        Controls.Add(preview);preview.Click+=PreviewVoice;
        FormClosing+=(s,e)=>StopPreview();
        foreach(var item in VoiceChoice.All)
            if(!language.Items.Contains(item.LanguageName))language.Items.Add(item.LanguageName);
        language.SelectedIndexChanged+=(s,e)=>{
            voice.Items.Clear();
            foreach(var item in VoiceChoice.All)
                if(item.LanguageName==(string)language.SelectedItem)voice.Items.Add(item);
            voice.SelectedIndex=0;
        };
        voice.SelectedIndexChanged+=(s,e)=>{if(ready&&voice.SelectedItem!=null)SaveVoice();};
        language.SelectedIndex=0;
        ClientSize=new Size(656,516);
        Load+=(s,e)=>{
            uint dpi=96;
            try{dpi=GetDpiForWindow(Handle);}catch(EntryPointNotFoundException){}
            ResizeFor(dpi,Screen.FromHandle(Handle).WorkingArea);
            CenterToScreen();
            if(motion)Opacity=.02;
        };
        Shown+=(s,e)=>{opened=last=Now;SyncTimer();};
        VisibleChanged+=(s,e)=>SyncTimer();
        Resize+=(s,e)=>SyncTimer();
        SystemEventsSetup();
        timer.Tick+=(s,e)=>Frame();
        KeyPreview=true;
        KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape&&confirming){Confirm(false);e.Handled=true;}};
        FormClosing+=(s,e)=>{
            if(active==null)return;
            if(e.CloseReason==CloseReason.WindowsShutDown){active.Cancel();return;}
            e.Cancel=true;
            if(!active.IsCancellationRequested)Confirm(true);
        };
    }
    private void SystemEventsSetup()
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged+=PreferencesChanged;
    }
    private void PreferencesChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs args)
    {
        if(IsDisposed||!IsHandleCreated)return;
        motion=Animated;
        if(!motion){percent=target;Opacity=1;}
        SyncTimer();Invalidate(true);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged-=PreferencesChanged;
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
    private void SyncTimer()
    {
        if(IsDisposed||Disposing)return;
        timer.Enabled=Visible&&WindowState!=FormWindowState.Minimized&&motion;
        if(!timer.Enabled)Opacity=1;
    }
    private void Place(Control item,int x,int y,int w,int h)
    {
        item.Bounds=Rectangle.Round(new RectangleF(x*scale,y*scale,w*scale,h*scale));
    }
    private void PositionButton()
    {
        if(ready||failed)Place(install,436,456,180,40);
        else Place(install,224,353,208,41);
    }
    private void ResizeFor(uint dpi,Rectangle area)
    {
        scale=Math.Min(Math.Max(.5f,dpi/96f),Math.Min((area.Width-12)/656f,(area.Height-12)/516f));
        ClientSize=new Size((int)Math.Round(656*scale),(int)Math.Round(516*scale));
        PositionButton();
        Place(minimize,580,3,38,37);Place(closeButton,618,3,36,37);
        Place(links[0],188,406,65,34);Place(links[1],255,406,150,34);Place(links[2],408,406,75,34);
        foreach(var picker in new[]{language,voice})
        {
            picker.Font=new Font("Segoe UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel);
            picker.ItemHeight=Math.Max(14,(int)(25*scale));
        }
        Place(language,86,407,146,32);Place(voice,246,407,222,32);Place(preview,476,406,94,34);
        Place(abort,178,282,165,37);Place(keep,349,282,116,37);
        var old=Region;
        using(var path=Round(new RectangleF(0,0,ClientSize.Width,ClientSize.Height),16*scale))
            Region=new Region(path);
        if(old!=null)old.Dispose();
        Invalidate(true);
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x02E0&&links[0]!=null)
        {
            var bounds=(NativeRect)Marshal.PtrToStructure(m.LParam,typeof(NativeRect));
            var at=new Point(bounds.Left,bounds.Top);
            ResizeFor((uint)(m.WParam.ToInt64()&65535),Screen.FromPoint(at).WorkingArea);
            Location=at;
            m.Result=IntPtr.Zero;return;
        }
        base.WndProc(ref m);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect {public int Left,Top,Right,Bottom;}
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(!confirming&&e.Button==MouseButtons.Left&&e.Y<44*scale)
        {
            ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);
        }
        base.OnMouseDown(e);
    }
    private void Confirm(bool visible)
    {
        confirming=visible;
        keep.Visible=abort.Visible=visible;
        foreach(var link in links)link.Visible=!visible&&!ready;
        language.Visible=voice.Visible=preview.Visible=ready&&!visible;
        minimize.Visible=closeButton.Visible=!visible;
        install.Visible=!visible&&(active==null||ready||failed);
        AcceptButton=visible?keep:install;
        if(visible)keep.Focus();
        Invalidate(true);
    }
    private void CancelInstall()
    {
        if(active==null)return;
        step="Cancelando…";quantity="";active.Cancel();Invalidate();
    }
    private void StartProgress()
    {
        started=true;failed=ready=false;
        install.Visible=install.Enabled=false;
        install.Text="Instalando…";
        began=changed=Now;percent=target=0;message=quantity=previousStep="";
        step="Preparando la descarga…";
        Invalidate();
    }
    private void UpdateProgress(string label,int value,long bytes)
    {
        if(label!=step){previousStep=step;step=label;changed=Now;}
        target=Math.Max(target,value);
        if(!motion)percent=target;
        quantity=label.StartsWith("Descargando")?
            String.Format("{0:0.0} de {1:0.0} MB    {2} %",bytes/1000000d,Package.DownloadBytes/1000000d,value):"";
        AccessibleDescription=step+" "+quantity;
        Invalidate();
    }
    private void FinishProgress(bool success,string note)
    {
        ready=success;failed=!success;ended=Now;message=note;
        if(success)target=100;
        if(!motion)percent=target;
        install.Text=success?"Abrir Órbita":"Reintentar";
        AccessibleDescription=success?"Órbita ya está instalada. Al abrirla podrás personalizar tu asistente y conectar tus cuentas.":note;
        PositionButton();Confirm(false);
    }
    private void Frame()
    {
        double now=Now,dt=Math.Min(.1,now-last);last=now;
        phase+=dt*(1+2*percent/100);
        percent+=(target-percent)*(1-Math.Exp(-dt*15));
        if(target-percent<.05)percent=target;
        if(Opacity<1)Opacity=Math.Max(.02,Transitions.Smooth((now-opened)/.48));
        foreach(Control item in Controls)
        {
            var button=item as ActionButton;
            if(button!=null&&button.Visible)button.Tick(dt,started&&!failed&&!ready?now-began:-1);
        }
        if(!confirming)Invalidate();
    }
    private static GraphicsPath Round(RectangleF rect,float r)
    {
        var path=new GraphicsPath();
        float d=Math.Min(2*r,Math.Min(rect.Width,rect.Height));
        path.AddArc(rect.Left,rect.Top,d,d,180,90);
        path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
        path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    private static void Write(Graphics g,string text,RectangleF rect,float size,Color color,bool bold=false,StringAlignment align=StringAlignment.Center)
    {
        using(var font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center})
            g.DrawString(text,font,brush,rect,format);
    }
    private static void Glow(Graphics g,RectangleF rect,Color color)
    {
        using(var path=new GraphicsPath())
        {
            path.AddEllipse(rect);
            using(var brush=new PathGradientBrush(path){CenterColor=color,SurroundColors=new[]{Color.FromArgb(0,color)}})
                g.FillPath(brush,path);
        }
    }
    private sealed class ActionButton:Button
    {
        public bool Primary,IsLink;
        private bool hover,down;
        private double level;
        internal double HoverLevel {get{return level;}}
        public ActionButton()
        {
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;DoubleBuffered=true;TabStop=true;
            SetStyle(ControlStyles.SupportsTransparentBackColor,true);
            BackColor=Color.Transparent;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        internal void Tick(double dt,double progressTime)
        {
            double target=hover?1:0;
            if(IsLink&&progressTime>0&&!hover)
            {
                var index=Array.IndexOf(((Setup)Parent).links,this);
                double t=progressTime-.46-index*.32;
                if(t>0&&t<.56)target=.85*Math.Sin(t*Math.PI/.56);
            }
            if(Primary||Math.Abs(target-level)>.001)
            {level+=(target-level)*(1-Math.Exp(-dt*18));Invalidate();}
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var owner=(Setup)Parent;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(owner.scale,owner.scale);
            float width=Width/owner.scale,height=Height/owner.scale;
            float over=(float)(owner.motion?level:hover?1:0);
            var rect=new RectangleF(0,0,width,height);
            if(Primary)
            {
                rect.Inflate(-1,-2);
                rect.Y+=down?2:-over*1.8f;
                using(var path=Round(rect,rect.Height/2))
                using(var fill=new LinearGradientBrush(rect,Ice,Mint,25f))
                {
                    g.FillPath(fill,path);
                    var state=g.Save();g.SetClip(path);
                    float x=(float)((owner.Now%4)/.9*1.65-.55)*width;
                    if(owner.motion&&x<width)
                    using(var sheen=new LinearGradientBrush(new PointF(x,0),new PointF(x+55,22),Color.Transparent,Color.Transparent))
                    {
                        sheen.InterpolationColors=new ColorBlend{Colors=new[]{Color.Transparent,Color.FromArgb(138,255,255,255),Color.Transparent},Positions=new[]{0f,.5f,1f}};
                        g.FillRectangle(sheen,x,0,65,height);
                    }
                    g.Restore(state);
                }
            }
            float size=Primary?14:IsLink?12:Text.Length==1?21:13;
            Color textColor=IsLink?Color.FromArgb(134+(int)(121*over),247+(int)(8*over),220+(int)(35*over)):Soft;
            Write(g,Text,rect,size,Primary?Color.FromArgb(8,36,36):hover?Color.White:textColor,Primary);
            if(IsLink&&over>0)
            using(var pen=new Pen(Ice,1))g.DrawLine(pen,8,height-6,8+(width-16)*over,height-6);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Round(RectangleF.Inflate(rect,-5,-4)),Color.White,Color.Black);
        }
    }
    private void Orbit(Graphics g,double time)
    {
        var state=g.Save();
        g.SetClip(new RectangleF(0,44,656,472));
        Glow(g,new RectangleF(80,-74,496,440),Color.FromArgb(55,failed?Coral:Color.FromArgb(67,122,158)));
        for(int i=0;i<6;i++)
        {
            int r=240+i*23;
            var rect=new Rectangle(328-r,257-r,r*2,r*2);
            using(var rail=new Pen(Color.FromArgb(25,165,193,206),.8f))
            using(var gradient=new LinearGradientBrush(rect,Ice,Lilac,0f))
            using(var pen=new Pen(gradient,2.5f+i*.32f))
            {
                g.DrawEllipse(rail,rect);
                pen.DashPattern=new[]{3f,16f,2f,22f,4f,10f,3f,31f,4f,17f};
                pen.DashOffset=(float)((time*(i%2==0?-10:9)+i*17)%1300);
                pen.DashCap=DashCap.Round;
                g.DrawEllipse(pen,rect);
            }
        }
        using(var shade=new LinearGradientBrush(new Rectangle(0,44,656,475),BackColor,BackColor,90f))
        {
            var clear=Color.FromArgb(0,BackColor);
            shade.InterpolationColors=new ColorBlend{Colors=new[]{BackColor,clear,clear,BackColor},Positions=new[]{0f,.35f,.62f,1f}};
            g.FillRectangle(shade,0,44,656,472);
        }
        if(started)
        {
            using(var dim=new LinearGradientBrush(new Rectangle(0,342,656,170),BackColor,BackColor,0f))
            {
                var clear=Color.FromArgb(0,BackColor);
                var solid=Color.FromArgb(247,BackColor);
                dim.InterpolationColors=new ColorBlend{Colors=new[]{clear,solid,solid,clear},Positions=new[]{0f,.16f,.84f,1f}};
                g.FillRectangle(dim,0,342,656,170);
            }
        }
        g.TranslateTransform(328,148);
        double age=motion?Now-ended:2;
        if(ready&&age<1.4)
        {
            float radius=60+(float)Transitions.Smooth(age/1.4)*125;
            using(var ring=new Pen(Color.FromArgb((int)(100*Math.Sin(Math.PI*age/1.4)),Ice),1.2f))
                g.DrawEllipse(ring,-radius,-radius,radius*2,radius*2);
        }
        for(int i=0;i<3;i++)
        {
            float r=54+7*i;
            using(var pen=new Pen(Color.FromArgb(139-i*34,failed?Coral:Ice),2))
            {
                pen.DashPattern=new[]{2f,13f,3f,19f,2f,9f};
                pen.DashOffset=(float)((time*(i%2==0?12:-11))%1200);
                pen.DashCap=DashCap.Round;
                g.DrawEllipse(pen,-r,-r,r*2,r*2);
            }
        }
        Glow(g,new RectangleF(-63,-63,126,126),Color.FromArgb(65,failed?Coral:Color.CornflowerBlue));
        using(var gradient=new LinearGradientBrush(new PointF(-41,0),new PointF(41,0),failed?Coral:Ice,failed?Color.Salmon:Lilac))
        using(var pen=new Pen(gradient,6))
        {
            g.RotateTransform((float)(time*19%360)+45);
            g.DrawEllipse(pen,-40,-21,80,42);
            g.RotateTransform(-90);
            g.DrawEllipse(pen,-40,-21,80,42);
        }
        g.Restore(state);
    }
    private void Progress(Graphics g,double now)
    {
        double age=motion?now-ended:2;
        float p=failed||ready||!motion?1:(float)Transitions.Smooth((now-began)/.45);
        float check=ready?(float)Transitions.Smooth(age/.45):0;
        float width=(208+248*p)*(1-check)+44*check;
        float height=(41-33*p)*(1-check)+44*check;
        var rect=new RectangleF(328-width/2,374-13*p-height/2,width,height);
        using(var path=Round(rect,height/2))
        using(var fill=new LinearGradientBrush(rect,Ice,Lilac,0f))
        using(var well=new SolidBrush(Color.FromArgb(37,49,62)))
        {
            fill.InterpolationColors=new ColorBlend{Colors=new[]{Color.FromArgb(85,219,255),Ice,Lilac},Positions=new[]{0f,.52f,1f}};
            g.FillPath(well,path);
            var save=g.Save();g.SetClip(path);
            float fraction=ready?1:failed?Math.Max(.05f,(float)percent/100):1-p+p*(float)percent/100;
            var filled=new RectangleF(rect.X,rect.Y,width*fraction,height);
            if(failed){using(var red=new SolidBrush(Coral))g.FillRectangle(red,filled);}
            else
            {
                g.FillRectangle(fill,filled);
                if(motion&&!ready)
                {
                    if(quantity!="")g.SetClip(filled,CombineMode.Intersect);
                    float x=rect.Left+(float)(now%1.18/1.18)*(width+108)-108;
                    using(var band=new LinearGradientBrush(new PointF(x,0),new PointF(x+108,0),Color.Transparent,Color.Transparent))
                    {
                        var light=quantity==""?Ice:Color.White;
                        band.InterpolationColors=new ColorBlend{Colors=new[]{Color.Transparent,light,Color.Transparent},Positions=new[]{0f,.5f,1f}};
                        g.FillRectangle(band,x,rect.Y,108,height);
                    }
                }
            }
            g.Restore(save);
        }
        if(ready)
        {
            float u=(float)Transitions.Smooth((age-.16)/.5);
            using(var pen=new Pen(Color.FromArgb(12,40,40),3){StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                float first=Math.Min(1,u/.36f),second=Math.Max(0,(u-.36f)/.64f);
                if(u>0)g.DrawLine(pen,319,361,319+6*first,361+6*first);
                if(second>0)g.DrawLine(pen,325,367,325+13*second,367-13*second);
            }
        }
        if(ready||failed)
        {
            if(ready)
            {
                Write(g,"Idioma de voz",new RectangleF(86,381,146,23),12,Soft,false,StringAlignment.Near);
                Write(g,"Voz",new RectangleF(246,381,222,23),12,Soft,false,StringAlignment.Near);
            }
            Write(g,message,new RectangleF(36,456,377,42),12,failed?Color.LightSalmon:Soft);
            return;
        }
        if(p<.8f)return;
        float roll=motion?(float)Transitions.Smooth((now-changed)/.23):1;
        Write(g,previousStep,new RectangleF(100,372-16*roll,255,24),12,Color.FromArgb((int)(255*(1-roll)),Soft),false,StringAlignment.Near);
        Write(g,step,new RectangleF(100,372+16*(1-roll),255,24),12,Color.FromArgb((int)(255*roll),Soft),false,StringAlignment.Near);
        Write(g,quantity,new RectangleF(348,372,208,24),12,Ice,false,StringAlignment.Far);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(scale,scale);
        double now=Now;
        if(failed&&motion&&now-ended<.32)
            g.TranslateTransform((float)(8*Math.Sin((now-ended)*Math.PI*6/.32)),0);
        Orbit(g,phase);
        using(var pen=new Pen(Color.FromArgb(55,184,200,228),1))
        using(var badge=Round(new RectangleF(68,13,73,18),9))
        using(var border=Round(new RectangleF(.6f,.6f,654.8f,514.8f),16))
        {
            g.DrawLine(pen,0,44,656,44);
            g.DrawPath(pen,badge);
            g.DrawPath(pen,border);
        }
        Write(g,"Órbita",new RectangleF(12,1,50,42),14,Color.White,true);
        Write(g,"Windows x64",new RectangleF(68,11,73,22),10,Soft);
        Write(g,ready?"Órbita ya está instalada":"Tus cuentas en un solo lugar",new RectangleF(60,224,536,50),31,Color.White,true);
        Write(g,ready?"Al abrirla podrás personalizar tu asistente y conectar tus cuentas.":
            "Conecta ChatGPT y usa los proveedores disponibles en Modelos.\nClaude requiere API. Órbita descargará Node.js desde su sitio oficial.\nSe instalará en D:\\Orbita. Necesitas 2 GB libres.",new RectangleF(92,271,472,63),13,Soft);
        if(!started)
        {
            Glow(g,new RectangleF(190,320,276,108),Color.FromArgb(105+(int)(55*install.HoverLevel),Mint));
            string caption=String.Format("Descarga de {0:0} MB. Las API son opcionales y pueden tener coste.",Package.DownloadBytes/1000000d);
            Write(g,caption,new RectangleF(65,463,526,36),11,Color.FromArgb(151,165,179));
        }
        else Progress(g,now);
        if(confirming)
        {
            using(var dim=new SolidBrush(Color.FromArgb(181,3,9,15)))
            using(var card=Round(new RectangleF(136,165,384,180),19))
            using(var bg=new SolidBrush(Color.FromArgb(28,36,48)))
            {
                g.FillRectangle(dim,0,0,656,516);g.FillPath(bg,card);
                Write(g,"¿Cancelar la instalación?",new RectangleF(150,182,356,42),22,Color.White,true);
                Write(g,"La instalación de Órbita está en curso.",new RectangleF(150,225,356,30),15,Soft);
            }
        }
        base.OnPaint(e);
    }
}
