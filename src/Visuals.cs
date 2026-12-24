using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Rectangle = System.Drawing.Rectangle;

namespace Orbita;

internal sealed partial class OrbitGlyph : FrameworkElement
{
    public bool Compact {get;set;}
    public bool SoundWave {get;set;}
    public bool Light {get;set;}
    public double Energy {get;set;}
    public double Shift {get;set;}
    internal static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    internal static SolidColorBrush ColorBrush(string hex)
    {
        var brush=new SolidColorBrush(ColorOf(hex));
        brush.Freeze();
        return brush;
    }
    protected override void OnRender(DrawingContext dc)
    {
        var scale=Math.Min(ActualWidth/(SoundWave?1020:Compact?100:490),ActualHeight/(SoundWave?415:Compact?100:490));
        if(scale<=0)return;
        dc.PushTransform(new TranslateTransform(ActualWidth/2,ActualHeight/2));
        dc.PushTransform(new ScaleTransform(scale,scale));
        if(SoundWave)DrawWave(dc,Light,Shift,Energy);
        else Draw(dc,Compact,Light,Shift,Energy);
        dc.Pop();
        dc.Pop();
    }
    public static void Draw(DrawingContext dc,bool compact,bool light,double shift=0,double energy=0)
    {
        string mint=light?"#008576":"#86FFE0";
        string lilac=light?"#6855CB":"#AA99FF";
        var color = new LinearGradientBrush {StartPoint=new(0,.33),EndPoint=new(1,.77)};
        color.GradientStops.Add(new(ColorOf(mint),0));
        color.GradientStops.Add(new(ColorOf(light?"#188FAB":"#6CE3FF"),.43));
        color.GradientStops.Add(new(ColorOf(light?"#4561DC":"#83A9FF"),.69));
        color.GradientStops.Add(new(ColorOf(lilac),1));
        if(compact)
        {
            dc.PushTransform(new RotateTransform(-38+shift*20));
            dc.DrawEllipse(null,new Pen(color,9),new(0,0),42,24);
            dc.PushTransform(new RotateTransform(78));
            dc.DrawEllipse(null,new Pen(color,8),new(0,0),42,24);
            dc.Pop();
            dc.DrawEllipse(ColorBrush(mint),null,new(30,17),8,8);
            dc.Pop();
            return;
        }

        DrawParticles(dc,light,shift,energy);
    }
    public static BitmapSource Render(FrameworkElement element,int width,int height)
    {
        element.Measure(new(width,height));
        element.Arrange(new(0,0,width,height));
        element.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(element);
        bmp.Freeze();
        return bmp;
    }
    public static void Export(BitmapSource image,string path)
    {
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var output=File.Create(path);
        png.Save(output);
    }
    public static void Icon(string path)
    {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen())
        {
            dc.DrawRoundedRectangle(ColorBrush("#121C23"),null,new Rect(0,0,256,256),62,62);
            dc.PushTransform(new TranslateTransform(128,128));
            dc.PushTransform(new ScaleTransform(2.42,2.42));
            Draw(dc,true,false);
            dc.Pop();
            dc.Pop();
        }
        var bitmap=new RenderTargetBitmap(256,256,96,96,PixelFormats.Pbgra32);
        bitmap.Render(v);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer=new MemoryStream();
        png.Save(buffer);
        using var writer=new BinaryWriter(File.Create(path));
        writer.Write(new byte[]{0,0,1,0,1,0,0,0,0,0,1,0,32,0});
        writer.Write((int)buffer.Length);
        writer.Write(22);
        writer.Write(buffer.ToArray());
    }
}

internal class Overlay : Window
{
    protected Overlay(bool passive)
    {
        AllowsTransparency=true;
        WindowStyle=WindowStyle.None;
        Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;
        ShowActivated=!passive;
        Topmost=true;
        SourceInitialized+=(_,_)=>{
            nint h = new WindowInteropHelper(this).Handle;
            if(passive)
            {
                nint ex=Native.GetWindowLongPtrW(h,-20);
                Native.SetWindowLongPtrW(h,-20,ex | 0x08000080);
            }
            Native.SetWindowDisplayAffinity(h,0x11);
        };
    }
}

internal sealed class Marker : Overlay
{
    private readonly DispatcherTimer timer = new() {Interval=TimeSpan.FromMilliseconds(160)};
    public Marker(Spot spot,WindowRef window) : base(true)
    {
        Title="Órbita · Guía";
        IsHitTestVisible=false;
        Content=new Border {BorderThickness=new(3), CornerRadius=new(12), BorderBrush=OrbitGlyph.ColorBrush("#4FFFD2"),
            Background=OrbitGlyph.ColorBrush("#142FFFD6"),Child=new Border {BorderBrush=OrbitGlyph.ColorBrush("#B00A2932"),BorderThickness=new(1),CornerRadius=new(8)}};
        var area=spot.Area;
        var bounds=Windows.Bounds(window);
        var started=DateTime.UtcNow;
        void Place()
        {
            var rect=Windows.Bounds(window);
            var handle=new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(handle,-1,rect.X+area.X-bounds.X-6,rect.Y+area.Y-bounds.Y-6,
                Math.Max(area.Width+12,32),Math.Max(area.Height+12,26),0x10);
        }
        SourceInitialized+=(_,_)=>{
            var hwnd=new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(hwnd,-20,Native.GetWindowLongPtrW(hwnd,-20)|0x20);
            Place();
        };
        Loaded+=(_,_)=>{ Place(); timer.Start(); };
        Closed+=(_,_)=>timer.Stop();
        timer.Tick+=(_,_)=>
        {
            if(!Native.IsWindowVisible(window.Handle)||Native.IsIconic(window.Handle)||
               (DateTime.UtcNow-started).TotalSeconds>14||!Windows.InOrbita()&&Native.GetForegroundWindow()!=window.Handle)
            { Close(); return; }
            try { Place(); } catch { Close(); }
        };
    }
}

internal sealed class Snip : Overlay
{
    private readonly System.Windows.Controls.Canvas canvas = new() { Background=OrbitGlyph.ColorBrush("#32101A24") };
    private readonly Border region=new() {BorderBrush=OrbitGlyph.ColorBrush("#7AFFD1"),BorderThickness=new(2),Background=OrbitGlyph.ColorBrush("#1D77FFC4")};
    private Point origin;
    public Rectangle Selection { get;private set; }
    public Snip() : base(false)
    {
        Title="Órbita · Selecciona una región";
        Cursor=Cursors.Cross;
        var display=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        SourceInitialized+=(_,_)=> Native.SetWindowPos(new WindowInteropHelper(this).Handle,-1,display.X,display.Y,display.Width,display.Height,0);
        Content=canvas;
        canvas.Children.Add(new TextBlock {Text="  Arrastra para recortar  ·  Esc para cancelar  ",Padding=new(8),
            Background=OrbitGlyph.ColorBrush("#161C24"),Foreground=Brushes.White,Margin=new(18),FontSize=16});
        canvas.Children.Add(region);
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)DialogResult=false;};
        MouseRightButtonDown+=(_,_)=>DialogResult=false;
        MouseLeftButtonDown+=(_,e)=>{origin=e.GetPosition(canvas);canvas.CaptureMouse();};
        MouseMove+=(_,e)=>{
            if(!canvas.IsMouseCaptured)return;
            var r=new Rect(origin,e.GetPosition(canvas));
            Canvas.SetLeft(region,r.Left);
            Canvas.SetTop(region,r.Top);
            region.Width=r.Width;
            region.Height=r.Height;
        };
        MouseLeftButtonUp+=(_,e)=>{
            if(!canvas.IsMouseCaptured)return;
            canvas.ReleaseMouseCapture();
            var rect=new Rect(PointToScreen(origin),PointToScreen(e.GetPosition(canvas)));
            Selection=Rectangle.Intersect(display,new((int)rect.X,(int)rect.Y,(int)rect.Width,(int)rect.Height));
            DialogResult=Selection.Width>=20&&Selection.Height>=20;
        };
    }

    public static Shot Capture(Rectangle part)
    {
        using var image=new System.Drawing.Bitmap(part.Width,part.Height);
        using var graphics=System.Drawing.Graphics.FromImage(image);
        graphics.CopyFromScreen(part.Location,System.Drawing.Point.Empty,part.Size);
        return Vision.Encode(image,part);
    }
}
