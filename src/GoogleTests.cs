using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class WorkspaceTransport:HttpMessageHandler
    {
        internal const string DocId="documento_de_prueba_123456";
        internal int Requests;
        internal int Writes;
        internal int Refresh;
        internal string Revision="";
        internal bool Conflict;
        internal bool Stale;
        internal bool Denied;
        internal List<string> Calls=[];
        internal List<string> Payloads=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var uri=req.RequestUri!;
            var path=uri.AbsolutePath;
            string body=req.Content==null?"":await req.Content.ReadAsStringAsync(token);
            HttpResponseMessage Reply(object data)=>new(HttpStatusCode.OK){Content=JsonContent.Create(data)};
            if(uri.Host=="oauth2.googleapis.com"&&path=="/token")
            {
                Refresh++;
                if(!body.Contains("grant_type=refresh_token"))throw new InvalidDataException("Solicitud de acceso inesperada.");
                return Reply(new{access_token="sesion-simulada",expires_in=3500});
            }
            if(req.Headers.Authorization?.Parameter!="sesion-simulada")throw new InvalidOperationException("Falta la autorización de prueba.");
            Requests++;
            Calls.Add(req.Method+" "+path);
            Payloads.Add(body);
            if(Denied)return new(HttpStatusCode.Forbidden);
            if(req.Method!=HttpMethod.Get)Writes++;
            var row=new{id="uno",title="Ensayar",notes="Sin ruido",status="needsAction",etag="\"anterior\""};
            if(uri.Host=="tasks.googleapis.com")
            {
                if(path=="/tasks/v1/users/@me/lists")
                    return req.Method==HttpMethod.Get?Reply(new{items=new[]{new{id="principal",title="Principal"}}}):Reply(new{id="nueva",title="Secundaria"});
                if(path is "/tasks/v1/lists/@default/tasks" or "/tasks/v1/lists/principal/tasks")
                {
                    if(req.Method==HttpMethod.Get)return Reply(new{items=new[]{row}});
                    if(req.Method==HttpMethod.Post)return Reply(new{id="dos",title="Repasar",etag="\"nuevo\""});
                }
                if(path.EndsWith("/tasks/uno/move")&&req.Method==HttpMethod.Post&&req.Headers.IfMatch.Count==1&&
                    uri.Query=="?destinationTasklist=principal"&&req.Content==null)return Reply(row);
                if(path.EndsWith("/tasks/uno")||path.EndsWith("/tasks/dos"))
                {
                    if(req.Headers.IfMatch.Count!=1)throw new InvalidOperationException("Falta la condición de versión de tarea.");
                    if(Conflict)return new(HttpStatusCode.PreconditionFailed);
                    if(req.Method==HttpMethod.Delete)return new(HttpStatusCode.NoContent);
                    if(req.Method==HttpMethod.Patch)return Reply(new{id="uno",title="Ensayar",notes="Actualizado",status="completed",etag="\"editado\""});
                }
            }
            if(uri.Host=="www.googleapis.com")
            {
                if(path=="/drive/v3/files"&&req.Method==HttpMethod.Get)
                    return Reply(new{files=new[]{new{id=DocId,name="Ensayo"}}});
                if(path=="/drive/v3/files/"+DocId+"/export")
                    return new(HttpStatusCode.OK){Content=new ByteArrayContent(WordFile.Create(new("doc","Ensayo","Texto",DateTime.Now)))};
                if(path=="/drive/v3/files/"+DocId && req.Method==HttpMethod.Patch)return Reply(new{id=DocId});
            }
            if(uri.Host=="docs.googleapis.com")
            {
                if(req.Method==HttpMethod.Post&&path=="/v1/documents")return Reply(new {documentId=DocId,title="Nuevo",revisionId="r1"});
                if(req.Method==HttpMethod.Get&&path=="/v1/documents/"+DocId)
                    return Reply(new{documentId=DocId,title="Ensayo",revisionId=Stale?"r2":"r1",body=new{content=new object[]{
                        new{sectionBreak=new{}},new{paragraph=new{elements=new[]{new{startIndex=1,textRun=new{content="Hola Perú\n"}}}}}}}});
                if(req.Method==HttpMethod.Post&&path=="/v1/documents/"+DocId+":batchUpdate")
                {
                    var obj=JsonNode.Parse(body)!;
                    Revision=obj["writeControl"]!["requiredRevisionId"]!.ToString();
                    if(Conflict)return new(HttpStatusCode.Conflict);
                    if(obj["requests"]?.AsArray().Count is not >0)throw new InvalidDataException();
                    return Reply(new{writeControl=new{requiredRevisionId="r2"}});
                }
            }
            throw new InvalidDataException("Ruta de prueba inesperada "+path);
        }
    }
    private static async Task TestGoogle()
    {
        string uri=GoogleAccess.LoginUri("cliente-simulado","prueba","http://127.0.0.1:5061/",new string('a',64));
        var query=System.Web.HttpUtility.ParseQueryString(new Uri(uri).Query);
        Check("Google · enlace de escritorio, acceso acotado y sin navegador",uri.StartsWith("https://accounts.google.com/")&&
            query["code_challenge_method"]=="S256"&&query["scope"]==string.Join(" ",GoogleAccess.Scopes)&&query["state"]=="prueba"&&!uri.Contains(new string('a',64)));
        Check("Google · devolver código solo con estado esperado",GoogleAccess.AcceptCallback("GET /?state=prueba&code=ejemplo HTTP/1.1","prueba")=="ejemplo"&&
            GoogleAccess.AcceptCallback("GET /?state=otro&code=ejemplo HTTP/1.1","prueba")==null);
        var token=CancellationToken.None;
        foreach(var tool in Operation.All.Values.Where(x=>x.Cloud))
        {
            var account=new GoogleAccess{Refresh="solo-prueba",Client="prueba"};
            var transport=new WorkspaceTransport();
            var view=new Simulation();
            using var remote=new GoogleWorkspace(account,view,()=>true,transport);
            Task<string> Run(string name,object data)=>remote.Run(name,Args.Parse(Operation.All[name],JsonSerializer.Serialize(data)),token);
            try
            {
                string id=tool.Id;
                object args=Example(id);
                const string doc=WorkspaceTransport.DocId;
                if(tool.Group=="googledocs" && id is not ("googledocs_new" or "googledocs_find" or "googledocs_card_open" or "googledocs_card_file" or "googledocs_card_undo"))
                {
                    var payload=JsonSerializer.SerializeToNode(args)!.AsObject();
                    payload["document"]=doc;
                    args=payload;
                }
                if(id.EndsWith("_undo"))
                {
                    if(tool.Group=="googledocs")await Run("googledocs_insert",new{document=doc,text="Texto"});
                    else await Run("googletasks_add",new{title="Repasar"});
                    args=new{};
                }
                if(id=="googledocs_card_open")args=new{doc_id=doc};
                if(id=="googledocs_card_file")args=new{file_id=doc,action="open"};
                var result=await Run(id,args);
                string last=transport.Payloads.Last();
                bool passed=id switch{
                    "googledocs_find"=>result.Contains("Ensayo"),
                    "googledocs_card_open" or "googledocs_open" or "googledocs_card_file" or "googledocs_read"=>result.Contains("Hola Perú"),
                    "googledocs_new"=>transport.Writes==2&&last.Contains("Inicio")&&transport.Revision=="r1",
                    "googledocs_format"=>last.Contains("updateTextStyle")&&last.Contains("Arial"),
                    "googledocs_polish"=>last.Contains("deleteContentRange")&&last.Contains("Saludos"),
                    "googledocs_delete"=>last.Contains("deleteContentRange")&&last.Contains("\"startIndex\":6"),
                    "googledocs_insert"=>last.Contains("mundo")&&transport.Revision=="r1",
                    "googledocs_rename"=>transport.Calls.Last().StartsWith("PATCH /drive/")&&last.Contains("Otra"),
                    "googledocs_download"=>view.SavedFormat=="docx"&&view.Saved?.Length>100,
                    "googledocs_undo" or "googledocs_card_undo"=>transport.Revision=="r2"&&transport.Writes==2,
                    "googletasks_card_toggle" or "googletasks_complete"=>last.Contains("completed"),
                    "googletasks_update"=>last.Contains("Nuevo")&&last.Contains("ruido"),
                    "googletasks_delete"=>transport.Calls.Last().StartsWith("DELETE ")&&view.Count==2,
                    "googletasks_add" or "googletasks_card_add"=>last.Contains("2026-12-29T00:00:00.000Z")&&transport.Writes==1,
                    "googletasks_new_list"=>last.Contains("Secundaria")&&transport.Writes==1,
                    "googletasks_undo" or "googletasks_card_undo"=>transport.Writes==2&&transport.Calls.Last().StartsWith("DELETE "),
                    _=>result.Contains("Ensayar")&&transport.Writes==0
                };
                bool success=passed&&transport.Refresh==1&&view.Count>=1;
                if(success)googleProof.Add(id);
                else if(evidence.ContainsKey(id))evidence[id][2]="FALLO";
                Check("Google simulado · "+id,success);
            }
            catch(Exception e){Check("Google simulado · "+tool.Id+" · "+e.Message.Limit(100),false);}
        }
        var account2=new GoogleAccess{Refresh="solo-prueba"};
        var fake=new WorkspaceTransport();
        var review=new Simulation {Accept=false};
        bool connected=true;
        using var google=new GoogleWorkspace(account2,review,()=>connected,fake);
        async Task<bool> Refuses()
        {
            try{await google.Run("googletasks_delete",new(new(){["task"]="uno"}),token);return false;}
            catch(Exception ex)when(ex is OperationCanceledException or InvalidOperationException){return true;}
        }
        Check("Google · rechazar antes de renovar la sesión",await Refuses()&&fake.Refresh==0 && fake.Requests==0);
        review.Accept=true;fake.Denied=true;
        Check("Google · sin escritura ante permiso denegado",await Refuses()&&fake.Writes==0);
        fake.Denied=false;fake.Conflict=true;
        Check("Google · sin reintento ante conflicto de versión",await Refuses()&&fake.Writes==1);
        fake.Conflict=false;
        review.OnReview=p=>{if(p.Title.StartsWith("Eliminar"))connected=false;};
        Check("Google · desconexión durante revisión",await Refuses()&&fake.Writes==1);
        review.OnReview=null;connected=true;fake.Conflict=true;
        bool rejected=false;
        try{await google.Run("googledocs_delete",new(new(){["document"]=WorkspaceTransport.DocId,["passage"]="Perú"}),token);}
        catch(InvalidOperationException){rejected=true;}
        Check("Google · documento cambiado sin segundo envío",rejected&&fake.Revision=="r1"&&fake.Writes==2);
        fake.Conflict=false;
        review.OnReview=p=>{if(p.Title.StartsWith("Renombrar"))fake.Stale=true;};
        rejected=false;
        try{await google.Run("googledocs_rename",new(new(){["document"]=WorkspaceTransport.DocId,["new_title"]="Otro"}),token);}
        catch(InvalidOperationException){rejected=true;}
        Check("Google · cancelar renombrado si cambió la revisión",rejected&&fake.Writes==2);
        review.OnReview=null;
        string moved=await google.Run("googletasks_update",new(new(){["task"]="uno",["move_to"]="Principal"}),token);
        Check("Google · mover entre listas con revisión",moved.Contains("Tarea movida")&&fake.Writes==3);
        int previous=review.Count;
        await google.Run("googletasks_add",Args.Parse(Operation.All["googletasks_add"],"""{"tasks":["Uno",{"title":"Dos"}]}"""),token);
        Check("Google · lote con autorización por tarea",fake.Writes==5&&review.Count==previous+3&&fake.Payloads.Last().Contains("Dos"));
        previous=review.Count;
        review.OnReview=p=>{if(p.Title.StartsWith("Tarea 2"))review.Accept=false;};
        var interrupted=await google.Run("googletasks_add",Args.Parse(Operation.All["googletasks_add"],"""{"tasks":["Tres","Cuatro"]}"""),token);
        Check("Google · lote interrumpido sin repetir cambios",fake.Writes==6&&review.Count==previous+3&&interrupted.Contains("1 de 2"));
    }
}
