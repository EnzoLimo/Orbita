using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Web;

namespace Orbita;

internal sealed class GoogleAccess
{
    private static string DesktopFile=>Path.Combine(OrbitaStorage.Profile,"google-desktop.dat");
    internal static bool GeminiReady=>File.Exists(DesktopFile)||typeof(GoogleAccess).Assembly.GetManifestResourceInfo("Orbita.GoogleDesktop")!=null;
    internal static async Task<GoogleAccess> SignInGemini(Action<string> present,CancellationToken token)
    {
        if(File.Exists(DesktopFile))
        {
            byte[] bytes=ProtectedData.Unprotect(await File.ReadAllBytesAsync(DesktopFile,token),null,DataProtectionScope.CurrentUser);
            try{return await Connect(Encoding.UTF8.GetString(bytes),present,token,true);}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        using var stream=typeof(GoogleAccess).Assembly.GetManifestResourceStream("Orbita.GoogleDesktop")
            ??throw new InvalidOperationException("Falta registrar Órbita en Google Cloud.");
        using var reader=new StreamReader(stream);
        return await Connect(await reader.ReadToEndAsync(token),present,token,true);
    }
    public string Client {get;set;}="";
    public string Secret {get;set;}="";
    public string Refresh {get;set;}="";
    [JsonIgnore] internal string Token="";
    [JsonIgnore] internal DateTime Valid;
    internal static readonly string[] Scopes=["https://www.googleapis.com/auth/drive.file","https://www.googleapis.com/auth/tasks"];
    internal static string Encode(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    public bool GeminiOnly {get;set;}
    public string Project {get;set;}="";
    private static readonly string[] GeminiScopes=["https://www.googleapis.com/auth/generative-language.retriever"];
    internal static string LoginUri(string client,string state,string redirect,string verifier,bool gemini=false)
    {
        var query=HttpUtility.ParseQueryString("");
        query["client_id"]=client;
        query["redirect_uri"]=redirect;
        query["response_type"]="code";
        query["scope"]=string.Join(" ",gemini?GeminiScopes:Scopes);
        query["state"]=state;
        query["access_type"]="offline";
        query["prompt"]=gemini?"select_account consent":"consent";
        query["code_challenge_method"]="S256";
        query["code_challenge"]=Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return "https://accounts.google.com/o/oauth2/v2/auth?"+query;
    }
    internal static string? AcceptCallback(string? line,string state)
    {
        if(line==null||line.Length>8192||!line.StartsWith("GET /?")||!line.EndsWith(" HTTP/1.1"))return null;
        var query=HttpUtility.ParseQueryString(line[6..^9]);
        if(state!=query["state"])return null;
        if(query["error"]!=null)throw new InvalidOperationException("Se rechazó la conexión de Google.");
        return query["code"] is {Length:>0} code?code:null;
    }
    internal static async Task<GoogleAccess> Connect(string configuration,Action<string> present,CancellationToken token,bool gemini=false)
    {
        using var doc=JsonDocument.Parse(configuration);
        if(!doc.RootElement.TryGetProperty("installed",out var installed))
            throw new InvalidOperationException("Elige el JSON OAuth para una aplicación de escritorio de Google.");
        string client=installed.GetProperty("client_id").GetString()??"";
        if(!Regex.IsMatch(client,@"^[0-9A-Za-z_-]+\.apps\.googleusercontent\.com$"))
            throw new InvalidOperationException("El identificador de escritorio no es válido.");
        var account=new GoogleAccess {Client=client,Secret=installed.TryGetProperty("client_secret",out var value)?value.GetString()??"":""};
        if(gemini)
        {
            account.Project=installed.TryGetProperty("project_id",out var project)?project.GetString()??"":"";
            if(!Regex.IsMatch(account.Project,@"^[a-z0-9-]{4,63}$"))throw new InvalidOperationException("Falta el proyecto de Google Cloud en el cliente OAuth.");
        }
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start(4);
        string redirect=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        string verifier=Encode(RandomNumberGenerator.GetBytes(48)),state=Encode(RandomNumberGenerator.GetBytes(32));
        account.GeminiOnly=gemini;
        present(LoginUri(client,state,redirect,verifier,gemini));
        string? code=null;
        while(code==null)
        {
            using var connection=await listener.AcceptTcpClientAsync(token);
            using var wait=CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(4));
            using var stream=connection.GetStream();
            try
            {
                var buffer=new byte[16384];
                int used=0;
                while(used<buffer.Length)
                {
                    int read=await stream.ReadAsync(buffer.AsMemory(used),wait.Token);
                    if(read==0)break;
                    used+=read;
                    if(Encoding.ASCII.GetString(buffer,0,used).Contains("\r\n\r\n"))break;
                }
                code=AcceptCallback(Encoding.ASCII.GetString(buffer,0,used).Split("\r\n")[0],state);
                var msg=code!=null?"Vuelve a Orbita. Estamos comprobando la cuenta. Puedes cerrar esta pestana.":"Solicitud no reconocida.";
                string response="HTTP/1.1 "+(code==null?"400 Bad Request":"200 OK")+"\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"+msg;
                await stream.WriteAsync(Encoding.UTF8.GetBytes(response),wait.Token);
            }
            catch(OperationCanceledException)when(!token.IsCancellationRequested){}
            catch(IOException){}
        }
        listener.Stop();
        using var http=new HttpClient(new HttpClientHandler {UseCookies=false,AllowAutoRedirect=false});
        await account.Exchange(http,new(){["code"]=code,["code_verifier"]=verifier,["grant_type"]="authorization_code",["redirect_uri"]=redirect},token);
        if(account.Refresh=="")throw new InvalidOperationException("Google no autorizó acceso sin conexión. Revisa el cliente de escritorio.");
        return account;
    }
    internal async Task<string> Bearer(HttpClient http,CancellationToken token)
    {
        if(Token!=""&&Valid>DateTime.UtcNow)return Token;
        if(Refresh=="")throw new InvalidOperationException("Conecta Google primero.");
        await Exchange(http,new(){["grant_type"]="refresh_token",["refresh_token"]=Refresh},token);
        return Token;
    }
    private async Task Exchange(HttpClient http,Dictionary<string,string> values,CancellationToken token)
    {
        values["client_id"]=Client;
        if(Secret!="")values["client_secret"]=Secret;
        using var payload=new FormUrlEncodedContent(values);
        using var response=await http.PostAsync("https://oauth2.googleapis.com/token",payload,token);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Google no autorizó la sesión. Revisa el acceso y vuelve a conectar.");
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var root=doc.RootElement;
        if(root.TryGetProperty("scope",out var permissions)&&(GeminiOnly?GeminiScopes:Scopes).Except((permissions.GetString()??"").Split(' ')).Any())
            throw new InvalidOperationException("Faltan permisos para esta conexión de Google.");
        if(root.TryGetProperty("refresh_token",out var refresh))Refresh=refresh.GetString()??"";
        Token=root.GetProperty("access_token").GetString()??throw new InvalidOperationException("Respuesta de acceso incompleta.");
        Valid=DateTime.UtcNow.AddSeconds(Math.Max(0,root.GetProperty("expires_in").GetInt32()-90));
    }
    [JsonIgnore] internal CloudUndo? LastTask;
    [JsonIgnore] internal CloudUndo? LastDoc;
}

internal record CloudUndo(string Key,string Target,string Label,Func<GoogleWorkspace,CancellationToken,Task<string>> Restore);
