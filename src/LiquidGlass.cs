using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbita;

// Rounded-box displacement from bilalgursen/liquid-glass, refractionMap.ts
// 38ed8b9b2792e80cc6878230f395318a9c1d4d61. See licencias/LiquidGlass.txt.
// Only the material is sampled. Text and input remain native WPF children.
internal sealed class GlassLens : Decorator
{
    public double Radius {get;set;}=20;
    private ImageBrush? surface;
    private bool wasLight;
    private readonly RadialGradientBrush reflection=new(
        Color.FromArgb(115,124,255,230),Color.FromArgb(0,124,255,230));
    private double lightAt=.45;

    internal void Illuminate(double position)
    {
        if(Math.Abs(position-lightAt)<.001)return;
        lightAt=position;
        InvalidateVisual();
    }
    internal static ImageBrush Texture(int width,int height,double radius,bool light,bool mint=false)
    {
        var pixels=new byte[width*height*4];
        double hx=width*.5,hy=height*.5,half=Math.Min(hx,hy),r=Math.Min(radius,half);
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            double px=x+.5-hx,py=y+.5-hy;
            double dx=Math.Abs(px)-hx+r,dy=Math.Abs(py)-hy+r;
            double d=Math.Sqrt(Math.Pow(Math.Max(dx,0),2)+Math.Pow(Math.Max(dy,0),2))+Math.Min(Math.Max(dx,dy),0)-r;
            double ratio=Math.Clamp(1-Math.Abs(d)/half,0,1);
            double edge=Math.Clamp((1.5-d)*.5,0,1);
            double k=.011*Math.Pow(ratio,8)*edge*edge*(3-2*edge)/Math.Max(.0001,Math.Sqrt(px*px+py*py));
            double u=.5+(px-px*k*960)/width;
            double v=.5+(py-py*k*720)/height;
            double shine=Math.Exp(-Math.Abs(d+2)*.67)*(.3+.7*Math.Pow(Math.Cos(u*5+v*4),2));
            double blue=Math.Exp(-10*(1-u)-20*(v-.85)*(v-.85));
            double tint=Math.Exp(-12*u-35*(v-.12)*(v-.12))+Math.Exp(-12*(1-u)-18*(v-.54)*(v-.54));
            double shade=light?221+16*(1-v):16+20*(1-v)*(1-u*.7);
            double glow=shine*(light?56:93);
            int offset=(y*width+x)*4;
            pixels[offset]=(byte)Math.Clamp(shade+13+glow+blue*59+tint*48+(mint?21:0),0,255);
            pixels[offset+1]=(byte)Math.Clamp(shade+7+glow+blue*29+tint*53+(mint?34:0),0,255);
            pixels[offset+2]=(byte)Math.Clamp(shade+glow+blue*25+tint*13+(mint?5:0),0,255);
            pixels[offset+3]=255;
        }
        var image=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
        image.Freeze();
        var brush=new ImageBrush(image);
        brush.Freeze();
        return brush;
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<2||h<2)return;
        var rect=new Rect(0,0,w,h);
        if(SystemParameters.HighContrast)
        {
            dc.DrawRoundedRectangle(SystemColors.WindowBrush,new Pen(SystemColors.WindowTextBrush,1),rect,Radius,Radius);
            return;
        }
        bool light=TryFindResource("Base") is SolidColorBrush b&&b.Color.R>150;
        if(surface==null||light!=wasLight)
        {
            // Fixed-resolution textures keep live window resizing allocation-free.
            surface=h>120?Texture(218,774,Radius,light):Texture((int)w,(int)h,Radius,light);
            wasLight=light;
        }
        dc.DrawRoundedRectangle(surface,new Pen(OrbitGlyph.ColorBrush(light?"#839DAE":"#739FAFBE"),1),rect,Radius,Radius);
        if(h<110)return;
        dc.PushClip(new RectangleGeometry(rect,Radius,Radius));
        dc.DrawEllipse(reflection,null,new Point(w+8,h*lightAt),28,h*.21);
        dc.DrawEllipse(reflection,null,new Point(w*(1-lightAt),h+3),w*.32,10);
        dc.Pop();
    }
}

internal partial class MainWindow
{
    private void OpenPersonal(object sender,RoutedEventArgs e)=>ShowPage("Ajustes");

    private void FitShell(object sender,SizeChangedEventArgs e)
    {
        bool wide=e.NewSize.Width>=1150;
        bool low=e.NewSize.Height<730;
        double inset=wide?40:20;
        RailColumn.Width=new GridLength(wide?246:216);
        Rail.Margin=new Thickness(wide?28:10,low?8:28,0,low?8:28);
        TitleHeight.Height=new GridLength(low?54:wide?104:66);
        TitleStrip.Margin=new Thickness(inset,low?0:wide?30:0,28,0);
        Grid.SetRow(DestinationLens,wide?0:1);
        DestinationLens.Margin=wide?new Thickness(0,low?0:30,135,0):new Thickness(0,0,0,4);
        Home.Margin=new Thickness(inset,0,inset,low?10:28);
        Intro.MaxHeight=low?113:170;
        RailHeader.Height=new GridLength(low?54:78);
        foreach(var button in menus.Values)button.Padding=new Thickness(11,low?4:9,8,low?4:9);
        NavCategory.Margin=low?new Thickness(12,6,0,4):new Thickness(12,25,0,10);
        Suggestions.Height=low?45:wide?61:55;
        Suggestions.Margin=new Thickness(-6,low?9:19,-6,0);
        foreach(Button b in Suggestions.Children)b.FontSize=wide?17:13;
    }

    private void PlaceModes()
    {
        bool front=Welcome.Visibility==Visibility.Visible&&Dialog.Visibility!=Visibility.Visible&&TeamBoard.Visibility!=Visibility.Visible;
        if(front&&ModeSlot.Child==null)
        {
            InputStack.Children.Remove(ModeLens);
            ModeLens.Margin=new Thickness(0);
            ModeSlot.Child=ModeLens;
        }
        else if(!front&&ModeSlot.Child!=null)
        {
            ModeSlot.Child=null;
            ModeLens.Margin=new Thickness(0,0,0,10);
            InputStack.Children.Insert(InputStack.Children.IndexOf(InputFrame),ModeLens);
        }
    }
    private void SetGreeting()
    {
        PersonalHello.Visibility=Options.Personal.DisplayName.Length>0?Visibility.Visible:Visibility.Collapsed;
        PersonalHello.Text="Hola, "+Options.Personal.DisplayName;
        Greeting.Text=mode switch {
            Mode.Dictate=>"Habla para escribir",
            Mode.Guide=>"¿Qué quieres encontrar?",
            Mode.Look=>"¿Qué quieres revisar?",
            _=>"¿En qué te ayudo?"
        };
    }
}
