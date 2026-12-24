using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace Orbita;

internal sealed record LiveSettings(string Key,string Voice,bool Auto,bool? Cloud=null,int Speed=100)
{
    internal bool Local=>Cloud!=true||Key.Length==0;
    internal static LiveSettings Default=>new("",VoiceChoice.All[0].Name,false,false);
    private static string WakeFile=>Path.Combine(Path.GetDirectoryName(FileName)!,"activar-por-nombre");
    internal static bool WakeEnabled=>File.Exists(WakeFile);
    internal static void SetWake(bool enabled)
    {
        if(enabled)
        {
            if(Read() is {Auto:true} current)(current with{Auto=false}).Save();
            Directory.CreateDirectory(Path.GetDirectoryName(WakeFile)!);
            File.WriteAllText(WakeFile,"Órbita");
        }
        else File.Delete(WakeFile);
    }
    private static string FileName=>Path.Combine(OrbitaStorage.Profile,"voz-live.dat");

    internal static LiveSettings? Read(string? path=null)
    {
        path??=FileName;
        if(!File.Exists(path))return null;
        try
        {
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            try
            {
                var saved=JsonSerializer.Deserialize<LiveSettings>(bytes);
                if(saved is {Cloud:null or true})return Default with{Key=saved.Key,Cloud=false};
                using var record=JsonDocument.Parse(bytes);
                if(saved!=null&&!record.RootElement.TryGetProperty(nameof(Speed),out _))
                    return Default with{Key=saved.Key,Auto=saved.Auto};
                return saved==null?null:saved with{Voice=VoiceChoice.For(saved.Voice).Name,Speed=Math.Clamp(saved.Speed,85,115)};
            }
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        catch{return null;}
    }

    private void Save(string? path=null)
    {
        path??=FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(this);
        try
        {
            File.WriteAllBytes(path+".tmp",ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            File.Move(path+".tmp",path,true);
        }
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }

    internal static void ImportChoice(Vault profile)
    {
        var pending=Path.Combine(Engines.Root,"voz",VoiceChoice.SelectionFile);
        if(!File.Exists(pending))return;
        try
        {
            var id=File.ReadAllText(pending).Trim();
            var choice=VoiceChoice.All.FirstOrDefault(v=>v.Id==id);
            if(choice==null||!NeuralVoice.Available(choice))return;
            var path=Path.Combine(profile.Folder,"voz-live.dat");
            var saved=Read(path)??Default;
            (saved with{Voice=choice.Name,Cloud=false}).Save(path);
            var options=profile.Data.Options;
            if(options.OnboardingStatus==FirstRunStatus.Pending)
            {
                options.Personal.ReplyLanguage=choice.Language;
                if(options.OnboardingDraft is {} draft)draft.Values.ReplyLanguage=choice.Language;
                profile.Save();
            }
            File.Delete(pending);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or CryptographicException)
        { /* Keep the choice for the next start if the profile is temporarily locked. */ }
    }

    internal static bool Configure(Window? owner=null)
    {
        var current=Read()??Default;
        var selected=VoiceChoice.For(current.Voice);
        var choices=VoiceChoice.All.Where(NeuralVoice.Available).ToArray();
        using var closing=new CancellationTokenSource();
        CancellationTokenSource? preview=null;
        var form=new StackPanel{Margin=new Thickness(24)};
        var window=new Window{Title="Órbita · Voz en vivo",Width=484,SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height,Content=new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
            WindowStartupLocation=WindowStartupLocation.CenterScreen,FontSize=14,ResizeMode=ResizeMode.NoResize,
            Background=new SolidColorBrush(Color.FromRgb(16,20,25)),Foreground=Brushes.White};
        if(owner?.IsVisible==true)
        {
            window.Owner=owner;window.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            window.Resources.MergedDictionaries.Add(owner.Resources);
        }
        window.Closed+=(_,_)=>closing.Cancel();
        TextBlock Line(string caption,int size=14)
        {
            var line=new TextBlock{Text=caption,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,8)};
            form.Children.Add(line);return line;
        }
        Line("Voz y escucha",24);
        Line("Elige en qué idioma te responde. Órbita detecta lo que hablas en este equipo. Las consultas al asistente se envían como texto.");
        Line("Idioma");
        var language=new ComboBox{ItemsSource=choices.Select(v=>v.LanguageName).Distinct().ToArray(),Padding=new Thickness(8)};
        form.Children.Add(language);
        Line("Voz");
        var voice=new ComboBox{Padding=new Thickness(8),MinHeight=36};
        form.Children.Add(voice);
        language.SelectionChanged+=(_,_)=>{
            var filtered=choices.Where(v=>v.LanguageName==(string)language.SelectedItem).ToArray();
            voice.ItemsSource=filtered;
            voice.SelectedItem=filtered.Contains(selected)?selected:filtered.FirstOrDefault();
        };
        language.SelectedItem=choices.Contains(selected)?selected.LanguageName:choices.FirstOrDefault()?.LanguageName;
        var speedLabel=Line($"Velocidad · {current.Speed} %");
        var speed=new Slider{Minimum=85,Maximum=115,Value=current.Speed,TickFrequency=5,IsSnapToTickEnabled=true};
        form.Children.Add(speed);
        var hear=new Button{Content="Escuchar muestra",Padding=new Thickness(14,7,14,7),Margin=new Thickness(0,10,0,6),HorizontalAlignment=HorizontalAlignment.Left};
        form.Children.Add(hear);
        voice.SelectionChanged+=(_,_)=>preview?.Cancel();
        speed.ValueChanged+=(_,_)=>{preview?.Cancel();speedLabel.Text=$"Velocidad · {speed.Value:0} %";};
        Line("Al abrir Órbita");
        var start=new ComboBox{ItemsSource=new[]{"Micrófono apagado","Esperar a que diga «Órbita»","Conversar directamente"},
            SelectedIndex=WakeEnabled?1:current.Auto?2:0,Padding=new Thickness(6)};
        form.Children.Add(start);
        AutomationProperties.SetName(language,"Idioma de la voz");
        AutomationProperties.SetName(voice,"Voz");
        AutomationProperties.SetName(speed,"Velocidad de lectura en porcentaje");
        AutomationProperties.SetName(start,"Activación al abrir Órbita");
        Line("Di «Órbita» para empezar. Puedes interrumpir con tu voz o escribir en la isla. «Termina la conversación» vuelve a la espera. «Apaga el micrófono» detiene toda la escucha.");
        var message=Line("");
        hear.Click+=async (_,_)=>{
            if(preview!=null){preview.Cancel();return;}
            if(voice.SelectedItem is not VoiceChoice pick)return;
            using var sample=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            preview=sample;hear.Content="Detener muestra";message.Text="";
            int pace=(int)speed.Value;
            try{await Task.Run(()=>NeuralVoice.Render(pick.Id,pick.Sample,true,sample.Token,speed:pace),sample.Token);}
            catch(OperationCanceledException){}
            catch{message.Text="No se pudo reproducir la muestra. Revisa la salida de audio.";}
            finally{preview=null;hear.Content="Escuchar muestra";}
        };
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        form.Children.Add(buttons);
        Button Add(string caption)
        {
            var b=new Button{Content=caption,Padding=new Thickness(14,7,14,7),Margin=new Thickness(0,0,10,0)};
            buttons.Children.Add(b);return b;
        }
        var save=Add("Guardar");
        if(owner?.TryFindResource("Primary") is Style style)save.Style=style;
        if(choices.Length==0){save.IsEnabled=hear.IsEnabled=false;message.Text="Faltan las voces. Completa la instalación de Órbita.";}
        save.Click+=(_,_)=>{
            if(voice.SelectedItem is not VoiceChoice pick)return;
            try
            {
                new LiveSettings(current.Key,pick.Name,start.SelectedIndex==2,false,(int)speed.Value).Save();
                SetWake(start.SelectedIndex==1);
            }
            catch{message.Text="Windows no permitió guardar la configuración.";return;}
            window.DialogResult=true;
        };
        Add("Cancelar").IsCancel=true;
        Motion.Modal(window);
        return window.ShowDialog()==true;
    }
}
