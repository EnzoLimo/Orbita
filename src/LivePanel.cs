using System.Windows;

namespace Orbita;

internal sealed class LiveLink
{
    internal volatile bool Hands;
    internal Action<string>? Send;
    internal Action<string>? Narrate;
    internal volatile bool Reading;
    internal float Input,Playback;
    internal required Action<string,string> Caption;
    internal required Func<string,CancellationToken,Task<string?>> Action;
    internal required Func<string?> Model;
    internal Func<Personalization> Personal=()=>new();
    internal bool Submit(string text)
    {
        var target=Volatile.Read(ref Send);
        if(target==null)return false;
        target(text);
        return true;
    }
}

internal partial class MainWindow
{
    private CancellationTokenSource? liveVoice;
    private LiveLink? liveLink;
    private bool wakeInterrupted,wakeSession;
    private string liveStatus="";
    private bool Talking=>liveVoice!=null&&liveStatus is not (LocalConversation.Standby or "Conectando" or "Cerrando");
    private void AutoListen()
    {
        if(testing||quitting||quietSession||!openedManually||firstRun!=null||liveVoice!=null)return;
        var saved=LiveSettings.Read()??LiveSettings.Default;
        bool wake=LiveSettings.WakeEnabled;
        if(wake||saved.Auto)StartLive(saved,wake);
    }
    private void ResumeWake()
    {
        if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(async ()=>{
            if(!wakeInterrupted)return;
            while(liveVoice!=null&&!quitting)await Task.Delay(60);
            wakeInterrupted=false;
            AutoListen();
        });
    }
    private void VoiceControls()
    {
        ListenAnswer.Content=liveLink?.Reading==true||speech.Speaking?"Detener lectura":"Escuchar";
        bool passive=liveStatus==LocalConversation.Standby;
        VoiceToggle.Content=passive||liveVoice==null?"Conversar en vivo":"■  "+liveStatus;
        VoiceToggle.ToolTip=Talking?"Silenciar el micrófono sin detener las tareas":"Empezar a conversar ahora";
        VoiceState.Text=passive?"Micrófono · Di «Órbita»":liveLink?.Hands==true?"Manos libres · "+liveStatus:Talking&&WebVoice?
            WebLinked?"Gemini web · "+liveStatus:"Vincula Gemini web en Modelos":
            Talking&&ChatAccount.Approved==""?"Voz local · Configura ChatGPT":liveStatus;
        VoiceState.Visibility=liveVoice!=null?Visibility.Visible:Visibility.Collapsed;
        Micro.Content=Talking?"\uE720":"\uE74F";
        Micro.ToolTip=VoiceToggle.ToolTip;
        Micro.IsEnabled=VoiceToggle.IsEnabled=liveStatus is not ("Conectando" or "Cerrando")&&!quitting;
        if(tray!=null)tray.Text=liveVoice==null?"Órbita · ChatGPT":"Órbita · Micrófono · "+liveStatus;
        pill?.SpeakState(liveStatus,!WebVoice&&ChatAccount.Approved=="");
    }
    private void LiveLabel(string status)
    {
        liveStatus=status;
        if(status is "" or LocalConversation.Standby or "Cerrando")DisableLocalHands();
        if(Talking&&TutorialActive)EndTutorial(false);
        else if(TutorialActive)UpdateTutorial();
        VoiceControls();
        if(Talking||compactMode)ShowPill();
        else if(!compactMode&&IsActive&&phase==Phase.Idle&&pill?.HasDraft!=true)pill?.Hide();
    }
    private async void ConfigureLive()
    {
        if(testing||quitting)return;
        bool running=liveVoice!=null;
        speech.Stop();
        StopLive();
        bool changed=LiveSettings.Configure(this);
        if(changed)Notice("Voz guardada · "+(LiveSettings.Read()??LiveSettings.Default).Voice+".");
        while(liveVoice!=null&&!quitting)await Task.Delay(60);
        if(changed||running)AutoListen();
    }
    private void ToggleLive()
    {
        if(testing||quitting)return;
        if(liveVoice==null){StartLive(LiveSettings.Read()??LiveSettings.Default);return;}
        if(liveStatus==LocalConversation.Standby){liveLink?.Submit("");return;}
        if(Talking)StopLive();
    }
    private readonly VoiceDialog liveReview=new();
    private bool handsPc;
    private void DisableLocalHands()
    {
        AllowAutomatic.IsChecked=false;
        if(liveLink!=null)liveLink.Hands=false;
        liveReview.Stop();
        if(handsPc)CancelWorkOnly();
        if(!quitting)VoiceControls();
    }
    private void ToggleLocalHands(object sender,RoutedEventArgs e)
    {
        if(AllowAutomatic.IsChecked!=true){DisableLocalHands();StopLive();return;}
        if(testing||quitting||liveStatus=="Cerrando"||work!=null||phase!=Phase.Idle)
        {
            AllowAutomatic.IsChecked=false;
            return;
        }
        if(liveLink!=null)liveLink.Hands=true;
        if(liveVoice==null||liveStatus==LocalConversation.Standby)ToggleLive();
        VoiceControls();
        Notice("Manos libres. Di «Abre Calculadora», «Revisar» o «Modo manual».");
    }
    private void StopLive()
    {
        if(liveVoice==null)return;
        liveVoice.Cancel();
        LiveLabel("Cerrando");
    }
    private string AgentProgress()
    {
        if(work==null)return "Sin tareas activas.";
        if(phase==Phase.Reviewing)return "Espero tu confirmación en el panel.";
        return lanes.Count==0||TeamBoard.Visibility!=Visibility.Visible?"Hay una tarea en curso.":
            $"{teamDone} de {lanes.Count} agentes terminaron. El trabajo continúa.";
    }
    private string? SpokenRequest(string input,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(quitting||testing)return null;
        var text=input.Trim().TrimEnd('.',',','!','?');
        var key=TextUtil.Key(text);
        if(key is "deten la tarea" or "cancela la tarea" or "deten el trabajo")
        {
            if(work==null)return "No hay tareas activas.";
            CancelWorkOnly();return "Deteniendo la tarea.";
        }
        if(key is "abre el panel" or "muestra el panel"){ShowPanel();return "Panel abierto.";}
        if(key is "modo compacto" or "activa el modo compacto"){UseCompact();return "Modo compacto.";}
        if(key is "configura chatgpt" or "abre mi cuenta de chatgpt")
        {ShowPanel();ShowPage("ChatGPT");return "Revisa la cuota de tu plan en el panel.";}
        bool redirect=key.StartsWith("corrige la tarea ",StringComparison.Ordinal);
        bool delegated=key.StartsWith("encarga a los agentes ",StringComparison.Ordinal);
        if(redirect||delegated)text=text[(redirect?"corrige la tarea ":"encarga a los agentes ").Length..].Trim();
        else if(!LocalConversation.IsDesktopRequest(text))return null;
        if(text.Length==0)return "Dime la instrucción completa.";
        if(loginWork!=null||runningQueue||attachment!=null||jobs?.Busy==true||phase==Phase.Reviewing)
            return "Hay una operación pendiente. Revísala en el panel.";
        if(delegated||redirect)
        {
            if(delegated&&Options.TeamMode==2)return "Activa los equipos en el panel antes de delegar.";
            if(ChatAccount.Approved=="")return "Habilita la cuota de ChatGPT en el panel.";
            if(Options.Models.Any(s=>s.Id!="auto"&&!s.Id.StartsWith("GPT:"))||
               Options.Routes.Values.Any(id=>id!="auto"&&!id.StartsWith("GPT:")))return "Para usar otros proveedores, envía la tarea desde el panel.";
        }
        if(work!=null||phase!=Phase.Idle)
        {
            if(!redirect||phase!=Phase.Thinking)return "Ya hay una tarea en curso. Puedes seguir hablando conmigo.";
            string update=lastRequest.Limit(1800)+"\nCambio solicitado: "+text;
            CancelWorkOnly();followUp=update;
            return "Voy a aplicar el cambio.";
        }
        if(redirect)return "No hay una tarea en curso.";
        if(delegated)text="Trabaja en equipo. "+text;
        _=BeginText(text,Mode.Agent,Target(),pcOrder:!delegated&&!redirect&&liveLink?.Hands==true);
        if(handsPc&&phase==Phase.Reviewing&&liveReview.On)return "Di revisar o cancelar.";
        return phase==Phase.Reviewing?"Revisa la solicitud en la isla.":work==null?(lastAnswerFailed?"Revisa el panel.":agent.PrivateResult?"Listo.":Answer.Text.Limit(140)):"En marcha.";
    }
    private async Task<string?> HandsTurn(string text,CancellationToken ct)
    {
        var key=TextUtil.Key(text).TrimEnd(' ','.','!');
        if(key=="modo manual")
        {
            DisableLocalHands();
            return "Modo manual. La conversación sigue activa.";
        }
        if(key is "parada de emergencia" or "alto total" or "desactiva manos libres" or "desactivar manos libres")
        {
            CancelWorkOnly();
            StopLive();
            return "Detenido.";
        }
        if(key is "cancelar" or "cancela" or "detener" or "detente" or "cancela la orden" or "deten la tarea" or "cancela la tarea" or "deten el trabajo")
        {
            CancelWorkOnly();
            return "Orden cancelada.";
        }
        if(approval!=null&&spokenProposal is {} proposal)
        {
            if(!liveReview.On||!VoiceDialog.CanSpeak(proposal))return "Revisa la acción en el panel o di cancelar.";
            var decision=liveReview.Hear("Órbita "+text,liveReview.Revision,true);
            if(decision.Intent==VoiceIntent.Confirm&&ReviewBody.Text==proposal.Content&&approval.TrySetResult(proposal.Content))
                return "Confirmado.";
            return decision.Intent==VoiceIntent.Say?decision.Text:"Di revisar o cancelar.";
        }
        if(key is "revisar" or "revisa" or "confirmar"||key.StartsWith("confirmar "))return "No hay una acción pendiente.";
        if(key is "ayuda manos libres" or "que puedo hacer sin manos")
            return "Puedes abrir aplicaciones, cambiar de ventana, dictar texto y editar documentos. Di controla mi PC seguido de la tarea. Para una revisión di revisar o cancelar.";
        var explicitPc=HandsOrder.ExplicitPc(text);
        string command=explicitPc??text;
        if(HandsOrder.Quick(command,Profile) is {} quick)return quick;
        if(HandsOrder.Parse(command) is {} order)return await RunHandsOrder(command,order,ct);
        if((HandsOrder.PcRequest(command)??explicitPc) is {} request)
        {
            if(loginWork!=null||attachment!=null||work!=null||runningQueue||jobs?.Busy==true||phase!=Phase.Idle)
                return "Termina la operación pendiente o di cancelar.";
            if(request.Length==0)return "Indica la tarea.";
            _=BeginText(request,Mode.Agent,Target(),pcOrder:true);
            return phase==Phase.Reviewing?(liveReview.On?"Di revisar o cancelar.":"Revisa la acción en el panel."):
                work==null?(lastAnswerFailed?"Revisa el panel.":"Listo."):"En marcha.";
        }
        if(Regex.IsMatch(key,@"^(?:crea|anade|agrega|renombra|cambia|pon|programa|asigna|reabre|completa|aplaza|pasa|prioridad)\b.*\b(?:documento|tarea|nota)\b"))
            return "No identifiqué una orden local exacta. Repite la acción y el nombre.";
        return null;
    }
    private async Task<string?> VoiceTurn(string text,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!quitting&&!testing&&liveVoice is {IsCancellationRequested:false}&&liveLink?.Hands==true&&
            await HandsTurn(text,ct) is {} reply)return reply;
        var local=SpokenRequest(text,ct);
        if(local!=null)return local;
        if(!WebVoice)
        {
            var selected=Options.Models.FirstOrDefault()?.Id;
            if(selected!=null&&selected.StartsWith("GPT:")&&!gptModels.Contains(selected[4..]))
                return "Revisa el modelo de ChatGPT en el panel.";
            Volatile.Write(ref voiceModel,selected?.StartsWith("GPT:")==true?selected[4..]:DefaultVoiceModel());
            return null;
        }
        if(gemini is not {Connected:true} web)return "Vincula un chat nuevo de Gemini en Modelos.";
        LiveLabel("Gemini web");
        try{return await web.Ask((liveLink?.Personal()??Options.Personal).Instructions()+"\n"+text,ct);}
        catch(InvalidOperationException e){return e.Message;}
    }
    private string liveGrant="";
    private async Task<string> RunHandsOrder(string text,HandsOrder order,CancellationToken turn)
    {
        if(loginWork!=null||runningQueue||attachment!=null||jobs?.Busy==true||work!=null||phase!=Phase.Idle)
            return "Hay una operación pendiente. Revisa el panel.";
        if(!VoiceDialog.CanSpeak(new("Orden","Local",text,VoiceAllowed:true)))return "Revisa esa orden en el panel.";
        string permit=VoicePermit.Grant(order.Command,true,Profile.Desk);
        if(permit=="")return "Necesito un nombre exacto y único. Revisa el panel.";
        if(!BeginWork(Mode.Agent,null))return "Hay otra operación en curso.";
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(turn,work!.Token);
        try
        {
            liveGrant=permit;
            lastRequest=text;
            var result=await agent.Run(order.Command,Mode.Agent,null,null,"",linked.Token);
            previous="";
            ShowResult(text,result,local:true);
            return order.Reply;
        }
        catch(OperationCanceledException) when(linked.IsCancellationRequested){return "Orden detenida.";}
        catch(Exception e){HandleFailure(e,linked.Token);return "Revisa el resultado en el panel.";}
        finally{liveGrant="";EndWork();}
    }
    private bool IslandText(string text)
    {
        if(quitting||testing)return false;
        if(Talking&&liveLink?.Submit(text)==true)return true;
        if(phase==Phase.Reviewing){ShowPanel();return false;}
        if(loginWork!=null||runningQueue||jobs?.Busy==true||attachment!=null)
        {Notice("Termina la operación o revisa el adjunto en el panel.");return false;}
        if(phase==Phase.Thinking&&work!=null)
        {
            var context=lastRequest;
            CancelWorkOnly();followUp=context.Limit(1800)+"\nCambio solicitado: "+text;
            return true;
        }
        if(phase!=Phase.Idle||work!=null)return false;
        _=BeginText(text,Mode.Agent,Target());
        return true;
    }
    private async void StartLive(LiveSettings settings,bool wake=false)
    {
        if(liveVoice!=null||testing||quitting)return;
        speech.Stop();
        using var session=new CancellationTokenSource();
        wakeSession=wake;
        liveVoice=session;
        LiveLabel("Conectando");
        void Paint(Action render)
        {
            if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(()=>{
                if(liveVoice==session&&!session.IsCancellationRequested&&!quitting)render();
            });
        }
        void Update(string value)=>Paint(()=>{if(liveStatus!=value)LiveLabel(value);});
        int code;
        try{
            Task<string> Progress()=>Dispatcher.InvokeAsync(AgentProgress).Task;
            var mic=Options.Microphone;
            var link=liveLink=new LiveLink{
                Hands=AllowAutomatic.IsChecked==true,
                Personal=()=>Options.Personal with{ReplyLanguage=VoiceChoice.For(settings.Voice).Language},
                Caption=(query,answer)=>Paint(()=>pill?.Caption(query,answer)),
                Action=(query,ct)=>Dispatcher.InvokeAsync(()=>VoiceTurn(query,ct)).Task.Unwrap(),
                Model=()=>Volatile.Read(ref voiceModel)
            };
            code=await Task.Run(()=>LocalConversation.Run(settings.Voice,mic,Progress,Update,session.Token,link,wake,settings.Speed));
        }
        catch(OperationCanceledException) when(session.IsCancellationRequested){code=0;}
        catch{code=27;}
        finally{liveVoice=null;liveLink=null;wakeSession=false;_=Task.Run(NeuralVoice.Release);}
        if(!quitting)
        {
            LiveLabel("");
            if(code!=0&&!session.IsCancellationRequested)Notice(code==31?"No se pudo iniciar o mantener la voz local. Comprueba el paquete de voz.":"Revisa el micrófono y la salida de audio.",true);
        }
    }
    private string? voiceModel;
    private string? DefaultVoiceModel()=>new[]{"gpt-6.1-terra","gpt-6.2-sol","gpt-5.4-mini"}.FirstOrDefault(gptModels.Contains);
}
