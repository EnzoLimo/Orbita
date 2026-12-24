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
            "f5109dc868ec38703ad8f305e0aceece717cb60d4889873f434017af4e96cccb","OpenJS Foundation",100089160),
        new Client("piper.whl","Piper 1.9.2","https://files.pythonhosted.org/packages/2e/22/61932d4cc8cd39fe970a7ede457e32babee43bbc2b0ace51e235456ddb57/piper_tts-1.9.2-cp39-abi3-win_amd64.whl","0c89e953a9a8dd43fbac1137774607a6d8dc41364575c8ac743e17f5b1ff526c",null,34802488),
        new Client("es_AR-daniela-high.onnx","daniela","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_AR/daniela/high/es_AR-daniela-high.onnx","7CEB1FC0DAB349418C5B54A639AE9EE595212D7C9EA422220D8419163D5CC985",null,114199011),
        new Client("es_AR-daniela-high.onnx.json","daniela","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_AR/daniela/high/es_AR-daniela-high.onnx.json","AEDBF69647E1D754C62ECF8E0366CA5F16AF3E768E3C6B5329AF6EB6BDE3852B",null,7248),
        new Client("es_MX-claude-high.onnx","claude","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_MX/claude/high/es_MX-claude-high.onnx","3EF40A71EA63852CD8AB7E6FA7D2ECDCFA67A0B47C9C48E3F10E02EE02083EA0",null,63122309),
        new Client("es_MX-claude-high.onnx.json","claude","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_MX/claude/high/es_MX-claude-high.onnx.json","1AFC81F703C0E4CB3B4D7C0DCA096B8B54A98806807F0170CF5EB5557723C12D",null,4963),
        new Client("es_ES-sharvard-medium.onnx","sharvard","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_ES/sharvard/medium/es_ES-sharvard-medium.onnx","234DC4CF0FDB53CCB76B9B2C4D7EF1330364762674C1B78C1B62D8608C528A54",null,76753841),
        new Client("es_ES-sharvard-medium.onnx.json","sharvard","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_ES/sharvard/medium/es_ES-sharvard-medium.onnx.json","C3D92A576C2FB5AC5120C9FEEB6DD09E6577A564E20C75B91981EE1CEB441A90",null,6160),
        new Client("es_ES-davefx-medium.onnx","davefx","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_ES/davefx/medium/es_ES-davefx-medium.onnx","D2C9224E122321AAC3C33343957FFF4D0F465226CB74C66B0F520CA3F8C0DD07",null,63221984),
        new Client("es_ES-davefx-medium.onnx.json","davefx","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/es/es_ES/davefx/medium/es_ES-davefx-medium.onnx.json","7D82D069ECCCA0F87963BD23C33166FE1EF6D24A6B231543931BFE692397F256",null,6175),
        new Client("en_US-ljspeech-medium.onnx","ljspeech","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/en/en_US/ljspeech/medium/en_US-ljspeech-medium.onnx","6F52A751E2349ABE7A76735EB09DC1875298C77EA2342FFD2FEF79FF81B87F22",null,63531379),
        new Client("en_US-ljspeech-medium.onnx.json","ljspeech","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/en/en_US/ljspeech/medium/en_US-ljspeech-medium.onnx.json","141D612CC0A95ED7EFC1CA936B845C2364967F2E9217C5DBFCF69FC4D6C65860",null,4972),
        new Client("pt_BR-faber-medium.onnx","faber","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/pt/pt_BR/faber/medium/pt_BR-faber-medium.onnx","75E913EB463DB0B6AC7DDF68D3E4C9AC19ACE36DC3B710A81039B448352B8FFC",null,63221984),
        new Client("pt_BR-faber-medium.onnx.json","faber","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/pt/pt_BR/faber/medium/pt_BR-faber-medium.onnx.json","6B6801319E5A70AA4D75C63343515F55D1CD671ECD1AC511586BC16216812261",null,6257),
        new Client("fr_FR-siwis-medium.onnx","siwis","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx","B1D946FD68D0347155FA59BCE0A018924ABBEF3C1561181DB45CA463D83963EF",null,63221984),
        new Client("fr_FR-siwis-medium.onnx.json","siwis","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx.json","3B3EFDBCDCAE930C40D8255527170EC5C87BF05E510B67F53D75FD028DF40F43",null,6369),
        new Client("it_IT-paola-medium.onnx","paola","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/it/it_IT/paola/medium/it_IT-paola-medium.onnx","F9B8658AA8C01F8280AA88488F6E7643A639B6225A81514C40440A01F6364A20",null,63221984),
        new Client("it_IT-paola-medium.onnx.json","paola","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/it/it_IT/paola/medium/it_IT-paola-medium.onnx.json","10E46E8534DD2D4051F1534BA6542F189F854454ACEA44A6D45FF464A83260FA",null,6114),
        new Client("de_DE-thorsten-medium.onnx","thorsten","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/de/de_DE/thorsten/medium/de_DE-thorsten-medium.onnx","FD270EB3D1EBF91D763F8A0F949B1B1BEBDFEFAEA18C3AAF8577DD34536E064F",null,63221984),
        new Client("de_DE-thorsten-medium.onnx.json","thorsten","https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/de/de_DE/thorsten/medium/de_DE-thorsten-medium.onnx.json","E5BB7410DCBBCC0BE6F4544F6BC66612B315AB5CB3099EC44BB46D860BC7CCA9",null,6455)
    };

    private static bool Verified(string path,Client client)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=client.Size)return false;
        using(var stream=File.OpenRead(path))
        using(HashAlgorithm sha=client.Hash.Length==64?(HashAlgorithm)SHA256.Create():SHA512.Create())
            if(!String.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),client.Hash,StringComparison.OrdinalIgnoreCase))return false;
        if(client.Publisher==null)return true;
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
                string dir=c.File.Contains(".onnx")?Path.Combine(folder,"voz"):runtime;
                OrbitaStorage.EnsureFolder(dir);
                string target=Path.Combine(dir,c.File);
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
        string packages=Path.Combine(folder,@"voz\Lib\site-packages");
        using(var wheel=ZipFile.OpenRead(Path.Combine(runtime,"piper.whl")))
        {
            foreach(var entry in wheel.Entries)
            {
                stop.ThrowIfCancellationRequested();
                if(entry.Name.Length==0)continue;
                var path=Path.GetFullPath(Path.Combine(packages,entry.FullName));
                if(!path.StartsWith(packages+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                OrbitaStorage.EnsureFolder(Path.GetDirectoryName(path));
                if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                entry.ExtractToFile(path,true);
            }
        }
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
