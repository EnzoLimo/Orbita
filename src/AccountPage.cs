namespace Orbita;

internal partial class MainWindow
{
    private JsonElement? connection;
    private CancellationTokenSource? loginWork;
    private string accountNote="";
    private void WebChat(string url="https://chatgpt.com/")
    {
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception e){Notice(e.Message,true);}
    }
    internal bool ChatReady=>ChatAccount.Approved!=""&&gptModels.Count>0;
    internal bool ChatSignedIn=>connection?.GetProperty("connected").GetBoolean()==true;
    internal bool Connecting=>loginWork!=null;
    internal void CancelLogin()=>loginWork?.Cancel();
    internal async Task<string> SignIn()
    {
        if(!File.Exists(ChatAccount.Node))return "Falta Node.js. Completa la instalación y vuelve a intentarlo.";
        await AccountOp(ChatSignedIn?"status":"login",fromSetup:true);
        if(ChatSignedIn&&gptModels.Count>0)return "";
        return accountNote=="Se canceló la conexión."?accountNote:
            "No se pudo verificar el plan. Comprueba tu cuenta y reintenta.";
    }
    internal void ApproveChat()
    {
        if(!ChatSignedIn||Connecting||gptModels.Count==0)return;
        ChatAccount.Approved=connection!.Value.GetProperty("id").GetString()??"";
        AccountLabel();
    }
    internal bool CanApprove=>ChatSignedIn&&gptModels.Count>0&&!Connecting;
    private async Task<bool> CheckChatBeforeSend(string query)
    {
        if(InstantReply(query,mode,attachment)!=null||!UseModels(query,mode,attachment))return true;
        var ids=Options.Models.Take(Options.TeamMode==2?1:Options.Models.Count)
            .Select(s=>s.Id=="auto"?Options.Routes.GetValueOrDefault(s.Role=="General"?Routing.Detect(query):s.Role,"auto"):s.Id).ToArray();
        bool automatic=ids.Contains("auto")&&!ActiveModels(attachment?.Picture!=null).Any(id=>id.StartsWith("Anthropic:"));
        var selected=ids.Where(id=>id.StartsWith("GPT:")).ToArray();
        if(selected.Length==0&&(!automatic||!ChatSignedIn&&HasModel))return true;
        if(Connecting){Notice("Comprobando ChatGPT. Espera un momento y vuelve a enviar.");return false;}
        if(!CanApprove)
        {
            ShowPage("ChatGPT");
            Notice(ChatSignedIn?"Pulsa Actualizar para volver a cargar los modelos.":"Inicia sesión en ChatGPT y vuelve al asistente. Tu mensaje sigue en el cuadro de escritura.",true);
            return false;
        }
        if(selected.FirstOrDefault(id=>!gptModels.Contains(id[4..])) is {} missing)
        {
            Notice(Pretty(missing)+" no está disponible en esta cuenta. Elige otro modelo en el selector inferior.",true);
            return false;
        }
        if(ChatReady)return true;
        var account=connection!.Value.GetProperty("id").GetString();
        try
        {
            await Review(new("Activar ChatGPT para esta sesión","Solo cuota incluida",
                "Comprueba en ChatGPT que los créditos adicionales estén desactivados. Órbita no puede verificarlo. Al confirmar, se activará ChatGPT y se enviará tu mensaje.",
                Accept:"Confirmo y envío"),CancellationToken.None);
        }
        catch(OperationCanceledException){return false;}
        if(!CanApprove||connection!.Value.GetProperty("id").GetString()!=account)return false;
        ApproveChat();
        return ChatReady;
    }
    private async Task AccountOp(string op,string id="",bool startup=false,bool fromSetup=false)
    {
        if(loginWork!=null||work!=null||runningQueue||phase!=Phase.Idle){Notice("Espera a que termine la operación actual.");return;}
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        loginWork=limit;
        if(!startup&&liveVoice!=null&&!LiveSettings.WakeEnabled)StopLive();
        ChatAccount.Approved="";
        voiceModel=null;
        gptModels.Clear();
        DrawModels();
        if(!startup)
        {
            previous=""; agent.ClearResult(true);
            Answer.Text=LastQuestion.Text="";
            if(!fromSetup&&op is ("logout" or "select" or "add"))ComposerText.Text="";
            draft=null;
        }
        accountNote="";
        connection=null;
        if(!startup&&!fromSetup)ShowPage("ChatGPT");
        try
        {
            if(!File.Exists(ChatAccount.Node))return;
            var state=await ChatAccount.Call(new{op,id},limit.Token);
            limit.Token.ThrowIfCancellationRequested();
            connection=state;
            if(connection.Value.GetProperty("connected").GetBoolean())
            {
                var selected=connection.Value.GetProperty("id").GetString();
                var catalog=await ChatAccount.Call(new{op="models",id=selected},limit.Token);
                limit.Token.ThrowIfCancellationRequested();
                gptModels.AddRange(catalog.GetProperty("models").EnumerateArray().Select(x=>x.GetString()!).Distinct());
                voiceModel=DefaultVoiceModel();
            }
            if(op=="logout")accountNote="Se cerró la sesión en Órbita. La sesión del navegador es independiente.";
        }
        catch(OperationCanceledException){accountNote="Se canceló la conexión.";}
        catch(Exception e){accountNote=e.Message;}
        finally
        {
            loginWork=null;
            DrawModels();
            if(section=="Modelos")ShowPage(section);
            if(!quitting){AccountLabel();if(section=="ChatGPT")ShowPage("ChatGPT");}
        }
    }
    private void AccountLabel()
    {
        if(!testing&&pill!=null)VoiceControls();
        var enabled=sessions.Where(s=>s.Value.Models.Length>0&&(s.Key!="Claude"||claudeApproved)).Select(s=>s.Key).ToList();
        if(ChatAccount.Approved!="")enabled.Add("ChatGPT");
        if(WebLinked)enabled.Add("Gemini web");
        enabled.AddRange(apis.Where(x=>x.Enabled).Select(x=>x.Display+" API"));
        LocalLabel.Text=enabled.Count switch{0 when CanApprove=>"ChatGPT · Por confirmar",0=>"Sin modelos activos",1=>enabled[0].Limit(22),_=>enabled.Count+" conexiones activas"};
    }
    private void AccountPage()
    {
        Heading("ChatGPT","Usa tu suscripción sin clave API. Elige el espacio personal o Business en la autorización oficial. Team ahora se llama Business.");
        if(!File.Exists(ChatAccount.Node))
        {
            Row("Instala Node.js para ChatGPT","Usa el instalador de Windows y vuelve a abrir Órbita. Claude y Gemini funcionan de forma independiente.",Btn("Descargar Node.js",()=>WebChat("https://nodejs.org/es/download")));
            return;
        }
        if(loginWork!=null)
        {
            Row("Conectando con ChatGPT","Si aparece el navegador, termina allí la autorización.",Btn("Cancelar",()=>loginWork?.Cancel(),"Ghost"));
            return;
        }
        if(accountNote!="")Heading("Estado de la cuenta",accountNote);
        var state=connection;
        bool active=state?.GetProperty("connected").GetBoolean()==true;
        string current=state?.GetProperty("id").GetString()??"";
        if(state.HasValue)
        {
            int n=0;
            foreach(var p in state.Value.GetProperty("profiles").EnumerateArray())
            {
                string id=p.GetProperty("id").GetString()!;
                bool selected=id==current;
                bool signed=p.GetProperty("status").GetString()=="connected";
                string label=p.GetProperty("label").GetString()??"ChatGPT";
                Row((++n)+". "+label,selected?(active?"Plan conectado":"Seleccionada · sin permiso de uso"):signed?"Disponible":"Sesión cerrada",
                    selected&&signed?Btn("Cerrar sesión",async()=>await AccountOp("logout"),"Ghost"):
                    Btn(signed?"Usar cuenta":"Iniciar sesión",async()=>await AccountOp(signed?"select":"login",id),"Ghost"));
            }
        }
        Row("Cuenta o espacio de trabajo","Si tu organización bloquea aplicaciones OSS, usa tu cuenta personal o consulta al administrador.",
            Buttons(Btn(current==""?"Iniciar sesión con ChatGPT":"Añadir cuenta",async()=>await AccountOp(current==""?"login":"add")),
            Btn("Actualizar",async()=>await AccountOp("status"),"Ghost")));
        Heading("Solo cuota incluida","Comprueba los límites de cinco horas y semanales en ChatGPT. Si tienes Plus, desactiva créditos adicionales para apps. En Business necesitas cuota incluida y el administrador debe desactivar tu permiso de usar créditos. Órbita no puede verificar estos permisos.");
        Row("Límites del plan","Sin compras, claves API ni reintentos automáticos.",Btn("Revisar uso",()=>WebChat("https://chatgpt.com/settings/usage"),"Ghost"));
        Row("Business · Administrador global","Acceso externo → Todo el software de código abierto (OSS) → Usar el plan de ChatGPT.",
            Btn("Consola de administración",()=>WebChat("https://admin.openai.com/"),"Ghost"));
        if(active)
        {
            Switch("Confirmo que los créditos están desactivados","Activa ChatGPT para esta sesión. Las consultas se envían con contexto y preferencias. El historial local pertenece a este usuario de Windows.",ChatAccount.Approved==current,b=>{
                if(!b&&!LiveSettings.WakeEnabled)StopLive();
                if(b)ApproveChat();
                else {ChatAccount.Approved="";AccountLabel();}
            });
            Row("Asistente","Las órdenes directas de Windows no requieren consultas al modelo.",Btn("Ir al asistente",()=>ShowPage("Asistente")));
        }
        Heading("Conversación en vivo","Habla para interrumpir. Los agentes seguirán trabajando. Usa auriculares para evitar eco.");
        Row("Voces y micrófono","Voz local sin cuota de audio. ChatGPT usa texto y los límites de tu plan.",Btn("Configurar voz",ConfigureLive,"Ghost"));
        Row("Voz de ChatGPT","Disponible en tu sesión web.",Btn("Abrir ChatGPT",()=>WebChat(),"Ghost"));
    }
}
