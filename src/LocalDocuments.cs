using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Orbita;

internal record Paper(string Id,string Title,string Body,DateTime Changed,string Font="Calibri",int Size=11,int Spacing=115,int Indent=0);
internal record PaperChange(string Id,string Document,Paper? Original);
internal sealed partial class LocalDesk
{
    public List<Paper> Papers {get;set;}=[];
    public string OpenPaper {get;set;}="";
    public List<PaperChange> PaperHistory {get;set;}=[];
    public static int UniquePosition(string body,string fragment)
    {
        int i=body.IndexOf(fragment,StringComparison.Ordinal);
        if(fragment.Length==0 || i<0)throw new InvalidOperationException("El texto indicado no aparece en el documento.");
        if(body.IndexOf(fragment,i+1,StringComparison.Ordinal)>=0)throw new InvalidOperationException("El fragmento aparece varias veces. Incluye más contexto.");
        return i;
    }
    public static int InsertPosition(string body,Args a)
    {
        a.Exclusive("after","before","position");
        if(a.Get("after") is {Length:>0} after)return UniquePosition(body,after)+after.Length;
        if(a.Get("before") is {Length:>0} before)return UniquePosition(body,before);
        string spec=TextUtil.Key(a.Get("position"));
        if(spec is "inicio" or "start")return 0;
        if(spec is "end" or "fin" or "")return body.Length;
        int index=a.Number("position",0,0,body.Length);
        if(index<body.Length&&char.IsLowSurrogate(body[index]))throw new InvalidOperationException("La posición divide un carácter.");
        return index;
    }
    public static string FormatText(string text,Args a)
    {
        if(a.Flag("tidy"))text=string.Join("\n",text.ReplaceLineEndings("\n").Split('\n').Select(s=>Regex.Replace(s.Trim(),@"[ \t]+"," ")));
        if(a.Get("blank_lines") is {Length:>0})text=Regex.Replace(text.ReplaceLineEndings("\n"),@"\n{2,}",new string('\n',a.Number("blank_lines",1,0,6)+1));
        return text;
    }
    internal static string FileAction(Args a)=>a.Option("action","open","open","abrir","read","leer","download","guardar","descargar") switch{
        "download" or "guardar" or "descargar"=>"googledocs_download",_=>"googledocs_open"};
    internal static string ExportFolder(Args a)
    {
        string path=a.Get("folder");
        if(path=="")return "";
        if(!Regex.IsMatch(path,@"^[A-Za-z]:[\\/]")||!Directory.Exists(path))
            throw new InvalidOperationException("Elige una carpeta local existente con su ruta completa.");
        return Path.GetFullPath(path);
    }
    internal static string InsertBody(string body,Args a,int at)
    {
        string value=a.Need("text");
        if(a.Flag("inline"))return value;
        if(at>0&&body[at-1]!='\n'&&!value.StartsWith('\n'))value="\n"+value;
        if(at<body.Length&&body[at]!='\n'&&!value.EndsWith('\n'))value+="\n";
        return value;
    }
    internal async Task<string> DocumentsAsync(string id,Args a,string material,Func<string,string,Task> accept,
        Func<string,string,Task<string>> ask,IAssistantView view,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string key=a.Get("document","doc_id","file_id");
        if(key==""&&id is not ("googledocs_card_undo" or "googledocs_undo")&&Papers.Any(x=>x.Id==OpenPaper))key=OpenPaper;
        if(id=="googledocs_find")
        {
            string query=TextUtil.Key(a.Get("query"));
            int days=a.Number("days",0,0,36500);
            return Join(Papers.Where(x=>(days==0||x.Changed>=DateTime.Now.AddDays(-days)) &&
                TextUtil.Key(x.Title+"\n"+x.Body).Contains(query)).OrderByDescending(x=>x.Changed).Select(x=>$"{x.Title} · {x.Changed:g}  [{x.Id}]"));
        }
        if(id is "googledocs_card_undo" or "googledocs_undo")
        {
            var target=key==""?"":Pick(Papers,key,x=>x.Id,x=>x.Title,"documento").Id;
            if(a.Has("edit_id"))target=PaperHistory.SingleOrDefault(x=>x.Id==a.Get("edit_id"))?.Document
                ??throw new InvalidOperationException("No existe esa edición local.");
            var change=PaperHistory.LastOrDefault(x=>target==""||target==x.Document)??throw new InvalidOperationException("No hay cambios recientes.");
            if(a.Get("edit_id") is {Length:>0} rev && rev!=change.Id)throw new InvalidOperationException("El documento tiene cambios más recientes.");
            var current=Papers.Single(x=>x.Id==change.Document);
            await accept("Deshacer en «"+current.Title+"»",change.Original?.Body??"Se quitará el documento recién creado.");
            token.ThrowIfCancellationRequested();
            if(!Papers.Contains(current)||PaperHistory.LastOrDefault(x=>x.Document==change.Document)!=change)
                throw new InvalidOperationException("El documento cambió durante la revisión.");
            if(change.Original!=null)Papers[Papers.IndexOf(current)]=change.Original;
            else Papers.Remove(current);
            PaperHistory.Remove(change);
            if(OpenPaper==current.Id&&change.Original==null)OpenPaper="";
            return "Se deshizo el último cambio del documento.";
        }
        Paper? original=id=="googledocs_new"?null:Pick(Papers,key,x=>x.Id,x=>x.Title,"documento");
        var p=original??new Paper(Id(),a.Need("title").Limit(220),a.Get("content") is {Length:>0} input?input:material,DateTime.Now);
        bool cardCopy=id=="googledocs_card_file"&&TextUtil.Key(a.Get("action"))=="guardar en orbita";
        if(id=="googledocs_card_file")id=cardCopy?"googledocs_download":FileAction(a);
        var body=p.Body;
        switch(id)
        {
            case "googledocs_read":case "googledocs_open":case "googledocs_card_open":
                if(id!="googledocs_read")OpenPaper=p.Id;
                return body.Length>0?body:"Documento vacío · "+p.Title;
            case "googledocs_new":break;
            case "googledocs_rename":p=p with{Title=a.Need("new_title").Limit(220)};break;
            case "googledocs_download":
                string kind=TextUtil.Key(a.Get("format"));
                if(kind=="")kind="docx";
                if(kind is not ("txt" or "md" or "docx"))throw new InvalidOperationException("Elige DOCX, TXT o MD.");
                bool inApp=cardCopy||TextUtil.Key(a.Get("folder"))=="orbita";
                string folder=inApp?"":ExportFolder(a);
                var bytes=kind=="docx"?await Task.Run(()=>WordFile.Create(p),token):Encoding.UTF8.GetBytes(body);
                if(inApp)
                {
                    if(!Path.IsPathFullyQualified(view.ExportRoot))throw new InvalidOperationException("Falta el destino de exportación.");
                    string filename="Documento-"+Guid.NewGuid().ToString("N")+"."+kind;
                    var review=new Proposal("Exportar "+kind.ToUpperInvariant()+" sin cifrar","Exportaciones de Órbita en este equipo",
                        $"Crear una copia de «{p.Title}» fuera del diario cifrado. Sin reemplazar archivos.",Accept:"Guardar copia",
                        VoiceAllowed:VoiceDialog.CanSpeak(new("Contenido",p.Title,body,VoiceAllowed:true)));
                    await view.Review(review,token);
                    token.ThrowIfCancellationRequested();
                    if(!Papers.Contains(p))throw new InvalidOperationException("Cambió el documento. Vuelve a revisarlo.");
                    var destination=Directory.CreateDirectory(Path.Combine(view.ExportRoot,"Exportaciones"));
                    if((destination.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("La carpeta es un enlace.");
                    string file=Path.Combine(destination.FullName,filename);
                    await LocalExport.Write(file,kind,bytes,false,token);
                    return "Copia local de "+p.Title+" · "+file;
                }
                await view.ExportFile(p.Title,kind,bytes,token,folder);
                return "Documento exportado · "+p.Title+"."+kind;
            case "googledocs_insert":
                int at=InsertPosition(body,a);
                body=body.Insert(at,InsertBody(body,a,at));break;
            case "googledocs_delete":
                string remove=a.Need("passage");body=body.Remove(UniquePosition(body,remove),remove.Length);break;
            case "googledocs_polish":
                var old=a.Get("original") is {Length:>0} oldText?oldText:body;
                int pos=UniquePosition(body,old);
                a.Exclusive("replacement","instruction");
                var replacement=a.Get("replacement");
                if(replacement=="")replacement=await ask("Devuelve solo el texto mejorado. "+a.Get("instruction"),old);
                if(string.IsNullOrWhiteSpace(replacement))throw new InvalidOperationException("La revisión no devolvió texto.");
                body=body.Remove(pos,old.Length).Insert(pos,replacement);break;
            case "googledocs_format":
                var batch=a.Rows("changes");
                if(batch.Length>30)throw new InvalidOperationException("Usa hasta 30 cambios por documento.");
                foreach(var change in batch.Append(a))
                {
                    if(change!=a)
                    {
                        change.Only("font","font_size","line_spacing","first_line_indent","tidy","blank_lines","original","replacement");
                        if(change.Has("original")||change.Has("replacement"))
                        {
                            string prior=change.Need("original");
                            int location=UniquePosition(body,prior);
                            body=body.Remove(location,prior.Length).Insert(location,change.Need("replacement"));
                        }
                    }
                    body=FormatText(body,change);
                    p=p with{Font=change.Get("font") is {Length:>0} font?font.Limit(60):p.Font,Size=change.Number("font_size",p.Size,6,96),
                        Spacing=change.Number("line_spacing",p.Spacing,80,400),Indent=change.Number("first_line_indent",p.Indent,0,144)};
                }
                if(p==original&&body==p.Body)throw new InvalidOperationException("El formato solicitado no produce cambios.");
                break;
            default:throw new InvalidOperationException("Acción de documento no admitida.");
        }
        if(original==null&&Papers.Count>=500)throw new InvalidOperationException("Se alcanzó el límite de documentos locales.");
        if(body.Length>40000||Papers.Sum(x=>x.Body.Length)-(original?.Body.Length??0)+body.Length>2000000)
            throw new InvalidOperationException("Límite de texto local alcanzado. Exporta el material o reduce el documento.");
        p=p with{Body=body,Changed=DateTime.Now};
        string summary=$"{p.Title} · {p.Font}, {p.Size} pt · interlineado {p.Spacing}% · sangría {p.Indent} pt\n\n"+body;
        if(a.Get("label","summary") is {Length:>0} label)summary=label.Limit(240)+"\n"+summary;
        await accept(original==null?"Crear documento":"Actualizar «"+original.Title+"»",summary);
        token.ThrowIfCancellationRequested();
        if(original!=null&&!Papers.Contains(original))throw new InvalidOperationException("Cambió el documento durante la revisión.");
        OpenPaper=p.Id;
        if(original==null)Papers.Add(p);
        else Papers[Papers.IndexOf(original)]=p;
        string edit=Id();
        PaperHistory.Add(new(edit,p.Id,original));
        if(PaperHistory.Count>30)PaperHistory.RemoveAt(0);
        return $"Documento local · {p.Title}  [{p.Id}] · edición {edit}\n\n{body}";
    }
}

internal static class WordFile
{
    public static byte[] Create(Paper paper)
    {
        using var data=new MemoryStream();
        using(var zip=new ZipArchive(data,ZipArchiveMode.Create,true))
        {
            void Xml(string name,XElement root)
            {
                using var stream=zip.CreateEntry(name).Open();
                new XDocument(root).Save(stream,SaveOptions.DisableFormatting);
            }
            XNamespace types="http://schemas.openxmlformats.org/package/2006/content-types";
            XNamespace rel="http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            Xml("[Content_Types].xml",new(types+"Types",
                new XElement(types+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types+"Override",new XAttribute("PartName","/word/document.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"))));
            Xml("_rels/.rels",new(rel+"Relationships",new XElement(rel+"Relationship",new XAttribute("Id","rId1"),
                new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),new XAttribute("Target","word/document.xml"))));
            var body=new XElement(w+"body");
            foreach(var line in paper.Body.ReplaceLineEndings("\n").Split('\n'))
                body.Add(new XElement(w+"p",
                    new XElement(w+"pPr",new XElement(w+"spacing",new XAttribute(w+"line",paper.Spacing*240/100),new XAttribute(w+"lineRule","auto")),
                        new XElement(w+"ind",new XAttribute(w+"firstLine",paper.Indent*20))),
                    new XElement(w+"r",new XElement(w+"rPr",new XElement(w+"rFonts",new XAttribute(w+"ascii",paper.Font),new XAttribute(w+"hAnsi",paper.Font)),
                        new XElement(w+"sz",new XAttribute(w+"val",paper.Size*2))),
                        new XElement(w+"t",new XAttribute(XNamespace.Xml+"space","preserve"),line))));
            Xml("word/document.xml",new(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),body));
        }
        return data.ToArray();
    }
}

internal static class LocalExport
{
    public static async Task Write(string file,string type,byte[] bytes,bool overwrite,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(type is not ("docx" or "pdf" or "txt" or "md" or "rtf" or "html")||
            !Path.GetExtension(file).Equals("."+type,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La extensión no coincide.");
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,8192,true);
        try
        {
            await using(stream)
            {
                await stream.WriteAsync(bytes,token);
                await stream.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,file,overwrite);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

internal partial class MainWindow
{
    string IAssistantView.ExportRoot=>vault.Folder;
    public async Task ExportFile(string name,string type,byte[] bytes,CancellationToken token,string folder="")
    {
        if(testing||type is not ("docx" or "pdf" or "txt" or "md" or "rtf" or "html"))throw new InvalidOperationException("Formato de archivo no disponible.");
        var clean=new string(name.Where(c=>!Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim(' ','.').Limit(90);
        var picker=new SaveFileDialog{FileName=clean.Length==0?"Documento":clean,Filter=type.ToUpperInvariant()+"|*."+type,DefaultExt="."+type,AddExtension=true,OverwritePrompt=true};
        if(folder!="")picker.InitialDirectory=folder;
        token.ThrowIfCancellationRequested();
        ShowPanel();
        if(picker.ShowDialog(this)!=true)throw new OperationCanceledException();
        await LocalExport.Write(picker.FileName,type,bytes,true,token);
    }
}
