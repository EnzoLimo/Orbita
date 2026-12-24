using System.Drawing;
using Windows.Devices.Geolocation;
using Windows.Media.Control;

namespace Orbita;

// Injectable boundary for the desktop. Diagnostics replace every input and capture operation.
internal record Player(string Title,Func<string,CancellationToken,Task<bool>> Change);
internal interface IDesktop
{
    Task<string> Location(CancellationToken token);
    void LocationSettings();
    void Search(string browser,string query,CancellationToken token);
    int Volume(int? target=null,bool? muted=null);
    Task<Player?> PlayerFor(string key,CancellationToken token);
    bool RequestClose(WindowRef window);
    Task<string> ForceStop(WindowRef window,CancellationToken token);
    WindowRef? Current();
    List<WindowRef> List();
    bool PanelActive();
    Task Activate(WindowRef window,CancellationToken token);
    Task SetWindowState(WindowRef window,string action,CancellationToken token);
    Task<WindowRef?> Start(Installed app,CancellationToken token);
    Task<bool> CloseWindow(WindowRef window,CancellationToken token);
    void Validate(WindowRef window,bool foreground=true,bool sameTitle=true);
    Field Focus(WindowRef window);
    List<Spot> Controls(WindowRef window,CancellationToken token);
    Rectangle Bounds(WindowRef window);
    Shot Capture(WindowRef window);
    Task<bool> Paste(WindowRef window,string text,Field field,CancellationToken token);
    Task Shortcut(WindowRef window,string chord,CancellationToken token);
    Task Pointer(WindowRef window,string action,Point at,Point? end,int amount,Rectangle bounds,CancellationToken token);
}

internal sealed class Desktop(Preferences config):IDesktop
{
    public async Task<string> Location(CancellationToken token)
    {
        var permission=await Geolocator.RequestAccessAsync().AsTask(token);
        if(permission!=GeolocationAccessStatus.Allowed)return "Windows no dio acceso a la ubicación.";
        var location=new Geolocator {DesiredAccuracy=PositionAccuracy.Default};
        var reading=await location.GetGeopositionAsync(TimeSpan.FromMinutes(4),TimeSpan.FromSeconds(18)).AsTask(token);
        var p=reading.Coordinate.Point.Position;
        return $"Coordenadas aproximadas · {p.Latitude:F4}, {p.Longitude:F4}\nPrecisión estimada por Windows · {reading.Coordinate.Accuracy:N0} m";
    }
    public void LocationSettings()=>Process.Start(new ProcessStartInfo("ms-settings:privacy-location"){UseShellExecute=true})?.Dispose();
    public void Search(string browser,string query,CancellationToken token)
    {
        var start=BrowserSearch.StartInfo(browser,query);
        token.ThrowIfCancellationRequested();
        using var browserProcess=Process.Start(start)??throw new InvalidOperationException("No se pudo abrir "+browser+".");
    }
    public int Volume(int? target=null,bool? muted=null)=>MediaControl.Volume(target,muted);
    public async Task<Player?> PlayerFor(string key,CancellationToken token)
    {
        var manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(token);
        var session=key.Contains("spotify")?manager.GetSessions().FirstOrDefault(x=>x.SourceAppUserModelId.Contains("spotify",StringComparison.OrdinalIgnoreCase)):manager.GetCurrentSession();
        if(session==null)return null;
        var meta=await session.TryGetMediaPropertiesAsync().AsTask(token);
        string label=string.Join(" · ",new[]{meta.Title,meta.Artist}.Where(x=>!string.IsNullOrEmpty(x)));
        return new Player(label,async (key,token)=>
        {
            bool ok;
            if(key.Contains("aleatorio"))ok=await session.TryChangeShuffleActiveAsync(key.StartsWith("activa")).AsTask(token);
            else if(key.Contains("repite")||key.Contains("repeticion"))
            {
                var value=key.Contains("cancion")?global::Windows.Media.MediaPlaybackAutoRepeatMode.Track:
                    key.Contains("lista")?global::Windows.Media.MediaPlaybackAutoRepeatMode.List:global::Windows.Media.MediaPlaybackAutoRepeatMode.None;
                ok=await session.TryChangeAutoRepeatModeAsync(value).AsTask(token);
            }
            else if(key.Contains("segundo"))
            {
                double amount=double.Parse(Regex.Match(key,@"\d+").Value)*(key.StartsWith("avanza")?1:-1);
                var timeline=session.GetTimelineProperties();
                var ticks=Math.Clamp((timeline.Position+TimeSpan.FromSeconds(amount)).Ticks,0,timeline.EndTime.Ticks);
                ok=await session.TryChangePlaybackPositionAsync(ticks).AsTask(token);
            }
            else if(key.StartsWith("pausa"))ok=await session.TryPauseAsync().AsTask(token);
            else if(key.StartsWith("siguiente"))ok=await session.TrySkipNextAsync().AsTask(token);
            else if(key.StartsWith("anterior"))ok=await session.TrySkipPreviousAsync().AsTask(token);
            else if(key.StartsWith("reproduce")||key.StartsWith("reanuda")||key.StartsWith("continua"))ok=await session.TryPlayAsync().AsTask(token);
            else throw new InvalidOperationException("Indica si quieres pausar, reanudar o cambiar de pista.");
            return ok;
        });
    }
    public bool RequestClose(WindowRef win)=>win.Same(Windows.Describe(win.Handle,config))&&Native.PostMessage(win.Handle,0x10,0,0);
    public async Task<string> ForceStop(WindowRef item,CancellationToken token)
    {
        Validate(item,false);
        using var current=Process.GetCurrentProcess();
        using var proc=Process.GetProcessById(item.Pid);
        if(proc.StartTime.ToFileTimeUtc()!=item.Started || proc.SessionId!=current.SessionId)
            throw new InvalidOperationException("El proceso cambió.");
        Validate(item,false);
        token.ThrowIfCancellationRequested();
        if(proc.HasExited)return "La aplicación ya terminó.";
        proc.Kill(false);
        await proc.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(4),token);
        return "El proceso terminó.";
    }
    public WindowRef? Current()=>Windows.Current(config);
    public List<WindowRef> List()=>Windows.List(config);
    public bool PanelActive()=>Windows.InOrbita();
    public Task Activate(WindowRef win,CancellationToken token)=>Windows.ActivateAsync(win,config,token);
    public async Task SetWindowState(WindowRef win,string action,CancellationToken token)
    {
        int show=action switch{"minimiza"=>6,"maximiza"=>3,"restaura"=>1,_=>throw new InvalidOperationException("Estado de ventana desconocido.")};
        token.ThrowIfCancellationRequested();
        Validate(win);
        if(!Native.ShowWindowAsync(win.Handle,show))throw new InvalidOperationException("Windows no aceptó el cambio de ventana.");
        for(int i=0;i<25;i++)
        {
            token.ThrowIfCancellationRequested();
            Validate(win,false,false);
            bool minimized=Native.IsIconic(win.Handle);
            if(show==6?minimized:!minimized&&Native.IsZoomed(win.Handle)==(show==3))return;
            await Task.Delay(24,token);
        }
        throw new InvalidOperationException("No pude comprobar el estado de la ventana.");
    }
    public Task<WindowRef?> Start(Installed app,CancellationToken token)=>Catalog.OpenAsync(app,config,token);
    public async Task<bool> CloseWindow(WindowRef win,CancellationToken token)
    {
        Validate(win,false);
        token.ThrowIfCancellationRequested();
        if(!RequestClose(win))throw new InvalidOperationException("Windows no aceptó el cierre.");
        await Task.Delay(450,token);
        return !win.Same(Windows.Describe(win.Handle,config));
    }
    public void Validate(WindowRef win,bool foreground=true,bool sameTitle=true)=>Windows.Validate(win,config,foreground,sameTitle);
    public Field Focus(WindowRef win)=>Accessibility.Focus(win,true);
    public List<Spot> Controls(WindowRef win,CancellationToken token)=>Accessibility.Controls(win,token);
    public Rectangle Bounds(WindowRef win)=>Windows.Bounds(win);
    public Shot Capture(WindowRef win)=>Vision.Grab(win,config);
    public Task<bool> Paste(WindowRef win,string text,Field field,CancellationToken token)=>Input.Paste(win,config,text,field,token);
    public Task Shortcut(WindowRef win,string chord,CancellationToken token)=>Input.Shortcut(win,config,chord,token);
    public Task Pointer(WindowRef win,string action,Point at,Point? end,int amount,Rectangle bounds,CancellationToken token)
        =>Input.Pointer(win,config,action,at,end,amount,bounds,token);
}
