using System.Net;
using System.Net.Http;
using System.Net.Http.Json;

namespace Orbita;

internal record ToolServer(string Name, string Url, bool Enabled = true);
internal record RemoteTool(string Name, string Description, string Schema)
{
    public string Template()
    {
        using var doc=JsonDocument.Parse(Schema);
        var root=doc.RootElement;
        if(!root.TryGetProperty("properties",out var properties)||properties.ValueKind!=JsonValueKind.Object)return "{}";
        Dictionary<string,object?> result=[];
        foreach(var item in properties.EnumerateObject().Take(30))
        {
            if(item.Value.ValueKind!=JsonValueKind.Object)continue;
            if(item.Value.TryGetProperty("default",out var def))result[item.Name]=def;
            else result[item.Name]=item.Value.TryGetProperty("type",out var kind)?kind.ToString() switch{
                "boolean"=>false,"number" or "integer"=>0,"object"=>new {},"array"=>Array.Empty<object>(),_=>""
            }:"";
        }
        return JsonSerializer.Serialize(result);
    }
    public void Validate(JsonElement arguments)
    {
        if(arguments.ValueKind!=JsonValueKind.Object)throw new InvalidOperationException("Indica los parámetros como objeto JSON.");
        using var doc=JsonDocument.Parse(Schema);
        var root=doc.RootElement;
        if(root.TryGetProperty("required",out var required) && required.ValueKind==JsonValueKind.Array)
            foreach(var key in required.EnumerateArray())
                if(!arguments.TryGetProperty(key.GetString()!,out _))throw new InvalidOperationException("Falta el parámetro «"+key.GetString()+"».");
        if(!root.TryGetProperty("properties",out var props)||props.ValueKind!=JsonValueKind.Object)return;
        var names=new HashSet<string>();
        foreach(var item in arguments.EnumerateObject())
        {
            if(!names.Add(item.Name))throw new InvalidOperationException("El parámetro «"+item.Name+"» está repetido.");
            if(!props.TryGetProperty(item.Name,out var spec))
            {
                if(root.TryGetProperty("additionalProperties",out var allow) && allow.ValueKind==JsonValueKind.False)
                    throw new InvalidOperationException("El conector no admite «"+item.Name+"».");
                continue;
            }
            if(spec.ValueKind!=JsonValueKind.Object||!spec.TryGetProperty("type",out var type))continue;
            bool valid=type.ToString() switch {
                "string"=>item.Value.ValueKind==JsonValueKind.String,
                "integer"=>item.Value.ValueKind==JsonValueKind.Number&&item.Value.TryGetInt64(out _),
                "number"=>item.Value.ValueKind==JsonValueKind.Number,
                "array"=>item.Value.ValueKind==JsonValueKind.Array,
                "object"=>item.Value.ValueKind==JsonValueKind.Object,
                "boolean"=>item.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _=>true
            };
            if(!valid)throw new InvalidOperationException("Tipo incorrecto para «"+item.Name+"». Se esperaba "+type+".");
        }
    }
}

// Optional connectors are explicit, loopback-only Streamable HTTP endpoints.
internal sealed class ToolSession : IDisposable
{
    // Streamed events and chunked responses may omit Content-Length and line breaks.
    internal sealed class LimitedInput(Stream source):Stream
    {
        private int left=3_000_000;
        private int Count(int n)
        {
            if((left-=n)<0)throw new InvalidDataException("Respuesta MCP demasiado grande.");
            return n;
        }
        public override int Read(byte[] buffer,int offset,int count)=>Count(source.Read(buffer,offset,Math.Min(count,left+1)));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default)=>
            Count(await source.ReadAsync(buffer[..Math.Min(buffer.Length,left+1)],ct).ConfigureAwait(false));
        public override Task<int> ReadAsync(byte[] b,int o,int n,CancellationToken ct)=>ReadAsync(b.AsMemory(o,n),ct).AsTask();
        public override bool CanRead=>true;
        public override bool CanSeek=>false;
        public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){ }
        public override long Seek(long position,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long length)=>throw new NotSupportedException();
        public override void Write(byte[] b,int o,int n)=>throw new NotSupportedException();
    }
    private const string Version = "2025-11-25";
    private readonly HttpClient http;
    private readonly Uri endpoint;
    private int nextId;
    private string? session;
    private string protocol = Version;
    public ToolSession(ToolServer server,HttpMessageHandler? testHandler=null)
    {
        if (!server.Enabled || !Uri.TryCreate(server.Url,UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") || !uri.IsLoopback || uri.UserInfo.Length>0 ||
            uri.Query.Length>0 || uri.Fragment.Length>0 || uri.Host is not ("localhost" or "127.0.0.1" or "[::1]"))
            throw new InvalidOperationException("El conector debe estar activo y usar una dirección local como http://127.0.0.1:8080/mcp.");
        endpoint = uri;
        http=new HttpClient(testHandler??new HttpClientHandler {AllowAutoRedirect=false,UseProxy=false,UseCookies=false},testHandler==null){Timeout=TimeSpan.FromSeconds(35)};
    }
    private async Task<JsonElement> RequestAsync(string method, object args, CancellationToken cancellation, bool notify=false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        int id = ++nextId;
        object payload = notify ? new { jsonrpc="2.0", method, @params=args } : new { jsonrpc="2.0", id, method, @params=args };
        using var request = new HttpRequestMessage(HttpMethod.Post,endpoint) { Content=JsonContent.Create(payload) };
        request.Headers.Add("Accept","application/json, text/event-stream");
        if(session!=null) request.Headers.Add("Mcp-Session-Id",session);
        if(method!="initialize") request.Headers.Add("MCP-Protocol-Version",protocol);
        using var response = await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
        response.EnsureSuccessStatusCode();
        if(method=="initialize" && response.Headers.TryGetValues("Mcp-Session-Id",out var values)) session=values.Single();
        if(notify) return default;
        if (response.Content.Headers.ContentLength > 3_000_000) throw new InvalidDataException("Resultado MCP demasiado grande.");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var reader = new StreamReader(new LimitedInput(stream));
        bool events = response.Content.Headers.ContentType?.MediaType=="text/event-stream";
        var data = new StringBuilder();
        while(true)
        {
            string? line = await reader.ReadLineAsync(token);
            if (line != null && data.Length + line.Length > 3_000_000) throw new InvalidDataException("Respuesta MCP demasiado grande.");
            if(line != null && (!events || line.Length>0))
            {
                if(!events) data.AppendLine(line);
                else if (line.StartsWith("data:")) data.AppendLine(line[5..].TrimStart());
                continue;
            }
            if (data.Length>0)
            {
                using var json = JsonDocument.Parse(data.ToString());
                var root=json.RootElement;
                if(root.TryGetProperty("id",out var reply) && reply.ToString()==id.ToString())
                {
                    if(root.TryGetProperty("error",out var error)) throw new InvalidOperationException(error.GetProperty("message").GetString()?.Limit(300));
                    return root.GetProperty("result").Clone();
                }
                data.Clear();
            }
            if(line==null) throw new InvalidDataException("El servidor no respondió a la operación.");
        }
    }
    public async Task<List<RemoteTool>> ListAsync(CancellationToken token)
    {
        var result = await RequestAsync("initialize",new {protocolVersion=Version, capabilities=new {},
            clientInfo=new {name="orbita", version="1.3.0"}},token);
        protocol = result.GetProperty("protocolVersion").GetString() ?? Version;
        await RequestAsync("notifications/initialized",new {},token,true);
        var all = new List<RemoteTool>();
        var cursors=new HashSet<string>();
        int schemaBudget=4_000_000;
        string? cursor = null;
        do
        {
            var data = await RequestAsync("tools/list",cursor==null?new {}:new {cursor},token);
            foreach(var tool in data.GetProperty("tools").EnumerateArray())
            {
                string name = tool.GetProperty("name").GetString() ?? "";
                if (!Regex.IsMatch(name,@"^[a-zA-Z0-9_.-]{1,128}$")||all.Count>=250) continue;
                var description = tool.TryGetProperty("description",out var d) ? d.GetString() ?? "" : "";
                var schema=tool.GetProperty("inputSchema").GetRawText();
                if((schemaBudget-=schema.Length)<0)throw new InvalidDataException("Esquemas MCP demasiado extensos.");
                all.Add(new(name,description.Limit(220),schema));
            }
            cursor = data.TryGetProperty("nextCursor",out var next) ? next.GetString() : null;
            if(!string.IsNullOrEmpty(cursor) && (!cursors.Add(cursor)||cursors.Count>40))
                throw new InvalidOperationException("El conector devolvió demasiadas páginas o un cursor repetido.");
        } while(!string.IsNullOrEmpty(cursor) && all.Count<250);
        return all;
    }
    public async Task<string> CallAsync(string name, JsonElement arguments, CancellationToken token)
    {
        if(arguments.ValueKind!=JsonValueKind.Object) throw new InvalidOperationException("Los argumentos deben ser un objeto JSON.");
        var result=await InvokeAsync(name,arguments,token);
        string output=TextResult(result);
        return string.IsNullOrWhiteSpace(output) ? "La herramienta finalizó sin respuesta de texto." : output.Limit(10000);
    }
    public static string TextResult(JsonElement result)
    {
        if(result.TryGetProperty("content",out var parts)&&parts.ValueKind==JsonValueKind.Array)
            return string.Join("\n",parts.EnumerateArray().Where(x=>x.TryGetProperty("text",out _)).Select(x=>x.GetProperty("text").GetString()));
        return result.TryGetProperty("structuredContent",out var body)?body.GetRawText():"";
    }
    public async Task<JsonElement> InvokeAsync(string name,JsonElement arguments,CancellationToken token)
    {
        if(arguments.ValueKind!=JsonValueKind.Object)throw new InvalidOperationException("Se esperaba un objeto JSON.");
        var result=await RequestAsync("tools/call",new{name,arguments},token);
        if(result.TryGetProperty("isError",out var error)&&error.ValueKind!=JsonValueKind.False)
            throw new InvalidOperationException("El conector rechazó la operación. Comprueba acceso y cuota. No se ha reintentado.");
        return result;
    }
    public void Dispose() => http.Dispose();
}
