using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Orbita;

// Explicit cloud mode is separate from the default local workspace.
internal sealed partial class GoogleWorkspace:IDisposable
{
    private const string Drive="https://www.googleapis.com/drive/v3/files";
    private const string Docs="https://docs.googleapis.com/v1/documents";
    private const string Tasks="https://tasks.googleapis.com/tasks/v1";
    private readonly HttpClient http;
    private readonly GoogleAccess access;
    private readonly IAssistantView view;
    private readonly Func<bool> active;
    internal DateTime TaskDate {get;init;}=DateTime.Today;
    internal GoogleWorkspace(GoogleAccess account,IAssistantView ui,Func<bool> connected,HttpMessageHandler? transport=null)
    {
        access=account;view=ui;active=connected;
        http=new HttpClient(transport??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(35),MaxResponseContentBufferSize=16*1024*1024};
    }
    public void Dispose()=>http.Dispose();
    private static string Url(string str)=>Uri.EscapeDataString(str);
    internal static string Code(string value)
    {
        if(value=="@default"||Regex.IsMatch(value,@"\A[A-Za-z0-9_-]{1,220}\z"))return value;
        throw new InvalidOperationException("El identificador de Google no es válido.");
    }
    private void Guard(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!active())throw new InvalidOperationException("Se desconectó la cuenta de Google.");
    }
    private async Task Confirm(string title,string summary,CancellationToken token)
    {
        Guard(token);
        await view.Review(new(title,"Google · operación en tu cuenta",summary,false,"Autorizar"),token);
        Guard(token);
    }
    private async Task<byte[]> Request(HttpMethod method,string url,object? data,CancellationToken token,string? etag=null)
    {
        Guard(token);
        var uri=new Uri(url);
        if(uri.Scheme!="https"||uri.Host is not ("docs.googleapis.com" or "tasks.googleapis.com" or "www.googleapis.com")||
            !uri.IsDefaultPort||uri.UserInfo!="")throw new InvalidOperationException("Destino no autorizado.");
        using var request=new HttpRequestMessage(method,uri);
        var bearer=await access.Bearer(http,token);
        Guard(token);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        if(!string.IsNullOrWhiteSpace(etag))request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(etag));
        if(data!=null)request.Content=JsonContent.Create(data);
        using var response=await http.SendAsync(request,token);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException((int)response.StatusCode switch {
            401 or 403=>"Google denegó el acceso. Revisa los permisos del proyecto y del archivo.",
            404=>"Google no encontró el elemento o no está compartido con esta aplicación.",
            409 or 412=>"El elemento cambió antes de terminar. Actualiza la lista.",
            429=>"Se alcanzó una cuota de Google. La operación no se repetirá automáticamente.",
            _=>$"Google devolvió el código {(int)response.StatusCode}. Revisa el estado del elemento antes de reintentar."
        });
        return await response.Content.ReadAsByteArrayAsync(token);
    }
    private async Task<JsonObject> Api(HttpMethod method,string url,object? data,CancellationToken token,string? etag=null)
    {
        var bytes=await Request(method,url,data,token,etag);
        return bytes.Length==0?new():JsonNode.Parse(bytes)?.AsObject()??throw new InvalidOperationException("Respuesta incompleta de Google.");
    }
    private async Task<List<JsonObject>> Pages(string url,string field,CancellationToken token)
    {
        var all=new List<JsonObject>();string cursor="";
        var visited=new HashSet<string>();
        do
        {
            var obj=await Api(HttpMethod.Get,url+(cursor==""?"":"&pageToken="+Url(cursor)),null,token);
            if(obj[field] is JsonArray items)all.AddRange(items.OfType<JsonObject>());
            string next=S(obj,"nextPageToken");
            if(next!=""&&(!visited.Add(next)||visited.Count>=50||all.Count>=2000))throw new InvalidOperationException("Demasiados resultados. Acota la consulta.");
            cursor=next;
        }while(cursor!="");
        return all;
    }
    internal static string S(JsonObject item,string field)=>item[field]?.ToString()??"";
    private static string Identifier(JsonObject item)=>Code(S(item,"id"));
    public async Task<string> Run(string id,Args args,CancellationToken token)
    {
        if(!Operation.All.TryGetValue(id,out var tool)||!tool.Cloud)throw new InvalidOperationException("Acción no compatible con Google.");
        await Confirm("Conectar con "+(tool.Group=="googledocs"?"Google Docs":"Google Tasks"),id+"\n"+args.Json,token);
        if(id.EndsWith("_undo"))
        {
            var edit=tool.Group=="googledocs"?access.LastDoc:access.LastTask;
            if(edit==null)throw new InvalidOperationException("No hay cambios compatibles con deshacer en esta sesión.");
            string key=args.Get("undo_id","edit_id");
            if(key!=""&&key!=edit.Key)throw new InvalidOperationException("Ese cambio ha caducado.");
            if(args.Get("document") is {Length:>0} document && document!=edit.Target)throw new InvalidOperationException("El último cambio pertenece a otro documento.");
            await Confirm("Deshacer en Google",edit.Label,token);
            if(tool.Group=="googledocs")access.LastDoc=null;else access.LastTask=null;
            return await edit.Restore(this,token);
        }
        return tool.Group=="googledocs"?await Document(id,args,token):await TaskList(id,args,token);
    }

    private async Task<string> TaskList(string id,Args a,CancellationToken token)
    {
        string lists=Tasks+"/users/@me/lists";
        if(id=="googletasks_new_list")
        {
            var name=a.Need("title");
            var created=await Api(HttpMethod.Post,lists,new{title=name},token);
            access.LastTask=null;
            return "Lista de Google creada · "+name+"  ["+Identifier(created)+"]";
        }
        if(a.Get("priority")!=""||a.Flag("move"))
            throw new InvalidOperationException("Usa las listas locales para prioridad y orden manual.");
        if(a.Many("tasks").Length>0)
        {
            if(a.Has("scope")&&a.Get("scope") is not ("tasks" or "selected"))throw new InvalidOperationException("No combines alcance global y tareas individuales.");
            var batch=a.ArrayValue("tasks");
            if(batch.Count is <1 or >10 || id is not ("googletasks_add" or "googletasks_complete")||a.Has("task")||a.Has("title"))
                throw new InvalidOperationException("En tasks usa una lista de 1 a 10 tareas, sin una tarea individual.");
            var prepared=new List<Args>();
            foreach(var row in batch)
            {
                var item=row is JsonObject original?original.DeepClone().AsObject():new JsonObject{[id=="googletasks_add"?"title":"task"]=row?.ToString()};
                if(item.ContainsKey("tasks")||item.ContainsKey("scope"))throw new InvalidOperationException("No se admiten lotes anidados.");
                if(!item.ContainsKey("list"))item["list"]=a.Get("list");
                if(id=="googletasks_add")foreach(string key in new[]{"notes","due"})
                    if(!item.ContainsKey(key)&&a.Has(key))item[key]=a.Get(key);
                if(id=="googletasks_complete"&&!item.ContainsKey("done"))item["done"]=a.Flag("done",true);
                var args=Args.Parse(Operation.All[id],item.ToJsonString());
                args.Need(id=="googletasks_add"?"title":"task");
                prepared.Add(args);
            }
            var messages=new List<string>();
            foreach(var item in prepared)
            {
                try
                {
                    await Confirm($"Tarea {messages.Count+1} de {batch.Count} · Google",item.Json+"\nCada cambio se aplica por separado. Solo puedes deshacer el último.",token);
                    messages.Add(await TaskList(id,item,token));
                }
                catch(Exception e)when(messages.Count>0&&!token.IsCancellationRequested)
                {
                    return $"Lote interrumpido tras {messages.Count} de {batch.Count}. Revisa los cambios antes de reintentar.\n"+e.Message+"\n"+LocalDesk.Join(messages);
                }
            }
            return LocalDesk.Join(messages);
        }
        var list=a.Get("list","list_id");
        if(a.Get("view") is "listas" or "lists"||list!=""&&list!="@default")
        {
            var groups=await Pages(lists+"?maxResults=100","items",token);
            if(a.Get("view") is "listas" or "lists")return LocalDesk.Join(groups.Select(g=>S(g,"title")+"  ["+Identifier(g)+"]"));
            list=Identifier(LocalDesk.Pick(groups,list,Identifier,x=>S(x,"title"),"lista de Google"));
        }
        if(list=="")list="@default";
        string baseUrl=Tasks+"/lists/"+Code(list)+"/tasks";
        static string Caption(JsonObject task)=>(S(task,"status")=="completed"?"☑ ":"☐ ")+S(task,"title")+"  ["+Identifier(task)+"]"+
            (S(task,"due").Length>=10?" · "+S(task,"due")[..10]:"")+"\n"+S(task,"notes");
        JsonObject Changes()
        {
            var patch=new JsonObject();
            if(a.Has("title"))patch["title"]=a.Need("title");
            if(a.Flag("clear_notes")&&a.Has("notes"))throw new InvalidOperationException("Elige reemplazar o borrar las notas.");
            if(a.Present("notes")||a.Flag("clear_notes"))patch["notes"]=a.Flag("clear_notes")?"":a.Get("notes");
            if(a.Present("due"))
            {
                var date=a.Get("due");
                if(date=="")patch["due"]=null;
                else patch["due"]=LocalDesk.TaskDateString(date,TaskDate)+"T00:00:00.000Z";
            }
            return patch;
        }
        if(id is "googletasks_add" or "googletasks_card_add")
        {
            var change=Changes();a.Need("title");
            var result=await Api(HttpMethod.Post,baseUrl,change,token);
            string location=baseUrl+"/"+Identifier(result);
            access.LastTask=new(LocalDesk.Id(),Identifier(result),"Eliminar la tarea recién creada · "+S(result,"title"),async (c,t)=>{
                await c.Api(HttpMethod.Delete,location,null,t,S(result,"etag"));return "Se quitó la tarea de Google.";
            });
            return Caption(result);
        }
        var rows=await Pages(baseUrl+"?maxResults=100&showHidden=true&showCompleted=true&showDeleted=false","items",token);
        if(id is "googletasks_show" or "googletasks_read" or "googletasks_next" or "googletasks_card_sync" or "googletasks_card_sort")
        {
            var type=LocalDesk.TaskView(a);
            var sort=LocalDesk.TaskSort(a);
            if(sort is "priority" or "prioridad")throw new InvalidOperationException("La prioridad solo existe en el espacio local.");
            var active=rows.Where(x=>type switch{
                "completed" or "hechas"=>S(x,"status")=="completed",
                "hoy" or "today"=>S(x,"status")!="completed"&&S(x,"due").StartsWith(TaskDate.ToString("yyyy-MM-dd")),
                "overdue" or "vencidas"=>S(x,"status")!="completed"&&S(x,"due").Length>=10&&string.CompareOrdinal(S(x,"due")[..10],TaskDate.ToString("yyyy-MM-dd"))<0,
                _=>S(x,"status")!="completed"||id!="googletasks_next"&&(type is "all" or "todos"||a.Flag("include_completed",id!="googletasks_show"))});
            var sorted=active.OrderBy(x=>sort switch{"title" or "titulo"=>S(x,"title"),"manual" or "orden"=>S(x,"position"),_=>S(x,"due")==""?"9999":S(x,"due")});
            return LocalDesk.Join(sorted.Take(id=="googletasks_next"?1:500).Select(Caption));
        }
        if(id=="googletasks_complete"&&a.Has("scope"))
        {
            string scope=a.Option("scope","selected","one","selected","tasks","task","all","list","today","overdue","pending","completed");
            if(scope is "all" or "list" or "today" or "overdue" or "pending" or "completed")
            {
                if(a.Has("task")||scope=="list"&&!a.Has("list"))throw new InvalidOperationException("Alcance incompatible con la tarea o lista.");
                string today=TaskDate.ToString("yyyy-MM-dd");
                bool done=a.Flag("done",true);
                var group=rows.Where(r=>(S(r,"status")=="completed")!=done&&(scope switch{
                    "today"=>S(r,"due").StartsWith(today),"overdue"=>S(r,"due").Length>=10&&string.CompareOrdinal(S(r,"due")[..10],today)<0,
                    "completed"=>S(r,"status")=="completed","pending"=>S(r,"status")!="completed",_=>true
                })).ToArray();
                if(group.Length is 0 or >10)throw new InvalidOperationException("Acota el alcance a entre 1 y 10 cambios en la lista de Google.");
                var batch=new JsonArray();foreach(var row in group)batch.Add(Identifier(row));
                return await TaskList(id,new Args(new JsonObject{["list"]=list,["tasks"]=batch,["done"]=done}),token);
            }
        }
        var current=LocalDesk.Pick(rows,a.Need("task","task_id"),Identifier,x=>S(x,"title"),"tarea de Google");
        string link=baseUrl+"/"+Identifier(current);
        if(id=="googletasks_delete")
        {
            await Confirm("Eliminar tarea de Google",Caption(current)+"\nLa eliminación en Google no se deshace desde Órbita.",token);
            await Api(HttpMethod.Delete,link,null,token,S(current,"etag"));access.LastTask=null;
            return "Tarea eliminada de Google.";
        }
        var data=Changes();
        if(a.Get("move_to") is {Length:>0} destination)
        {
            if(data.Count!=0||a.Has("append_notes"))throw new InvalidOperationException("Mueve la tarea por separado de otras modificaciones.");
            var groups=await Pages(lists+"?maxResults=100","items",token);
            var picked=LocalDesk.Pick(groups,destination,Identifier,x=>S(x,"title"),"lista de destino");
            var dest=Identifier(picked);
            if(dest==list)throw new InvalidOperationException("Elige otra lista de destino.");
            await Confirm("Mover tarea de Google",Caption(current)+"\nDestino · "+S(picked,"title")+" ["+dest+"]\nNo se podrá deshacer desde Órbita.",token);
            var moved=await Api(HttpMethod.Post,link+"/move?destinationTasklist="+Url(dest),null,token,S(current,"etag"));
            access.LastTask=null;
            return "Tarea movida · "+Caption(moved);
        }
        if(id is "googletasks_complete" or "googletasks_card_toggle")
        {
            bool done=a.Flag("done",id=="googletasks_complete"||S(current,"status")!="completed");
            data["status"]=done?"completed":"needsAction";
            if(!done)data["completed"]=null;
        }
        if(a.Get("append_notes") is {Length:>0} note)data["notes"]=((data.ContainsKey("notes")?S(data,"notes"):S(current,"notes"))+"\n"+note).Trim();
        if(data.Count==0)throw new InvalidOperationException("Indica el cambio de la tarea.");
        var revert=new JsonObject();
        foreach(var pair in data)revert[pair.Key]=current[pair.Key]?.DeepClone();
        if(data.ContainsKey("status"))revert["completed"]=current["completed"]?.DeepClone();
        await Confirm("Actualizar tarea de Google",Caption(current)+"\n\n"+data,token);
        var response=await Api(HttpMethod.Patch,link,data,token,S(current,"etag"));
        access.LastTask=new(LocalDesk.Id(),Identifier(current),"Restaurar "+S(current,"title"),async (c,t)=>
            Caption(await c.Api(HttpMethod.Patch,link,revert,t,S(response,"etag"))));
        return Caption(response);
    }
}
