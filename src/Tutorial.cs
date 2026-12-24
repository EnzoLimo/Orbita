using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Orbita;

internal partial class MainWindow
{
    private enum Tip { Write, Model, Voice, Compact }
    private Tip tip;
    private FrameworkElement? anchor;
    private bool compactAfterTutorial;
    private bool TutorialActive=>TutorialOverlay?.Visibility==Visibility.Visible;
    private readonly RectangleGeometry highlight=new(),shade=new();

    internal static bool IncludeVoice(bool enabled,bool running,string state)=>
        enabled&&running&&state==LocalConversation.Standby;
    private bool VoiceTip=>IncludeVoice(wakeSession,liveVoice!=null,liveStatus);

    private void ReplayTutorial()
    {
        if(!CanGuide()){Notice("Espera a que termine la operación o la conversación para ver el tutorial.");return;}
        FirstRunOffer.Visibility=Visibility.Collapsed;
        ShowPage("Asistente");
        StartTutorial(false);
    }
    private void StartTutorial(bool automatic)
    {
        if(!CanGuide()||section!="Asistente"||!IsVisible&&!testing||TutorialActive)return;
        tip=Tip.Write;
        compactAfterTutorial=automatic&&Options.Personal.StartCompact;
        TipMask.Data=new CombinedGeometry(GeometryCombineMode.Exclude,shade,highlight);
        TipOutline.Data=highlight;
        TutorialOverlay.Visibility=Visibility.Visible;
        TutorialOverlay.LayoutUpdated+=PlaceTutorial;
        UpdateTutorial();
    }
    private void UpdateTutorial()
    {
        bool voice=VoiceTip;
        if(tip==Tip.Voice&&!voice)tip=Tip.Compact;
        bool model=HasModel;
        string shortcut=shortcuts.Values.Any(s=>s.Name=="Panel")?Options.Keys.GetValueOrDefault("Panel","").Replace("+"," + "):"";
        (anchor,TipTitle.Text,TipText.Text)=tip switch{
            Tip.Write=>((FrameworkElement)Composer,"Escribe tu primera pregunta","Elige una sugerencia o escribe aquí. Podrás editar el texto antes de enviarlo."),
            Tip.Model when model=>(ModelBar,"Elige quién responde","Abre el selector inferior para cambiar de modelo. Usa Automático si prefieres que Órbita elija según la tarea."),
            Tip.Model=>(menus["Modelos"],"Elige quién responde","Puedes conectar una cuenta más tarde. Mientras tanto, prueba Espacio local."),
            Tip.Voice=>(Micro,"Habla con Órbita","Di «Órbita» para empezar. «Termina la conversación» vuelve a la espera. «Apaga el micrófono» detiene la escucha."),
            _=>(FloatButton,"Vuelve al panel cuando quieras","Modo compacto deja una cápsula flotante. Para regresar, pulsa su símbolo"+(shortcut==""?".":" o usa "+shortcut+"."))
        };
        int total=voice?4:3;
        TipCount.Text=(tip==Tip.Compact?total:(int)tip+1)+" de "+total;
        TipBack.Visibility=tip==Tip.Write?Visibility.Collapsed:Visibility.Visible;
        TipNext.Content=tip==Tip.Compact?"Terminar":"Siguiente";
        if(tip==Tip.Model&&!model)anchor.BringIntoView();
        if(tip==Tip.Write)ComposerText.Focus();
        else TipNext.Focus();
        Motion.Enter(TipCard,y:6);
        PlaceTutorial(null,EventArgs.Empty);
    }
    private void PlaceTutorial(object? sender,EventArgs e)
    {
        if(!TutorialActive||anchor==null||!anchor.IsArrangeValid||!TutorialOverlay.IsArrangeValid)return;
        double width=TutorialOverlay.ActualWidth,height=TutorialOverlay.ActualHeight;
        if(width<1||height<1||anchor.ActualWidth==0)return;
        var rect=anchor.TransformToVisual(TutorialOverlay).TransformBounds(new Rect(anchor.RenderSize));
        rect.Inflate(4,4);
        rect.Intersect(new Rect(2,2,width-4,height-4));
        if(rect.IsEmpty)return;
        if(shade.Rect.Size!=TutorialOverlay.RenderSize)shade.Rect=new Rect(TutorialOverlay.RenderSize);
        if(highlight.Rect!=rect)
        {
            highlight.Rect=rect;
            highlight.RadiusX=highlight.RadiusY=tip==Tip.Write?20:14;
        }
        double w=TipCard.ActualWidth,h=TipCard.ActualHeight;
        if(w<1||h<1)return;
        double x=rect.Left+12,y=rect.Top-h-16;
        if(tip==Tip.Model&&anchor!=ModelBar){x=rect.Right+16;y=rect.Top+(rect.Height-h)/2;}
        else if(tip==Tip.Compact||tip==Tip.Voice)x=rect.Right-w;
        if(y<12)y=rect.Bottom+16;
        Canvas.SetLeft(TipCard,Math.Clamp(x,12,Math.Max(12,width-w-12)));
        Canvas.SetTop(TipCard,Math.Clamp(y,12,Math.Max(12,height-h-12)));
    }
    private void PreviousTip(object sender,RoutedEventArgs e)
    {
        tip=tip switch {Tip.Compact when VoiceTip=>Tip.Voice,Tip.Compact or Tip.Voice=>Tip.Model,_=>Tip.Write};
        UpdateTutorial();
    }
    private void NextTip(object sender,RoutedEventArgs e)
    {
        if(tip==Tip.Compact){EndTutorial();return;}
        tip=tip switch {Tip.Write=>Tip.Model,Tip.Model when VoiceTip=>Tip.Voice,_=>Tip.Compact};
        UpdateTutorial();
    }
    private void OmitTips(object sender,RoutedEventArgs e)=>EndTutorial();
    private void EndTutorial(bool applyCompact=true)
    {
        TutorialOverlay.LayoutUpdated-=PlaceTutorial;
        TutorialOverlay.Visibility=Visibility.Collapsed;
        anchor=null;
        bool initial=Options.TutorialStatus==TutorialState.Pending;
        Options.TutorialStatus=TutorialState.Seen;
        if(initial&&!HasModel)
        {
            offerLocalTask=true;
            SetMode(mode);
        }
        Persist();
        if(applyCompact&&compactAfterTutorial)UseCompact();
        else if(applyCompact)ComposerText.Focus();
    }
}
