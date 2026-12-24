using System.Net.Http;
using System.Text.Json.Nodes;

namespace Orbita;

internal sealed partial class GoogleWorkspace
{
    private async Task<List<JsonObject>> Files(string name,int days,CancellationToken token)
    {
        string q="trashed = false and mimeType = 'application/vnd.google-apps.document'";
        if(name!="")q+=" and name contains '"+name.Replace("\\","\\\\").Replace("'","\\'")+"'";
        if(days>0)q+=" and modifiedTime > '"+DateTime.UtcNow.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture)+"'";
        return await Pages(Drive+"?pageSize=100&fields=nextPageToken,files(id,name,modifiedTime)&orderBy=modifiedTime%20desc&q="+Url(q),"files",token);
    }
    internal static (string Text,bool Plain) Extract(JsonObject document)
    {
        var body=document["body"]?["content"] as JsonArray??throw new InvalidOperationException("El documento no tiene texto accesible.");
        var result=new StringBuilder();
        bool plain=true;
        foreach(var item in body.OfType<JsonObject>())
        {
            if(item["sectionBreak"]!=null)continue;
            if(item["paragraph"]?["elements"] is not JsonArray parts){plain=false;continue;}
            foreach(var element in parts.OfType<JsonObject>())
            {
                if(element["textRun"] is not JsonObject run){plain=false;continue;}
                if(element["startIndex"]?.GetValue<int>()!=result.Length+1)plain=false;
                result.Append(S(run,"content"));
            }
        }
        if(result.Length>0&&result[^1]=='\n')result.Length--;
        return (result.ToString(),plain);
    }
    private async Task<string> ApplyEdits(string identifier,string revision,List<object> requests,CancellationToken token)
    {
        if(revision.Length==0)throw new InvalidOperationException("Google no indicó una revisión. No se enviaron cambios.");
        var response=await Api(HttpMethod.Post,Docs+"/"+Code(identifier)+":batchUpdate",
            new{requests,writeControl=new{requiredRevisionId=revision}},token);
        return response["writeControl"]?["requiredRevisionId"]?.ToString()??"";
    }
    private static List<object> Replace(int at,int length,string added)
    {
        List<object> ops=[];
        if(length!=0)ops.Add(new {deleteContentRange=new{range=new{startIndex=at+1,endIndex=at+1+length}}});
        if(added!="")ops.Add(new {insertText=new {text=added,location=new {index=at+1}}});
        return ops;
    }
    private async Task<string> Document(string id,Args a,CancellationToken token)
    {
        if(id=="googledocs_find")
        {
            var files=await Files(a.Get("query"),a.Number("days",0,0,36500),token);
            return LocalDesk.Join(files.Select(f=>S(f,"name")+"  ["+Identifier(f)+"]"),"No encontré documentos compartidos con esta aplicación.");
        }
        if(id=="googledocs_new")
        {
            var doc=await Api(HttpMethod.Post,Docs,new{title=a.Need("title")},token);
            var code=Code(S(doc,"documentId"));
            access.LastDoc=null;
            string reply="Documento creado en Google · "+code;
            if(a.Get("content") is {Length:>0} newBody)
            {
                try{await ApplyEdits(code,S(doc,"revisionId"),Replace(0,0,newBody),token);}
                catch(Exception ex)when(ex is InvalidOperationException or HttpRequestException or OperationCanceledException)
                {throw new InvalidOperationException(reply+". No se confirmó el contenido. Revisa el documento antes de volver a crearlo.",ex);}
            }
            return reply;
        }
        string hint=a.Need("document","doc_id","file_id");
        var match=Regex.Match(hint,@"^https://docs\.google\.com/document/(?:u/\d+/)?d/([A-Za-z0-9_-]+)");
        string fileId;
        if(match.Success)fileId=Code(match.Groups[1].Value);
        else if(Regex.IsMatch(hint,@"^[A-Za-z0-9_-]{20,}$"))fileId=Code(hint);
        else fileId=Identifier(LocalDesk.Pick(await Files(hint,0,token),hint,Identifier,x=>S(x,"name"),"documento de Google"));
        if(id=="googledocs_card_file")id=LocalDesk.FileAction(a);
        if(id=="googledocs_download")
        {
            string format=TextUtil.Key(a.Get("format"));
            if(format=="")format="docx";
            string mime=format switch{"pdf"=>"application/pdf","docx"=>"application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "txt"=>"text/plain","md"=>"text/markdown","rtf"=>"application/rtf",_=>throw new InvalidOperationException("Elige TXT, DOCX, RTF, MD o PDF.")};
            var bytes=await Request(HttpMethod.Get,Drive+"/"+fileId+"/export?mimeType="+Url(mime),null,token);
            if(bytes.Length==0)throw new InvalidOperationException("El archivo recibido está vacío.");
            await view.ExportFile("Documento-"+fileId.Limit(16),format,bytes,token,LocalDesk.ExportFolder(a));
            return "Archivo de Google guardado.";
        }
        string source=Docs+"/"+fileId;
        var current=await Api(HttpMethod.Get,source,null,token);
        string title=S(current,"title"),rev=S(current,"revisionId");
        if(id=="googledocs_rename")
        {
            string newTitle=a.Need("new_title");
            await Confirm("Renombrar en Google Drive",title+" → "+newTitle,token);
            if(S(await Api(HttpMethod.Get,source,null,token),"revisionId")!=rev)throw new InvalidOperationException("Cambió el documento.");
            await Api(HttpMethod.Patch,Drive+"/"+fileId,new{name=newTitle},token);
            access.LastDoc=new(LocalDesk.Id(),fileId,"Recuperar el título "+title,async (c,t)=>{
                if(S(await c.Api(HttpMethod.Get,source,null,t),"title")!=newTitle)throw new InvalidOperationException("El título volvió a cambiar.");
                await c.Api(HttpMethod.Patch,Drive+"/"+fileId,new{name=title},t);return "Título restaurado.";
            });
            return "Título cambiado · "+newTitle;
        }
        var (body,plain)=Extract(current);
        if(id is "googledocs_read" or "googledocs_open" or "googledocs_card_open")
            return title+"\nhttps://docs.google.com/document/d/"+fileId+"/edit\n"+(plain?"":"Solo texto de párrafos. Puede faltar contenido complejo.\n")+body.Limit(40000);
        if(!plain)throw new InvalidOperationException("La estructura incluye tablas, imágenes u otros elementos. Solo se permite leer y exportar.");
        if(id=="googledocs_format")
        {
            if(body=="")throw new InvalidOperationException("No hay texto al que aplicar formato.");
            if(a.Has("changes")||a.Flag("tidy")||a.Has("blank_lines"))throw new InvalidOperationException("La limpieza de párrafos y los cambios en lote se hacen en el editor local.");
            object range=new {startIndex=1,endIndex=body.Length+1};
            var style=new Dictionary<string,object>();var paragraph=new Dictionary<string,object>();
            if(a.Get("font") is {Length:>0} font)style["weightedFontFamily"]=new{fontFamily=font};
            if(a.Has("font_size"))style["fontSize"]=new{magnitude=a.Number("font_size",11,6,96),unit="PT"};
            if(a.Has("line_spacing"))paragraph["lineSpacing"]=a.Number("line_spacing",115,80,400);
            if(a.Has("first_line_indent"))paragraph["indentFirstLine"]=new{magnitude=a.Number("first_line_indent",0,0,144),unit="PT"};
            List<object> changes=[];
            if(style.Count>0)changes.Add(new{updateTextStyle=new{range,textStyle=style,fields=string.Join(',',style.Keys)}});
            if(paragraph.Count>0)changes.Add(new{updateParagraphStyle=new{range,paragraphStyle=paragraph,fields=string.Join(',',paragraph.Keys)}});
            if(changes.Count==0)throw new InvalidOperationException("Indica tipografía, tamaño, interlineado o sangría.");
            await Confirm("Aplicar formato a todo el texto",title+"\n"+a.Json+"\nPara deshacer el formato usa el historial de Google Docs.",token);
            await ApplyEdits(fileId,rev,changes,token);
            access.LastDoc=null;
            return "Formato enviado a Google Docs.";
        }
        string removed="",inserted="";
        int position;
        if(id=="googledocs_insert")
        {
            position=LocalDesk.InsertPosition(body,a);
            inserted=LocalDesk.InsertBody(body,a,position);
        }
        else if(id is "googledocs_delete" or "googledocs_polish")
        {
            removed=id=="googledocs_delete"?a.Need("passage"):a.Need("original");
            position=LocalDesk.UniquePosition(body,removed);
            if(id=="googledocs_polish")
            {
                a.Exclusive("replacement","instruction");
                inserted=a.Need("replacement");
            }
        }
        else throw new InvalidOperationException("Operación no disponible en Google Docs.");
        inserted=inserted.ReplaceLineEndings("\n");
        await Confirm("Cambiar texto en "+title+" "+a.Get("label").Limit(100),$"Posición {position}\nEliminar\n{removed}\n\nInsertar\n{inserted}",token);
        var revision=await ApplyEdits(fileId,rev,Replace(position,removed.Length,inserted),token);
        access.LastDoc=revision==""?null:new(LocalDesk.Id(),fileId,"Restaurar el texto anterior en "+title+" sin recuperar estilos previos.",async (c,t)=>{
            await c.ApplyEdits(fileId,revision,Replace(position,inserted.Length,removed),t);
            return "Texto restaurado en Google Docs.";
        });
        return "Texto actualizado en Google Docs · "+title;
    }
}
