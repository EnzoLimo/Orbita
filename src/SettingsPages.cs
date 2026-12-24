using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private void HistoryPage()
    {
        Heading("Tus conversaciones","El historial se guarda cifrado para tu usuario de Windows. Puedes recuperar resultados y continuar una conversación.");
        var search=FieldBox(pageFilter,"Buscar en el historial");
        var rows=new StackPanel();
        var header=new DockPanel();
        var clear=Btn("Borrar historial",async ()=>{
            if(!await ConfirmChange("Borrar historial","Se quitarán todas las conversaciones y dictados guardados en este equipo."))return;
            Profile.History.Clear();
            recentText=previous="";
            retryAudio=null;
            NewChat(this,new RoutedEventArgs());
            Refresh(true);
        },"Ghost");
        clear.Margin=new Thickness(8,0,0,4);
        DockPanel.SetDock(clear,Dock.Right);
        header.Children.Add(clear);
        var field=new Grid();
        field.Children.Add(search);
        var hint=Label("Buscar en el historial",13,"Muted");
        hint.IsHitTestVisible=false;hint.Margin=new(14,0,0,4);
        field.Children.Add(hint);header.Children.Add(field);
        search.TextChanged+=(_,_)=>{pageFilter=search.Text;ListHistory();};
        Card(header);
        Page.Children.Add(rows);
        void ListHistory()
        {
            rows.Children.Clear();
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            clear.IsEnabled=Profile.History.Count>0;
            int count=0;
            string term=TextUtil.Key(pageFilter);
            foreach(var entry in Profile.History.Where(x=>term.Length==0||TextUtil.Key(x.Request+" "+x.Result+" "+x.Kind).Contains(term)).Take(150))
            {
                count++;
                var body=new StackPanel();
                body.Children.Add(Label($"{entry.Kind}  ·  {TextUtil.PhraseTime(entry.When)}  {entry.Destination.Limit(40)}",12,"Teal"));
                body.Children.Add(Label(entry.Request.Limit(105),16,"Ink",true));
                var text=Label(entry.Result.Limit(210),14,"Muted");
                text.Margin=new Thickness(0,6,0,7);
                body.Children.Add(text);
                body.Children.Add(Buttons(Btn("Continuar",()=>{
                    if(phase!=Phase.Idle)return;
                    previous=entry.Request+"\n"+entry.Result;
                    lastRequest=entry.Request;
                    lastMode=Mode.Agent;
                    lastTarget=null;
                    ExportControls();
                    RemoveAttachment(this,new RoutedEventArgs());
                    draft=entry.Result;
                    ShowPage("Asistente");
                    SetMode(Mode.Agent);
                    ShowResult(entry.Request,entry.Result);
                    ComposerText.Focus();
                },"Ghost"),Btn("Copiar",()=>{Clipboard.SetText(entry.Result);Notice("Copiado.");},"Ghost"),
                    Btn("Eliminar",()=>{Profile.History.Remove(entry);Persist(true);ListHistory();},"Ghost")));
                Card(body,rows);
            }
            if(count==0)EmptyState(rows,"\uE81C",term.Length==0?"Tu historial está vacío":"Sin coincidencias",
                term.Length==0?"Aquí aparecerán tus conversaciones y tareas cuando el historial esté activado.":"Prueba con otra palabra o borra la búsqueda.",
                term.Length==0?Btn("Ir al asistente",()=>ShowPage("Asistente"),"Ghost"):Btn("Borrar búsqueda",search.Clear,"Ghost"));
        }
        ListHistory();
    }

    private void StatsPage()
    {
        Heading("Actividad local","Las métricas del dictado se calculan con los audios procesados en este equipo.");
        int words=Profile.Stats.Sum(x=>x.Words);
        int tasks=Profile.Stats.Sum(x=>x.Turns);
        double seconds=Profile.Stats.Sum(x=>x.Seconds);
        var metrics=new System.Windows.Controls.Primitives.UniformGrid {Columns=3,Margin=new Thickness(0,0,0,10)};
        void MetricBox(string title,string value)
        {
            var body=new StackPanel();
            var number=Label(value,30,"Teal",true);
            number.Foreground=Brush("Spectrum");
            body.Children.Add(number);
            body.Children.Add(Label(title,13,"Muted"));
            Card(body,metrics).Margin=new Thickness(0,0,7,0);
        }
        MetricBox("Tareas completadas",tasks.ToString("N0"));
        MetricBox("Palabras dictadas",words.ToString("N0"));
        MetricBox("Palabras por minuto",seconds>0?Math.Round(words*60/seconds).ToString("N0"):"—");
        Page.Children.Add(metrics);
        Heading("Últimos siete días");
        int largest=Math.Max(1,Profile.Stats.Where(x=>x.Day>=DateTime.Today.AddDays(-6)).Select(x=>x.Turns).DefaultIfEmpty(0).Max());
        var graph=new StackPanel();
        for(int i=6;i>=0;i--)
        {
            DateTime day=DateTime.Today.AddDays(-i);
            var entry=Profile.Stats.FirstOrDefault(x=>x.Day==day);
            var line=new DockPanel {Margin=new Thickness(0,8,0,8)};
            var date=Label(day.ToString("ddd dd",CultureInfo.GetCultureInfo("es-PE")),13,"Muted");
            date.Width=78;
            line.Children.Add(date);
            var value=Label((entry?.Turns??0).ToString(),13,"Ink",true);
            value.Width=50;
            value.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(value,Dock.Right);
            line.Children.Add(value);
            var bar=new Grid {Background=Brush("Inset"), Height=7};
            double ratio=(double)(entry?.Turns??0)/largest;
            bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(ratio,GridUnitType.Star)});
            bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1-ratio,GridUnitType.Star)});
            bar.Children.Add(new Border{Background=Brush("Spectrum"),CornerRadius=new CornerRadius(5)});
            line.Children.Add(bar);
            graph.Children.Add(line);
        }
        Card(graph);
        var saved=Math.Max(0,words/40d-seconds/60d);
        Row("Tiempo estimado ahorrado","Referencia de escritura manual de 40 palabras por minuto.",
            Label(saved.ToString("0.0")+" min",19,"Teal",true));
    }

    private async Task<bool> ConfirmChange(string title,string text)
    {
        if(phase!=Phase.Idle)return false;
        try {await Review(new(title,"En este equipo",text,false,"Confirmar"),CancellationToken.None);return true;}
        catch(OperationCanceledException){return false;}
    }
    private void AgentPage()
    {
        Heading("Permisos del agente","Detén una operación desde la cápsula o con "+Options.Keys["Detener"]+". Las acciones de escritorio se revisan antes de ejecutarlas.");
        Switch("Ver ventana","Leer el destino, reconocer texto, buscar controles y recortar.",Options.Vision,b=>Options.Vision=b);
        Switch("Control del escritorio","Permitir ratón, atajos y escritura en la ventana elegida.",Options.Control,b=>Options.Control=b);
        Switch("Abrir aplicaciones","Abrir y activar ventanas, pedir su cierre y hacer búsquedas web.",Options.Launch,b=>Options.Launch=b);
        Switch("Editar selección","Reescribir una selección e insertar un dictado desde su atajo.",Options.Edit,b=>Options.Edit=b);
        Switch("Borradores","Preparar textos y respuestas para revisar.",Options.Draft,b=>Options.Draft=b);
        Switch("Crear prompts","Combina hasta cuatro referencias con la orden «Crea un prompt para…».",Options.Prompts,b=>Options.Prompts=b);
        Switch("Multimedia","Usar las teclas de reproducción y el volumen de Windows.",Options.AudioControl,b=>Options.AudioControl=b);
        Switch("Recordatorios","Crear avisos y recibir notificaciones mientras Órbita está abierta.",Options.Scheduling,b=>Options.Scheduling=b);
        Row("Movimiento del puntero","Velocidad de la guía y tiempo entre acciones.",Choice("Velocidad",["Inmediato","Rápido","Normal","Pausado"],Options.Pace<150?0:Options.Pace<300?1:Options.Pace>600?3:2,i=>Options.Pace=new[]{90,180,450,850}[i]));
        Form("Excluir aplicaciones · nombres de proceso separados por comas",FieldBox(Options.Excluded,"Ejemplo: chrome, Discord, Outlook"),"Guardar",v=>{Options.Excluded=v;Persist();Notice("Exclusiones guardadas.");});
        Heading("Personalización");
        Form("Instrucciones para las respuestas",FieldBox(Options.Rules,"Preferencias",true),"Guardar",v=>{Options.Rules=v;Persist();Notice("Instrucciones guardadas.");});
        Switch("Memoria","Guarda solo datos que añadas o pidas recordar explícitamente.",Options.Remember,b=>Options.Remember=b);
        Form("Añadir un dato a la memoria",FieldBox("","Dato personal"),"Añadir",v=>{
            if(v.Length==0)return;
            if(!Options.Remember){Notice("Activa Memoria para guardar un dato.",true);return;}
            Profile.Memories.Add(new(v));Refresh();
        });
        foreach(var memory in Profile.Memories.ToArray())
            Row(memory.Text,"",Btn("Olvidar",()=>{Profile.Memories.Remove(memory);Refresh(true);},"Ghost"));
        Heading("Rutinas","Guarda una instrucción de varios pasos y ejecútala con su nombre.");
        var group=new StackPanel();
        var name=FieldBox("","Nombre");
        var body=FieldBox("","Instrucción de la rutina",true);
        group.Children.Add(Label("Nombre",13,"Muted"));
        group.Children.Add(name);
        group.Children.Add(Label("Pasos en lenguaje natural",13,"Muted"));
        group.Children.Add(body);
        group.Children.Add(Buttons(Btn("Guardar rutina",()=>{
            if(name.Text.Trim().Length<2 || body.Text.Trim().Length==0){Notice("Completa el nombre y los pasos.",true);return;}
            Profile.Routines.RemoveAll(r=>TextUtil.Key(r.Name)==TextUtil.Key(name.Text));
            Profile.Routines.Add(new(name.Text.Trim(),body.Text.Trim()));Refresh();
        },"Primary")));
        Card(group);
        foreach(var routine in Profile.Routines.ToArray())
            Row(routine.Name,routine.Instructions.Limit(170),Buttons(Btn("Usar",()=>Prepare(routine.Name),"Ghost"),
                Btn("Editar",()=>{name.Text=routine.Name;body.Text=routine.Instructions;name.BringIntoView();},"Ghost"),
                Btn("Quitar",()=>{Profile.Routines.Remove(routine);Refresh(true);},"Ghost")));
    }

    private void AlarmPage()
    {
        Heading("Recordatorios","Órbita avisa desde la bandeja de Windows y recupera avisos pendientes al abrirse. Prueba «Programa una tarea en diez minutos: abre la calculadora». Las tareas esperan tu revisión.");
        Form("Por ejemplo, «Recuérdame en 20 minutos revisar el horno»",FieldBox("","Recordatorio en lenguaje natural"),"Crear",async v=>{
            if(!Options.Scheduling){Notice("Activa los recordatorios en Agente.",true);return;}
            var alarm=Scheduling.Parse(v,DateTime.Now,Options.Personal.Zone);
            if(alarm==null){Notice("Incluye un texto y una hora o intervalo.",true);return;}
            if(!await ConfirmChange("Programar aviso",alarm.Text+"\n"+alarm.Due.ToString("g")+(alarm.Minutes>0?$" · cada {alarm.Minutes} min":"")))return;
            Profile.Alarms.Add(alarm);Refresh();
        });
        if(Profile.Alarms.Count==0)EmptyState(Page,"\uEA8F","Sin recordatorios","Puedes programar un aviso único o uno que se repita.",
            Btn("Probar un ejemplo",()=>Prepare("Avísame cada dos horas de que debo descansar."),"Ghost"));
        foreach(var item in Profile.Alarms.OrderBy(x=>x.Fired).ThenBy(x=>x.Due).ToArray())
        {
            void Update(Alarm revised)
            {
                int index=Profile.Alarms.FindIndex(x=>x.Id==item.Id);
                if(index<0||Profile.Alarms[index]!=item){Notice("Ese aviso cambió. Actualiza la página.");return;}
                Profile.Alarms[index]=revised;
                Refresh();
            }
            string date=item.Due.ToString("dd MMM · HH:mm",CultureInfo.GetCultureInfo("es-PE"));
            string repeat=item.Minutes>0?$" · cada {item.Minutes} min":"";
            var controls=Buttons(
                Btn("+10 min",()=>Update(item with{Due=DateTime.Now.AddMinutes(10),Fired=false,Paused=false}),"Ghost"),
                Btn(item.Fired?"Reactivar":item.Paused?"Reanudar":"Pausar",()=>Update(item with{Paused=!item.Fired&&!item.Paused,Fired=false}),"Ghost"),
                Btn("Editar",async ()=>{
                    if(phase!=Phase.Idle)return;
                    try
                    {
                        string text=await Review(new("Editar aviso","Escribe el texto. Incluye otro plazo si quieres cambiar la hora.",item.Text,true,"Actualizar"),CancellationToken.None);
                        var edited=Scheduling.Parse(text,DateTime.Now,Options.Personal.Zone);
                        Update(edited==null?item with{Text=text.Trim()}:edited with{Id=item.Id,IsAction=item.IsAction});
                    }
                    catch(OperationCanceledException){}
                },"Ghost"),
                Btn("Quitar",async ()=>{if(await ConfirmChange("Quitar aviso",item.Text)){Profile.Alarms.Remove(item);Refresh(true);}},"Ghost"));
            controls.MaxWidth=342;
            if(item.IsAction)controls.Children.Insert(0,Btn("Preparar",()=>Prepare(item.Text),"Primary"));
            Row(item.Text,(item.IsAction?"Tarea · ":"")+(item.Fired?"Entregado · ":item.Paused?"En pausa · ":"")+date+repeat,controls);
        }
    }

    private void Prepare(string request)
    {
        if(phase!=Phase.Idle)return;
        ShowPage("Asistente");
        SetMode(Mode.Agent);
        ComposerText.Text=request;
        ComposerText.CaretIndex=request.Length;
        ComposerText.Focus();
    }
    private void ConnectionsPage()
    {
        GooglePanel();
        Heading("Aplicaciones y archivos","El agente encuentra apps instaladas por nombre. También puedes registrar aplicaciones o enlaces HTTPS concretos.");
        Row("Aplicaciones instaladas",apps.IsCompletedSuccessfully?$"{apps.Result.Count} entradas descubiertas en el menú Inicio.":"Catálogo de Windows",
            Btn("Elegir ejecutable",()=>{
                var picker=new OpenFileDialog {Filter="Aplicación de Windows|*.exe"};
                if(picker.ShowDialog(this)!=true)return;
                string name=Path.GetFileNameWithoutExtension(picker.FileName);
                if(!Windows.Allowed(name,name,Options)){Notice("Esta aplicación está excluida.",true);return;}
                Profile.Apps.Add(new(name,picker.FileName));Refresh();
            },"Ghost"));
        Form("Acceso web · Nombre | https://…",FieldBox("","Nombre y enlace"),"Añadir",value=>{
            var pair=value.Split('|',2,StringSplitOptions.TrimEntries);
            if(pair.Length!=2 || pair[0].Length==0 || !Catalog.Web(pair[1])){Notice("Indica nombre y enlace HTTPS separados por |.",true);return;}
            Profile.Apps.Add(new(pair[0],pair[1]));Refresh();
        });
        foreach(var app in Profile.Apps.ToArray())
            Row(app.Name,app.Location,Buttons(Btn("Abrir",()=>Prepare("Abre "+app.Name),"Ghost"),Btn("Quitar",()=>{Profile.Apps.Remove(app);Refresh(true);},"Ghost")));
        Heading("Notas Markdown","Prueba «Crea nota Ideas: preparar un guion», «Agrega a la nota Ideas: revisar el audio», «Mis notas» o «Lee la nota Ideas». Cada escritura pide revisión.");
        Row("Cuaderno local",Profile.Notebook.Length==0?"Sin carpeta":Profile.Notebook,Buttons(
            Btn("Elegir carpeta",()=>{
                var picker=new OpenFolderDialog { Title="Carpeta de notas Markdown" };
                if(picker.ShowDialog(this)!=true)return;
                try{Agent.NotePath(picker.FolderName,"Prueba");}catch(InvalidOperationException ex){Notice(ex.Message,true);return;}
                Profile.Notebook=picker.FolderName;Refresh();
            },"Ghost"),
            Btn("Desconectar",()=>{Profile.Notebook="";Refresh(true);},"Ghost")));
        Heading("Carpetas permitidas","Las búsquedas leen los nombres y el contenido de archivos de texto solo en estas carpetas.");
        Row("Biblioteca local",$"{Profile.Folders.Count} carpetas autorizadas",Btn("Elegir carpeta",()=>{
            var picker=new OpenFolderDialog();
            if(picker.ShowDialog(this)!=true)return;
            if(!Profile.Folders.Contains(picker.FolderName,StringComparer.OrdinalIgnoreCase))Profile.Folders.Add(picker.FolderName);
            Refresh();
        },"Ghost"));
        foreach(var folder in Profile.Folders.ToArray())
            Row(Path.GetFileName(folder),folder,Btn("Quitar",()=>{Profile.Folders.Remove(folder);Refresh(true);},"Ghost"));
        if(Profile.Folders.Count>0)
        {
            var files=new StackPanel();
            var query=FieldBox("","Buscar archivos");
            Form("Buscar por nombre o contenido",query,"Buscar",async term=>{
                if(term.Length==0)return;
                files.Children.Clear();
                var roots=Profile.Folders.ToArray();
                try
                {
                    var results=await Task.Run(()=>Library.Search(roots,term,true,CancellationToken.None));
                    if(query.Text.Trim()!=term || !roots.SequenceEqual(Profile.Folders))return;
                    foreach(var file in results)
                        Row(file.Name,file.DirectoryName??"",Btn(Library.Supported(file.FullName)?"Adjuntar":"Copiar ruta",async ()=>{
                            if(Library.Supported(file.FullName))await LoadAttachment(file.FullName);
                            else {Clipboard.SetText(file.FullName);Notice("Ruta copiada.");}
                        },"Ghost"),files);
                    if(results.Count==0)files.Children.Add(Label("No hubo coincidencias.",14,"Muted"));
                }catch(Exception ex){Notice(ex.Message,true);}
            });
            Page.Children.Add(files);
        }

        Heading("Extensiones MCP","Conecta un servidor local mediante HTTP. Cada ejecución requiere revisar los argumentos.");
        Form("Nombre sin espacios | http://127.0.0.1:puerto/mcp",FieldBox("","Servidor MCP local"),"Añadir",v=>{
            var parts=v.Split('|',2,StringSplitOptions.TrimEntries);
            if(parts.Length!=2||!Regex.IsMatch(parts[0],@"^[\w-]{1,32}$")){Notice("Indica el nombre y la dirección separados por |.",true);return;}
            var server=new ToolServer(parts[0],parts[1]);
            try{using var test=new ToolSession(server);}
            catch(Exception ex){ Notice(ex.Message,true);return; }
            ProviderReadiness.RemoveServer(Profile,server.Name);
            Profile.Servers.RemoveAll(x=>TextUtil.Key(x.Name)==TextUtil.Key(server.Name));
            Profile.Servers.Add(server);Refresh();
        });
        foreach(var server in Profile.Servers.ToArray())
        {
            var tools=new StackPanel();
            Row(server.Name,server.Url,Buttons(Btn("Herramientas",async ()=>{
                tools.Children.Clear();
                try
                {
                    using var connection=new ToolSession(server);
                    var found=await connection.ListAsync(CancellationToken.None);
                    foreach(var tool in found)
                    {
                        var use=Btn("Usar",()=>Prepare($"conector {server.Name} {tool.Name} "+tool.Template()),"Ghost");
                        use.ToolTip=tool.Schema.Limit(1100);
                        Row(tool.Name,tool.Description,use,tools);
                    }
                    if(found.Count==0)Notice("El servidor no ofreció herramientas.");
                }catch(Exception ex){Notice(ex.Message.Limit(160),true);}
            },"Ghost"),Btn("Quitar",()=>{ProviderReadiness.RemoveServer(Profile,server.Name);Profile.Servers.Remove(server);Refresh(true);},"Ghost")));
            Page.Children.Add(tools);
        }
    }

    private void SettingsPage()
    {
        Heading("Preferencias","Personaliza la voz, los atajos y la apariencia de Órbita en este equipo.");
        Row("ChatGPT","Plan, sesiones y límites.",Btn("Gestionar cuenta",()=>ShowPage("ChatGPT")));
        Row("Conversar en vivo","Idioma, voz, velocidad e inicio automático.",Btn("Configurar voz",ConfigureLive,"Ghost"));
        Heading("Atajos globales","También puedes iniciar y detener la voz desde la bandeja.");
        var keys=new StackPanel();
        var fields=new Dictionary<string,TextBox>();
        foreach(var pair in Options.Keys)
        {
            var line=new DockPanel();
            var field=FieldBox(pair.Value,pair.Key);
            field.Width=193;
            DockPanel.SetDock(field,Dock.Right);
            line.Children.Add(field);
            line.Children.Add(Label(pair.Key));
            keys.Children.Add(line);
            fields[pair.Key]=field;
        }
        keys.Children.Add(Buttons(Btn("Guardar atajos",()=>{
            var next=fields.ToDictionary(x=>x.Key,x=>x.Value.Text.Trim());
            try
            {
                if(next.Values.Select(Keys.ForShortcut).Distinct().Count()!=next.Count)
                    throw new InvalidOperationException("Elige atajos diferentes para cada acción.");
                Options.Keys=next;
                Persist();
                Notice("Atajos actualizados.");
                RegisterKeys();
            }catch(InvalidOperationException ex){Notice(ex.Message,true);}
        },"Primary"),Btn("Restablecer",()=>{Options.Keys=new Preferences().Keys; RegisterKeys(); Refresh();},"Ghost")));
        Card(keys);
        Heading("Apariencia");
        Switch("Tema claro","",Options.Light,b=>{
            Options.Light=b;
            ApplyColors();
            BuildNav();
            BuildModes();
            SetMode(mode);
            Refresh();
        });
        Switch("Reducir movimiento","Desactiva las transiciones de la app, los agentes y la isla.",Options.ReducedMotion,b=>{
            Options.ReducedMotion=Motion.Reduced=b;
            AnimateGlass();
            if(pill!=null)pill.ReducedMotion=b;
            RefreshPointers();
        });
        Switch("Isla flotante","Aparece al trabajar en otra aplicación. El modo compacto se mantiene hasta que vuelvas al panel.",Options.AlwaysPill,b=>{ Options.AlwaysPill=b; if(!b&&!compactMode&&!Talking)pill?.Hide(); });
        Switch("Cápsula arriba","También puedes moverla desde su símbolo.",Options.TopPill,b=>{Options.TopPill=b;pill?.Position(b,true);});
        Heading("Datos y ejecución");
        Switch("Guardar historial","Conserva hasta 500 resultados. El audio y las capturas se procesan en memoria.",Options.SaveHistory,b=>Options.SaveHistory=b);
        Row("Perfil de Windows",vault.Folder,Btn("Copiar ruta",()=>{Clipboard.SetText(vault.Folder);Notice("Ruta copiada.");},"Ghost"));
        if(!testing)
        {
            Switch("Iniciar con Windows","Se abre en la bandeja sin activar el micrófono.",LoginStartup.Read()==true,b=>{
                if(!LoginStartup.Set(b)){Notice("Windows no permitió cambiar el inicio automático.",true);Refresh();}
            });
        }
        Switch("Empezar en modo compacto","Solo al abrir Órbita manualmente.",Options.Personal.StartCompact,b=>Options.Personal.StartCompact=b);
        Heading("Ayuda");
        Row("Personalizar Órbita","Perfil, sugerencias, respuestas, cuentas y Windows.",Btn("Personalizar Órbita",Customize,"Ghost"));
        Row("Primeros pasos","Recorre el panel sin cambiar tu perfil.",Btn("Ver tutorial",ReplayTutorial,"Ghost"));
        if(quietSession)Row("Atajos y avisos en pausa","Para evitar conflictos, sal primero de la versión anterior si sigue abierta.",Btn("Activar aquí",()=>{quietSession=false;RegisterKeys();Refresh();},"Ghost"));
        Row("Órbita · 1.3","Al cerrar el panel, el asistente queda en la bandeja.",Btn("Salir de Órbita",Quit,"Ghost"));
    }
}
