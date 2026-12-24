using System.Text.Json.Serialization;
using System.Buffers.Binary;

namespace Orbita;

internal sealed partial class LocalDesk
{
    private sealed record Upload(string Owner,string Name,string Mime,int Total,MemoryStream Bytes,long Last);
    [JsonIgnore] private readonly Dictionary<string,Upload> uploads=[];
    [JsonIgnore] private readonly Dictionary<string,(string Thread,Resource Item)> held=[];
    [JsonIgnore] internal int UploadCount=>uploads.Count;
    private static string FileName(string name)
    {
        if(name.Length is <1 or >160||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name is "." or "..")
            throw new InvalidOperationException("Indica solo el nombre del adjunto, sin ruta.");
        return name;
    }
    private void ForgetAttachments(string thread)
    {
        foreach(string k in held.Keys.Where(k=>held[k].Thread==thread).ToArray())held.Remove(k);
        foreach(var key in LastImages.Keys.Where(k=>k==thread||k.StartsWith(thread+"/")).ToArray())LastImages.Remove(key);
    }
    private Resource[] ResolveFiles(Resource? material,string[] names)
    {
        var attached=material?.Sources.ToArray()??[];
        if(names.Length==0)return attached;
        if(names.Length>Resource.Max)throw new InvalidOperationException("Hasta cuatro adjuntos por petición.");
        var chosen=new List<Resource>();
        foreach(string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var local=attached.Where(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(local.Length==0)
                local=held.TryGetValue(name,out var value)?[value.Item]:held.Values.Select(f=>f.Item).Distinct()
                    .Where(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(local.Length!=1)throw new InvalidOperationException("Adjunta el archivo o indica un identificador de carga único · "+name.Limit(80));
            chosen.Add(local[0]);
        }
        if(attached.Except(chosen).Any())throw new InvalidOperationException("Los nombres no coinciden con todos los adjuntos.");
        return chosen.ToArray();
    }
    internal void CacheFiles(string thread,string entry,Resource[] files,string uploadId="")
    {
        for(int i=0;i<files.Length;i++)
        {
            var data=files[i];
            if(data.Text.Length>100000||data.Picture?.Png.Length>3500000)continue;
            string slot=thread+"/"+entry+"/"+i;
            if(held.Count>=8)held.Remove(held.Keys.First());
            if(!held.Values.Any(v=>ReferenceEquals(v.Item,data)))held[uploadId==""?slot:uploadId]=(thread,data);
            if(data.Picture is not {} image)continue;
            while(LastImages.Count>6)LastImages.Remove(LastImages.Keys.First());
            if(i==0||!LastImages.ContainsKey(thread))LastImages[thread]=image.Png;
            LastImages[slot]=image.Png;
        }
    }
    private static Resource DecodeFile(string name,string mime,byte[] data)
    {
        if(mime=="image/png")
        {
            if(data.Length<32||!data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
                BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) is <1 or >3072||BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)) is <1 or >3072)
                throw new InvalidOperationException("PNG no válido o mayor de 3072 píxeles.");
            using var stream=new MemoryStream(data);
            using var bitmap=new System.Drawing.Bitmap(stream);
            return new(name,"",Vision.Encode(bitmap,new(0,0,bitmap.Width,bitmap.Height)));
        }
        if(mime is not ("text/plain" or "text/csv" or "text/markdown" or "application/json"))
            throw new InvalidOperationException("Carga texto UTF-8, CSV, Markdown, JSON o PNG. Para PDF y DOCX utiliza el clip.");
        string text;
        try{text=new UTF8Encoding(false,true).GetString(data);}
        catch(DecoderFallbackException){throw new InvalidOperationException("El texto no es UTF-8.");}
        if(text.Length>100000||text.Contains('\0'))throw new InvalidOperationException("Contenido de texto no válido o excesivo.");
        return new(name,text);
    }
    internal async Task<string> UploadFile(Args a,Resource? material,IAssistantView view,CancellationToken token)
    {
        var owner=HelperOf(a.Need("bot"));
        string key=a.Get("uploadId");
        if(key!=""&&(!Regex.IsMatch(key,@"^[A-Za-z0-9_-]{1,80}$")||held.ContainsKey(key)||Sent.Any(r=>r.Key=="upload/"+key)))
            throw new InvalidOperationException("El identificador es inválido o ya se completó la carga.");
        long now=Environment.TickCount64;
        foreach(var old in uploads.Keys.Where(k=>now-uploads[k].Last>600000).ToArray())uploads.Remove(old);
        Resource[] chosen;
        if(a.Has("chunk"))
        {
            if(material!=null||key=="")throw new InvalidOperationException("Para enviar fragmentos usa uploadId y quita el clip.");
            byte[] chunk;
            try{chunk=Convert.FromBase64String(a.Need("chunk"));}
            catch(FormatException){throw new InvalidOperationException("Fragmento Base64 inválido.");}
            int total=a.Number("total",0,1,1048576),offset=a.Number("offset",0,0,1048576);
            if(chunk.Length is <1 or >65536||offset+chunk.Length>total)
                throw new InvalidOperationException("Fragmento fuera de rango. Máximo 64 KiB por parte y 1 MiB en total.");
            if(!uploads.TryGetValue(key,out var partial))
            {
                if(offset!=0||uploads.Count>=3)throw new InvalidOperationException("Inicia en cero y usa hasta tres cargas parciales.");
                partial=new(owner.Id,FileName(a.Need("name")),a.Need("type").ToLowerInvariant(),total,new(),now);
            }
            if(partial.Owner!=owner.Id||partial.Total!=total||offset!=partial.Bytes.Length||
                a.Has("name")&&partial.Name!=a.Get("name")||a.Has("type")&&partial.Mime!=a.Get("type").ToLowerInvariant())
                throw new InvalidOperationException("Fragmento fuera de orden, repetido o de otro archivo.");
            partial.Bytes.Write(chunk);uploads[key]=partial with{Last=now};
            if(partial.Bytes.Length!=total)return $"Recibido en memoria · {partial.Bytes.Length}/{total} bytes.";
            uploads.Remove(key);
            using(partial.Bytes)
                chosen=[await Task.Run(()=>DecodeFile(partial.Name,partial.Mime,partial.Bytes.ToArray()),token)];
        }
        else
        {
            if(material==null)throw new InvalidOperationException("Adjunta un archivo con el clip o envía fragmentos.");
            if(a.Has("offset")||a.Has("total")||a.Has("type")||uploads.ContainsKey(key))
                throw new InvalidOperationException("Usa offset, total y type con chunk. No mezcles dos cargas.");
            chosen=material.Sources.ToArray();
            if(a.Has("name"))
            {
                if(chosen.Length!=1)throw new InvalidOperationException("Solo se puede renombrar un adjunto a la vez.");
                chosen[0]=chosen[0] with{Name=FileName(a.Get("name"))};
            }
        }
        var existing=Threads.LastOrDefault(t=>t.Owner==owner.Id);
        if(existing==null&&Threads.Count>=200)throw new InvalidOperationException("Límite de conversaciones alcanzado.");
        var session=existing??new ThreadLog(Id(),owner.Id,chosen[0].Name,"","Nueva",[]);
        await view.Review(new("Añadir a conversación local",owner.Name,string.Join("\n",chosen.Select(x=>x.Name)),false,"Adjuntar"),token);
        token.ThrowIfCancellationRequested();
        var row=new Dialogue("Adjuntos",string.Join("\n",chosen.Select(x=>x.Name+"\n"+x.Text)).Limit(7000),DateTime.Now,chosen.Select(x=>x.Name).ToArray());
        if(existing!=null&&!Threads.Remove(existing))throw new InvalidOperationException("El hilo cambió durante la carga.");
        Threads.Add(session.Append(row) with{State="Adjunto recibido"});
        CacheFiles(session.Id,row.Id,chosen,key);
        if(key!="")
        {
            Sent.Add(new("upload/"+key,row.Id,session.Id));
            if(Sent.Count>768)Sent.RemoveAt(0);
        }
        await view.PersistAsync(true);
        return $"Adjunto local · hilo {session.Id} · entrada {row.Id}.";
    }
}
