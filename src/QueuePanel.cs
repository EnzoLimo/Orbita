using System.Windows;
using System.Windows.Controls;

namespace Orbita;

internal partial class MainWindow
{
    private JobQueue? jobs;
    private bool runningQueue;
    private string queuePosition="";
    private string QueueSummary()=>jobs?.Ready==true?jobs.Summary:"Cola no disponible.";
    private async Task RestoreQueue()
    {
        jobs=new JobQueue(new QueueStorage(vault.Folder));
        try
        {
            await jobs.Restore();
            if(jobs.Pending>0)Notice("Cola en pausa · "+jobs.Summary+". Abre Espacio local → Cola.");
        }
        catch(Exception){Notice("No se pudo abrir la cola. Conservé el archivo sin ejecutar pasos.",true);}
    }
    private static string? QueueCommand(string text)
    {
        string key=TextUtil.Key(text).TrimEnd('.','!','?');
        if(key is "ver cola" or "estado de la cola" or "mis trabajos")return "ver";
        if(key is "reanudar cola" or "reanuda la cola" or "ejecutar cola" or "ejecuta la cola")return "reanudar";
        if(key is "cancelar cola" or "cancela la cola")return "cancelar";
        var m=Regex.Match(text,@"(?i)^(?:encola|agrega a la cola|pon en cola|añade a la cola)[ :]+");
        return m.Success?"añadir "+text[m.Length..]:null;
    }
    private void PauseJobsClick(object sender,RoutedEventArgs e)=>PauseQueue();
    private void PauseQueue()
    {
        if(runningQueue)CancelWorkOnly();
        if(jobs!=null)Notice("Cola en pausa · "+QueueSummary());
    }
    private async Task ManageQueue(string command)
    {
        if(!BeginWork(Mode.Agent,null))return;
        var token=work!.Token;
        try{await RunQueueCommand(command,token);}
        catch(Exception ex){HandleFailure(ex,token);}
        finally{EndWork();}
    }
    private async Task RunQueueCommand(string command,CancellationToken token)
    {
        if(jobs is not {Ready:true}||jobs.Busy)throw new InvalidOperationException("Espera a que la cola termine de abrirse o de guardar.");
        if(attachment!=null)throw new InvalidOperationException("Quita los adjuntos antes de usar la cola.");
        if(command.StartsWith("añadir ",StringComparison.Ordinal))
        {
            string[] lines=command[7..].Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            if(lines.Length==0||lines.Length>JobQueue.Capacity||lines.Any(x=>x.Length>JobQueue.MaxRequest))
                throw new InvalidOperationException("Usa de 1 a 48 líneas de hasta 3000 caracteres.");
            foreach(string line in lines)
            {
                if(line.StartsWith("análisis local: ",StringComparison.OrdinalIgnoreCase))continue;
                var call=ExtensionCommand.Parse(line);
                if(call==null||!Operation.All.TryGetValue(call.Id,out var action))
                    throw new InvalidOperationException("Usa una acción del catálogo o el prefijo «análisis local: ».");
                _=Args.Parse(action,call.Payload);
            }
            if(command.Length>30000)throw new InvalidOperationException("Divide el lote para poder revisarlo.");
            if(lines.Length+jobs.Pending>JobQueue.Capacity)throw new InvalidOperationException("Solo quedan "+(JobQueue.Capacity-jobs.Pending)+" espacios en la cola.");
            int replaced=jobs.ReplacedOnAdd(lines.Length);
            string warning=replaced==0?"":$"Se quitarán {replaced} resultados anteriores de la cola. Guarda antes lo que necesites.\n\n";
            await Review(new("Guardar "+lines.Length+" pasos","Cola privada de este equipo",warning+string.Join("\n",lines),
                Accept:replaced==0?"Guardar":"Reemplazar y guardar",VoiceAllowed:replaced==0),token);
            token.ThrowIfCancellationRequested();
            await jobs.Add(lines);
        }
        else if(command=="reanudar")
        {
            if(jobs.Pending==0)throw new InvalidOperationException("No quedan trabajos pendientes.");
            if(jobs.Items.Any(j=>j.Stage==JobStage.Review))throw new InvalidOperationException("Revisa y omite el paso interrumpido en Espacio local → Cola.");
            string detail=string.Join("\n",jobs.Items.Where(j=>!j.Finished).Select(j=>j.Request));
            await Review(new("Continuar trabajos guardados","Cola local",detail,VoiceAllowed:true),token);
            token.ThrowIfCancellationRequested();
            runningQueue=true;
            PauseJobs.Visibility=Visibility.Visible;
            try
            {
                await jobs.Run(async(job,ct)=>
                {
                    ct.ThrowIfCancellationRequested();
                    if(job.Request.StartsWith("análisis local: ",StringComparison.OrdinalIgnoreCase))
                        return await brain.AskAsync(Options.Personal.Instructions()+" Analiza la petición sin ejecutar acciones.",job.Request[16..],ct,
                            tokens:900,cores:Options.Threads);
                    if(ExtensionCommand.Parse(job.Request)==null)throw new InvalidOperationException("La acción guardada no es válida.");
                    grant=VoicePermit.Grant(job.Request,handsFree&&autoVoice&&!dialogue.Paused,Profile.Desk);
                    try{return await agent.Run(job.Request,Mode.Agent,null,null,"",ct);}
                    finally{grant="";}
                },(step,total)=>
                {
                    queuePosition=$"Cola {step}/{total} · ";
                    Status("Guardados "+jobs.Completed+" resultados");
                },token);
            }
            finally
            {
                runningQueue=false;
                queuePosition="";
                PauseJobs.Visibility=Visibility.Collapsed;
            }
        }
        else if(command=="cancelar"||command=="vaciar"||command.StartsWith("omitir ",StringComparison.Ordinal))
        {
            string details=command.StartsWith("omitir ")?jobs.Items.Single(j=>j.Id==command[7..]).Request:jobs.Summary;
            await Review(new(command=="cancelar"?"Cancelar pasos pendientes":command=="vaciar"?"Borrar resultados de la cola":"Ya comprobé el efecto. Omitir sin repetir",
                "Cola del equipo",details),token);
            token.ThrowIfCancellationRequested();
            if(command=="cancelar")await jobs.CancelPending();
            else if(command=="vaciar")await jobs.Clear();
            else await jobs.Resolve(command[7..]);
        }
        else if(command!="ver")throw new InvalidOperationException("Control de cola no reconocido.");
        ShowResult("Cola local · "+jobs.Summary,string.Join("\n\n",jobs.Items.Select((j,n)=>$"{n+1}. {j.Caption} · {j.Request.Limit(140)}\n{j.Result.Limit(800)}")));
    }
    private void QueuePage()
    {
        Heading("Cola de trabajo",QueueSummary()+"\nUna acción por línea o «análisis local: » seguido de una petición al modelo. Hasta 48 pasos. Se restaura en pausa. Los resultados terminados se reemplazan al añadir otro lote.");
        var input=FieldBox("","Añadir pasos",true);input.Height=105;
        var editor=new StackPanel();
        editor.Children.Add(input);
        editor.Children.Add(Buttons(Btn("Encolar",()=>_=ManageQueue("añadir "+input.Text.Trim()),"Primary"),
            Btn("Reanudar",()=>_=ManageQueue("reanudar"),"Ghost"),Btn("Pausa",PauseQueue,"Ghost"),
            Btn("Cancelar pendientes",()=>_=ManageQueue("cancelar"),"Ghost"),Btn("Limpiar",()=>_=ManageQueue("vaciar"),"Ghost")));
        Card(editor);
        if(jobs==null)return;
        foreach(var item in jobs.Items)
        {
            var buttons=Buttons(Btn("Ver",()=>{ShowPage("Asistente");ShowResult(item.Caption,item.Request+"\n\n"+item.Result);},"Ghost"));
            if(item.Stage==JobStage.Review)buttons.Children.Add(Btn("Revisar y omitir",()=>_=ManageQueue("omitir "+item.Id),"Ghost"));
            Row(item.Caption,item.Request.Limit(110)+"\n"+item.Result.Limit(120),buttons);
        }
    }
}
