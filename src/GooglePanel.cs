using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private void GooglePanel()
    {
        Heading("Google Docs y Tasks","Conexión opcional. Para trabajar sin cuenta utiliza Espacio local. Solo activa esta conexión con un proyecto propio sin facturación. Se aplican los límites de Google.");
        if(Profile.Google!=null)
        {
            Row("Google conectado","Acceso a tus tareas y a archivos de Drive autorizados para esta aplicación.",Btn("Desconectar",async ()=>{
                if(!await ConfirmChange("Olvidar la sesión de Google","Se borrará el acceso guardado en este equipo. Para revocar el acceso también en Google, revisa los permisos de tu cuenta."))return;
                Profile.Google=null;Refresh(true);
            },"Ghost"));
        }
        else if(connecting!=null)
        {
            Row("Autorización en espera","Abre el enlace en el navegador que tú elijas. Órbita no abre pestañas automáticamente.",Btn("Cancelar",()=>connecting?.Cancel(),"Ghost"));
            var link=FieldBox(loginLink,"Enlace de autorización",true);
            link.IsReadOnly=true;Card(link);
            Page.Children.Add(Btn("Copiar enlace de Google",()=>{System.Windows.Clipboard.SetText(loginLink);Notice("Enlace copiado. No lo compartas.");},"Primary"));
        }
        else Row("Sin cuenta vinculada","Requiere un cliente OAuth de escritorio propio con las API Docs, Drive y Tasks habilitadas.",Btn("Elegir JSON OAuth",StartLogin,"Ghost"));
    }

    private async void StartLogin()
    {
        if(testing||phase!=Phase.Idle||connecting!=null||Profile.Google!=null)return;
        var picker=new OpenFileDialog{Title="Cliente OAuth de escritorio de Google",Filter="Cliente de escritorio|*.json"};
        if(picker.ShowDialog(this)!=true)return;
        if(!await ConfirmChange("Conectar Google","Se pedirá permiso para ver y modificar tus tareas y los archivos que autorices a Órbita. El acceso se cifra en tu perfil local. No habilita servicios de pago."))return;
        using var lifetime=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        connecting=lifetime;
        try
        {
            if(new FileInfo(picker.FileName).Length>65000)throw new InvalidOperationException("El archivo de configuración es demasiado grande.");
            var json=await File.ReadAllTextAsync(picker.FileName,lifetime.Token);
            var account=await GoogleAccess.Connect(json,url=>{loginLink=url;if(section=="Conexiones")ShowPage(section);},lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            Profile.Google=account;
            Persist(true);
            Notice("Acceso de Google guardado en este equipo.");
        }
        catch(OperationCanceledException){Notice("Se canceló la autorización o caducó el enlace.");}
        catch(Exception ex){Notice(ex is InvalidOperationException ? ex.Message.Limit(155):"No se pudo autorizar la conexión. Revisa tu cliente OAuth de escritorio.",true);}
        finally
        {
            connecting=null;loginLink="";
            if(!quitting&&section=="Conexiones")ShowPage(section);
        }
    }
}
