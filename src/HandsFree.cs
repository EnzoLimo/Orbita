using System.Windows;
using System.Windows.Threading;

namespace Orbita;

internal static class VoicePermit
{
    internal static readonly Proposal SessionRequest=new("Automático de esta sesión","Solo en este equipo",
        "Crear listas. Crear, marcar o actualizar tareas individuales. Crear, renombrar, insertar o dar formato simple a documentos. Solo cambios locales con deshacer. Para terminar di Órbita modo manual o parada de emergencia.",
        Accept:"Activar hasta detener",VoiceAllowed:true);
    public static bool Reversible(string id)=>id is "googletasks_add" or "googletasks_card_add" or "googletasks_new_list"
        or "googletasks_complete" or "googletasks_card_toggle" or "googletasks_update" or "googledocs_new" or "googledocs_insert" or "googledocs_rename" or "googledocs_format";
    public static bool Ordinary(string id)=>Reversible(id)||id is "googletasks_undo"
        or "circleback_add_action_item" or "circleback_complete_action_item" or "circleback_card_toggle"
        or "cue_ask" or "cue_reply" or "grokbot_send" or "grokbot_card_send" or "manus_dispatch" or "manus_send";
    private static bool ExactTarget(LocalDesk desk,string id,Args args)
    {
        static bool Match(string key,string code,string name)=>key==code||TextUtil.Key(key)==TextUtil.Key(name);
        if(id.StartsWith("googledocs_",StringComparison.Ordinal))
        {
            if(id=="googledocs_new")return true;
            string doc=args.Get("document");
            return doc!=""&&desk.Papers.Count(p=>Match(doc,p.Id,p.Title))==1;
        }
        string destination=args.Get("list","list_id");
        string? list=null;
        if(destination!="")
        {
            var choices=desk.Lists.Where(l=>Match(destination,l.Id,l.Title)).Take(2).ToArray();
            if(choices.Length!=1)return false;
            list=choices[0].Id;
        }
        if(id is "googletasks_add" or "googletasks_card_add" or "googletasks_new_list")return true;
        string key=args.Get("task","task_id");
        return key!=""&&desk.Items.Count(t=>(list==null||t.ListId==list)&&Match(key,t.Id,t.Title))==1;
    }
    public static string Grant(string request,bool authorized,LocalDesk? desk=null)
    {
        if(!authorized||!VoiceDialog.CanSpeak(new("Orden","Local",request,VoiceAllowed:true)))return "";
        var call=ExtensionCommand.Parse(request);
        if(call is not {Route:"local"}||!Reversible(call.Id))return "";
        var args=Args.Parse(Operation.All[call.Id],call.Payload);
        if(args.Has("tasks")||args.Has("scope")||args.Has("clear_notes")||args.Has("move_to")||args.Has("changes")||args.Has("tidy")||args.Has("blank_lines"))return "";
        if(desk==null)
        {
            if(call.Id is not ("googletasks_add" or "googletasks_new_list" or "googledocs_new")||args.Has("list"))return "";
        }
        else if(!ExactTarget(desk,call.Id,args))return "";
        return call.Id;
    }
    internal static bool Consume(ref string grant,Proposal proposal,bool active,bool automatic,bool paused)
    {
        if(!active||paused||!automatic||!Applies(grant,proposal))return false;
        grant="";return true;
    }
    public static bool Applies(string grant,Proposal p)=>grant!=""&&grant==p.LocalOperation&&Reversible(grant)&&
        VoiceDialog.CanSpeak(p)&&!p.Editable;
}

internal partial class MainWindow
{
    private readonly VoiceDialog dialogue=new();
    private HandsCapture? listener;
    private CancellationTokenSource? listening;
    private Proposal? spokenProposal;
    private string grant="";
    private bool autoVoice;
    private long speechStarted;
    private bool handsFree=>dialogue.On;
    private void SessionChange(object sender,Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if(e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.ConsoleConnect)
            ResumeWake();
        if(e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.SessionLogoff
            or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect or Microsoft.Win32.SessionSwitchReason.RemoteDisconnect)
            SuspendVoice();
    }
    private void PowerChange(object sender,Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if(e.Mode==Microsoft.Win32.PowerModes.Suspend)SuspendVoice();
        if(e.Mode==Microsoft.Win32.PowerModes.Resume)ResumeWake();
    }
    private void SuspendVoice()
    {
        if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(()=>{
            wakeInterrupted|=openedManually&&liveVoice is {IsCancellationRequested:false};
            StopLive();
            if(!quitting&&(handsFree||phase==Phase.Listening)){Cancel();Notice("Sesión interrumpida. Vuelve a activar la escucha.");}
        },DispatcherPriority.Send);
    }
    private void ReviewChanged(object sender,System.Windows.Controls.TextChangedEventArgs e)
    {
        if(spokenProposal==null)return;
        spokenProposal=spokenProposal with{Content=ReviewBody.Text};
        if(liveReview.On)
        {
            liveReview.SetReview(spokenProposal);
            VoiceReview.Text=VoiceDialog.CanSpeak(spokenProposal)?"Di «revisar» para confirmar el nuevo texto.":"Revisa el texto en el panel.";
            return;
        }
        dialogue.SetReview(spokenProposal);
        VoiceFeedback();
    }
    private string VoiceLabel=>listener?.Muted==true?"Micrófono · audio bloqueado":
        dialogue.Label+(autoVoice&&!dialogue.Paused?" · auto":"");
    private void VoiceFeedback()
    {
        listener?.Sync(dialogue.Revision);
        string label=handsFree?VoiceLabel:"Manos libres apagado";
        if(VoiceState.Text!=label)VoiceState.Text=label;
        if(liveVoice==null)VoiceToggle.Content="Conversar en vivo";
        VoiceToggle.IsEnabled=handsFree||listening==null&&phase is not (Phase.Listening or Phase.Transcribing);
        VoiceGuidance.Visibility=handsFree?Visibility.Visible:Visibility.Collapsed;
        VoiceState.Foreground=HandsButton.Foreground=Brush(handsFree?"Teal":"Muted");
        AllowAutomatic.IsEnabled=!handsFree;
        Micro.IsEnabled=!handsFree&&phase is Phase.Idle or Phase.Listening;
        VoiceReview.Visibility=handsFree?Visibility.Visible:Visibility.Collapsed;
        if(handsFree)
        {
            var hint=spokenProposal!=null&&VoiceDialog.CanSpeak(spokenProposal)?"Di «Órbita revisar» o «cancelar».":"Confirmación manual. Puedes decir «cancelar».";
            if(dialogue.Challenge!="")hint="Di «Órbita confirmar "+dialogue.Challenge+"» o «cancelar».";
            VoiceReview.Text=label+" · "+hint;
            if(!IsActive||!IsVisible||WindowState==WindowState.Minimized)
            {
                pill?.Update(label+(phase==Phase.Idle?"":" · "+latestStatus),Phase.Listening,Options.TopPill);
                ShowPill();
            }
        }
        var tooltip=("Órbita · "+label).Limit(62);
        if(liveVoice==null&&tray!=null&&tray.Text!=tooltip)tray.Text=tooltip;
    }
    private const string VoiceHelp="Habla para conversar. Di «Órbita, abre…» para actuar o «parada de emergencia» para apagar el micrófono.";
    internal void ActivateVoiceVisible()
    {
        if(!testing&&!quitting&&firstRun==null&&!handsFree&&IsVisible&&WindowState!=WindowState.Minimized&&IsActive&&phase==Phase.Idle)
        {
            AllowAutomatic.IsChecked=true;
            ToggleLocalHands(AllowAutomatic,new RoutedEventArgs());
        }
    }
    private void HandsClick(object sender,RoutedEventArgs e)=>ToggleLive();
    private void StopHands()
    {
        if(!handsFree)return;
        dialogue.Stop();
        VoiceGuidance.Text="";
        grant="";
        autoVoice=false;
        AllowAutomatic.IsChecked=false;
        listener=null;
        if(listening!=null)_=listening.CancelAsync();
        if(!quitting)
        {
            VoiceFeedback();
            pill?.Update("Micrófono apagado",Phase.Idle,Options.TopPill);
            if(!Options.AlwaysPill)pill?.Hide();
        }
    }
    private void VoicePulse()
    {
        if(listener==null)return;
        if(dialogue.ExpireAction())
        {
            VoiceGuidance.Text="La acción caducó tras tres minutos. Di Órbita catálogo para volver a elegir.";
            VoiceFeedback();
        }
        listener.WorkInProgress(work!=null||phase!=Phase.Idle);
        if(!speech.Speaking&&Environment.TickCount64-speechStarted>450)listener.Finished();
        if(pulseCount%4==0)VoiceFeedback();
    }
    private void VoiceInput(string words,long turn)
    {
        bool paused=dialogue.Paused;
        var decision=dialogue.Live(words,turn,work!=null||phase!=Phase.Idle);
        VoiceFeedback();
        switch(decision.Intent)
        {
            case VoiceIntent.Off:Cancel();return;
            case VoiceIntent.Cancel:VoiceGuidance.Text=VoiceHelp;CancelWorkOnly();return;
            case VoiceIntent.Say:
                if(!paused&&dialogue.Paused){grant="";if(runningQueue)PauseQueue();else CancelWorkOnly();}
                if(spokenProposal==null)VoiceGuidance.Text=decision.Text;
                ReadAloud(decision.Text);return;
            case VoiceIntent.Status:
                ReadAloud(dialogue.Label+(autoVoice?". Automático local. ":". Manual. ")+(phase switch{
                    Phase.Idle=>"En espera.",Phase.Reviewing=>"Falta confirmar.",Phase.Acting=>"Aplicando cambios.",
                    Phase.Paused=>"En pausa.",_=>"Procesando."
                })+" "+QueueSummary());return;
            case VoiceIntent.Confirm:
                if(approval!=null&&spokenProposal!=null&&ReviewBody.Text==spokenProposal.Content&&VoiceDialog.CanSpeak(spokenProposal))
                    approval.TrySetResult(spokenProposal.Content);
                return;
            case VoiceIntent.EnableAuto:
                if(autoVoice)ReadAloud("El automático local ya está activo.");
                else _=RequestAutomatic();
                return;
            case VoiceIntent.DisableAuto:
                if(spokenProposal==VoicePermit.SessionRequest)approval?.TrySetCanceled();
                autoVoice=false;grant="";AllowAutomatic.IsChecked=false;
                VoiceFeedback();ReadAloud("Modo manual. Automático local desactivado.");return;
            case VoiceIntent.PauseJobs: PauseQueue();return;
            case VoiceIntent.ResumeJobs: _=ManageQueue("reanudar");return;
            case VoiceIntent.DropJobs: _=ManageQueue("cancelar");return;
            case VoiceIntent.Chat:case VoiceIntent.Command:case VoiceIntent.Dictate:
                VoiceGuidance.Text=decision.Text.Limit(140);
                _=SpokenTurn(decision);return;
        }
    }
    private async Task RequestAutomatic()
    {
        if(!handsFree||dialogue.Paused||!BeginWork(Mode.Agent,null))return;
        var token=work!.Token;
        var source=listener;
        try
        {
            await Review(VoicePermit.SessionRequest,token);
            token.ThrowIfCancellationRequested();
            if(source!=listener||!handsFree||dialogue.Paused)return;
            autoVoice=true;
            AllowAutomatic.IsChecked=true;
            VoiceFeedback();
            ReadAloud("Automático local activo hasta detener. Di Órbita modo manual para revocarlo.");
        }
        catch(Exception ex){HandleFailure(ex,token);}
        finally{EndWork();}
    }
    private async Task SpokenTurn(VoiceDecision decision)
    {
        if(attachment!=null){Notice("Quita el adjunto o usa el panel para revisarlo.",true);return;}
        bool dictate=decision.Intent==VoiceIntent.Dictate;
        var target=Target();
        string text=decision.Text;
        var chosen=dictate?Mode.Dictate:Mode.Agent;
        if(!BeginWork(chosen,target))return;
        var token=work!.Token;
        retryAudio=null;
        clipTime=0;
        try
        {
            if(dictate)
            {
                var destination=target!=null&&Options.Edit&&Options.Control?target:null;
                Field? field=null;
                if(destination!=null&&Native.GetForegroundWindow()==destination.Handle)
                    field=await SampleField(destination,token);
                if(field is not {Writable:true,Sensitive:false}){destination=null;field=null;}
                string prepared=Options.Finish==2?await QuickTools.Polish(Profile,brain,text,destination,token):QuickTools.ForDictation(Profile,text);
                prepared=await Review(new("Dictado",destination?.Label??"Borrador privado en Órbita",prepared,true,
                    destination==null?"Guardar borrador":"Insertar",VoiceAllowed:true),token);
                if(destination!=null)Windows.Validate(destination,Options,true,true);
                await ProcessText(prepared,chosen,destination,field,token,true);
            }
            else if(decision.Intent==VoiceIntent.Chat)
                await ProcessText(text,chosen,target,null,token,chatOnly:true);
            else if(QueueCommand(text) is {} command)await RunQueueCommand(command,token);
            else
            {
                grant=VoicePermit.Grant(text,autoVoice&&handsFree&&!dialogue.Paused,Profile.Desk);
                token.ThrowIfCancellationRequested();
                bool automatic=grant!="";
                await ProcessText(text,chosen,target,null,token);
                if(automatic&&grant==""&&handsFree&&!dialogue.Paused&&!token.IsCancellationRequested)
                {
                    Notice("Cambio local guardado. Puedes deshacerlo.");
                    if(Options.Speak)ReadAloud("Cambio local guardado.");
                }
            }
        }
        catch(Exception ex){HandleFailure(ex,token);}
        finally{grant="";EndWork();}
    }
    private bool AutoApprove(Proposal proposal)=>
        VoicePermit.Consume(ref liveGrant,proposal,liveVoice is {IsCancellationRequested:false},AllowAutomatic.IsChecked==true,false)||
        VoicePermit.Consume(ref grant,proposal,handsFree,autoVoice,dialogue.Paused);
}
