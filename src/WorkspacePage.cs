using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private int localTab;
    private int providerIndex;
    private CancellationTokenSource? connecting;
    private string loginLink="";
    private string mostRecentOperation="";
    private static string Command(string id,object args)=>"local "+id+" "+JsonSerializer.Serialize(args,new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
    private void RunHere(string text)
    {
        if(phase!=Phase.Idle)return;
        ShowPage("Asistente");SetMode(Mode.Agent);
        ComposerText.Clear();
        _=BeginText(text,Mode.Agent,null);
    }
    private void WorkspacePage()
    {
        Heading("Espacio local","Documentos, tareas y conversaciones de este perfil. Para enviar datos a un proveedor externo necesitas elegir una conexión y autorizar la acción.");
        string[] sections=["Documentos","Tareas","Reuniones","Equipo","Catálogo","Flujos","Cola"];
        var tabs=new WrapPanel();
        for(int i=0;i<sections.Length;i++)
        {
            int n=i;
            var button=Btn(sections[i],()=>{localTab=n;ShowPage("Espacio local");},localTab==n?"Primary":"Ghost");
            button.Tag="LensButton";button.Padding=new(13,8,13,8);
            button.Margin=new Thickness(2);
            tabs.Children.Add(button);
        }
        var strip=Card(tabs);strip.Padding=new(5);strip.CornerRadius=new(23);strip.Margin=new(0,0,0,16);
        var desk=Profile.Desk;
        switch(localTab)
        {
            case 0:
                var block=new StackPanel();
                var name=FieldBox("","Título del documento");
                var content=FieldBox("","Texto del documento",true);
                block.Children.Add(Label("Título",13,"Muted"));
                block.Children.Add(name);block.Children.Add(Label("Texto · también puedes importar el último adjunto",13,"Muted"));block.Children.Add(content);
                block.Children.Add(Buttons(Btn("Crear documento",()=>{
                    if(name.Text.Trim()==""){Notice("Indica un título.",true);return;}
                    RunHere(Command("googledocs_new",new{title=name.Text.Trim(),content=content.Text}));
                },"Primary"),Btn("Adjuntar…",()=>AttachClick(this,new RoutedEventArgs()),"Ghost"),
                Btn("Deshacer",()=>RunHere("local googledocs_undo {}"),"Ghost")));
                Card(block);
                Heading("Tus documentos",desk.Papers.Count==0?"También puedes pedir «Crea documento Ideas: primeras tomas del viaje».":"Usa el catálogo para sustituir pasajes o dar formato.");
                foreach(var doc in desk.Papers.OrderByDescending(x=>x.Changed).Take(80))
                {
                    var controls=Buttons(Btn("Leer",()=>RunHere(Command("googledocs_read",new{document=doc.Id})),"Ghost"),
                     Btn("Añadir",()=>Prepare(Command("googledocs_insert",new{document=doc.Id,text=""})),"Ghost"),
                     Btn("Word",()=>RunHere(Command("googledocs_download",new{document=doc.Id,format="docx"})),"Ghost"),
                     Btn("Quitar",()=>ForgetLocal(doc.Title,()=>{desk.Papers.Remove(doc);desk.PaperHistory.RemoveAll(x=>x.Document==doc.Id);}),"Ghost"));
                    controls.MaxWidth=316;
                    Row(doc.Title,doc.Id+" · "+doc.Body.Limit(95),controls);
                }
                break;
            case 1:
                Form("Lista nueva",FieldBox("","Nombre de la lista"),"Crear",v=>RunHere(Command("googletasks_new_list",new{title=v})));
                var add=new StackPanel();
                var list=Choice("Lista de destino",desk.Lists.Select(x=>x.Title),0,_=>{},170);
                list.HorizontalAlignment=HorizontalAlignment.Left;
                var task=FieldBox("","Nombre de la tarea");
                var due=FieldBox("","Fecha o vacío");
                add.Children.Add(Label("Nueva tarea",15,"Ink",true));add.Children.Add(task);add.Children.Add(list);
                add.Children.Add(Label("Fecha opcional · AAAA-MM-DD, hoy o mañana",13,"Muted"));add.Children.Add(due);
                add.Children.Add(Buttons(Btn("Añadir tarea",()=>RunHere(Command("googletasks_add",new{title=task.Text,list=desk.Lists[list.SelectedIndex].Id,due=due.Text})),"Primary"),
                    Btn("Deshacer",()=>RunHere("local googletasks_undo {}"),"Ghost")));
                Card(add);
                foreach(var set in desk.Lists)
                {
                    var rows=LocalDesk.Ordered(desk.Items.Where(x=>x.ListId==set.Id),"due").ToList();
                    Heading(set.Title,rows.Count==0?"Sin tareas":$"{rows.Count(x=>!x.Done)} pendientes · {rows.Count(x=>x.Done)} hechas");
                    foreach(var item in rows.Take(200))
                        Row(item.Title,item.Due+"  "+item.Priority+"\n"+item.Notes.Limit(100),Buttons(
                            Btn(item.Done?"Reabrir":"Completar",()=>RunHere(Command("googletasks_complete",new{task=item.Id,done=!item.Done})),"Ghost"),
                            Btn("Editar",()=>Prepare(Command("googletasks_update",new{task=item.Id,title=item.Title,due=item.Due,notes=item.Notes})),"Ghost"),
                            Btn("Eliminar",()=>RunHere(Command("googletasks_delete",new{task=item.Id})),"Ghost")));
                }
                break;
            case 2:
                Heading("Transcripciones","Adjunta una transcripción propia desde el asistente. Escribe «Importa reunión» y el título. La fecha corresponde al día en que se importó.");
                Row("Importar texto","También admite DOCX, PDF con texto, VTT y SRT.",Btn("Elegir archivo",async ()=>{
                    var picker=new OpenFileDialog{Filter="Transcripciones|*.txt;*.md;*.srt;*.vtt;*.docx;*.pdf"};
                    if(phase!=Phase.Idle||picker.ShowDialog(this)!=true)return;
                    if(references.Count>0){Notice("Revisa primero los otros adjuntos en el asistente.");return;}
                    await LoadAttachment(picker.FileName);
                    if(references.Count==1)Prepare("Importa reunión "+Path.GetFileNameWithoutExtension(picker.FileName));
                },"Primary"));
                foreach(var meeting in desk.Meetings.AsEnumerable().Reverse())
                {
                    var actions=Buttons(Btn("Resumen",()=>RunHere(Command("circleback_recap",new{meeting=meeting.Id})),"Ghost"),
                        Btn("Preguntar",()=>Prepare(Command("circleback_ask",new{meeting=meeting.Id,question=""})),"Ghost"),
                        Btn("Acuerdo",()=>Prepare(Command("circleback_add_action_item",new{meeting=meeting.Id,title="",assignee=""})),"Ghost"),
                        Btn("Quitar",()=>ForgetLocal(meeting.Title,()=>{desk.Meetings.Remove(meeting);desk.Commitments.RemoveAll(x=>x.MeetingId==meeting.Id);}),"Ghost"));
                    actions.MaxWidth=295;
                    Row(meeting.Title,meeting.When.ToString("d")+"  ·  "+meeting.Id+"\n"+meeting.Transcript.Limit(115),actions);
                    foreach(var action in desk.Commitments.Where(x=>x.MeetingId==meeting.Id))
                        Row(action.Title,action.Person+"  "+action.Description,Btn(action.Done?"Reabrir":"Completar",()=>RunHere(Command("circleback_card_toggle",new{id=action.Id,done=!action.Done})),"Ghost"));
                }
                break;
            case 3:
                Heading("Perfiles y proyectos","La IA utiliza la cuenta de ChatGPT conectada.");
                Page.Children.Add(Buttons(Btn("Nuevo asistente",()=>Prepare("Crea asistente Guionista: escribe guiones breves en español"),"Primary"),
                    Btn("Nuevo grupo",()=>Prepare(Command("cue_create_group",new{name="Equipo",agents=new[]{"general","codigo"}})),"Ghost"),
                    Btn("Nuevo proyecto",()=>Prepare(Command("manus_new_project",new{name="",instruction=""})),"Ghost")));
                foreach(var agent in desk.Helpers)
                    Row(agent.Name,agent.Id+" · "+agent.Guide,Buttons(Btn("Preguntar",()=>Prepare(Command("cue_ask",new{agent=agent.Id,message=""})),"Ghost"),
                        Btn("Editar",()=>Prepare(Command("cue_edit_agent",new{agent_id=agent.Id,name=agent.Name,about=agent.Guide})),"Ghost")));
                foreach(var project in desk.Projects)
                    Row(project.Title,project.Id+" · "+project.Guide,Btn("Empezar",()=>Prepare(Command("manus_dispatch",new{project_id=project.Id,prompt=""})),"Ghost"));
                Heading("Conversaciones","Se guardan en el espacio local hasta que las elimines. Las imágenes solo permanecen en memoria.");
                foreach(var thread in desk.Threads.AsEnumerable().Reverse())
                    Row(thread.Title,thread.Id+" · "+thread.State,Buttons(Btn("Leer",()=>RunHere(Command("cue_open_task",new{task_id=thread.Id})),"Ghost"),
                        Btn("Seguir",()=>Prepare(Command("cue_reply",new{task_id=thread.Id,text=""})),"Ghost"),
                        Btn("Quitar",()=>RunHere(Command("manus_delete",new{task_id=thread.Id})),"Ghost")));
                break;
            case 4: OperationBrowser();break;
            case 5: FlowsPage();break;
            case 6: QueuePage();break;
        }
    }
    private async void ForgetLocal(string label,Action remove)
    {
        if(!await ConfirmChange("Eliminar de este equipo",label+"\nTambién se quitarán las versiones o acuerdos relacionados."))return;
        remove();Refresh(true);
    }

    private void OperationBrowser()
    {
        Heading("Acciones disponibles","Elige una operación y completa los campos necesarios. Los nombres identifican las funciones de referencia. No incluyas contraseñas ni claves.");
        var groups=Operation.Groups.Select((x,i)=>Operation.Labels[i]+" · "+x).ToArray();
        Row("Familia","128 acciones de referencia",Choice("Familia",groups,providerIndex,i=>{providerIndex=i;ShowPage(section);},250));
        var actions=Operation.All.Values.Where(x=>x.Group==Operation.Groups[providerIndex]).ToArray();
        var box=new StackPanel();
        void Pick(int index)
        {
            box.Children.Clear();
            var op=actions[index];mostRecentOperation=op.Id;
            box.Children.Add(Label("Acción "+VoiceActions.Index(op)+" · "+VoiceActions.Title(op)+" · "+op.Id,15,"Teal",true));
            box.Children.Add(Label(op.Help,14,"Muted"));
            box.Children.Add(Label("Con manos libres di «Órbita acción "+VoiceActions.Index(op)+"», «Órbita campo uno …» y «Órbita ejecutar acción».",13,"Muted"));
            if(op.Fields.Length>0)box.Children.Add(Label("Parámetros de referencia · "+string.Join(", ",op.Fields),13,"Muted"));
            var fields=FieldBox(op.Template(),"Parámetros JSON",true);fields.Height=145;box.Children.Add(fields);
            void Use(string prefix)
            {
                try
                {
                    var parsed=Args.Parse(op,fields.Text);
                    if(prefix=="google"&&Profile.Google==null){Notice("Conecta primero tu cuenta en Conexiones.",true);return;}
                    Prepare(prefix+" "+op.Id+" "+parsed.Json);
                }catch(Exception ex){Notice(ex.Message,true);}
            }
            var buttons=Buttons();
            if(op.Local)buttons.Children.Add(Btn("Preparar local",()=>Use("local"),"Primary"));
            if(Profile.Bindings.TryGetValue(op.Id,out var active))
            {
                box.Children.Add(Label("Adaptador explícito · "+active.Server+" → "+active.Tool,13,"Teal"));
                buttons.Children.Add(Btn("Preparar con adaptador",()=>Use("mcp"),"Primary"));
                buttons.Children.Add(Btn("Revocar",async ()=>
                {
                    if(phase!=Phase.Idle)return;
                    try{await ProviderReadiness.Revoke(Profile,this,op.Id,CancellationToken.None);Pick(index);}
                    catch(OperationCanceledException){}
                    catch(Exception ex){Notice(ex.Message.Limit(150),true);}
                },"Ghost"));
            }
            else if(!op.Local)box.Children.Add(Label("Elige un servidor y vincula la herramienta. El acceso y los créditos requieren una respuesta estructurada del proveedor.",13,"Muted"));
            if(op.Cloud)buttons.Children.Add(Btn("Preparar para Google",()=>Use("google"),"Ghost"));
            box.Children.Add(buttons);
            foreach(var server in Profile.Servers.Where(s=>s.Enabled))
            {
                var available=new StackPanel();
                box.Children.Add(Btn("Buscar en MCP · "+server.Name,async ()=>
                {
                    available.Children.Clear();
                    try
                    {
                        if(!Profile.Servers.Contains(server))return;
                        using var session=new ToolSession(server);
                        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
                        var tools=(await session.ListAsync(timeout.Token)).OrderBy(t=>t.Name).ToArray();
                        if(!Profile.Servers.Contains(server)||op.Id!=mostRecentOperation)return;
                        available.Children.Clear();
                        if(tools.Length==0)throw new InvalidOperationException("El conector no tiene herramientas disponibles.");
                        if(tools.Select(t=>t.Name).Distinct().Count()!=tools.Length)
                            throw new InvalidOperationException("El servidor ha publicado nombres duplicados.");
                        int index=Array.FindIndex(tools,t=>t.Name==op.Id);
                        var detail=new StackPanel();
                        void SelectTool(int i)
                        {
                            detail.Children.Clear();
                            var selected=tools[i];
                            detail.Children.Add(Label(selected.Description,13,"Muted"));
                            var input=FieldBox(selected.Name==op.Id?fields.Text:selected.Template(),"Parámetros para "+selected.Name,true);
                            input.Height=105;
                            detail.Children.Add(input);
                            detail.Children.Add(Btn("Vincular a "+op.Id,async ()=>
                            {
                                if(phase!=Phase.Idle)return;
                                try{await ProviderReadiness.Bind(Profile,this,op,server,selected,CancellationToken.None);Pick(Array.IndexOf(actions,op));}
                                catch(OperationCanceledException){}
                                catch(Exception ex){Notice(ex.Message.Limit(180),true);}
                            },"Primary"));
                            detail.Children.Add(Btn("Preparar "+selected.Name,()=>
                            {
                                try
                                {
                                    if(!Profile.Servers.Contains(server))throw new InvalidOperationException("Conexión eliminada.");
                                    using var doc=JsonDocument.Parse(input.Text);
                                    selected.Validate(doc.RootElement);
                                    Prepare("conector "+server.Name+" "+selected.Name+" "+doc.RootElement.GetRawText());
                                }
                                catch(Exception ex){Notice(ex.Message,true);}
                            },"Ghost"));
                        }
                        available.Children.Add(Label(index<0?"El nombre no coincide. Elige la herramienta que deseas usar.":"Nombre coincidente. Verifica su descripción y parámetros.",13,"Muted"));
                        var options=new[]{"Selecciona una herramienta"}.Concat(tools.Select(t=>t.Name));
                        available.Children.Add(Choice("Herramienta MCP",options,index+1,i=>{if(i>0)SelectTool(i-1);else detail.Children.Clear();},335));
                        available.Children.Add(detail);
                        if(index>=0)SelectTool(index);
                    }
                    catch(Exception ex){Notice(ex.Message,true);}
                },"Ghost"));
                box.Children.Add(available);
            }
            box.Children.Add(Label("En Conexiones puedes añadir un servidor MCP. La búsqueda solo consulta el catálogo. Revisa los datos antes de autorizar cada envío.",13,"Muted"));
        }
        int selected=Math.Max(0,Array.FindIndex(actions,x=>x.Id==mostRecentOperation));
        Row("Operación",actions.Length+" entradas",Choice("Acción",actions.Select(x=>x.Id),selected,Pick,300));
        Card(box);Pick(selected);
    }
}
