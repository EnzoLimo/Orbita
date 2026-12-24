using System.Security.Cryptography;

namespace Orbita;

internal record ActionBinding(string Server,string Url,string Tool,string Contract);

internal static class ProviderReadiness
{
    private static string Contract(RemoteTool tool)=>Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(tool.Name+"\n"+tool.Description+"\n"+tool.Schema)));
    private static string Owner(Operation op)=>op.Group switch{"claude"=>"Claude","cue"=>"Cue","manus"=>"Manus",_=>op.Owner};
    // Remember tools that require the reviewed adapter path, including after unbinding.
    // Only a fingerprint is kept. Changing a server's display name cannot bypass this rule.
    private static string Identity(string url,string tool)
    {
        var endpoint=new Uri(url);
        string key=endpoint.Scheme+"|"+endpoint.Port+"|"+endpoint.AbsolutePath+"|"+tool;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }
    internal static bool Managed(Profile p,ToolServer server,string tool)=>p.ManagedTools.Contains(Identity(server.Url,tool))||
        p.Bindings.Values.Any(b=>b.Tool==tool&&Identity(b.Url,b.Tool)==Identity(server.Url,tool));
    public static void RemoveServer(Profile p,string name)
    {
        foreach(string key in p.Bindings.Where(x=>TextUtil.Key(x.Value.Server)==TextUtil.Key(name)).Select(x=>x.Key).ToArray())
        {
            var original=p.Bindings[key];
            p.ManagedTools.Add(Identity(original.Url,original.Tool));
            p.Bindings.Remove(key);
        }
    }
    public static async Task Bind(Profile profile,IAssistantView view,Operation op,ToolServer server,RemoteTool remote,CancellationToken token)
    {
        if(!server.Enabled||!profile.Servers.Contains(server))throw new InvalidOperationException("El conector no está activo.");
        if(Operation.All.ContainsKey(remote.Name)&&remote.Name!=op.Id)
            throw new InvalidOperationException("El nombre de la herramienta corresponde a otra acción del catálogo.");
        using var check=new ToolSession(server);
        using var schema=JsonDocument.Parse(remote.Schema);
        if(schema.RootElement.ValueKind!=JsonValueKind.Object||!schema.RootElement.TryGetProperty("type",out var type)||type.GetString()!="object")
            throw new InvalidOperationException("Se requiere una herramienta con argumentos de objeto.");
        if(schema.RootElement.TryGetProperty("required",out var req)&&req.EnumerateArray().Any(k=>!op.Fields.Contains(k.GetString())||k.GetString() is "token" or "reopen_token"))
            throw new InvalidOperationException("Esta herramienta requiere parámetros no disponibles en la acción.");
        await view.Review(new("Vincular "+op.Id,server.Name+" · "+server.Url,
            $"{Owner(op)} → {remote.Name}\n{remote.Description}\n\nVerifica quién opera este servidor. La vinculación no acredita al proveedor. Solo se enviarán parámetros tras otra revisión.",
            false,"Vincular"),token);
        token.ThrowIfCancellationRequested();
        if(!profile.Servers.Contains(server))throw new InvalidOperationException("El conector cambió.");
        profile.Bindings.TryGetValue(op.Id,out var before);
        string fingerprint=Identity(server.Url,remote.Name);
        if(!profile.ManagedTools.Contains(fingerprint)&&profile.ManagedTools.Count>=4096)
            throw new InvalidOperationException("Se alcanzó el límite de adaptadores guardados.");
        profile.ManagedTools.Add(fingerprint);
        if(before!=null)profile.ManagedTools.Add(Identity(before.Url,before.Tool));
        profile.Bindings[op.Id]=new(server.Name,server.Url,remote.Name,Contract(remote));
        try{await view.PersistAsync(true);}
        catch{if(before==null)profile.Bindings.Remove(op.Id);else profile.Bindings[op.Id]=before;throw;}
    }
    public static async Task Revoke(Profile profile,IAssistantView view,string id,CancellationToken token)
    {
        if(!profile.Bindings.TryGetValue(id,out var link))throw new InvalidOperationException("Esta acción no tiene adaptador.");
        await view.Review(new("Revocar adaptador local",link.Server,"Quitar "+id+" → "+link.Tool+
            ". Esto impide futuros envíos desde esta acción. El proveedor administra su propia sesión.",false,"Revocar"),token);
        token.ThrowIfCancellationRequested();
        if(profile.Bindings.GetValueOrDefault(id)!=link)throw new InvalidOperationException("La vinculación cambió.");
        profile.ManagedTools.Add(Identity(link.Url,link.Tool));
        profile.Bindings.Remove(id);
        try{await view.PersistAsync(true);}
        catch(Exception error)
        {
            throw new IOException("El adaptador queda bloqueado en esta sesión. No se guardó la revocación en disco. Comprueba el espacio y vuelve a guardar antes de salir.",error);
        }
    }
    public static async Task<string> Execute(Profile profile,IAssistantView view,Operation op,Args args,
        CancellationToken token,Func<ToolServer,ToolSession>? factory=null)
    {
        token.ThrowIfCancellationRequested();
        if(!profile.Bindings.TryGetValue(op.Id,out var link))
            throw new InvalidOperationException("Vincula "+op.Id+" a un adaptador autorizado en Espacio local → Catálogo. No se ejecutó nada.");
        var server=profile.Servers.SingleOrDefault(s=>s.Name==link.Server&&s.Url==link.Url&&s.Enabled)
            ??throw new InvalidOperationException("El servidor vinculado no está disponible. Revisa la autorización.");
        void Validate()
        {
            token.ThrowIfCancellationRequested();
            if(!profile.Servers.Contains(server)||!ReferenceEquals(link,profile.Bindings.GetValueOrDefault(op.Id)))
                throw new InvalidOperationException("Se revocó o cambió el adaptador.");
        }
        string caption="Enviar "+op.Id+" al adaptador";
        var json=System.Text.Json.Nodes.JsonNode.Parse(args.Json)!.AsObject();
        using var payload=JsonDocument.Parse(json.ToJsonString());
        await view.Review(new(caption,server.Name+" · "+server.Url,
            $"Herramienta: {link.Tool}\n{json.ToJsonString()}\n\nEl servidor puede contactar al proveedor. No autorices compras ni operaciones con coste. No se reintentará automáticamente.",
            false,"Autorizar una vez"),token);
        Validate();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var session=factory?.Invoke(server)??new ToolSession(server);
        var tools=await session.ListAsync(timeout.Token);
        var matches=tools.Where(t=>t.Name==link.Tool).ToArray();
        if(matches.Length!=1||Contract(matches[0])!=link.Contract)
            throw new InvalidOperationException("Cambió la herramienta o su contrato. Vuelve a vincularla antes de enviar datos.");
        matches[0].Validate(payload.RootElement);
        Validate();
        var result=await session.InvokeAsync(link.Tool,payload.RootElement,timeout.Token);
        Validate();
        string response=ToolSession.TextResult(result);
        if(string.IsNullOrWhiteSpace(response))throw new InvalidDataException("El servidor no devolvió contenido verificable.");
        return response.Limit(12000);
    }
}