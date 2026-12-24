using System.Drawing;

namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class PracticeDesktop:IDesktop
    {
        private static WindowRef Item(int i,string process,string title)=>new(i,10+i,100+i,process,title,"Ejemplo");
        public WindowRef Editor=Item(1,"notepad","Bloc de notas");
        public WindowRef Calc=Item(2,"CalculatorApp","Calculadora");
        public WindowRef Browser=Item(3,"firefox","Práctica - Navegador");
        public WindowRef Drawing=Item(4,"mspaint","Boceto - Paint");
        public WindowRef? Active;
        public Field InputField=new(100,"editor",true,false,"");
        public readonly List<string> Events=[];
        public readonly List<Spot> Buttons=[
            new("Siete","Button",new(60,80,80,56),"Windows"),new("Igual","Button",new(441,170,88,61),"Windows"),
            new("Archivo","MenuItem",new(1,1,70,26),"Windows"),new("Pinceles","Button",new(129,40,84,32),"Windows"),
            new("Relleno","Button",new(234,44,70,27),"Windows")];
        public Point? Final;
        public int Scroll;
        public WindowRef? Current()=>Active;
        public List<WindowRef> List()=>[Editor,Calc,Browser,Drawing];
        public bool PanelActive()=>false;
        public bool NotResponding;
        public Task<string> Location(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Events.Add("ubicación");
            return Task.FromResult("Coordenadas de prueba");
        }
        public void LocationSettings()=>Events.Add("ajustes de ubicación");
        public void Search(string browser,string query,CancellationToken token)=>Events.Add("buscar "+browser+" "+query);
        public int Volume(int? target=null,bool? muted=null)
        {
            Events.Add("audio "+(target?.ToString()??muted?.ToString()));
            return target??50;
        }
        public Task<Player?> PlayerFor(string key,CancellationToken token)
        {
            return Task.FromResult<Player?>(new("Tema de prueba",(command,cancel)=>
            {
                cancel.ThrowIfCancellationRequested();Events.Add("música "+command);
                return Task.FromResult(true);
            }));
        }
        public bool RequestClose(WindowRef window)
        {
            Validate(window,false);Events.Add("solicitud "+window.ProcessName);return true;
        }
        public Task<string> ForceStop(WindowRef window,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();Validate(window,false);Events.Add("forzar "+window.ProcessName);
            return Task.FromResult("Terminó la prueba.");
        }
        public Task Activate(WindowRef window,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Active=window;
            Events.Add("activar "+window.ProcessName);
            return Task.CompletedTask;
        }
        public Task SetWindowState(WindowRef window,string action,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validate(window);
            Events.Add(action);
            if(action=="minimiza")Active=null;
            return Task.CompletedTask;
        }
        public Task<WindowRef?> Start(Installed app,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(!Catalog.Web(app.Path))throw new NotSupportedException();
            Events.Add("url "+app.Path);
            Active=Browser;
            return Task.FromResult<WindowRef?>(Active);
        }
        public Task<bool> CloseWindow(WindowRef window,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Events.Add("cerrar "+window.ProcessName);
            if(NotResponding)return Task.FromResult(false);
            Active=null;
            return Task.FromResult(true);
        }
        public void Validate(WindowRef window,bool foreground=true,bool sameTitle=true)
        {
            var actual=List().FirstOrDefault(w=>window.Same(w));
            if(actual==null || foreground && !window.Same(Active)||sameTitle && actual.Title!=window.Title)throw new InvalidOperationException("Ventana cambiada.");
        }
        public Field Focus(WindowRef window)=>InputField;
        public List<Spot> Controls(WindowRef window,CancellationToken token)=>Buttons.ToList();
        public Rectangle Bounds(WindowRef window)=>new(0,0,660,260);
        public Shot Capture(WindowRef window)=>TestImage();
        public Task<bool> Paste(WindowRef window,string text,Field field,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validate(window);
            Accessibility.CheckField(InputField,field);
            Events.Add("texto "+text);
            return Task.FromResult(true);
        }
        public Task Shortcut(WindowRef window,string chord,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validate(window);
            Events.Add("teclas "+chord);
            return Task.CompletedTask;
        }
        public Task Pointer(WindowRef window,string action,Point at,Point? end,int amount,Rectangle bounds,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validate(window);
            if(!bounds.Contains(at) || end is {} dest&&!bounds.Contains(dest))throw new InvalidOperationException();
            Events.Add(action);
            Final=end??at;
            Scroll=amount;
            return Task.CompletedTask;
        }
    }

    private static async Task DesktopTests()
    {
        var desk=new PracticeDesktop();
        desk.Active=desk.Editor;
        var view=new Simulation();
        using var brain=new Brain();
        var profile=new Profile();
        profile.Options.Pace=150;
        var agent=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()),desk);
        Task<string> Send(string query,CancellationToken token=default)=>agent.Run(query,Mode.Agent,desk.Active,null,"",token);
        async Task Refuse(string name,string command,Action<Proposal> change,CancellationToken token=default)
        {
            view.OnReview=change;
            int count=desk.Events.Count;
            bool stopped=false;
            try{await Send(command,token);}
            catch(Exception e)when(e is OperationCanceledException or InvalidOperationException){stopped=true;}
            finally{view.OnReview=null;}
            Check("Simulación · "+name,stopped && desk.Events.Count==count);
        }
        await Send("Abre el Bloc de notas y escribe ¡Hola, Perú!");
        Check("Simulación · editor, abrir y escribir",desk.Events is ["activar notepad","texto ¡Hola, Perú!"] && view.Count==2);
        await Send("Cambia a la calculadora y haz clic en Siete");
        Check("Simulación · calculadora y clic",desk.Active==desk.Calc && desk.Events[^1]=="clic" && desk.Final==desk.Buttons[0].Center);
        await Send("Señálame el botón Igual");
        Check("Simulación · guía sin pulsación",view.Point==desk.Buttons[1] && desk.Events.Count==4);
        await Send("Hazlo");
        Check("Simulación · ejecutar la guía confirmada",desk.Final==desk.Buttons[1].Center && desk.Events.Count==5);
        await Send("Cambia al navegador y pulsa Ctrl+F");
        Check("Simulación · buscar en navegador",desk.Active==desk.Browser && desk.Events[^1]=="teclas Ctrl+F");
        await Send("Desplaza hacia abajo 6 pasos");
        Check("Simulación · desplazar navegador",desk.Events[^1]=="desplazar" && desk.Scroll==-6);
        int beforeNavigation=view.Count;
        foreach(var (command,chord) in new[]{
            ("Abre una nueva pestaña","Ctrl+T"),("Siguiente pestaña","Ctrl+Tab"),("Pestaña anterior","Ctrl+Shift+Tab"),
            ("Busca en la página","Ctrl+F"),("Avanza una página","PageDown"),("Retrocede una página","PageUp"),
            ("Aumenta el zoom","Ctrl+Mas"),("Restablece el zoom","Ctrl+0")})
        {
            await agent.Run(command,Mode.Agent,desk.Active,null,"",default,handsNavigation:true);
            Check("Manos libres · "+command,desk.Events[^1]=="teclas "+chord&&view.Count==beforeNavigation);
        }
        await agent.Run("Sube 3 pasos",Mode.Agent,desk.Active,null,"",default,handsNavigation:true);
        Check("Manos libres · desplazamiento",desk.Scroll==3&&view.Count==beforeNavigation);
        await Send("Siguiente pestaña");
        Check("Manos libres · revisión al desactivar",view.Count==beforeNavigation+1);
        int previousEvents=desk.Events.Count;
        view.Accept=false;
        try{await agent.Run("Pulsa Enter",Mode.Agent,desk.Active,null,"",default,handsNavigation:true);}
        catch(OperationCanceledException){}
        finally{view.Accept=true;}
        Check("Manos libres · Enter sigue sujeto a confirmación",view.Count==beforeNavigation+2&&desk.Events.Count==previousEvents);
        int beforeSearch=view.Count;
        await agent.Run("Abre Brave y busca Steam.",Mode.Agent,null,null,"",default,handsNavigation:true);
        Check("Manos libres · búsqueda directa en Brave",desk.Events[^1]=="buscar Brave Steam"&&view.Count==beforeSearch);
        await Send("Abre Chrome, busca clases de piano.");
        Check("Navegador · revisión manual y consulta completa",desk.Events[^1]=="buscar Chrome clases de piano"&&view.Count==beforeSearch+1);
        int prior=desk.Events.Count;
        await Send("Abre Brave y busca");
        await Send("Abre Brave y busca Steam y luego cierra la ventana");
        Check("Navegador · no enviar una orden parcial",desk.Events.Count==prior);
        profile.Options.Excluded="brave.exe";
        await Refuse("No abrir un navegador excluido","Abre Brave y busca Steam",_=>{});
        profile.Options.Excluded="";
        await Refuse("Permiso revocado durante la revisión","Busca conciertos en Brave",_=>profile.Options.Launch=false);
        profile.Options.Launch=true;
        await Send("Cambia a Paint y arrastra Pinceles hasta Relleno");
        Check("Simulación · arrastrar entre herramientas",desk.Active==desk.Drawing && desk.Events[^1]=="arrastrar" && desk.Final==desk.Buttons[4].Center);
        await Send("Haz clic derecho en Archivo");
        Check("Simulación · menú contextual",desk.Events[^1]=="derecho");
        await Send("Mueve el cursor a 60,42");
        Check("Simulación · coordenadas",desk.Final==new Point(60,42));
        await Refuse("cancelar si se mueve el botón","Haz clic en Archivo",_=>desk.Buttons[2]=desk.Buttons[2] with { Area=new(260,5,80,26) });
        await Refuse("cambio de foco durante aprobación","Pulsa Ctrl+S",_=>desk.Active=desk.Editor);
        await Refuse("selección cambiada","Escribe contenido",_=>desk.InputField=desk.InputField with{Selection="Otro texto"});
        await Refuse("permiso revocado","Escribe contenido",_=>profile.Options.Control=false);
        profile.Options.Control=true;
        using var stop=new CancellationTokenSource();
        await Refuse("ninguna tecla tras cancelar","Pulsa Ctrl+F",_=>stop.Cancel(),stop.Token);
        await Refuse("destino de otra pestaña","Pulsa Ctrl+F",_=>desk.Editor=desk.Editor with {Title="Cambió"});
        desk.Active=desk.Calc;
        await Send("Cierra la calculadora");
        Check("Simulación · cierre dirigido",desk.Events[^1]=="cerrar CalculatorApp");
        await Send("Sal de Paint");
        Check("Simulación · salir de una aplicación",desk.Events[^1]=="solicitud mspaint");
        await Refuse("no forzar sin cierre previo","Fuerza el cierre de Paint",_=>{});
        desk.NotResponding=true;
        await Send("Cierra Paint");
        int approvals=view.Count;
        await Send("Fuerza el cierre de Paint");
        Check("Simulación · proceso sin respuesta",desk.Events[^1]=="forzar mspaint"&&view.Count==approvals+1);
        await Send("Cierra el navegador");
        await Refuse("navegador protegido","Fuerza el cierre de navegador",_=>{});
        await Send("Volumen al 30 por ciento");
        Check("Simulación · volumen",desk.Events[^1]=="audio 30");
        await Refuse("audio desactivado durante revisión","Volumen al 45",_=>profile.Options.AudioControl=false);
        profile.Options.AudioControl=true;
        string title=await Send("Ahora suena");
        await Send("Pausa la música");
        Check("Simulación · título y pausa",title=="Tema de prueba"&&desk.Events[^1].StartsWith("música pausa"));
        await Send("Avanza 10 segundos");
        Check("Simulación · avance multimedia",desk.Events[^1]=="música avanza 10 segundos");
        string place=await Send("Dónde estoy");
        Check("Simulación · ubicación privada",agent.PrivateResult&&place=="Coordenadas de prueba"&&desk.Events[^1]=="ubicación");
        await Send("Abre ajustes de ubicación");
        Check("Simulación · permisos de ubicación",desk.Events[^1]=="ajustes de ubicación");
        await Send("Ubica Lima Perú");
        Check("Simulación · buscar lugar",desk.Events[^1].EndsWith("/maps/search/?api=1&query=Lima%20Per%C3%BA"));
        Check("Simulación · sin inferencia ni ventanas reales",!brain.Loaded);
        desk.Active=desk.Editor;
        foreach(var action in new[]{"maximiza","restaura","minimiza"})
        {
            int count=view.Count;
            await agent.Run(action+" esta ventana",Mode.Agent,desk.Active,null,"",default,handsNavigation:true);
            Check("Manos libres · "+action,desk.Events[^1]==action&&view.Count==count);
        }
    }
}
