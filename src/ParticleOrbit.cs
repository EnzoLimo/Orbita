using System.Windows;
using System.Windows.Media;
using static System.Math;

namespace Orbita;

internal sealed partial class OrbitGlyph
{
    private static readonly Pen[,] ink=CreateInk();
    private static Pen[,] CreateInk()
    {
        var pens=new Pen[2,7];
        for(int theme=0;theme<2;theme++)
        {
            var color=new LinearGradientBrush{
                MappingMode=BrushMappingMode.Absolute,StartPoint=new(-150,0),EndPoint=new(150,0)};
            color.GradientStops.Add(new(ColorOf(theme==0?"#85FFE0":"#007C72"),0));
            color.GradientStops.Add(new(ColorOf(theme==0?"#83DAFE":"#176FA5"),.45));
            color.GradientStops.Add(new(ColorOf(theme==0?"#C2A4FF":"#7142CB"),1));
            for(int i=0;i<7;i++)
            {
                var pen=new Pen(color,i switch{0=>1.45,1=>1.6,6=>10,_=>1.5+i*.44}){
                    StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                pen.Freeze();pens[theme,i]=pen;
            }
        }
        return pens;
    }
    private static readonly double[] opacity=[.29,.65,.28,.46,.67,.92,.08];
    private static void DrawWave(DrawingContext dc,bool light,double phase,double energy)
    {
        foreach(int side in new[]{-1,1})
        {
            var color=ColorOf(side<0?(light?"#007264":"#78EDDC"):(light?"#604FA1":"#A7A8FF"));
            var pen=new Pen(new SolidColorBrush(color),4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            for(int i=0;i<22;i++)
            {
                double t=i/21d;
                double h=(7+42*Pow(Sin(PI*t*1.17+.76),2)+30*Pow(Sin(PI*t*2.35),4))*
                    (.71+.25*Cos(i*1.26+side*phase*2)+energy*.36);
                double x=side*(207+i*12.8);
                dc.PushOpacity(.9-.86*t);
                dc.DrawLine(pen,new(x,-h),new(x,h));
                dc.Pop();
            }
            var glow=new RadialGradientBrush(Color.FromArgb(53,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B));
            dc.DrawEllipse(glow,null,new(side*111,-side*29),156,195);
        }
        DrawParticles(dc,light,phase,energy,true);
    }
    private static void DrawParticles(DrawingContext dc,bool light,double phase,double energy,bool wave=false)
    {
        var aura=new RadialGradientBrush();
        aura.GradientStops.Add(new(Colors.Transparent,.15));
        aura.GradientStops.Add(new(ColorOf(light?"#304995FF":"#365A8CFF"),.54));
        aura.GradientStops.Add(new(Colors.Transparent,1));
        dc.DrawEllipse(aura,null,new(0,0),230,230);
        // Batch the particle strokes by brightness instead of creating individual controls.
        var paths=new StreamGeometry[6];
        var layers=new StreamGeometryContext[paths.Length];
        for(int i=0;i<paths.Length;i++){paths[i]=new();layers[i]=paths[i].Open();}
        void Dash(int layer,double a,double radius,double length,double tilt)
        {
            double x=Cos(a)*radius,y=Sin(a)*radius;
            layers[layer].BeginFigure(new(x,y),false,false);
            layers[layer].LineTo(new(x+length*Cos(tilt),y+length*Sin(tilt)),true,false);
        }
        for(int i=0;!wave&&i<100;i++)
        {
            double a=Tau*i/100;
            Dash(i%10==0?1:0,a,180,i%25==0?24:i%10==0?17:9+8*energy*(1+Sin(i+phase*4)),a);
        }
        for(int layer=0;layer<16;layer++)
        for(int j=0;j<59;j++)
        {
            double p=layer/15d;
            double a=Tau*(j/59d+layer*.38223+.0038*Sin(j*394.31+layer*471.46))+phase*(.23+p*.16);
            double u=2*a+phase*.65+p*1.64;
            double radius=128+22*Sin(u)+25*(p-.5)+5*Sin(j*107.31+layer*9.41)+8*Cos(4*a+phase*.8)+energy*9*Sin(5*a+phase);
            double slope=52*Cos(u)-32*Sin(4*a+phase*.8);
            if(wave)
            {
                radius=134+22*Sin(2*a+phase*.63+p*4.9)+14*(p-.5)+9*Cos(4*a+phase+PI)+5*Sin(j*107.31+layer*9.41)+energy*9*Sin(5*a+phase);
                slope=44*Cos(2*a+phase*.63+p*4.9)+36*Sin(4*a+phase);
            }
            double intensity=.5+.5*Sin(a*3+phase+p*3);
            Dash(2+(int)(intensity*3.99),a,radius,3+5*intensity,a+PI/2-Atan2(slope,radius));
        }
        for(int i=0;!wave&&i<36;i++)
        {
            double a=i*2.4+phase*.19,f=(i*.618+phase*.11)%1;
            Dash(2+(int)(Sin(f*PI)*2),a,153+94*f,4+5*f,a+.7);
        }
        for(int i=0;i<paths.Length;i++)
        {
            layers[i].Close();
            paths[i].Freeze();
            dc.PushOpacity(opacity[i]);
            dc.DrawGeometry(null,ink[light?1:0,i],paths[i]);
            dc.Pop();
            if(i<4)continue;
            dc.PushOpacity(opacity[6]);
            dc.DrawGeometry(null,ink[light?1:0,6],paths[i]);
            dc.Pop();
        }
    }
}

internal partial class MainWindow
{
    private bool rendering,firstOpen=true;
    private TimeSpan lastFrame;
    private void ConnectGlass()
    {
        IsVisibleChanged+=(_,_)=>{
            if(IsVisible)
            {
                Motion.Enter(Shell,y:firstOpen?14:0,scale:firstOpen?.96:1,ms:firstOpen?500:200);
                if(firstOpen)
                {
                    Motion.Enter(Orb,scale:.75,ms:670,delay:80);
                    Motion.Enter(Greeting,y:14,delay:170);
                    Motion.Enter(Subtitle,y:10,delay:220);
                    Motion.Enter(InputStack,y:18,ms:450,delay:260);
                    firstOpen=false;
                }
            }
            AnimateGlass();
        };
        Activated+=(_,_)=>AnimateGlass();
        Deactivated+=(_,_)=>AnimateGlass();
        StateChanged+=(_,_)=>AnimateGlass();
        Welcome.IsVisibleChanged+=(_,_)=>AnimateGlass();
        Closed+=(_,_)=>StopGlass();
    }
    private void StopGlass()
    {
        if(!rendering)return;
        CompositionTarget.Rendering-=DrawGlass;
        rendering=false;
        lastFrame=TimeSpan.Zero;
    }
    private void AnimateGlass()
    {
        if(!Motion.Enabled||!IsActive||!IsVisible||WindowState==WindowState.Minimized||!Welcome.IsVisible||disposed)
        {StopGlass();return;}
        if(rendering)return;
        rendering=true;
        CompositionTarget.Rendering+=DrawGlass;
    }
    private void DrawGlass(object? sender,EventArgs e)
    {
        if(!Motion.Enabled){StopGlass();return;}
        var now=((RenderingEventArgs)e).RenderingTime;
        double dt=lastFrame==TimeSpan.Zero?1d/60:Min(.1,(now-lastFrame).TotalSeconds);
        if(dt<=0)return;
        lastFrame=now;
        float level=phase==Phase.Listening?recorder.Level:
            liveLink==null||!Talking?0:liveStatus=="Hablando"?Volatile.Read(ref liveLink.Playback):Volatile.Read(ref liveLink.Input);
        double target=Min(1,Sqrt(Clamp(level,0,1))*2.1);
        Orb.Energy+=(target-Orb.Energy)*(1-Exp(-dt/(target>Orb.Energy?.05:.2)));
        Orb.Shift+=dt*(.94+Orb.Energy*.88);
        Orb.InvalidateVisual();
        RailMark.Shift=Orb.Shift*.6;
        RailMark.InvalidateVisual();
        Rail.Illuminate(.5+.43*Sin(Orb.Shift*1.6));
    }
}
