using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static Orbita.Transitions;

namespace Orbita;

internal static class Motion
{
    internal static bool Reduced {get;set;}
    internal static bool Enabled=>!Reduced&&SystemParameters.ClientAreaAnimation;
    private static bool installed;
    private sealed class Ease: EasingFunctionBase
    {
        internal bool Spring;
        protected override Freezable CreateInstanceCore()=>new Ease{Spring=Spring};
        protected override double EaseInCore(double t)=>Spring?Bounce(t):Smooth(t);
    }
    private static Ease Easing(bool spring)
    {
        var ease=new Ease{Spring=spring,EasingMode=EasingMode.EaseIn};
        ease.Freeze();return ease;
    }
    private static readonly Ease smooth=Easing(false),bounce=Easing(true);
    internal static DoubleAnimation Tween(double from,double to,int ms,int delay=0,bool spring=false)=>
        new(from,to,TimeSpan.FromMilliseconds(ms)){
            BeginTime=TimeSpan.FromMilliseconds(delay),FillBehavior=FillBehavior.Stop,
            EasingFunction=spring?bounce:smooth
        };

    internal static void Install()
    {
        if(installed)return;
        installed=true;
        void Feedback(object sender,RoutedEventArgs args)
        {
            if(!Enabled||sender is not Button b||!b.IsVisible)return;
            // Animate the inner border. The hit area and keyboard focus remain stationary.
            var target=b.Template?.FindName("Box",b) as FrameworkElement??b;
            if(target.RenderTransform!=Transform.Identity&&target.RenderTransform is not ScaleTransform)return;
            var scale=target.RenderTransform as ScaleTransform;
            if(scale==null||scale.IsFrozen)
            {
                scale=new ScaleTransform();
                target.RenderTransform=scale;target.RenderTransformOrigin=new(.5,.5);
            }
            bool down=args.RoutedEvent==Mouse.PreviewMouseDownEvent||args.RoutedEvent==Keyboard.PreviewKeyDownEvent;
            double value=down?(b.ActualWidth<=46?IconScale:PressScale):1;
            int duration=down?Press:Quick;
            double from=scale.ScaleX;
            scale.ScaleX=scale.ScaleY=value;
            var step=Tween(from,value,duration);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,step);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,step);
        }
        void KeyFeedback(object sender,KeyEventArgs e){if(e.Key==Key.Space&&!e.IsRepeat)Feedback(sender,e);}
        void Pointer(object sender,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left)Feedback(sender,e);}
        void Hover(object sender,MouseEventArgs e)
        {
            if(!Enabled||sender is not Button b||b.Template?.FindName("Box",b) is not Border box)return;
            bool inside=e.RoutedEvent==Mouse.MouseEnterEvent;
            box.BeginAnimation(UIElement.OpacityProperty,Tween(inside?1:.82,inside?.82:1,inside?HoverIn:HoverOut));
        }
        void Handle(RoutedEvent e,Delegate handler)=>EventManager.RegisterClassHandler(typeof(Button),e,handler,true);
        Handle(Mouse.MouseEnterEvent,new MouseEventHandler(Hover));
        Handle(Mouse.MouseLeaveEvent,new MouseEventHandler(Hover));
        Handle(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Pointer));
        Handle(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(Pointer));
        Handle(Mouse.LostMouseCaptureEvent,new MouseEventHandler(Feedback));
        Handle(Keyboard.PreviewKeyDownEvent,new KeyEventHandler(KeyFeedback));
        Handle(Keyboard.PreviewKeyUpEvent,new KeyEventHandler(KeyFeedback));
        EventManager.RegisterClassHandler(typeof(ComboBox),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{
            var box=(ComboBox)sender;
            box.DropDownOpened-=Drop;box.DropDownOpened+=Drop;
        }));
    }
    private static void Drop(object? sender,EventArgs e)
    {
        if(sender is ComboBox combo&&combo.Template?.FindName("PART_Popup",combo) is System.Windows.Controls.Primitives.Popup popup&&
            popup.Child is FrameworkElement child)Menu(child,false);
    }

    internal static void Enter(FrameworkElement item,double x=0,double y=0,double scale=1,int ms=Fast,int delay=0,Point? origin=null)
    {
        if(!Enabled)return;
        var move=new TranslateTransform();
        var zoom=new ScaleTransform();
        var group=new TransformGroup();
        group.Children.Add(zoom);group.Children.Add(move);
        item.RenderTransformOrigin=origin??new Point(.5,.5);
        item.RenderTransform=group;
        if(x!=0)move.BeginAnimation(TranslateTransform.XProperty,Tween(x,0,ms,delay));
        if(y!=0)move.BeginAnimation(TranslateTransform.YProperty,Tween(y,0,ms,delay));
        if(scale!=1)
        {
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Tween(scale,1,ms,delay));
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Tween(scale,1,ms,delay));
        }
        double opacity=(double)item.GetAnimationBaseValue(UIElement.OpacityProperty);
        if(delay>0)
        {
            var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.FromMilliseconds(delay)));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(opacity,TimeSpan.FromMilliseconds(delay+ms),smooth));
            item.BeginAnimation(UIElement.OpacityProperty,frames);
        }
        else item.BeginAnimation(UIElement.OpacityProperty,Tween(0,opacity,ms));
    }
    internal static void Menu(FrameworkElement menu,bool above)=>
        Enter(menu,scale:DropScale,origin:above?new Point(.95,1):new Point(.1,0));
    internal static void Modal(Window dialog)
    {
        dialog.Loaded+=(_,_)=>{if(dialog.Content is FrameworkElement content)Enter(content,scale:ModalScale);};
    }
    internal static void StaggerItems(Panel rows)
    {
        if(!Enabled)return;
        for(int i=0;i<Math.Min(rows.Children.Count,6);i++)
            if(rows.Children[i] is FrameworkElement item)Enter(item,y:12,ms:Reveal,delay:i*Stagger);
    }
    internal static void Changed(FrameworkElement item)=>Enter(item,y:4,ms:Quick);
    internal static void Shake(FrameworkElement item)
    {
        if(!Enabled)return;
        var move=new TranslateTransform();
        item.RenderTransform=move;
        var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        foreach(var (x,time) in new[]{(-6,80),(6,140),(-4,200),(4,260),(0,340)})
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(x,TimeSpan.FromMilliseconds(time),smooth));
        move.BeginAnimation(TranslateTransform.XProperty,frames);
    }
    internal static void Notify(FrameworkElement item,bool error)
    {
        item.BeginAnimation(UIElement.OpacityProperty,null);
        item.IsHitTestVisible=true;item.Visibility=Visibility.Visible;
        Enter(item,y:-16,scale:DropScale,ms:Toast);
        if(error)Shake(item);
    }
    internal static void Dismiss(FrameworkElement item)
    {
        if(!Enabled||!item.IsVisible){item.Visibility=Visibility.Collapsed;return;}
        item.IsHitTestVisible=false;
        var move=new TranslateTransform();
        item.RenderTransform=move;
        move.BeginAnimation(TranslateTransform.YProperty,Tween(0,-16,Fast));
        var hide=Tween(item.Opacity,0,Fast);
        hide.Completed+=(_,_)=>{if(!item.IsHitTestVisible)item.Visibility=Visibility.Collapsed;};
        item.BeginAnimation(UIElement.OpacityProperty,hide);
    }
}
