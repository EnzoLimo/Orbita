using System.Net.Http;
using System.Net;
using System.Net.Http.Json;

namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class TestServer:HttpMessageHandler
    {
        internal Operation? Published;
        internal readonly List<(string Name,string Json)> Calls=[];
        internal readonly List<string> Methods=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root=doc.RootElement;
            var method=root.GetProperty("method").GetString()!;
            Methods.Add(method);
            if(method!="initialize"&&request.Headers.GetValues("Mcp-Session-Id").Single()!="local-test")throw new InvalidOperationException();
            if(method=="notifications/initialized")return new(HttpStatusCode.Accepted);
            var id=root.GetProperty("id").GetInt32();
            var args=root.GetProperty("params");
            HttpResponseMessage Respond(object result)=>new(HttpStatusCode.OK){Content=JsonContent.Create(new {jsonrpc="2.0",id,result})};
            if(method=="initialize")
            {
                var response=Respond(new{protocolVersion="2025-11-25",capabilities=new{tools=new{}}});
                response.Headers.Add("Mcp-Session-Id","local-test");
                return response;
            }
            if(method=="tools/list")
            {
                if(Published is {} op)
                    return Respond(new{tools=new[]{new{name=op.Id,description="Prueba",inputSchema=new{
                        type="object",properties=op.Fields.ToDictionary(k=>k,_=>new{}),additionalProperties=false}}}});
                if(args.TryGetProperty("cursor",out _))
                    return Respond(new {tools=new[]{new{name="segunda",inputSchema=new {type="object"}}}});
                return Respond(new {tools=new[]{new{name="suma",description="Calcula una suma",inputSchema=new{
                    type="object",required=new[]{"n"},properties=new {n=new{type="integer"}},additionalProperties=false}}},nextCursor="dos"});
            }
            if(method!="tools/call")throw new InvalidOperationException();
            if(Published!=null)
            {
                string name=args.GetProperty("name").GetString()!;
                Calls.Add((name,args.GetProperty("arguments").GetRawText()));
                return Respond(new{content=new[]{new{type="text",text="Recibido "+name}}});
            }
            var value=args.GetProperty("arguments").GetProperty("n").GetInt32()+2;
            var json=JsonSerializer.Serialize(new {jsonrpc="2.0",id,result=new{content=new[]{new{type="text",text=value.ToString()}}}});
            return new(HttpStatusCode.OK){Content=new StringContent("event: message\ndata: "+json+"\n\n",Encoding.UTF8,"text/event-stream")};
        }
    }

    private static async Task ConnectorTests()
    {
        using var server=new TestServer();
        using var pipeline=new ToolSession(new("prueba","http://127.0.0.1:8808/mcp"),server);
        var tools=await pipeline.ListAsync(CancellationToken.None);
        Check("MCP simulado · sesión y paginación",tools.Count==2 && server.Methods.SequenceEqual(new[]{"initialize","notifications/initialized","tools/list","tools/list"}));
        Check("MCP simulado · plantilla",tools[0].Template()=="{\"n\":0}");
        bool Rejected(string text)
        {
            using var input=JsonDocument.Parse(text);
            try {tools[0].Validate(input.RootElement);return false;}catch(InvalidOperationException){return true;}
        }
        Check("MCP simulado · parámetros",Rejected("{}")&&Rejected("{\"n\":\"hola\"}")&&Rejected("{\"n\":1,\"extra\":true}")&&Rejected("{\"n\":1,\"n\":2}"));
        using var arg=JsonDocument.Parse("{\"n\":6}");
        tools[0].Validate(arg.RootElement);
        var result=await pipeline.CallAsync("suma",arg.RootElement,CancellationToken.None);
        Check("MCP simulado · resultado por eventos",result=="8" && server.Methods.Count==5);
        using var stopped=new CancellationTokenSource();
        stopped.Cancel();
        bool canceled=false;
        try{await pipeline.CallAsync("suma",arg.RootElement,stopped.Token);}catch(OperationCanceledException){canceled=true;}
        Check("MCP simulado · cancelación sin llamada",canceled && server.Methods.Count==5);
        using var tooLarge=new MemoryStream(new byte[3000001]);
        using var bounded=new ToolSession.LimitedInput(tooLarge);
        Check("MCP · tamaño acotado en flujo sin longitud ni saltos de línea",await Fails<InvalidDataException>(()=>bounded.CopyToAsync(Stream.Null)));
        await CatalogConnectors();
    }

    private static async Task CatalogConnectors()
    {
        using var brain=new Brain();
        var view=new Simulation();
        var desktop=new PracticeDesktop();
        var settings=new ToolServer("local","http://127.0.0.1:8808/mcp");
        var profile=new Profile{Servers=[settings]};
        var agent=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()),desktop);
        var dispatched=new HashSet<string>();
        foreach(var op in Operation.All.Values.Where(o=>o.Local))
        {
            using var server=new TestServer{Published=op};
            agent.SessionFactory=s=>new ToolSession(s,server);
            string payload=op.Id=="manus_send"?JsonSerializer.Serialize(new{prompt="Preparar",task_id="hilo",connectors=new[]{"archivos"}}):
                samples.TryGetValue(op.Id,out var example)?example:op.Template();
            string json=Args.Parse(op,payload).Json;
            Task<string> Send(string route="mcp ")=>agent.Run(route+op.Id+" "+json,Mode.Agent,null,null,"",default);
            using var inspect=new ToolSession(settings,server);
            var tool=(await inspect.ListAsync(default)).Single();
            bool guard=await Fails<InvalidOperationException>(()=>Send("conector local "));
            await ProviderReadiness.Bind(profile,view,op,settings,tool,default);
            view.Accept=false;
            guard&=await Fails<OperationCanceledException>(()=>Send())&&server.Calls.Count==0;
            view.Accept=true;
            string answer=await Send();
            var call=server.Calls.Single();
            bool success=answer=="Recibido "+op.Id&&agent.PrivateResult&&call.Name==op.Id&&
                System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(json),System.Text.Json.Nodes.JsonNode.Parse(call.Json));
            await ProviderReadiness.Revoke(profile,view,op.Id,default);
            guard&=await Fails<InvalidOperationException>(()=>Send())&&await Fails<InvalidOperationException>(()=>Send("conector local "))&&server.Calls.Count==1;
            if(guard&&success)
            {
                dispatched.Add(op.Id);delivered.Add(op.Id);
                if(op.Id=="manus_send")Exercised(op.Id,new{connectors=new[]{"archivos"}});
            }
            else if(evidence.ContainsKey(op.Id))evidence[op.Id][2]="FALLO";
        }
        using(var privateServer=new TestServer())
        {
            agent.SessionFactory=s=>new ToolSession(s,privateServer);
            foreach(string secret in new[]{"api_key","apiKey","refresh-token","client_secret","Authorization","reopen_token"})
            {
                var nested=JsonSerializer.Serialize(new{params2=new[]{new Dictionary<string,string>{{secret,"ejemplo"}}}});
                var rejected=await Fails<InvalidOperationException>(()=>agent.Run("conector local suma "+nested,Mode.Agent,null,null,"",default));
                Check("MCP · credencial anidada bloqueada antes de contactar · "+secret,rejected&&privateServer.Methods.Count==0);
            }
        }
        Check($"MCP simulado · {dispatched.Count} rutas locales con parámetros, rechazo previo y revocación",dispatched.Count==128&&desktop.Events.Count==0);
        if(evidence.Count==128)Check("MCP · revisión, entrega y revocación en 128 adaptadores de prueba",delivered.SetEquals(Operation.All.Keys));
    }
}
