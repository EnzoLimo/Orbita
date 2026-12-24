using System.Net.Http;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Security.Cryptography;

namespace Orbita;

internal sealed record ModelSlot(string Id="auto",string Role="General",string Effort="low");
internal record ModelAnswer(string Text,byte[]? Image=null,string? Path=null);

internal sealed class ProviderAccess
{
    internal static readonly string Folder=Path.Combine(OrbitaStorage.Data,"providers");
    public string Key {get;set;}="";
    public GoogleAccess? Google {get;set;}
    internal static readonly Dictionary<string,string> Hosts=new()
    {
        ["Gemini"]="https://generativelanguage.googleapis.com/v1beta/",
        ["OpenRouter"]="https://openrouter.ai/api/v1/",
        ["NVIDIA"]="https://integrate.api.nvidia.com/v1/",
        ["OpenAI"]="https://api.openai.com/v1/",
        ["Claude"]="https://api.anthropic.com/v1/",
        ["Personalizada"]=""
    };
    public string Service {get;set;}="Gemini";
    public string Name {get;set;}="";
    internal string Display=>Name==""?Label:Name+" · "+Label;
    public string Endpoint {get;set;}="";
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public List<string> Catalog {get;set;}=[];
    internal string Prefix=>"API-"+Id+":";
    internal bool Enabled;
    internal string Label=>Service=="Personalizada"?Address().Host:Service;
    internal HttpClient? Mock;
    private string FileName=>Path.Combine(Folder,"api-"+Guid.ParseExact(Id,"N").ToString("N")+".dat");
    internal static IEnumerable<ProviderAccess> Saved()
    {
        if(!Directory.Exists(Folder))yield break;
        foreach(var file in Directory.EnumerateFiles(Folder,"api-*.dat"))
        {
            ProviderAccess? value;
            try
            {
                value=JsonSerializer.Deserialize<ProviderAccess>(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser));
                if(value==null||value.Service=="Gemini"||value.Google!=null||value.FileName!=file||!Hosts.ContainsKey(value.Service)||value.Catalog.Count==0||!value.Catalog.All(value.Valid))continue;
                value.Address();
            }
            catch(Exception){continue;}
            yield return value;
        }
    }
    internal void Save()
    {
        Directory.CreateDirectory(Folder);
        var path=FileName;
        File.WriteAllBytes(path+".tmp",ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser));
        File.Move(path+".tmp",path,true);
    }
    internal void Forget(){File.Delete(FileName);File.Delete(FileName+".tmp");}
    internal Uri Address()
    {
        string raw=Service=="Personalizada"?Endpoint.Trim():Hosts[Service];
        raw=Regex.Replace(raw.TrimEnd('/'),"/chat/completions$","",RegexOptions.IgnoreCase);
        if(!Uri.TryCreate(raw+"/",UriKind.Absolute,out var url)||url.Scheme!="https"||url.IsLoopback||
            url.UserInfo!=""||url.Query!=""||url.Fragment!=""||url.HostNameType!=UriHostNameType.Dns||!url.Host.Contains('.'))
            throw new InvalidOperationException("Indica una URL HTTPS pública sin claves, parámetros ni credenciales.");
        return url;
    }
    internal bool Valid(string s)=>s.Length is >0 and <=200&&!s.Contains("..")&&
        Regex.IsMatch(s,Service=="Gemini"?@"^[a-zA-Z0-9._-]+$":@"^[a-zA-Z0-9_.-][a-zA-Z0-9:/_.@+-]*$")&&
        !string.Equals(s,Key,StringComparison.Ordinal);
    internal static List<string> Manual(string models)=>models.Split([',',';','\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
    private static readonly HttpClient Client=new(new HttpClientHandler {UseCookies=false,AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(150),MaxResponseContentBufferSize=36*1024*1024};
    private readonly SemaphoreSlim refresh=new(1);
    private async Task<JsonElement> Send(string path,object? body,CancellationToken token,Action<string>? delta=null)
    {
        if(Mock==null&&(Service=="Gemini"||Google!=null||Address().Host.Equals("generativelanguage.googleapis.com",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("La API de Gemini está desactivada. Usa Gemini con tu cuenta web.");
        using var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,new Uri(Address(),path));
        if(Google!=null&&Service!="Gemini")throw new InvalidOperationException("El acceso de Google solo sirve para Gemini.");
        if(Google==null&&(string.IsNullOrWhiteSpace(Key)||Key.Any(c=>c<33||c>126)))
            throw new InvalidOperationException("Revisa la clave API.");
        if(Service=="Claude")
        {
            request.Headers.Add("x-api-key",Key);
            request.Headers.Add("anthropic-version","2023-06-01");
        }
        else if(Google!=null)
        {
            await refresh.WaitAsync(token);
            try{request.Headers.Authorization=new("Bearer",await Google.Bearer(Client,token));}
            finally{refresh.Release();}
            request.Headers.Add("x-goog-user-project",Google.Project);
        }
        else if(Service=="Gemini")request.Headers.Add("x-goog-api-key",Key);
        else request.Headers.Authorization=new("Bearer",Key);
        if(body!=null)request.Content=JsonContent.Create(body);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(150));
        token=deadline.Token;
        using var response=await (Mock??Client).SendAsync(request,delta==null?HttpCompletionOption.ResponseContentRead:HttpCompletionOption.ResponseHeadersRead,token);
        if(!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Error {(int)response.StatusCode} de {Label}. Revisa credenciales, modelo y cuota.");
        if(delta!=null&&response.Content.Headers.ContentType?.MediaType=="text/event-stream")
        {
            var stream=await response.Content.ReadAsStreamAsync(token);
            var text=new StringBuilder();
            bool claude=Service=="Claude";
            await foreach(var item in SseParser.Create(stream).EnumerateAsync(token))
            {
                if(claude?item.EventType=="message_stop":item.Data=="[DONE]")
                    return claude?JsonSerializer.SerializeToElement(new{content=new[]{new{type="text",text=text.ToString()}}}):
                        JsonSerializer.SerializeToElement(new{choices=new[]{new{message=new{content=text.ToString()}}}});
                using var chunk=JsonDocument.Parse(item.Data);
                var root=chunk.RootElement;
                if(root.TryGetProperty("error",out _))throw new InvalidOperationException(Label+" interrumpió la respuesta.");
                JsonElement part;
                if(claude)
                {
                    if(!root.TryGetProperty("delta",out var block)||!block.TryGetProperty("text",out part))continue;
                }
                else if(!root.TryGetProperty("choices",out var choices)||choices.GetArrayLength()==0||
                    !choices[0].TryGetProperty("delta",out var change)||!change.TryGetProperty("content",out part))continue;
                if(part.ValueKind!=JsonValueKind.String||part.GetString() is not {Length:>0} value)continue;
                if(text.Length+value.Length>16*1024*1024)throw new InvalidOperationException("Respuesta demasiado larga.");
                text.Append(value);
                delta(value);
            }
            throw new InvalidOperationException(Label+" no terminó la respuesta.");
        }
        await response.Content.LoadIntoBufferAsync(36*1024*1024,token);
        using var json=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token),cancellationToken:token);
        return json.RootElement.Clone();
    }
    internal async Task Discover(CancellationToken token)
    {
        bool gemini=Service=="Gemini";
        var json=await Send(gemini?"models?pageSize=1000":Service=="Claude"?"models?limit=100":"models",null,token);
        var names=new List<string>();
        foreach(var row in json.GetProperty(gemini?"models":"data").EnumerateArray())
        {
            if(gemini&&(!row.TryGetProperty("supportedGenerationMethods",out var methods)||!methods.EnumerateArray().Any(m=>m.GetString()=="generateContent")))continue;
            var id=row.GetProperty(gemini?"name":"id").GetString()??"";
            if(gemini&&id.StartsWith("models/"))id=id[7..];
            if(Valid(id)&&!Regex.IsMatch(id,@"tts-|speech-|embedding|whisper|moderation|live-|computer-use|deep-research|text-to-speech",RegexOptions.IgnoreCase))names.Add(id);
        }
        if(names.Count==0)throw new InvalidOperationException("No se encontraron modelos. Introduce el identificador manualmente.");
        Catalog=names.Distinct().OrderBy(s=>s).ToList();
    }
    internal async Task<ModelAnswer> Generate(string model,string prompt,byte[]? image,CancellationToken token,Action<string>? delta=null)
    {
        if(!Enabled||!Catalog.Contains(model)||!Valid(model))throw new InvalidOperationException("Activa la API y comprueba el modelo en Modelos.");
        bool claude=Service=="Claude";
        if(Service is "Personalizada" or "Gemini")delta=null;
        if(!claude&&Service!="Gemini")
        {
            object content=prompt;
            if(image is {Length:>0})
            {
                string mime=image[0]==0xff?"image/jpeg":image[0]==82?"image/webp":"image/png";
                content=new object[]{new{type="text",text=prompt},new{type="image_url",image_url=new{url="data:"+mime+";base64,"+Convert.ToBase64String(image)}}};
            }
            var resultJson=await Send("chat/completions",new{model,messages=new[]{new{role="user",content}},stream=delta!=null},token,delta);
            if(!resultJson.TryGetProperty("choices",out var rows)||rows.GetArrayLength()==0||
                !rows[0].GetProperty("message").TryGetProperty("content",out var message))
                throw new InvalidOperationException(Label+" no devolvió una respuesta de chat.");
            string value=message.ValueKind==JsonValueKind.Array?
                string.Join("\n",message.EnumerateArray().Where(a=>a.TryGetProperty("text",out _)).Select(a=>a.GetProperty("text").GetString())):
                message.GetString()??"";
            return new(value);
        }
        var parts=new List<object>();
        if(image!=null)
        {
            string data=Convert.ToBase64String(image);
            string mime=image[0]==0xff?"image/jpeg":image[0]==82?"image/webp":"image/png";
            if(claude)parts.Add(new{type="image",source=new{type="base64",media_type=mime,data}});
            else parts.Add(new{inlineData=new{mimeType=mime,data}});
        }
        if(claude)
        {
            parts.Add(new{type="text",text=prompt});
            var reply=await Send("messages",new{model,max_tokens=1600,messages=new[]{new{role="user",content=parts}},stream=delta!=null},token,delta);
            return new(string.Join("\n",reply.GetProperty("content").EnumerateArray().Where(b=>b.GetProperty("type").GetString()=="text").Select(b=>b.GetProperty("text").GetString())));
        }
        parts.Add(new{text=prompt});
        object generationConfig=model.Contains("image")?new{responseModalities=new[]{"TEXT","IMAGE"}}:new{maxOutputTokens=2200};
        var result=await Send("models/"+model+":generateContent",new{contents=new[]{new{parts}},generationConfig},token);
        if(!result.TryGetProperty("candidates",out var choices)||choices.GetArrayLength()==0)
            throw new InvalidOperationException("Gemini no devolvió contenido.");
        var text=new StringBuilder();
        byte[]? picture=null;
        foreach(var item in choices[0].GetProperty("content").GetProperty("parts").EnumerateArray())
        {
            if(item.TryGetProperty("thought",out var thought)&&thought.GetBoolean())continue;
            if(item.TryGetProperty("text",out var part))text.AppendLine(part.GetString());
            if(item.TryGetProperty("inlineData",out var file)&&file.GetProperty("mimeType").GetString()?.StartsWith("image/")==true)
                picture=file.GetProperty("data").GetBytesFromBase64();
        }
        if(picture==null)return new(text.ToString().Trim());
        string folder=Path.Combine(Folder,"Imagenes");
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+(picture[0]==0xff?".jpg":picture[0]==82?".webp":".png"));
        await File.WriteAllBytesAsync(path,picture,token);
        return new(text+"Imagen guardada en "+path,picture,path);
    }
}
