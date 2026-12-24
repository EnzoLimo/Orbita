using System.Net;
using System.Net.Http;
using System.Net.Http.Json;

namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class ModelTransport:HttpMessageHandler
    {
        public readonly TaskCompletionSource<bool> Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Stall,Fail,Empty;
        internal int Posts,Aborted,Flight,Peak,Tokens;
        internal string Prompt="";
        internal Func<string,string>? Answer;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.Method!=HttpMethod.Post||request.RequestUri?.ToString()!="http://127.0.0.1:1/v1/chat/completions")
                throw new InvalidOperationException("Ruta de simulación no permitida.");
            int n=Interlocked.Increment(ref Flight);
            Peak=Math.Max(Peak,n);
            try
            {
                using var json=JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(token));
                Posts++;var data=json.RootElement;
                Tokens=data.GetProperty("max_tokens").GetInt32();
                Prompt=data.GetProperty("messages")[1].GetProperty("content").ToString();
                Started.TrySetResult(true);
                if(Stall)await Task.Delay(TimeSpan.FromSeconds(6),token);
                if(Fail)return new(HttpStatusCode.ServiceUnavailable);
                var text=Empty?"":Answer?.Invoke(Prompt)??"Respuesta "+Posts+" · "+Prompt.Limit(110);
                return new(HttpStatusCode.OK){Content=JsonContent.Create(new{choices=new[]{new{message=new{content=text}}}})};
            }
            catch(OperationCanceledException){Aborted++;throw;}
            finally{Interlocked.Decrement(ref Flight);}
        }
    }

    private static async Task ModelPressure()
    {
        var clock=Stopwatch.StartNew();
        using var transport=new ModelTransport{Stall=true};
        using var brain=new Brain(transport,TimeSpan.FromSeconds(3));
        using var stop=new CancellationTokenSource();
        var work=brain.AskAsync("instrucción",new string('h',96000),stop.Token,tokens:900,cores:100);
        await transport.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var backlog=Enumerable.Range(0,64).Select(i=>Fails<InvalidOperationException>(()=>brain.AskAsync("prueba","texto "+i,default))).ToArray();
        var refused=await Task.WhenAll(backlog);
        var at=Stopwatch.GetTimestamp();stop.Cancel();
        bool halted=await Fails<OperationCanceledException>(()=>work);
        Check($"Modelo simulado · solicitud de 96000 caracteres, 64 competidoras rechazadas, cancelación en {Stopwatch.GetElapsedTime(at).TotalMilliseconds:F2} ms",
            halted&&transport.Aborted==1&&transport.Posts==1&&transport.Prompt.Length==96000&&transport.Tokens==900&&refused.All(x=>x)&&
            Engines.Budget(100)<=4&&Engines.Budget(-5)==1&&!brain.Loaded);
        transport.Stall=false;
        transport.Fail=true;
        bool failure=await Fails<InvalidOperationException>(()=>brain.AskAsync("","fallo",default))&&transport.Posts==2;
        transport.Fail=false;transport.Empty=true;
        bool empty=await Fails<InvalidOperationException>(()=>brain.AskAsync("","vacío",default))&&transport.Posts==3;
        transport.Empty=false;
        bool longText=await Fails<InvalidOperationException>(()=>brain.AskAsync("",new string('x',100001),default))&&transport.Posts==3;
        Check("Modelo simulado · fallo HTTP sin reenvío, respuesta vacía y entrada excesiva",failure&&empty&&longText);
        using var limited=new Brain(transport,TimeSpan.FromMilliseconds(110));
        transport.Stall=true;
        bool timeout=await Fails<TimeoutException>(()=>limited.AskAsync("","no responde",default));
        transport.Stall=false;
        string final=await limited.AskAsync("","recuperación",default);
        Check("Modelo simulado · tiempo agotado y recuperación en el siguiente trabajo",timeout&&transport.Aborted==2&&transport.Peak==1&&final.Contains("recuperación"));
        var account=new Profile{Desk=ExampleDesk()};
        var agent=new Agent(new Simulation(),account,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        var queue=new JobQueue(new MemoryJournal());await queue.Restore();
        await queue.Add(Enumerable.Range(0,48).Select(n=>"local manus_send "+JsonSerializer.Serialize(new{task_id="hilo",profile=n%2==0?"fast":"high",prompt="Solicitud "+n,send_id="local-"+n})));
        long marker=0;
        await queue.Run(async(job,ct)=>{
            int before=transport.Posts;
            string text=await agent.Run(job.Request,Mode.Agent,null,null,"",ct);
            if(transport.Posts==before+1&&transport.Tokens==(marker%2==0?320:1200)&&transport.Prompt.Contains("Solicitud "+marker))marker++;
            return text;
        },null,default);
        Check($"Carga de inferencia simulada · {marker} mensajes con presupuesto trazado, tiempo total {clock.Elapsed.TotalSeconds:F2} s",
            marker==48&&queue.Completed==48&&transport.Peak==1&&account.Desk.Sent.Count==48&&!brain.Loaded);
        int posts=transport.Posts;
        string last=queue.Items.Last().Request;
        var frozen=JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(account))!;
        var again=new Agent(new Simulation(),frozen,brain,Task.FromResult(new List<Installed>()),new PracticeDesktop());
        await again.Run(last,Mode.Agent,null,null,"",default);
        bool mismatch=await Fails<InvalidOperationException>(()=>again.Run(last.Replace("Solicitud 47","Distinta"),Mode.Agent,null,null,"",default));
        Check("Modelo simulado · mismo send_id tras restaurar no genera otra inferencia, contenido distinto bloqueado",
            mismatch&&transport.Posts==posts&&frozen.Desk.Sent.Count==48);
    }
}
