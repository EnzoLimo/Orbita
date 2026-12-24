using System.Windows;
using System.Windows.Controls;
namespace Orbita;
internal partial class MainWindow
{
    internal void TestSelectors(string dir,Action<string,bool> check)
    {
        if(!testing)throw new InvalidOperationException();
        void Render(string file){
            OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)Content,970,710),Path.Combine(dir,file+".png"));
        }
        gptModels.AddRange(["gpt-6.3-astra","gpt-6.1-terra"]);
        sessions["Claude"]=("demo",["sonnet","opus","haiku"]);
        apis.Add(new(){Service="OpenRouter",Enabled=true,Catalog=["org/model:free"]});
        Options.Models=[new()];
        Options.ChainModels=false;
        Options.RecentModels.Clear();
        ShowPage("Asistente");DrawModels();Render("Selector");
        Options.FavoriteModels=["GPT:gpt-6.3-astra"];
        var menu=BuildPicker(0,()=>{});
        OrbitGlyph.Export(OrbitGlyph.Render(menu,366,454),Path.Combine(dir,"Menu.png"));
        ChooseModel(-1,"GPT:gpt-6.1-terra");
        ChooseModel(-1,"Anthropic:opus");
        check("Botón + añade dos modelos",Options.Models.Count==3);
        ChainClick(this,new RoutedEventArgs());
        ChooseModel(0,"GPT:gpt-6.3-astra");
        check("Manual y por etapas",Options.ChainModels&&Options.Models[0].Id=="GPT:gpt-6.3-astra");
        Render("Etapas");
        DropModel(1);
        check("Quitar modelo",Options.Models.Count==2);
        ShowPage("Modelos");Render("Conectados");
        sessions.Clear();apis.Clear();
        AddApi("OpenRouter",Path.Combine(dir,"API.png"));
        ShowPage("Modelos");Render("Modelos");
    }
}
internal static partial class Diagnostics
{
    private sealed class FakeApi(string service):System.Net.Http.HttpMessageHandler
    {
        internal bool Good=true;
        internal bool Forwarded;
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage req,CancellationToken ct)
        {
            bool gem=service=="Gemini",claude=service=="Claude",get=req.Content==null;
            string body=get?"":await req.Content!.ReadAsStringAsync(ct);
            string url=req.RequestUri!.AbsoluteUri;
            Good&=!(url+body).Contains("clave-prueba")&&
                (gem||claude?req.Headers.GetValues(gem?"x-goog-api-key":"x-api-key").Single()=="clave-prueba":req.Headers.Authorization?.ToString()=="Bearer clave-prueba");
            string reply;
            if(get)
            {
                Good&=url.Contains("/models");
                reply=gem?"""{"models":[{"name":"models/gemini-test","supportedGenerationMethods":["generateContent"]}]}""":"""{"data":[{"id":"org/model:free"}]}""";
            }
            else
            {
                Good&=url.EndsWith(gem?"models/gemini-test:generateContent":claude?"messages":"chat/completions");
                Forwarded=body.Contains("borrador");
                if(!gem)Good&=body.Contains("org/model:free");
                reply=gem?"""{"candidates":[{"content":{"parts":[{"text":"listo"}]}}]}""":
                    claude?"""{"content":[{"type":"text","text":"listo"}]}""":"""{"choices":[{"message":{"content":"listo"}}]}""";
            }
            return new(System.Net.HttpStatusCode.OK){Content=new System.Net.Http.StringContent(reply)};
        }
    }
    private static async Task CheckClients()
    {
        var googleUrl=GoogleAccess.LoginUri("test","estado","http://127.0.0.1:4444/","verificador",true);
        Check("Google · selección de cuenta y PKCE",googleUrl.Contains("select_account")&&googleUrl.Contains("S256")&&googleUrl.Contains("generative-language")&&!googleUrl.Contains("drive.file"));
        Check("Google · rechazo de estado incorrecto",GoogleAccess.AcceptCallback("GET /?state=otro&code=test HTTP/1.1","estado")==null);
        string runtime=Path.Combine(AppContext.BaseDirectory,"runtime");
        if(Directory.Exists(runtime))
            Check("Clientes de Windows",ChatAccount.Node==Path.Combine(runtime,"node.exe")&&new PersonalAgent().Executable()==Path.Combine(runtime,"claude.exe"));
        const string status="""{"loggedIn":true,"authMethod":"claude.ai","apiProvider":"firstParty","subscriptionType":"pro","email":"demo@example.test"}""";
        bool signed=false;
        var client=new PersonalAgent{Simulate=(args,input,interactive)=>{
            if(args.Contains("status"))return signed?(0,status):(1,"");
            if(args.Contains("login")){signed=interactive&&args.Contains("--claudeai");return(0,"");}
            if(args.Contains("logout")){signed=false;return(0,"");}
            return(0,"""{"type":"result","is_error":false,"result":"borrador"}""");
        }};
        var first=await client.Connect(default);
        Check("Acceso oficial simulado de Claude",first.Models.Contains("sonnet"));
        foreach(string service in ProviderAccess.Hosts.Keys)
        {
            var handler=new FakeApi(service);
            using var http=new System.Net.Http.HttpClient(handler);
            var api=new ProviderAccess{Service=service,Key="clave-prueba",Endpoint="https://api.example.test/v1/chat/completions",Mock=http};
            await api.Discover(default);
            try{await api.Generate(api.Catalog.Single(),"prueba",null,default);Check("API inactiva",false);}
            catch(InvalidOperationException){Check("API inactiva "+service,true);}
            api.Enabled=true;
            var result=await Routing.Dispatch([new("sonnet"),new(api.Catalog.Single())],true,(s,p,ct)=>p==null?
                client.Ask(first.Id,s.Id,"consulta",ct):api.Generate(s.Id,p.Text,null,ct),default);
            Check("Claude a "+service+" · catálogo y respuesta",handler.Good&&handler.Forwarded&&result.Last().Contains("listo"));
            if(service=="Personalizada")Check("URL normalizada",api.Address().AbsoluteUri=="https://api.example.test/v1/");
        }
        foreach(var url in new[]{"http://example.test","https://localhost","https://usuario:secreto@example.test","https://example.test/?key=test"})
        {
            try{new ProviderAccess{Service="Personalizada",Endpoint=url}.Address();Check("URL insegura",false);}
            catch(InvalidOperationException){Check("Bloqueo de URL no válida",true);}
        }
        try{await client.Ask("otra cuenta","opus","",default);Check("Cambio de cuenta",false);}
        catch(InvalidOperationException){Check("Cambio de cuenta bloquea el envío",true);}
        await client.Logout(default);
        Check("Cierre de sesión de Claude",!signed);
    }
    private static async Task CheckRouting()
    {
        await CheckClients();
        await LocalVoiceProbe.CheckStream();
        Check("Voz · al interrumpir se descarta el audio anterior y se admite el siguiente turno",true);
        List<string> models=["auto","GPT:gpt-6.3-astra","GPT:gpt-6.1-terra","Anthropic:sonnet","API-demo:gemini-test"];
        string Pick(string query)=>Routing.Resolve(new(),query,models,new()).Id;
        Check("Automático · código, revisión, imagen y consulta",Pick("programa en Python")==models[3]&&Pick("Revisa mi código")==models[1]&&Pick("genera una imagen")!=models[4]&&Pick("Hola")==models[2]);
        ModelSlot[] plan=[new("primero"),new("segundo"),new("tercero")];
        int live=0;
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var parallel=await Routing.Dispatch(plan,false,async(s,p,t)=>{
            if(Interlocked.Increment(ref live)==3)gate.TrySetResult();
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(4),t);
            return new(s.Id+" listo");
        },default);
        Check("Tres respuestas simultáneas en orden",parallel.Length==3&&parallel.All(s=>s.Contains(" listo"))&&parallel[0].Contains("primero"));
        var chain=await Routing.Dispatch(plan,true,(s,p,t)=>Task.FromResult(new ModelAnswer((p?.Text??"")+s.Id)),default);
        Check("Etapas con contexto",chain.Last().Contains("primerosegundotercero"));
        var failed=await Routing.Dispatch(plan,true,(s,p,t)=>throw new InvalidOperationException("prueba"),default);
        Check("Fallo detiene las etapas",failed.Length==1&&failed[0].Contains("prueba"));
        try{await Routing.Dispatch(plan,false,(s,p,t)=>Task.FromResult(new ModelAnswer("no")),new CancellationToken(true));Check("Cancelación",false);}
        catch(OperationCanceledException){Check("Cancelación",true);}
    }
}
