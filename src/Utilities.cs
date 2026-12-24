namespace Orbita;

internal sealed partial class Agent
{
    private (WindowRef Window,DateTime Sent)? closePending;
    private static readonly HashSet<string> CloseProtected = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "brave", "firefox", "opera", "explorer", "dwm", "ApplicationFrameHost",
        "SystemSettings", "ShellExperienceHost", "StartMenuExperienceHost","TextInputHost", "sihost", "SearchHost"
    };
    private async Task<string?> Utility(string raw,string key,CancellationToken token)
    {
        if (key is "mi ubicacion" or "¿donde estoy" or "donde estoy" or "obten mi ubicacion")
        {
            PrivateResult=true;
            await view.Review(new("Consultar ubicación","Permiso de ubicación de Windows",
                "Se mostrarán las coordenadas de este equipo en Órbita durante este turno. El resultado se excluye del historial.",false,"Consultar"),token);
            token.ThrowIfCancellationRequested();
            return await desktop.Location(token);
        }
        if(key is "abre ajustes de ubicacion" or "abre configuracion de ubicacion")
        {
            Require(Config.Launch,"Abrir aplicaciones");
            await view.Review(new("Abrir ajustes de ubicación","Configuración de Windows","Acceso a la ubicación de este equipo.",false,"Abrir"),token);
            Require(Config.Launch,"Abrir aplicaciones");
            token.ThrowIfCancellationRequested();
            desktop.LocationSettings();
            return "Solicitud enviada a Configuración.";
        }
        var map=Regex.Match(raw,@"(?i)^(?:ubica|busca en (?:google )?maps|abre en el mapa|muestra en el mapa)\s+(.+)$");
        if(map.Success)
        {
            Require(Config.Launch,"Abrir aplicaciones");
            string place=map.Groups[1].Value.Trim();
            await view.Review(new("Buscar un lugar","Google Maps en el navegador",place,false,"Buscar"),token);
            var uri="https://www.google.com/maps/search/?api=1&query="+Uri.EscapeDataString(place);
            Require(Config.Launch,"Abrir aplicaciones");
            target=await desktop.Start(new(uri,uri),token);
            return "Se abrió la búsqueda del lugar.";
        }
        if(key.StartsWith("fuerza el cierre de ")) return await ForceClose(key["fuerza el cierre de ".Length..],token);
        var quit=Regex.Match(raw,@"(?i)^(?:sal de|cierra todas las ventanas de|cierra la aplicaci[oó]n)\s+(.+)$");
        if(quit.Success)return await QuitWindows(quit.Groups[1].Value,token);
        if(Regex.IsMatch(key,@"^(?:abre (?:google docs|google tasks|gmail|google calendar|mi correo)|nuevo documento de google)$"))
        {
            Require(Config.Launch,"Abrir aplicaciones");
            string uri=key switch {
                "abre google docs"=>"https://docs.google.com/document/",
                "abre google tasks"=>"https://tasks.google.com/",
                "abre google calendar"=>"https://calendar.google.com/",
                "nuevo documento de google"=>"https://docs.google.com/document/create",
                _=>"https://mail.google.com/"
            };
            return await Open(new("abrir",uri),token);
        }
        if (key is "mis recordatorios" or "lista mis recordatorios" or "muestra los recordatorios")
            return profile.Alarms.Count==0?"No hay recordatorios.":string.Join("\n",profile.Alarms.OrderBy(x=>x.Due)
                .Select(x=>$"{x.Due:dd/MM HH:mm} · {x.Text} {(x.Paused?"(en pausa)":x.Fired?"(entregado)":"")}"));
        var update=Regex.Match(raw.Trim(),@"(?i)^(?:actualiza|edita|cambia) (?:el )?recordatorio(?: de)? ([^:]+):\s*(.+)$");
        if(update.Success)
        {
            Require(Config.Scheduling,"Recordatorios");
            var phrase=TextUtil.Key(update.Groups[1].Value);
            var found=profile.Alarms.Where(x=>TextUtil.Key(x.Text).Contains(phrase)).ToArray();
            if(found.Length!=1)return "Especifica un único recordatorio.";
            var old=found[0];
            string next=update.Groups[2].Value.Trim();
            var edited=Scheduling.Parse(next,DateTime.Now,Config.Personal.Zone);
            var revised=edited==null ? old with{Text=next}:edited with{Id=old.Id,IsAction=old.IsAction};
            await view.Review(new("Editar recordatorio",old.Text,revised.Due.ToString("g")+" · "+revised.Text,false,"Guardar"),token);
            int at=profile.Alarms.IndexOf(old);
            if(at<0)throw new InvalidOperationException("El recordatorio cambió durante la revisión.");
            profile.Alarms[at]=revised;
            view.Persist();
            return "Recordatorio actualizado · "+revised.Text;
        }
        var alarmAction=Regex.Match(key,@"^(pausa|reanuda|cancela|pospon|completa|descarta) (?:el )?recordatorio(?: de)? (.+)$");
        if(alarmAction.Success)
        {
            Require(Config.Scheduling,"Recordatorios");
            var matches=profile.Alarms.Where(x=>TextUtil.Key(x.Text).Contains(alarmAction.Groups[2].Value)).ToList();
            if(matches.Count!=1)return "Indica el nombre de un solo recordatorio, tal como aparece en Recordatorios.";
            var item=matches[0];
            var op=alarmAction.Groups[1].Value;
            await view.Review(new("Actualizar recordatorio",item.Text,op=="pospon"?"Posponer diez minutos":op),token);
            int index=profile.Alarms.FindIndex(x=>x.Id==item.Id);
            if(index==-1||profile.Alarms[index]!=item)throw new InvalidOperationException("El aviso cambió mientras lo revisabas.");
            if(op=="cancela")profile.Alarms.RemoveAt(index);
            else profile.Alarms[index]=op switch {
                "pausa"=>item with {Paused=true}, "reanuda"=>item with {Paused=false},
                "pospon"=>item with {Fired=false,Paused=false,Due=DateTime.Now.AddMinutes(10)}, _=>item with {Fired=true}
            };
            view.Persist(op=="cancela");
            return "Aviso actualizado · "+item.Text;
        }
        if(key is "mis rutinas" or "lista mis rutinas")
            return profile.Routines.Count==0?"Aún no hay rutinas. Crea una en Agente.":string.Join("\n",profile.Routines.Select(x=>x.Name+" · "+x.Instructions));
        if (Regex.IsMatch(key,@"^(¿?que (?:cancion )?(?:suena|estoy escuchando|se esta reproduciendo)|ahora suena|pausa spotify|reanuda spotify|reproduce spotify|activa (?:el )?(?:modo )?aleatorio|desactiva (?:el )?(?:modo )?aleatorio|repite (?:esta cancion|la lista)|quita la repeticion|(?:avanza|retrocede) \d{1,4} segundos?)$"))
            return await Music(key,token);
        return null;
    }

    private async Task<string> Music(string key,CancellationToken token)
    {
        Require(Config.AudioControl,"Multimedia");
        bool readOnly=key.Contains("que ")||key=="ahora suena";
        var session=await desktop.PlayerFor(key,token);
        if(session==null)return "No hay una sesión multimedia compatible. Abre primero el reproductor.";
        string label=session.Title;
        if(readOnly)return string.IsNullOrEmpty(label)?"Windows no indicó el título de esta reproducción.":label;
        await view.Review(new("Controlar reproducción",label,key),token);
        token.ThrowIfCancellationRequested();
        Require(Config.AudioControl,"Multimedia");
        bool ok=await session.Change(key,token);
        return ok?"El reproductor aceptó el cambio.":"El reproductor no admite esa operación.";
    }

    private async Task<string> QuitWindows(string name,CancellationToken token)
    {
        Require(Config.Launch,"Abrir aplicaciones");
        var targets=desktop.List().Where(w=>Catalog.Matches(w,name)).ToList();
        if(targets.Count==0 || targets.Select(x=>x.ProcessName).Distinct().Count()!=1)
            return "No pude identificar una aplicación única.";
        await view.Review(new("Pedir cierre de todas las ventanas",targets[0].ProcessName,
            string.Join("\n",targets.Select(x=>x.Title)),false,"Solicitar cierre"),token);
        Require(Config.Launch,"Abrir aplicaciones");
        foreach(var targetWindow in targets)desktop.Validate(targetWindow,false,true);
        int count=0;
        foreach(var targetWindow in targets)
        {
            token.ThrowIfCancellationRequested();
            if(desktop.RequestClose(targetWindow))count++;
        }
        return $"Se pidió cerrar {count} de {targets.Count} ventanas. Comprueba los avisos de guardado.";
    }
    private async Task<string> ForceClose(string name,CancellationToken token)
    {
        Require(Config.Launch,"Abrir aplicaciones");
        var pending=closePending;
        closePending=null;
        if(pending==null || (DateTime.UtcNow-pending.Value.Sent).TotalSeconds>60)
            throw new InvalidOperationException("Primero pide cerrar la ventana de forma normal.");
        var item=pending.Value.Window;
        if(!Catalog.Matches(item,name) || CloseProtected.Contains(item.ProcessName))
            throw new InvalidOperationException("La aplicación no admite este tipo de cierre.");
        desktop.Validate(item,false,true);
        await view.Review(new("Forzar el cierre de "+item.ProcessName,item.Title,
            "Se perderán los cambios sin guardar en todo este proceso. Identificador "+item.Pid,false,"Forzar cierre"),token);
        Require(Config.Launch,"Abrir aplicaciones");
        desktop.Validate(item,false,true);
        token.ThrowIfCancellationRequested();
        return await desktop.ForceStop(item,token);
    }
}
