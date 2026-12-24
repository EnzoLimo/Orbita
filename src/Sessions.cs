using System.Windows;
using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private bool workingHidden;
    private Mode lastMode;
    private WindowRef? lastAttempt;
    private double clipTime;
    private bool lastAnswerFailed;
    private Field? savedField;
    private string? followUp;
    private long pulseCount;
    private long releaseAt;
    private CancellationTokenSource? previewRun;
    private bool discardRelease;
    internal static (long WaitUntil,bool Discard) ReleaseTiming(Mode recording,long elapsed)
        =>recording==Mode.Dictate ? (Math.Max(500,elapsed+75),elapsed<200)
                                : elapsed<500 ? (0,false) : (elapsed+200,false);

    private async void SendClick(object sender,RoutedEventArgs e)
    {
        string query=ComposerText.Text.Trim();
        if(phase!=Phase.Idle)
        {
            try
            {
                if(query.Length>0&&Agent.IsStopExtension(query))
                {
                    if(agent.TryStopExtension(query)){ComposerText.Clear();Notice("Deteniendo el trabajo seleccionado.");}
                    else Notice("No hay un trabajo activo para ese destino.",true);
                    return;
                }
            }
            catch(Exception ex){Notice(ex.Message.Limit(160),true);return;}
            if(query.Length>0 && phase==Phase.Thinking&&!runningQueue)
            {
                followUp=query;
                ComposerText.Clear();
                Cancel();
            }
            return;
        }
        if(query.Length==0)
        {
            if(attachment!=null)query="Describe el contenido y resume los puntos principales.";
            else if(mode==Mode.Look)query="¿Qué muestra esta ventana?";
            else { Notice("Escribe un mensaje o elige Conversar en vivo."); return; }
        }
        if(attachment!=null && mode is Mode.Guide or Mode.Dictate)
        { Notice("Usa Agente o Ver pantalla para consultar los adjuntos.",true);return; }
        var original=ComposerText.Text;
        var file=attachment;
        var chosen=mode;
        try
        {
            if(!await CheckChatBeforeSend(query)||quitting||phase!=Phase.Idle||work!=null||
                original!=ComposerText.Text||file!=attachment||chosen!=mode)return;
        }
        catch(InvalidOperationException ex){Notice(ex.Message.Limit(160),true);return;}
        ComposerText.Clear();
        _=BeginText(query,mode,Target());
    }
    private async Task BeginText(string input,Mode chosen,WindowRef? target,bool pcOrder=false)
    {
        if(!BeginWork(chosen,target))return;
        retryAudio=null;
        clipTime=0;
        var token=work!.Token;
        handsPc=pcOrder;
        try { await ProcessText(input,chosen,target,null,token,pcOrder:pcOrder); }
        catch(Exception ex){ HandleFailure(ex,token); }
        finally { handsPc=false;EndWork(); }
    }

    private bool BeginWork(Mode chosen,WindowRef? target)
    {
        if(phase!=Phase.Idle||work!=null||quitting||jobs?.Busy==true)return false;
        ClearNotice();
        speech.Stop();
        work=new CancellationTokenSource();
        workingHidden=!IsVisible||WindowState==WindowState.Minimized;
        wentBack=workingHidden;
        lastMode=chosen;
        lastRequest="";
        lastAttempt=target;
        savedField=null;
        lastAnswerFailed=false;
        draft=null;
        Profile.Desk.ResultZoom=1;
        agent.ClearResult();
        ExportControls();
        Status("Preparando",Phase.Thinking);
        return true;
    }

    private async Task ProcessText(string input,Mode chosen,WindowRef? target,Field? captured,CancellationToken token,bool prepared=false,bool chatOnly=false,bool pcOrder=false)
    {
        token.ThrowIfCancellationRequested();
        if(!chatOnly&&chosen==Mode.Agent&&QueueCommand(input) is {} command){await RunQueueCommand(command,token);return;}
        lastRequest=input;
        string result;
        bool localReply=false;
        if(chosen==Mode.Dictate)
        {
            Status(Options.Finish==2?"Puliendo el dictado":"Preparando el texto");
            draft=prepared?input:QuickTools.ForDictation(Profile,input);
            if(!prepared&&Options.Finish==2)draft=await QuickTools.Polish(Profile,brain,input,target,token);
            result=recentText=draft;
            copiedPrompt=null;
            token.ThrowIfCancellationRequested();
            if(target!=null && captured?.Writable==true && !captured.Sensitive && Options.Edit && Options.Control)
            {
                savedField=captured;
                try
                {
                    Status("Insertando en "+target.ProcessName,Phase.Acting);
                    if(!await Input.Paste(target,Options,result,captured,token))
                        Notice("No pude comprobar el dictado. Revisa el campo antes de repetirlo.",true);
                    latest=target;
                    lastTarget=target;
                }
                catch(Exception ex) when(ex is not OperationCanceledException)
                {
                    ShowResult("Dictado listo para copiar",result,true);
                    Profile.Record(new(DateTime.Now,"Dictado","Dictado",result,target.Label,clipTime));
                    Persist();
                    Notice(ex.Message.Limit(200),true);
                    return;
                }
            }
            else if(workingHidden) Notice("Dictado listo en el panel. No se encontró un campo editable autorizado.");
        }
        else
        {
            Status("Preparando el turno");
            var attached=attachment;
            if(chatOnly)
            {
                Task reading=Task.CompletedTask;
                async Task SpeakAfter(Task before,string sentence)
                {
                    await before.ConfigureAwait(false);
                    await Dispatcher.InvokeAsync(async ()=>{
                        if(!handsFree||token.IsCancellationRequested)return;
                        Status("Conversando");
                        ReadAloud(sentence);
                        await speech.FinishAsync(token);
                    }).Task.Unwrap().ConfigureAwait(false);
                }
                try
                {
                    result=await agent.Converse(input,previous,token,sentence=>reading=SpeakAfter(reading,sentence));
                }
                finally{await reading;}
            }
            else if(InstantReply(input,chosen,attached) is {} instant)
            {
                agent.ClearResult(true);
                result=instant;
                localReply=true;
            }
            else if(!pcOrder&&UseModels(input,chosen,attached))
            {
                agent.ClearResult(true);
                result=await RunModels(input,attached,token);
            }
            else
            {
                string selected=Options.Models[0].Id;
                brain.Selected=selected.StartsWith("GPT:")?selected[4..]:null;
                brain.Effort=Options.Models[0].Effort;
                try{result=await agent.Run(input,chosen,target,attached,previous,token,handsNavigation:pcOrder&&liveLink?.Hands==true);}
                finally{brain.Selected=null;brain.Effort="low";}
            }
            target=agent.Target;
            draft=agent.Draft;
            savedField=agent.LastField;
            ExportControls(agent.PromptFiles);
            if(attached!=null)RemoveAttachment(this,new RoutedEventArgs());
        }
        token.ThrowIfCancellationRequested();
        string title=chosen==Mode.Dictate?"Dictado":input;
        lastTarget=target;
        if(target!=null)latest=target;
        bool privacy=chosen!=Mode.Dictate && agent.PrivateResult;
        previous=chosen==Mode.Dictate || privacy?"":$"{previous}\nUsuario: {input}\nÓrbita: {result}";
        if(previous.Length>2400)previous=previous[^2400..];
        ShowResult(title,result,local:localReply);
        if(!privacy)
        {
            Profile.Record(new(DateTime.Now,labels[(int)chosen],title,result,target?.ProcessName??"",clipTime));
            await PersistAsync();
        }
        if(!chatOnly && (Options.Speak||handsFree) && chosen!=Mode.Dictate && !speech.Speaking && !privacy)
            ReadAloud(result);
        if(handsFree && speech.Speaking)
        {
            Status("Leyendo la respuesta");
            await speech.FinishAsync(token);
        }
    }
    private void ShowResult(string title,string text,bool error=false,bool local=false)
    {
        AnswerBy.Text=local?"Órbita · Respuesta local":"Órbita";
        LastQuestion.Text=title.Limit(160);
        Answer.FontSize=16*Profile.Desk.ResultZoom;
        Answer.Text=text;
        Answer.ScrollToHome();
        Answer.Foreground=Brush(error?"Error":"Ink");
        lastAnswerFailed=error;
        bool opening=Dialog.Visibility!=Visibility.Visible;
        Welcome.Visibility=Visibility.Collapsed;
        Dialog.Visibility=Visibility.Visible;
        if(opening)Motion.Enter(Dialog,y:8);
        if(error)Motion.Shake(LastQuestion);
        Suggestions.Visibility=Visibility.Collapsed;
        PlaceModes();
        if(section!="Asistente"&&phase!=Phase.Idle)ShowPage("Asistente");
    }
    private void HandleFailure(Exception ex,CancellationToken token)
    {
        if(quitting)return;
        if(token.IsCancellationRequested || ex is OperationCanceledException)
        {
            string message=token.IsCancellationRequested?"Tarea detenida.":"Acción cancelada o interrumpida.";
            if(phase!=Phase.Listening && !string.IsNullOrWhiteSpace(agent.Draft) && lastMode!=Mode.Dictate && lastRequest.Length>0)
            {
                draft=agent.Draft;
                ShowResult("Borrador conservado",draft);
            }
            Notice(message);
            return;
        }
        string info=ex switch {
            TimeoutException=>"La aplicación tardó en responder. Vuelve a intentarlo.",
            JsonException=>"El modelo no pudo producir un plan válido. Reformula la instrucción.",
            NAudio.MmException=>"El micrófono no está disponible. Revisa el dispositivo seleccionado.",
            _=>ex.Message.Limit(500)
        };
        string partial=lastMode!=Mode.Dictate && lastRequest.Length>0?string.Join("\n",agent.Progress):"";
        string preserved=lastMode==Mode.Dictate?draft??"":agent.Draft??"";
        if(preserved.Length>0) draft=preserved;
        var messageText=string.Join("\n\n",new[]{partial,info,preserved}.Where(x=>x.Length>0));
        ShowResult(lastRequest.Length==0?"No se pudo completar":lastRequest,messageText,true);
        Notice(info,true);
    }

    private void EndWork()
    {
        CloseTeam();
        if(quitting)return;
        var stopped=work?.IsCancellationRequested==true;
        work?.Dispose();
        work=null;
        ending=false;
        voiceField=null;
        readingField=null;
        pushHold=awaitingDouble=false;
        releaseAt=0;
        discardRelease=false;
        heldKey=0;
        transcript="";
        recorder.Close();
        string pillText=stopped?"Detenido":lastAnswerFailed?"Revisa el panel":agent.PrivateResult?"Resultado privado · Abrir panel":
            Toast.Visibility==Visibility.Visible?ToastLabel.Text.Limit(64):
            lastMode==Mode.Dictate?"Dictado listo":Answer.Text.Length>62?"Respuesta lista · Abrir panel":Answer.Text.Limit(62);
        Status(pillText,Phase.Idle);
        lastPillMessage=Environment.TickCount64;
        if(workingHidden&&IsVisible&&wentBack)Hide();
        if(workingHidden||!IsActive)ShowPill();
        if(followUp!=null)
        {
            var text=followUp;
            followUp=null;
            _=BeginText(text,Mode.Agent,Target());
        }
        if(handsFree)VoiceFeedback();
    }
    private void Cancel()
    {
        StopHands();
        CancelWorkOnly();
    }
    private void CancelWorkOnly()
    {
        dialogue.DiscardAction();
        listener?.Sync(dialogue.Revision);
        grant="";
        followUp=null;
        speech.Stop();
        Highlight(null);
        approval?.TrySetCanceled();
        if(work==null)return;
        _=work.CancelAsync();
        if(phase==Phase.Listening && !ending)
        {
            recorder.Close();
            EndWork();
        }
    }
    private void CancelClick(object sender,RoutedEventArgs e)=>Cancel();
    private void FinishClick(object sender,RoutedEventArgs e)=>_=FinishVoiceAsync();
    private void MicroClick(object sender,RoutedEventArgs e)=>ToggleLive();
    private void ToggleVoice(Mode chosen,int key)
    {
        if(chosen==Mode.Dictate){ShowPage("ChatGPT");return;}
        ToggleLive();
    }
    private static async Task<Field?> SampleField(WindowRef target,CancellationToken token)
    {
        try { return await Task.Run(()=>Accessibility.Focus(target,true),token).WaitAsync(TimeSpan.FromSeconds(3),token); }
        catch(Exception ex) when(ex is TimeoutException or InvalidOperationException) { return null; }
    }
    private void Pulse(object? sender,EventArgs e)
    {
        pulseCount++;
        VoicePulse();
        if (phase!=Phase.Idle && Keys.Down(27)) { Cancel(); return; }

        if(phase!=Phase.Listening || ending || work==null)return;
        long now=Environment.TickCount64;
        long elapsed=now-startTicks;
        if(pushHold && heldKey!=0 && !Keys.Down(heldKey))
        {
            pushHold=false;
            (releaseAt,discardRelease)=ReleaseTiming(recordingMode,elapsed);
        }
        if(releaseAt!=0 && elapsed>=releaseAt)
        {
            if(discardRelease){Cancel();Notice("Mantén pulsado el atajo o púlsalo dos veces para dictar.");}
            else _=FinishVoiceAsync();
            return;
        }
        if(recorder.Ended || recorder.Duration>=Microphone.MaxMinutes*60)
        { _=FinishVoiceAsync();return; }
        if(elapsed>10000 && recorder.Duration==0)
        {
            Cancel();
            Notice("El micrófono no entregó audio. Revisa el dispositivo.",true);
            return;
        }
        var time=TimeSpan.FromMilliseconds(elapsed);
        string prefix=recordingMode==Mode.Dictate?"Dictando":"Escuchando";
        if(recorder.Duration>=(Microphone.MaxMinutes-1)*60)prefix="Último minuto";
        string line=$"{prefix} · {time:mm\\:ss}"+(transcript.Length>0?"   "+transcript:"");
        StatusLine.Text=line;
        pill?.Update(line,Phase.Listening,Options.TopPill);
        pill?.Level(recorder.Level);
        if(Options.LivePreview && !previewBusy && now>=nextPreview && recorder.Duration>1)
        {
            nextPreview=now+4500;
            _=PreviewAsync(work);
        }
    }
    private async Task PreviewAsync(CancellationTokenSource owner)
    {
        previewBusy=true;
        using var partial=CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
        previewRun=partial;
        try
        {
            var clip=recorder.Snapshot(8);
            if(!clip.Audible)return;
            var preview=await VoiceModel.RecognizeAsync(clip.Bytes,new Preferences {Language=Options.Language,Threads=Options.Threads},partial.Token);
            if(work==owner && phase==Phase.Listening)transcript=preview.Limit(65);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException) { Debug.WriteLine(ex.GetType().Name); }
        finally {previewRun=null;previewBusy=false;}
    }
    private async Task FinishVoiceAsync()
    {
        if(phase!=Phase.Listening || ending || work==null)return;
        ending=true;
        if(previewRun!=null)_=previewRun.CancelAsync();
        var token=work.Token;
        Status("Transcribiendo en tu equipo",Phase.Transcribing);
        try
        {
            var clip=await recorder.EndAsync();
            token.ThrowIfCancellationRequested();
            if(clip.Seconds<.24||!clip.Audible)
            {
                throw new InvalidOperationException("No se detectó voz. Prueba otro micrófono o habla más cerca.");
            }
            voiceField=readingField==null?null:await readingField;
            retryAudio=clip;
            await Transcribe(clip,token);
        }
        catch(Exception ex){HandleFailure(ex,token);}
        finally{EndWork();}
    }
    private async Task Transcribe(Clip clip,CancellationToken token)
    {
        clipTime=clip.Seconds;
        string text=await VoiceModel.RecognizeAsync(clip.Bytes,Options,token);
        token.ThrowIfCancellationRequested();
        if(string.IsNullOrWhiteSpace(text)||Regex.IsMatch(text,@"^\[.*\]$"))
            throw new InvalidOperationException("No pude distinguir palabras en el audio.");
        retryAudio=null;
        await ProcessText(text,recordingMode,voiceWindow,voiceField,token);
    }

    private async void RetryClick(object s,RoutedEventArgs e)
    {
        if(phase!=Phase.Idle)return;
        if(retryAudio is {} audio)
        {
            if(!BeginWork(recordingMode,voiceWindow))return;
            var token=work!.Token;
            Status("Reintentando la transcripción",Phase.Transcribing);
            try{await Transcribe(audio,token);}
            catch(Exception ex){HandleFailure(ex,token);}
            finally{EndWork();}
        }
        else if(lastRequest.Length>0)
        {
            ComposerText.Text=lastRequest;
            SetMode(lastMode);
            ComposerText.Focus();
        }
    }
    private void CopyClick(object s,RoutedEventArgs e)
    {
        if(Answer.Text.Length==0)return;
        string text=draft??Answer.Text;
        Clipboard.SetText(text);
        copiedPrompt=promptResult?new(text,Input.GetClipboardSequenceNumber(),Environment.TickCount64):null;
        Notice(copiedPrompt==null?"Copiado.":"Prompt copiado. Usa "+Options.Keys["Último texto"]+" en el destino durante 90 s. Las imágenes se exportan en ZIP.");
    }
    private void ListenClick(object s,RoutedEventArgs e)
    {
        if(liveLink is {Reading:true} link)Volatile.Read(ref link.Narrate)?.Invoke("");
        else if(speech.Speaking){speech.Stop();ListenAnswer.Content="Escuchar";}
        else if(Answer.Text.Length>0)ReadAloud(draft??Answer.Text);
    }
    private async void SaveClick(object s,RoutedEventArgs e)
    {
        if(Answer.Text.Length==0)return;
        try{await SaveDocument(draft??Answer.Text,CancellationToken.None);}
        catch(OperationCanceledException) { }
    }
    public async Task SaveDocument(string text,CancellationToken token)
    {
        var picker=new SaveFileDialog { FileName="Nota",AddExtension=true,DefaultExt=".txt",Filter="Texto|*.txt|Markdown|*.md",OverwritePrompt=true };
        ShowPanel();
        if(picker.ShowDialog(this)!=true) throw new OperationCanceledException();
        if(Path.GetExtension(picker.FileName).ToLowerInvariant() is not (".txt" or ".md"))
            throw new InvalidOperationException("Guarda como TXT o Markdown.");
        string temporary=picker.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary,text,token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary,picker.FileName,true);
        }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
        Notice("Archivo guardado.");
    }
    private async void InsertClick(object s,RoutedEventArgs e)=>await InsertText(draft??Answer.Text,pinned==null?Target()??lastTarget:Target(),false);
    private async Task InsertLast()
    {
        if(phase!=Phase.Idle)return;
        if(copiedPrompt!=null)
        {
            var ticket=copiedPrompt;
            copiedPrompt=null;
            if(!ticket.Valid(Input.GetClipboardSequenceNumber(),Environment.TickCount64) || !Options.Prompts)
            {
                Notice("El prompt caducó o cambió el portapapeles. No se insertó nada.",true);
                ShowPill();
                return;
            }
            await InsertText(ticket.Text,Target(),true,ticket);
            return;
        }
        var text=recentText.Length>0 ? recentText : Profile.History.FirstOrDefault(x=>x.Kind=="Dictado")?.Result;
        if(string.IsNullOrEmpty(text)){ Notice("Todavía no hay dictados.");return; }
        await InsertText(text,Target(),true);
    }
    private async Task InsertText(string text,WindowRef? destination,bool quick,CopyTicket? ticket=null)
    {
        if(text.Length==0||phase!=Phase.Idle)return;
        if(!Options.Control || !Options.Edit || destination==null){Notice("Elige un destino y habilita el control y la edición.",true);return;}
        var previousDraft=draft;
        var package=exported;
        var wasPrompt=promptResult;
        if(!BeginWork(Mode.Dictate,destination))return;
        var token=work!.Token;
        try
        {
            if(!quick)
                text=await Review(new("Insertar en el campo activo",destination.Label,text,true,"Insertar"),token);
            if(Windows.InOrbita())await Windows.ActivateAsync(destination,Options,token);
            Windows.Validate(destination,Options,true,true);
            var field=await SampleField(destination,token)??throw new InvalidOperationException("No se pudo comprobar el campo.");
            if(ticket!=null&&!ticket.Valid(Input.GetClipboardSequenceNumber(),Environment.TickCount64))
                throw new InvalidOperationException("Cambió el portapapeles. Se canceló la inserción.");
            bool checkedText=await Input.Paste(destination,Options,text,field,token,ticket);
            Notice(checkedText?"Texto insertado.":"Envío sin verificar. Revisa el campo antes de repetirlo.",!checkedText);
        }
        catch(OperationCanceledException) { }
        catch(Exception ex){ Notice(ex.Message,true); }
        finally{draft=previousDraft;ExportControls(wasPrompt?package:null); EndWork();}
    }

    private void ShowAttachment(Resource item)
    {
        Motion.Enter(Attachment,y:8);
        if(references.Count>=Resource.Max){Notice("Puedes adjuntar hasta cuatro referencias por turno.",true);return;}
        references.Add(item);
        AttachmentLabel();
        ComposerText.Focus();
    }
    private void RemoveAttachment(object sender,RoutedEventArgs e)
    {
        references.Clear();
        AttachmentLabel();
    }
    private async void AttachClick(object sender,RoutedEventArgs e)
    {
        if(phase!=Phase.Idle)return;
        var picker=new OpenFileDialog {Filter="Documentos e imágenes|*.pdf;*.docx;*.txt;*.md;*.csv;*.png;*.jpg;*.jpeg;*.bmp;*.json;*.srt;*.vtt;*.log;*.xml;*.cs;*.py;*.js;*.ts;*.lua;*.luau"};
        picker.Multiselect=true;
        if(picker.ShowDialog(this)!=true)return;
        if(picker.FileNames.Length+references.Count>Resource.Max){Notice("Adjunta hasta cuatro archivos en total.",true);return;}
        foreach(var file in picker.FileNames)await LoadAttachment(file);
    }
    private async Task LoadAttachment(string path)
    {
        try
        {
            string name=Path.GetFileName(path);
            Resource item = await Task.Run(()=>Library.Supported(path)?new Resource(name,Library.Read(path)):new Resource(name,"",Vision.Load(path)));
            if(phase!=Phase.Idle)return;
            ShowPage("Asistente");
            SetMode(Mode.Agent);
            ShowAttachment(item);
        }
        catch(Exception ex){Notice(ex.Message.Limit(260),true);}
    }
    private async void CropClick(object sender,RoutedEventArgs e)
    {
        if(phase!=Phase.Idle||testing)return;
        if(!Options.Vision){Notice("Activa el acceso visual en Agente.",true);return;}
        Hide();
        pill?.Hide();
        try
        {
            await Task.Delay(180);
            var clip=new Snip();
            if(clip.ShowDialog()!=true)return;
            await Task.Delay(170);
            var shot=Snip.Capture(clip.Selection);
            ShowPage("Asistente");
            SetMode(Mode.Look);
            ShowAttachment(new($"Recorte · {shot.Width} × {shot.Height}","",shot));
        }
        finally {ShowPanel();}
    }
}
