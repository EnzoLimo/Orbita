using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Orbita;

internal partial class MainWindow
{
    private readonly List<ProviderAccess> apis=[];
    private GeminiWeb? gemini;
    internal bool WebLinked=>gemini?.Connected==true;
    internal bool ClaudeReady=>apis.Any(a=>a.Service=="Claude"&&a.Enabled&&a.Catalog.Count>0);
    internal bool HasModel=>ActiveModels(false).Any(id=>id!="auto");
    private bool WebVoice=>Options.Models.FirstOrDefault()?.Id==GeminiWeb.Id;
    private bool pairing;
    private async void PairGemini()=>await LinkGemini(false);
    internal async Task LinkGemini(bool fromSetup)
    {
        if(pairing||testing||quitting)return;
        if(WebLinked)
        {
            if(fromSetup)return;
            gemini!.Disconnect();gemini=null;
            providerNote="Gemini desvinculado. La sesión de Google sigue en tu navegador.";
        }
        else
        {
            pairing=true;
            providerNote="Comprobando el chat nuevo de Gemini…";
            if(!fromSetup)ShowPage("Modelos");
            var prefs=new Preferences{Excluded=Options.Excluded};
            try
            {
                var paired=await Task.Run(()=>GeminiWeb.Connect(prefs));
                if(quitting||(fromSetup&&firstRun==null)){paired.Disconnect();return;}
                gemini=paired;
                providerNote="Elige Gemini web en el selector del asistente. En primera posición también recibe tus preguntas de voz como texto.";
            }
            catch(InvalidOperationException e){providerNote=e.Message;}
            catch{providerNote="No pude verificar la pestaña. Deja visible un chat nuevo de Gemini en Chrome o Edge.";}
            finally{pairing=false;}
        }
        DrawModels();AccountLabel();
        if(section=="Modelos")ShowPage(section);
    }
    internal async Task CheckGemini()
    {
        var current=gemini;
        if(current==null||!current.Connected||pairing)return;
        if(!await Task.Run(current.TabAvailable)&&gemini==current)
        {
            current.Disconnect();
            AccountLabel();DrawModels();
            Notice("Se cerró o cambió la pestaña de Gemini. Vuelve a vincularla en Modelos.",true);
        }
    }
    private void ApiRows()
    {
        Row("Gemini web · "+(WebLinked?"Vinculado":"Experimental"),WebLinked?
            "Usa el modelo que elijas en la web. Mantén ese chat visible en su ventana y úsalo solo desde Órbita. Solo texto, con los límites de tu cuenta.":
            "Inicia sesión y elige Hydrogen u otro modelo en un chat nuevo de Chrome o Edge. Al vincularlo, Órbita podrá enviar texto y leer las respuestas por accesibilidad. Sin API.",
            Buttons(Btn("Abrir Gemini",()=>WebChat(GeminiWeb.Home),"Ghost"),
                Btn(pairing?"Comprobando…":WebLinked?"Desvincular":"Vincular",PairGemini,"Ghost")));
        Row("Otras API","OpenRouter, NVIDIA, OpenAI, Claude o cualquier servicio HTTPS compatible con Chat Completions.",
            Btn("+  Añadir API",()=>AddApi("OpenRouter"),"Ghost"));
        foreach(var api in apis)
        {
            Row(api.Display+" · API",api.Catalog.Count+" modelos · "+(api.Enabled?"Activa durante esta sesión":"En pausa")+
                (api.Google!=null?" · Google OAuth":""),
                Buttons(Btn(api.Enabled?"Pausar":"Activar",()=>{
                    if(work!=null||loginWork!=null)return;
                    api.Enabled=!api.Enabled;
                    providerNote=api.Enabled?"API activa. Las consultas a sus modelos pueden generar cargos.":"API en pausa.";
                    DrawModels();AccountLabel();ShowPage("Modelos");
                },"Ghost"),Btn(api.Google!=null?"Desconectar":"Quitar",()=>{
                    if(work!=null||loginWork!=null)return;
                    try{api.Forget();}
                    catch{Notice("No se pudo quitar la credencial guardada.",true);return;}
                    api.Enabled=false;
                    apis.Remove(api);
                    Options.RecentModels.RemoveAll(id=>id.StartsWith(api.Prefix));
                    Options.FavoriteModels.RemoveAll(id=>id.StartsWith(api.Prefix));
                    providerNote="Conexión eliminada de Órbita. Las asignaciones anteriores quedan inactivas.";
                    Persist();DrawModels();AccountLabel();ShowPage("Modelos");
                },"Ghost")));
        }
    }
    internal void AddApi(string service,string? preview=null,Window? setup=null)
    {
        if(loginWork!=null||work!=null||phase!=Phase.Idle||runningQueue){Notice("Espera a que termine la operación actual.");return;}
        var panel=new StackPanel{Margin=new Thickness(26)};
        var dialog=new Window{Title="Conectar proveedor",Owner=testing?null:setup??this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=525,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height-20,
            Background=Brush("Base"),Foreground=Brush("Ink"),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
            ResizeMode=ResizeMode.NoResize,Resources=Resources};
        void Add(FrameworkElement item,int bottom=8)
        {
            item.Margin=new Thickness(0,0,0,bottom);panel.Children.Add(item);
        }
        Add(Label("Conectar proveedor",22,"Ink",true));
        Add(Label("La API tiene su propia cuota y facturación. Solo se usará al elegir uno de sus modelos o asignarlo a una tarea.",13,"Muted"),15);
        var secret=new PasswordBox{Padding=new Thickness(10),Background=Brush("Base"),Foreground=Brush("Ink"),BorderBrush=Brush("Line"),MaxLength=4096};
        AutomationProperties.SetName(secret,"Clave API");
        var url=FieldBox("","URL base HTTPS");
        var models=FieldBox("","Identificadores de modelos");
        var alias=FieldBox("","Nombre opcional");
        var hint=Label("",12,"Muted");
        var note=Label("",13,"Error");
        var remember=new CheckBox{Content="Guardar cifrada para este usuario de Windows",Foreground=Brush("Ink")};
        CancellationTokenSource? pending=null;
        var keys=Btn("Obtener clave",()=>WebChat(service switch{
            "OpenRouter"=>"https://openrouter.ai/settings/keys",
            "NVIDIA"=>"https://build.nvidia.com/","OpenAI"=>"https://platform.openai.com/api-keys",
            "Claude"=>"https://console.anthropic.com/settings/keys",_=>""}),"Ghost");
        var names=ProviderAccess.Hosts.Keys.Where(n=>n!="Gemini").ToList();
        void Select(string selected)
        {
            service=selected;
            secret.Clear();models.Clear();alias.Clear();note.Text="";
            url.Text=ProviderAccess.Hosts[service];url.IsReadOnly=service!="Personalizada";
            keys.Visibility=service=="Personalizada"?Visibility.Collapsed:Visibility.Visible;
            hint.Text=
                "Escribe el ID exacto si el proveedor no publica su catálogo. Se admiten barras y sufijos de modelo.";
        }
        if(setup==null)
        {
            Add(Choice("Proveedor",names,names.IndexOf(service),i=>Select(names[i]),440),12);
            Add(Label("URL base",13,"Teal",true),3);Add(url);
        }
        else Add(Label("Claude API · Anthropic",15,"Teal",true));
        Add(Label("Clave API",13,"Teal",true),3);Add(secret,4);
        Add(Buttons(keys),6);
        if(setup==null)
        {
            Add(Label("Modelos · opcional, separados por comas",13,"Teal",true),3);Add(models,4);
            Add(Label("Deja el campo vacío para consultar el catálogo.",12,"Muted"));
            Add(Label("Nombre de esta conexión · opcional",13,"Teal",true),3);Add(alias);
        }
        Add(remember,10);Add(hint,4);Add(note,6);
        var submit=Btn("Conectar y activar",()=>_ = Connect(),"Primary");
        Add(submit,0);
        Select(service);
        if(setup!=null)hint.Text="Se verificará la clave consultando el catálogo. Al reiniciar, la API guardada quedará en pausa.";
        dialog.Closing+=(_,_)=>{pending?.Cancel();secret.Clear();};
        async Task Connect()
        {
            if(pending!=null||work!=null)return;
            var candidate=new ProviderAccess{Service=service,Endpoint=url.Text.Trim(),Name=alias.Text.Trim().Limit(35),
                Key=secret.Password.Trim(),Catalog=ProviderAccess.Manual(models.Text)};
            if((candidate.Key.Length==0||candidate.Key.Any(c=>c<33||c>126))){note.Text="Escribe una clave válida.";return;}
            if(!candidate.Catalog.All(candidate.Valid)){note.Text="Comprueba los identificadores de modelo.";return;}
            using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(1));
            pending=limit;
            panel.IsEnabled=false;
            try
            {
                candidate.Address();
                bool manual=candidate.Catalog.Count>0;
                note.Text="Consultando modelos…";
                if(!manual)await candidate.Discover(limit.Token);
                limit.Token.ThrowIfCancellationRequested();
                if(remember.IsChecked==true)candidate.Save();
                candidate.Enabled=true;
                apis.Add(candidate);
                providerNote=candidate.Display+(manual?" · IDs manuales sin verificar.":" · Catálogo cargado.")+" Elige un modelo en Asistente. Las llamadas pueden tener coste.";
                pending=null;dialog.DialogResult=true;
                AccountLabel();DrawModels();if(setup==null)ShowPage("Modelos");
            }
            catch(OperationCanceledException){note.Text="Conexión cancelada o caducada.";}
            catch(InvalidOperationException e){note.Text=setup==null?e.Message.Limit(154):"No se pudo validar Claude. Revisa la clave y el acceso al catálogo.";}
            catch(System.Security.Cryptography.CryptographicException){note.Text="Windows no pudo cifrar la clave. Desmarca Guardar para usarla solo esta vez.";}
            catch{note.Text=setup!=null?"Revisa la clave y el acceso a los modelos de Anthropic.":"No se pudo conectar. Revisa la URL y la clave o introduce un ID manual.";}
            finally{pending=null;panel.IsEnabled=true;}
        }
        if(testing){if(preview!=null)OrbitGlyph.Export(OrbitGlyph.Render(panel,516,690),preview);return;}
        Motion.Modal(dialog);
        dialog.ShowDialog();
    }
}
