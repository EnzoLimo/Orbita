using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class RepositoryMock:HttpMessageHandler
    {
        public int Count;
        public string LastUrl="";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.RequestUri?.Host!="api.github.com"||request.Method!=HttpMethod.Get||request.Headers.Authorization!=null)
                throw new InvalidOperationException("Solicitud no esperada en GitHub.");
            Count++;
            LastUrl=request.RequestUri.ToString();
            bool prs=request.RequestUri.AbsolutePath.EndsWith("/pulls");
            object pull=new{number=8,title="Propuesta",html_url="https://github.com/prueba/repo/pull/8",pull_request=new{}};
            object issue=new{number=4,title="Pendiente",html_url="https://github.com/prueba/repo/issues/4"};
            var response=new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(prs?new[]{pull}:new[]{issue,pull})};
            return Task.FromResult(response);
        }
    }
    private static async Task TestCompanion()
    {
        using var brain=new Brain();
        using var handler=new RepositoryMock();
        var profile=new Profile{Desk=ExampleDesk()};
        var demo=new PracticeDesktop();demo.Active=demo.Editor;
        var view=new Simulation();
        var agent=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()),demo){TestRepository=handler};
        Task<string> Run(string id,object payload,Resource? material=null)=>agent.Run("local "+id+" "+JsonSerializer.Serialize(payload),Mode.Agent,demo.Active,material,"",CancellationToken.None);
        foreach(var op in Operation.All.Values.Where(o=>Agent.IsViewer(o.Id)))
        {
            view.Captures=0;
            var message=await Run(op.Id,new{});
            Check("Visor simulado · "+op.Id,view.Captures==2&&message.Contains("2 imágenes"));
        }
        var issues=await Run("claude_issues",new{folder="prueba/repo"});
        Check("GitHub simulado · claude_issues",issues.Contains("Pendiente")&&!issues.Contains("Propuesta"));
        var reviews=await Run("claude_prs",new{folder="prueba/repo"});
        Check("GitHub simulado · claude_prs",reviews.Contains("Propuesta")&&handler.Count==2);
        await Run("cue_open",new{url="https://example.org/doc"});
        Check("Ventana simulada · cue_open",demo.Events.Last()=="url https://example.org/doc");
        await Run("grokbot_card_upload",new{bot="general"},new("Datos","<script>texto</script>",TestImage()));
        Check("Local · grokbot_card_upload",profile.Desk.LastImages.ContainsKey("hilo")&&profile.Desk.Threads.Single().Entries.Last().Files[0]=="Datos");
        await Run("manus_publish",new{task_id="hilo"});
        Check("Exportación local · manus_publish",view.SavedFormat=="html"&&Encoding.UTF8.GetString(view.Saved!).Contains("&lt;script&gt;")&&!Encoding.UTF8.GetString(view.Saved!).Contains("<script>"));
        await Run("manus_share",new{task_id="hilo"});
        Check("Exportación local · manus_share",view.SavedFormat=="txt"&&Encoding.UTF8.GetString(view.Saved!).Contains("Resultado A"));
        bool blocked=false;
        try{await Run("claude_issues",new{folder="../otro"});}catch(InvalidOperationException){blocked=true;}
        Check("GitHub · rechazar rutas",blocked&&handler.Count==2);
        profile.Options.Vision=false;
        blocked=false;
        try{await Run("cue_screen",new{});}catch(InvalidOperationException){blocked=true;}
        Check("Visor · permiso revocado",blocked&&view.Captures==2);
    }
}
