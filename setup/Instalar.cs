using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Orbita;

[assembly: AssemblyTitle("Instalar Órbita")]
[assembly: AssemblyProduct("Órbita")]
[assembly: AssemblyVersion("1.3.1.0")]

public static class Package
{
    private sealed class Client
    {
        public string File,Name,Url,Hash,Publisher;
        public long Size;
        public Client(string file,string name,string url,string hash,string publisher,long size)
        { File=file;Name=name;Url=url;Hash=hash;Publisher=publisher;Size=size; }
    }
    private static readonly Client[] Clients={
        new Client("node.exe","ChatGPT · Node.js","https://nodejs.org/dist/v26.13.1/win-x64/node.exe",
            "f5109dc868ec38703ad8f305e0aceece717cb60d4889873f434017af4e96cccb","OpenJS Foundation",100089160)
    };

    private static bool Verified(string path,Client client)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=client.Size)return false;
        using(var stream=File.OpenRead(path))
        using(HashAlgorithm sha=client.Hash.Length==64?(HashAlgorithm)SHA256.Create():SHA512.Create())
            if(!String.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),client.Hash,StringComparison.OrdinalIgnoreCase))return false;
        var ps=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -Command \"& { $ErrorActionPreference='Stop'; $s=Get-AuthenticodeSignature -LiteralPath $env:ORBITA_FILE; if ($s.Status -ne 'Valid' -or $s.SignerCertificate.GetNameInfo('SimpleName',$false) -ne $env:ORBITA_SIGNER){exit 1} }\"")
            {UseShellExecute=false,CreateNoWindow=true};
        ps.EnvironmentVariables["PSModulePath"]=Path.Combine(Path.GetDirectoryName(ps.FileName),"Modules");
        ps.EnvironmentVariables["ORBITA_FILE"]=path;
        ps.EnvironmentVariables["ORBITA_SIGNER"]=client.Publisher;
        using(var proc=Process.Start(ps))
        {
            if(!proc.WaitForExit(45000)){proc.Kill();return false;}
            return proc.ExitCode==0;
        }
    }

    private static void Extract(string folder,CancellationToken stop)
    {
        string root=Path.GetFullPath(folder)+Path.DirectorySeparatorChar;
        using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("Orbita.zip"))
        using(var zip=new ZipArchive(source,ZipArchiveMode.Read))
        {
            foreach(var entry in zip.Entries)
            {
                stop.ThrowIfCancellationRequested();
                var path=Path.GetFullPath(Path.Combine(folder,entry.FullName));
                if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                OrbitaStorage.EnsureFolder(Path.GetDirectoryName(path));
                if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("La instalación contiene archivos redirigidos.");
                entry.ExtractToFile(path,true);
            }
        }
    }

    public static long DownloadBytes
    {
        get { long bytes=0;foreach(var c in Clients)bytes+=c.Size;return bytes; }
    }
    public static void Prepare(string folder,Action<string,int> report,CancellationToken stop)
    {
        Prepare(folder,delegate(string step,int pct,long bytes){report(step,pct);},stop);
    }
    internal static void Prepare(string folder,Action<string,int,long> report,CancellationToken stop)
    {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var runtime=Path.Combine(folder,"runtime");
        OrbitaStorage.EnsureFolder(runtime);
        long total=DownloadBytes,done=0;
        using(var http=new HttpClient())
        {
            http.Timeout=TimeSpan.FromMinutes(20);
            foreach(var c in Clients)
            {
                stop.ThrowIfCancellationRequested();
                string target=Path.Combine(runtime,c.File);
                if(File.Exists(target)&&(File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("No se puede instalar sobre un archivo redirigido.");
                report("Comprobando "+c.Name,(int)(done*95/total),done);
                if(Verified(target,c)){done+=c.Size;continue;}
                string temp=Path.Combine(runtime,Guid.NewGuid().ToString("N")+".exe");
                try
                {
                    report("Descargando "+c.Name,(int)(done*95/total),done);
                    using(var response=http.GetAsync(c.Url,HttpCompletionOption.ResponseHeadersRead,stop).GetAwaiter().GetResult())
                    {
                        response.EnsureSuccessStatusCode();
                        if(response.RequestMessage.RequestUri.Scheme!="https")throw new InvalidDataException();
                        using(var source=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        using(stop.Register(source.Dispose))
                        {
                            if(source.CanTimeout)source.ReadTimeout=90000;
                            var buffer=new byte[131072];
                            int n,last=-1;
                            while((n=source.Read(buffer,0,buffer.Length))>0)
                            {
                                stop.ThrowIfCancellationRequested();
                                if(file.Length+n>c.Size)throw new InvalidDataException();
                                file.Write(buffer,0,n);
                                int pct=(int)((done+file.Length)*95/total);
                                if(pct!=last){report("Descargando "+c.Name,pct,done+file.Length);last=pct;}
                            }
                        }
                    }
                    done+=c.Size;
                    report("Verificando "+c.Name,(int)(done*95/total),done);
                    if(!Verified(temp,c))throw new InvalidDataException("No se verificó la descarga de "+c.Name+".");
                    stop.ThrowIfCancellationRequested();
                    if(File.Exists(target))File.Replace(temp,target,null);
                    else File.Move(temp,target);
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
        report("Preparando Órbita",96,done);
        Extract(folder,stop);
        stop.ThrowIfCancellationRequested();
        report("Órbita está lista",100,done);
    }

}

internal sealed partial class Setup:Form
{
    private static readonly Color Mint=Color.FromArgb(96,230,207);
    private static readonly Color Soft=Color.FromArgb(188,199,213);
    private readonly ActionButton install=new ActionButton();
    private CancellationTokenSource active;
    private bool ready;
    private readonly string folder=OrbitaStorage.ApplicationFolder;

    public Setup()
    {
        Text="Instalar Órbita";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(16,20,25);
        DoubleBuffered=true;
        ConnectMotion();
    }
    private Process playing;
    private void StopPreview()
    {
        var process=playing;
        playing=null;
        if(process==null)return;
        try{if(!process.HasExited)process.Kill();}catch{}
        process.Dispose();preview.Text="Escuchar";
    }
    private void PreviewVoice(object sender,EventArgs args)
    {
        if(playing!=null){StopPreview();return;}
        if(!ready||voice.SelectedItem==null)return;
        var choice=(VoiceChoice)voice.SelectedItem;
        var process=new Process{StartInfo=new ProcessStartInfo(Path.Combine(folder,"Orbita.exe"),"--probar-voz "+choice.Id)
            {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder},EnableRaisingEvents=true,SynchronizingObject=this};
        process.Exited+=(s,e)=>{
            if(playing!=process)return;
            if(process.ExitCode!=0){message="No se pudo reproducir la muestra.";Invalidate();}
            StopPreview();
        };
        playing=process;preview.Text="Detener";
        try{if(!process.Start())StopPreview();}
        catch{StopPreview();message="No se pudo reproducir la muestra.";Invalidate();}
    }
    private void SaveVoice()
    {
        StopPreview();
        try
        {
            var choice=(VoiceChoice)voice.SelectedItem;
            File.WriteAllText(Path.Combine(folder,"voz",VoiceChoice.SelectionFile),choice.Id);
            message="Puedes probar y cambiar la voz en Ajustes.";
        }
        catch{message="No se guardó la voz. Puedes elegirla en Ajustes.";}
        Invalidate();
    }
    private async void Install(object sender,EventArgs args)
    {
        if(active!=null||confirming)return;
        if(ready)
        {
            StopPreview();
            try
            {
                var start=new ProcessStartInfo(Path.Combine(folder,"Orbita.exe")){WorkingDirectory=folder,UseShellExecute=false};
                start.EnvironmentVariables["ORBITA_SETUP_CENTER"]=(Left+Width/2)+","+(Top+Height/2);
                Process.Start(start);
                Close();
            }
            catch{message=@"Abre D:\Orbita\Aplicacion\Orbita.exe.";Invalidate();}
            return;
        }
        active=new CancellationTokenSource();
        Transitions.Sound("click");
        StartProgress();
        try
        {
            var operation=active;
            Action<string,int,long> report=(step,pct,bytes)=>BeginInvoke((Action)(()=>{
                if(operation!=active||operation.IsCancellationRequested||pct==100)return;
                UpdateProgress(step,pct,bytes);
            }));
            await Task.Run(()=>Package.Prepare(folder,report,operation.Token));
            operation.Token.ThrowIfCancellationRequested();
            Transitions.Sound("done");
            ready=true;
            FinishProgress(true,"");
            SaveVoice();
        }
        catch(Exception ex)
        {
            if(!active.IsCancellationRequested)
                FinishProgress(false,ex is InvalidDataException?ex.Message:
                    ex is HttpRequestException?"Se interrumpió la conexión a Internet.":
                    "Revisa la conexión, el espacio libre y que Órbita esté cerrada. Vuelve a intentarlo.");
        }
        finally
        {
            bool canceled=active.IsCancellationRequested;
            active.Dispose();active=null;install.Enabled=true;
            if(canceled)Close();
        }
    }
    [STAThread]
    private static void Main()
    {
        bool first;
        using(var single=new Mutex(true,@"Local\Orbita.Instalador.131",out first))
        {
            if(!first)return;
            EnableDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Setup());
        }
    }
}
