using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Orbita;

internal partial class MainWindow
{
    private Action? advancedPage;
    private void LegacyPage(Action render)
    {
        if(approval!=null)return;
        advancedPage=render;
        Page.Children.Clear();
        PageScroll.ScrollToTop();
        HeaderTools(Btn("‹  Volver a "+section,()=>{advancedPage=null;ShowPage(section);},"Ghost"),HorizontalAlignment.Left);
        render();
    }

    private void HeaderTools(UIElement element,HorizontalAlignment align=HorizontalAlignment.Right)
    {
        ToolsSlot.HorizontalAlignment=align;
        ToolsSlot.Child=element;
    }

    private static Color Accent(int tint)=>OrbitGlyph.ColorOf(tint switch {
        1=>"#85D4FF",2=>"#B8A0FF",3=>"#FF8889",_=>"#86F7DC"});

    private Border Surface(UIElement child,bool featured=false,int tint=0,double pad=20)
    {
        var panel=new Border{
            Child=child,BorderThickness=new(featured?2:1),Padding=new(pad),CornerRadius=new(18),
            BorderBrush=Brush(featured?"Spectrum":"Rim"),Background=Brush("Sheet")
        };
        if(Options.Light||SystemParameters.HighContrast)return panel;
        Color accent=Accent(tint);
        var bg=new DrawingGroup();
        using(var dc=bg.Open())
        {
            var rect=new Rect(0,0,1,1);
            dc.DrawRectangle(Brush("Sheet"),null,rect);
            void Bloom(Color c,double x,double y,byte alpha)
            {
                c.A=alpha;
                var spot=new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)){
                    Center=new(x,y),GradientOrigin=new(x,y),RadiusX=.72,RadiusY=.9};
                dc.DrawRectangle(spot,null,rect);
            }
            Bloom(accent,featured?.06:.45,featured?.38:1.1,featured?(byte)37:(byte)23);
            if(featured)Bloom(Accent(2),.85,.27,34);
        }
        bg.Freeze();
        panel.Background=new DrawingBrush(bg);
        if(featured)panel.Effect=new DropShadowEffect{Color=accent,Opacity=.14,BlurRadius=28,ShadowDepth=0};
        return panel;
    }

    private Border Badge(string glyph,int tint=0,double size=40)
    {
        var c=Accent(tint);
        bool adaptive=Options.Light||SystemParameters.HighContrast;
        var icon=Label(glyph,size*.49,"Teal");
        icon.FontFamily=icons;
        icon.HorizontalAlignment=HorizontalAlignment.Center;
        if(!adaptive)icon.Foreground=new SolidColorBrush(c);
        return new Border{
            Width=size,Height=size,CornerRadius=new(size/2),VerticalAlignment=VerticalAlignment.Center,Child=icon,
            Background=adaptive?Brush("Active"):new SolidColorBrush(Color.FromArgb(27,c.R,c.G,c.B)),
            BorderBrush=adaptive?Brush("Line"):new SolidColorBrush(Color.FromArgb(56,c.R,c.G,c.B)),
            BorderThickness=new(1)};
    }

    private CheckBox Toggle(bool initial,Action<bool> changed,string name)
    {
        var toggle=new CheckBox{Template=AllowAutomatic.Template,IsChecked=initial,Width=44,
            VerticalAlignment=VerticalAlignment.Center,Cursor=System.Windows.Input.Cursors.Hand};
        AutomationProperties.SetName(toggle,name);
        toggle.Click+=(_,_)=>changed(toggle.IsChecked==true);
        return toggle;
    }

    private Grid Columns(double gap,params (double Weight,FrameworkElement Child)[] items)
    {
        var grid=new Grid();
        foreach(var item in items)grid.Children.Add(item.Child);
        bool? stacked=null;
        void Fit(double width)
        {
            bool single=width>0&&width<(items.Length>=3?770:595);
            if(single==stacked)return;
            stacked=single;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            for(int i=0;i<items.Length;i++)
            {
                if(single)
                {
                    if(i>0)grid.RowDefinitions.Add(new(){Height=new(gap)});
                    grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
                }
                else
                {
                    if(i>0)grid.ColumnDefinitions.Add(new(){Width=new(gap)});
                    grid.ColumnDefinitions.Add(new(){Width=new(items[i].Weight,GridUnitType.Star)});
                }
                Grid.SetColumn(items[i].Child,single?0:2*i);
                Grid.SetRow(items[i].Child,single?2*i:0);
            }
        }
        Fit(Page.ActualWidth);
        grid.SizeChanged+=(_,args)=>Fit(args.NewSize.Width);
        return grid;
    }
}
