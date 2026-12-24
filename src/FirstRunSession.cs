using System.Windows;
using System.Windows.Threading;

namespace Orbita;

internal partial class MainWindow
{
    private FirstRunWindow? firstRun;
    private bool openedManually,offerLocalTask;
    private bool NeedsSetup=>FirstRunDraft.Target(Options)==LaunchTarget.Setup;

    internal void OpenApplication()
    {
        if(quitting||testing)return;
        if(firstRun!=null)FocusSetup();
        else if(openedManually)ShowPanel();
        else OpenSession(false);
    }
    private void FocusSetup()
    {
        if(firstRun==null)return;
        if(firstRun.WindowState==WindowState.Minimized)firstRun.WindowState=WindowState.Normal;
        var child=firstRun.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
        (child??firstRun).Activate();
    }
    private void AcceptOffer(object sender,RoutedEventArgs e)=>Customize();
    private void DismissOffer(object sender,RoutedEventArgs e)=>FirstRunOffer.Visibility=Visibility.Collapsed;
    private bool CanGuide()=>phase==Phase.Idle&&!Talking&&!handsFree&&!runningQueue&&work==null&&
        approval==null&&!Connecting&&!pairing&&connecting==null&&firstRun==null&&ReviewLayer.Visibility!=Visibility.Visible;
    private void Customize()
    {
        if(!CanGuide()){Notice("Termina la operación o la conversación antes de personalizar Órbita.");return;}
        FirstRunOffer.Visibility=Visibility.Collapsed;
        ShowSetup(true);
    }
    private void ShowSetup(bool repeat)
    {
        if(testing||quitting)return;
        var wizard=firstRun=new FirstRunWindow(this,Options);
        bool wasListening=liveVoice!=null;
        bool priorWake=LiveSettings.WakeEnabled;
        if(repeat)
        {
            wizard.Owner=this;
            wizard.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        }
        wizard.Closed+=(_,_)=>{
            firstRun=null;
            if(quitting)return;
            if(!wizard.Finished)
            {
                if(!repeat&&wizard.Skipped)OpenSession(true);
                else if(!repeat)Quit();
                return;
            }
            if(wasListening&&priorWake&&!wizard.WakeRequested)StopLive();
            offerLocalTask=false;
            SetMode(Options.Personal.InitialMode);
            ShowPage("Asistente");
            OpenSession(true,true);
            if(wizard.WakeRequested&&LiveSettings.WakeEnabled)AutoListen();
            if(!string.IsNullOrEmpty(wizard.Notice))Notice(wizard.Notice,true);
        };
        if(repeat)wizard.ShowDialog();
        else wizard.Show();
    }
    private void OpenSession(bool forcePanel,bool fromWizard=false,bool hidden=false)
    {
        var target=FirstRunDraft.Target(Options,hidden,forcePanel);
        if(target==LaunchTarget.Tray)return;
        if(target==LaunchTarget.Setup&&!quietSession){ShowSetup(false);return;}
        openedManually=true;
        bool tutorial=target==LaunchTarget.Tutorial&&!quietSession;
        if(target==LaunchTarget.Compact)UseCompact();
        else ShowPanel();
        if(Options.OnboardingStatus==FirstRunStatus.Existing&&IsVisible)
        {
            FirstRunOffer.Visibility=Visibility.Visible;
            Options.OnboardingStatus=FirstRunStatus.Offered;
            Options.OnboardingVersion=1;
            Persist();
        }
        if(!fromWizard&&vault.Notice!=null)Notice(vault.Notice,true);
        if(quietSession)return;
        if(!fromWizard&&!tutorial)_=AccountOp("status",startup:true);
        if(!fromWizard)AutoListen();
        if(tutorial)Dispatcher.InvokeAsync(async ()=>{
            if(Motion.Enabled)await Task.Delay(Transitions.Reveal+Transitions.Fast);
            if(!quitting&&Options.TutorialStatus==TutorialState.Pending)StartTutorial(true);
        },DispatcherPriority.Loaded);
    }
}
