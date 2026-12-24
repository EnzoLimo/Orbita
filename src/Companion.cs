using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Orbita;

internal sealed partial class Agent
{
    internal HttpMessageHandler? TestRepository;
    internal static bool IsViewer(string id)=>id is "view_bot_desktop_live" or "grokbot_open_computer_window" or "grokbot_card_screen" or "cue_computer" or "cue_screen" or "manus_computer";
    internal static bool IsCompanion(string id)=>IsViewer(id)||id is "grokbot_card_upload" or "cue_open" or "manus_publish" or "manus_share" or "claude_issues" or "claude_prs";

    private async Task<string?> Companion(string id,Args args,Resource? material,CancellationToken token)
    {
        if(!IsCompanion(id))return null;
        if(IsViewer(id))
        {
            string label=ResolveOwner(args);
            string part=args.Option("viewer_part","full","full","window","left","right","top","bottom");
            Require(Config.Vision,"Ver ventana");
            var chosen=target??throw new InvalidOperationException("Elige la ventana que quieres revisar en Destino.");
            if(!args.Flag("wake",true)&&!chosen.Same(desktop.Current()))throw new InvalidOperationException("El destino no está activo. No se activó otra ventana.");
            await view.Review(new("Ver esta ventana en el equipo",label+chosen.Label+" · "+part,
                "Se mostrará una vista local durante un máximo de un minuto. No se envían capturas a otros equipos. Pulsa Esc para terminar.",false,"Ver ventana"),token);
            var win=await Foreground(token);
            view.Status("Vista local activa · Esc para detener",Phase.Acting);
            async Task<Shot> Next()
            {
                Require(Config.Vision,"Ver ventana");
                desktop.Validate(win);
                var frame=await Task.Run(()=>Region(desktop.Capture(win),part),token).WaitAsync(TimeSpan.FromSeconds(4),token);
                desktop.Validate(win);
                token.ThrowIfCancellationRequested();
                return frame;
            }
            int count=await view.WatchWindow(label+win.Label,Next,token);
            return "Vista local finalizada · "+count+" imágenes procesadas en memoria.";
        }
        if(id=="cue_open")
        {
            var actor=ResolveOwner(args);
            var url=args.Need("url");
            if(!Catalog.Web(url))throw new InvalidOperationException("Solo se admiten direcciones HTTPS externas sin credenciales.");
            if(args.Flag("copy"))return Draft=url;
            Require(Config.Launch,"Abrir aplicaciones");
            await view.Review(new("Abrir en el navegador predeterminado",actor+"Enlace HTTPS",url,false,"Abrir"),token);
            Require(Config.Launch,"Abrir aplicaciones");
            target=await desktop.Start(new(url,url),token);
            return target==null?"Se solicitó abrir el enlace.":"Enlace abierto en "+target.ProcessName+".";
        }
        if(id is "claude_issues" or "claude_prs")
        {
            args.Exclusive("session","session_id");
            string repo=args.Get("folder").Trim('/');
            if(args.Get("session","session_id") is {Length:>0} sid)
            {
                var log=LocalDesk.Pick(profile.Desk.Threads,sid,x=>x.Id,x=>x.Title,"sesión");
                if(repo!=""&&log.Folder!=repo)throw new InvalidOperationException("El repositorio no corresponde a esa sesión.");
                repo=log.Folder;
            }
            if(!Regex.IsMatch(repo,@"\A[a-zA-Z0-9][\w-]{0,38}/[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,99}\z"))
                throw new InvalidOperationException("Escribe en folder el nombre público en GitHub con el formato propietario/repositorio. No se leen rutas privadas.");
            bool pr=id=="claude_prs";
            if(material!=null)throw new InvalidOperationException("Quita el adjunto para consultar un repositorio público.");
            string show=args.Option("show","open","open","closed","all","true","false");
            var endpoint="https://api.github.com/repos/"+repo+(pr?"/pulls":"/issues")+"?state="+(show is "true" or "false"?"open":show)+"&per_page=50";
            await view.Review(new("Consultar GitHub público","Lectura por Internet sin cuenta",endpoint,false,"Consultar"),token);
            token.ThrowIfCancellationRequested();
            using var http=new HttpClient(TestRepository??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false},TestRepository==null)
                {Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=8*1024*1024};
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Orbita-Windows/1.3");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var res=await http.GetAsync(endpoint,token);
            if(!res.IsSuccessStatusCode)throw new InvalidOperationException("GitHub no pudo leer el repositorio público. HTTP "+(int)res.StatusCode+".");
            using var data=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(token));
            var rows=data.RootElement.EnumerateArray().Where(row=>pr||!row.TryGetProperty("pull_request",out _))
                .Select(row=>new{Number=row.GetProperty("number").GetInt32(),Title=row.GetProperty("title").GetString()??""}).ToArray();
            string Link(int number)=>"https://github.com/"+repo+(pr?"/pull/":"/issues/")+number;
            if(pr&&args.Has("open")&&TextUtil.Key(args.Get("open")) is not ("false" or "no" or "0"))
            {
                int number=TextUtil.Key(args.Get("open")) is "true" or "si"?rows.FirstOrDefault()?.Number??0:args.Number("open",0,1,int.MaxValue);
                if(!rows.Any(row=>row.Number==number))throw new InvalidOperationException("No hay una propuesta con ese número en la respuesta.");
                Require(Config.Launch,"Abrir aplicaciones");
                string link=Link(number);
                await view.Review(new("Abrir propuesta del repositorio","GitHub",link,false,"Abrir"),token);
                token.ThrowIfCancellationRequested();Require(Config.Launch,"Abrir aplicaciones");
                target=await desktop.Start(new(link,link),token);
            }
            return show=="false"?rows.Length+" propuestas.":LocalDesk.Join(rows.Select(row=>"#"+row.Number+" · "+row.Title+"\n"+Link(row.Number)));
        }
        if(id=="grokbot_card_upload")return await profile.Desk.UploadFile(args,material,view,token);
        args.Exclusive("task_id","query");
        var thread=LocalDesk.Pick(profile.Desk.Threads,args.Get("task_id","query"),x=>x.Id,x=>x.Title,"conversación");
        string content=LocalDesk.ThreadText(thread,40);
        bool page=id=="manus_publish";
        string exportName=thread.Title;
        if(page)
        {
            _=args.Option("visibility","private","private","local","privado");
            if(args.Get("website_id") is {Length:>0} site)
            {
                if(!Regex.IsMatch(site,@"^[a-zA-Z0-9_-]{1,80}$"))throw new InvalidOperationException("Identificador de sitio no válido.");
                exportName=site;
            }
        }
        if(page)
            content="<!doctype html><html lang=\"es\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>"+
                WebUtility.HtmlEncode(thread.Title)+"</title><style>body{max-width:760px;margin:5em auto;padding:1em;font:18px/1.6 system-ui;background:#101317;color:#f1f6f6}article{white-space:pre-wrap;overflow-wrap:anywhere}b{color:#8beed4}</style><b>Órbita · conversación</b><article>"+
                WebUtility.HtmlEncode(content)+"</article></html>";
        await view.Review(new("Exportar conversación a un archivo","Solo en tu equipo",exportName+"\nEl archivo se guardará sin cifrado. No se publicará ni se compartirá automáticamente.",false,"Elegir destino"),token);
        await view.ExportFile(exportName,page?"html":"txt",Encoding.UTF8.GetBytes(content),token);
        return "Archivo guardado localmente. No se envió a ninguna persona ni se publicó.";
    }
}

internal sealed class WindowMonitor:Overlay
{
    private readonly Image picture=new(){Stretch=Stretch.Uniform};
    internal bool Finished;
    internal WindowMonitor(string title):base(true)
    {
        Title="Órbita · Vista local";
        Width=405;Height=298;
        var area=SystemParameters.WorkArea;
        Left=area.Right-Width-24;Top=area.Top+32;
        var dock=new DockPanel();
        var header=new DockPanel{Margin=new(0,0,0,8)};
        var close=new Button{Content="Detener",Padding=new(9,4,9,4),Focusable=false,Background=OrbitGlyph.ColorBrush("#8BEED4"),BorderThickness=new(0)};
        close.Click+=(_,_)=>Finished=true;
        DockPanel.SetDock(close,Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock{Text="●  LOCAL    "+title,Foreground=OrbitGlyph.ColorBrush("#8BEED4"),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
        DockPanel.SetDock(header,Dock.Top);
        dock.Children.Add(header);dock.Children.Add(picture);
        Content=new Border{Padding=new(12),CornerRadius=new(17),Child=dock,Background=OrbitGlyph.ColorBrush("#FA171B20"),BorderBrush=OrbitGlyph.ColorBrush("#38444F"),BorderThickness=new(1)};
        Closed+=(_,_)=>{Finished=true;picture.Source=null;};
    }
    public void Draw(Shot shot)
    {
        using var memory=new MemoryStream(shot.Png);
        var image=new BitmapImage();
        image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=720;image.StreamSource=memory;image.EndInit();
        image.Freeze();picture.Source=image;
    }
}
internal partial class MainWindow
{
    public async Task<int> WatchWindow(string title,Func<Task<Shot>> capture,CancellationToken token)
    {
        if(testing)throw new InvalidOperationException("No se muestran ventanas en diagnóstico.");
        var box=new WindowMonitor(title);
        var timer=Stopwatch.StartNew();
        int frames=0;
        try
        {
            while(!box.Finished&&timer.Elapsed.TotalSeconds<60)
            {
                var shot=await capture();
                token.ThrowIfCancellationRequested();
                if(box.Finished)break;
                box.Draw(shot);
                if(frames++==0)box.Show();
                await Task.Delay(1100,token);
            }
            return frames;
        }
        finally{if(box.IsVisible)box.Close();}
    }
}
