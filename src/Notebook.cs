namespace Orbita;

internal sealed partial class Agent
{
    internal static string NotePath(string folder,string name)
    {
        var title=name.Trim(' ','.','«','»','"','“','”');
        if(title.EndsWith(".md",StringComparison.OrdinalIgnoreCase))title=title[..^3];
        if(title.Length is <1 or >105 || title.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
           Regex.IsMatch(title,@"(?i)^(?:aux|con|nul|prn|com\d|lpt\d)(?:\.|$)") ||
           title.EndsWith('.') || title.EndsWith(' '))throw new InvalidOperationException("Escribe un título sencillo sin rutas.");
        var dir=new DirectoryInfo(folder);
        if(!dir.Exists||dir.FullName.StartsWith(@"\\")||dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("Elige una carpeta local disponible para tus notas.");
        string path=Path.Combine(dir.FullName,title+".md");
        if(File.Exists(path)&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("Elige un archivo de notas directo.");
        return path;
    }
    private async Task<string?> Notebook(string input,string key,CancellationToken token)
    {
        if(!Regex.IsMatch(key,@"^(?:mis notas$|lista (?:mis )?notas$|busca en (?:mis )?notas |lee la nota |abre la nota |crea (?:una |la )?nota |agrega a la nota |anade a la nota |estado de mis notas$)"))return null;
        var folder=profile.Notebook;
        if(string.IsNullOrEmpty(folder))throw new InvalidOperationException("Elige una carpeta para tus notas Markdown en Conexiones.");
        PrivateResult=true;
        string Validate(string title)
        {
            if(profile.Notebook!=folder)throw new InvalidOperationException("Cambió la carpeta de notas.");
            token.ThrowIfCancellationRequested();
            return NotePath(folder,title);
        }
        Validate("Prueba");
        if(key=="estado de mis notas")return "Carpeta de notas disponible · "+folder;
        if(key.StartsWith("lista ")||key=="mis notas"||key.StartsWith("busca "))
        {
            var term=Regex.Replace(key,"^(?:busca en (?:mis )?notas )?","").Trim();
            if(!key.StartsWith("busca "))term="";
            var hits=await Task.Run(()=>{
                var list=new List<string>();
                foreach(var path in Directory.EnumerateFiles(folder,"*.md",new EnumerationOptions{AttributesToSkip=FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.System}).Take(1500))
                {
                    token.ThrowIfCancellationRequested();
                    var title=Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        if(term=="" || TextUtil.Key(title).Contains(term) || TextUtil.Key(Library.Read(path,48000)).Contains(term))
                            list.Add(title);
                    }
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException){}
                    if(list.Count>=50)break;
                }
                return list;
            },token);
            Validate("Prueba");
            return hits.Count==0?"No encontré notas.":string.Join("\n",hits);
        }
        string spec=Regex.Replace(input.Trim(),@"(?i)^(?:lee la nota |abre la nota |crea (?:una |la )?nota |agrega a la nota |a[nñ]ade a la nota )","").Trim();
        if(key.StartsWith("lee ")||key.StartsWith("abre "))
        {
            var note=Validate(spec);
            if(!File.Exists(note))return "No encontré esa nota en la carpeta elegida.";
            var data=await Task.Run(()=>Library.Read(note,24000),token);
            Validate(spec);
            return Draft=data;
        }
        int split=spec.IndexOf(':');
        if(split<1||string.IsNullOrWhiteSpace(spec[(split+1)..]))
            throw new InvalidOperationException("Separa título y texto con dos puntos, por ejemplo «Crea nota Ideas: preparar un guion».");
        string title=spec[..split].Trim();
        string dest=Validate(title);
        bool append=!key.StartsWith("crea ");
        if(append && !File.Exists(dest))throw new InvalidOperationException("La nota no existe.");
        if(!append && File.Exists(dest))throw new InvalidOperationException("Ya existe esa nota. Usa «Agrega a la nota» con el mismo título.");
        var stamp=append?File.GetLastWriteTimeUtc(dest):default;
        var body=await view.Review(new(append?"Añadir a la nota":"Crear nota Markdown",dest,spec[(split+1)..].Trim(),true,"Guardar",VoiceAllowed:true),token);
        Validate(title);
        if(append && (!File.Exists(dest)||File.GetLastWriteTimeUtc(dest)!=stamp))throw new InvalidOperationException("La nota cambió mientras la revisabas.");
        await using(var output=new FileStream(dest,append?FileMode.Open:FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            if(append)output.Seek(0,SeekOrigin.End);
            var bytes=Encoding.UTF8.GetBytes((append?Environment.NewLine:"")+body.Trim()+Environment.NewLine);
            token.ThrowIfCancellationRequested();
            await output.WriteAsync(bytes);
        }
        return (append?"Actualicé la nota «":"Creé la nota «")+title+"».";
    }
}
