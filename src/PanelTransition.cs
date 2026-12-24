using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbita;

internal partial class MainWindow
{
    private Overlay? snapshot;
    private void CloseSnapshot()
    {
        var old=snapshot;
        snapshot=null;
        old?.Close();
    }

    private void FoldToIsland()
    {
        CloseSnapshot();
        if(!Motion.Enabled||pill==null||!IsVisible||WindowState==WindowState.Minimized||!Shell.IsArrangeValid)return;
        try
        {
            var dpi=VisualTreeHelper.GetDpi(Shell);
            var origin=Shell.PointToScreen(new Point());
            int w=(int)Math.Ceiling(Shell.ActualWidth*dpi.DpiScaleX);
            int h=(int)Math.Ceiling(Shell.ActualHeight*dpi.DpiScaleY);
            if(w<=0||h<=0||(long)w*h>12000000)return;
            var bitmap=new RenderTargetBitmap(w,h,dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
            bitmap.Render(Shell);
            bitmap.Freeze();
            var x=origin.X/dpi.DpiScaleX;
            var y=origin.Y/dpi.DpiScaleY;
            double cx=pill.Left+pill.Width/2,cy=pill.Top+21;
            double left=Math.Min(x,cx-150),top=Math.Min(y,cy-25);
            var image=new Image{Source=bitmap,Width=Shell.ActualWidth,Height=Shell.ActualHeight,RenderTransformOrigin=new(.5,.5)};
            Canvas.SetLeft(image,x-left);Canvas.SetTop(image,y-top);
            var zoom=new ScaleTransform();
            var move=new TranslateTransform();
            image.RenderTransform=new TransformGroup{Children={zoom,move}};
            var frame=new Flight{
                Left=left,Top=top,Width=Math.Max(x+image.Width,cx+150)-left,Height=Math.Max(y+image.Height,cy+25)-top,
                Content=new Canvas{Children={image}}};
            snapshot=frame;
            frame.Show();
            const int duration=490;
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Motion.Tween(1,265/image.Width,duration));
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Motion.Tween(1,42/image.Height,duration));
            move.BeginAnimation(TranslateTransform.XProperty,Motion.Tween(0,cx-x-image.Width/2,duration));
            move.BeginAnimation(TranslateTransform.YProperty,Motion.Tween(0,cy-y-image.Height/2,duration));
            var fade=Motion.Tween(1,0,300,190);
            fade.Completed+=(_,_)=>{if(snapshot==frame)CloseSnapshot();};
            image.BeginAnimation(OpacityProperty,fade);
        }
        catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {CloseSnapshot();}
    }

    private sealed class Flight : Overlay
    {
        public Flight():base(true){IsHitTestVisible=false;}
    }

    private void ReturnFromIsland()
    {
        CloseSnapshot();
        if(!Motion.Enabled||pill==null||ActualWidth<1||ActualHeight<1)return;
        var dpi=VisualTreeHelper.GetDpi(pill);
        var from=PointFromScreen(new Point((pill.Left+pill.Width/2)*dpi.DpiScaleX,(pill.Top+21)*dpi.DpiScaleY));
        Motion.Enter(Shell,x:from.X-ActualWidth*.5,y:from.Y-ActualHeight*.5,scale:.18,ms:510);
    }
}
