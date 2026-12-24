using System.Windows;
using System.Windows.Threading;

namespace Orbita;

internal static class Program
{
    internal static bool ExplicitVoice(string[] args)=>args.Count(a=>a=="--manos-libres")==1&&
        args.All(a=>a is "--manos-libres" or "--sin-atajos");
    [STAThread]
    public static int Main(string[] args)
    {
        if(args is ["--probar-voz",var id])
        {
            var pick=VoiceChoice.All.FirstOrDefault(v=>v.Id==id);
            if(pick==null||!NeuralVoice.Available(pick))return 2;
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
            try{NeuralVoice.Render(pick.Id,pick.Sample,true,timeout.Token).GetAwaiter().GetResult();return 0;}
            catch{return 1;}
        }
        if(args is ["--configurar-voz"])
        {
            try{OrbitaStorage.Start();return LiveSettings.Configure()?0:1;}
            catch(Exception ex){MessageBox.Show(ex.Message,"Órbita · Voz",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
        }
        if(args is ["--prueba-local"])return LocalVoiceProbe.Test().GetAwaiter().GetResult();
        if(args is ["--verificar-13",var block,var folder]&&block is "cuenta" or "equipo" or "isla")return Diagnostics.Verify13(block,folder);
        if(args.Length>0&&args[0] is not ("--bandeja" or "--sin-atajos")&&!ExplicitVoice(args))return 2;
        if(args.Length>0&&args[0].StartsWith("--verificar",StringComparison.Ordinal)&&args is not ["--verificar-acciones",_])return 2;
        if (args is ["--verificar-acciones", var output])
            return Diagnostics.RunActions(output);

        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        if (args is ["--diagnostico", ..])
            return Diagnostics.Run(args.Skip(1).ToArray());

        using var instance = new Mutex(true, @"Local\Orbita.AsistenteVisual.ChatGPT", out bool first);
        if (!first)
        {
            if (!args.Contains("--bandeja")&&EventWaitHandle.TryOpenExisting(@"Local\Orbita.Mostrar.ChatGPT", out var show))
                using (show) show.Set();
            return 0;
        }
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Orbita.Mostrar.ChatGPT");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            OrbitaStorage.Start();
            var profile = new Vault();
            LiveSettings.ImportChoice(profile);
            var window = new MainWindow(profile, false);
            app.MainWindow = window;
            var registered = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
                app.Dispatcher.InvokeAsync(window.OpenApplication), null, Timeout.Infinite, false);
            app.DispatcherUnhandledException += (_, e) =>
            {
                window.ReportError(e.Exception);
                e.Handled = true;
            };
            if(ExplicitVoice(args))
            {
                void Visible(object? sender,EventArgs e)
                {
                    window.ContentRendered-=Visible;
                    window.ActivateVoiceVisible();
                }
                window.ContentRendered+=Visible;
            }
            window.Start(args.Contains("--bandeja"),args.Contains("--sin-atajos"));
            try { return app.Run(); }
            finally { registered.Unregister(null); window.Dispose(); }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Órbita · Inicio", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}

