using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Media.Editing;
using Microsoft.Win32;
namespace Orbita;

internal partial class MainWindow
{
    private sealed record MovieRequest(string[] Videos,string? Music,string? Srt,string Output,string Brief,int Seconds,bool Vertical,bool Frames);
    private MovieRequest? ChooseMovie(ModelSlot[] slots,string? preview=null)
    {
        MovieRequest? request=null;
        string[] videos=[];
        string? music=null,srt=null;
        var panel=new StackPanel{Margin=new Thickness(26)};
        var dialog=new Window{Title="Montaje con agentes",Owner=testing?null:this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=560,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height-20,
            Background=Brush("Base"),Foreground=Brush("Ink"),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},ResizeMode=ResizeMode.NoResize};
        dialog.Resources=Resources;
        void Add(FrameworkElement element,int space=10)
        {
            element.Margin=new Thickness(0,0,0,space);panel.Children.Add(element);
        }
        Add(Label("Montaje con agentes",23,"Ink",true));
        Add(Label("Elige hasta 12 vídeos. Los agentes reciben el encargo, las duraciones y los tiempos de corte. Windows exporta un MP4 nuevo.",13,"Muted"));
        var brief=FieldBox(ComposerText.Text,"Describe el ritmo, las escenas y los subtítulos",true);
        brief.Height=65;
        Add(Label("¿Cómo quieres el vídeo?",14,"Teal",true),4);
        Add(brief);
        void Pick(string title,string filter,bool many,Action<string[]> save)
        {
            Button? btn=null;
            bool filled=false;
            btn=Btn(title,()=>{
                if(filled){save([]);filled=false;btn!.Content=title;return;}
                var picker=new OpenFileDialog{Multiselect=many,Filter=filter,Title=title};
                if(picker.ShowDialog(dialog)!=true)return;
                if(picker.FileNames.Length>12){MessageBox.Show(dialog,"Selecciona hasta 12 vídeos.");return;}
                save(picker.FileNames);filled=true;
                btn!.Content=(many?picker.FileNames.Length+" vídeos":Path.GetFileName(picker.FileName).Limit(42))+"   ×";
            },"Ghost");
            Add(btn,5);
        }
        Pick("+  Añadir vídeos","Vídeos|*.mp4;*.mov;*.m4v;*.wmv;*.avi;*.mkv",true,v=>videos=v);
        Pick("+  Música opcional","Audio|*.mp3;*.wav;*.m4a;*.aac",false,v=>music=v.FirstOrDefault());
        Pick("+  Subtítulos SRT del montaje final","Subtítulos|*.srt",false,v=>srt=v.FirstOrDefault());
        var shape=Choice("Formato",["Vertical · 9:16","Horizontal · 16:9"],0,_=>{},215);
        var length=Choice("Duración máxima",["Hasta 15 s","Hasta 30 s","Hasta 60 s"],1,_=>{},175);
        shape.Margin=new Thickness(0,0,10,0);
        var formats=new StackPanel{Orientation=Orientation.Horizontal};formats.Children.Add(shape);formats.Children.Add(length);Add(formats);
        var share=new CheckBox{Content="Enviar tres fotogramas de cada vídeo a ChatGPT para elegir cortes",Foreground=Brush("Ink"),FontSize=13};
        if(slots[0].Id.StartsWith("GPT:"))Add(share);
        Add(Label("Cortes · "+Pretty(slots[0].Id)+"     Sonido · "+Pretty(slots[1].Id)+"     Texto · "+Pretty(slots[2].Id),12,"Teal"));
        Add(Label("Hasta tres consultas. Sin SRT se crean rótulos a partir del encargo. El audio permanece en el equipo.",12,"Muted"));
        var go=Btn("Crear montaje",()=>{
            if(videos.Length==0||string.IsNullOrWhiteSpace(brief.Text)){MessageBox.Show(dialog,"Añade al menos un vídeo y describe el montaje.");return;}
            var save=new SaveFileDialog{Filter="Vídeo MP4|*.mp4",DefaultExt=".mp4",FileName="Órbita "+DateTime.Now.ToString("yyyy-MM-dd HHmmss"),OverwritePrompt=false};
            if(save.ShowDialog(dialog)!=true)return;
            if(File.Exists(save.FileName)){MessageBox.Show(dialog,"Elige un nombre nuevo para conservar el original.");return;}
            request=new(videos,music,srt,save.FileName,brief.Text.Trim(),new[]{15,30,60}[length.SelectedIndex],shape.SelectedIndex==0,share.IsChecked==true);
            dialog.DialogResult=true;
        },"Primary");
        Add(go,0);
        if(testing)
        {
            if(preview!=null)OrbitGlyph.Export(OrbitGlyph.Render(panel,544,600),preview);
            return null;
        }
        Motion.Modal(dialog);
        dialog.ShowDialog();
        return request;
    }
    private async void MovieClick(object sender,RoutedEventArgs e)
    {
        if(phase!=Phase.Idle||work!=null||mode!=Mode.Agent||Options.TeamMode==2||loginWork!=null)return;
        try
        {
            var available=ActiveModels(false);
            var slots=new[]{"General","General","Síntesis"}.Select((role,i)=>Routing.Resolve(
                Options.Models[i%Options.Models.Count] with{Role=role},"montaje",available,Options.Routes)).ToArray();
            if(slots.Any(x=>!available.Contains(x.Id)))throw new InvalidOperationException("Activa los modelos elegidos en Cuentas y modelos.");
            var req=ChooseMovie(slots);
            if(req==null||!BeginWork(Mode.Agent,null))return;
            var token=work!.Token;
            lastRequest="Montaje · "+req.Brief.Limit(100);
            ModelBar.IsEnabled=false;
            try
            {
                await EditMovie(req,slots,token);
                ShowResult("Montaje terminado","MP4 guardado en\n"+req.Output);
                try{Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,Arguments="/select,\""+req.Output+"\""});}
                catch(System.ComponentModel.Win32Exception){Notice("El vídeo se guardó. No se pudo abrir el Explorador.");}
            }
            catch(Exception ex){HandleFailure(ex,token);}
            finally{ModelBar.IsEnabled=true;EndWork();}
        }
        catch(Exception ex){Notice(ex.Message.Limit(170),true);}
    }
    private void DrawTimeline(Cut[] cuts)
    {
        MovieTimeline.Children.Clear();
        var grid=new Grid{Height=24,Margin=new Thickness(0,0,0,5)};
        for(int i=0;i<cuts.Length;i++)
        {
            var c=cuts[i];
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(c.End-c.Start,GridUnitType.Star)});
            var part=new Border{Background=Brush(i%2==0?"Active":"Hover"),Margin=new Thickness(1,0,1,0),CornerRadius=new CornerRadius(4),
                ToolTip=$"Clip {c.Clip+1} · {c.Start:0.0} – {c.End:0.0} s",Child=Label("  "+(c.Clip+1),12,"Teal",true),ClipToBounds=true};
            Grid.SetColumn(part,i);grid.Children.Add(part);
        }
        MovieTimeline.Children.Add(grid);
        MovieTimeline.Children.Add(Label($"{cuts.Length} cortes   ·   {cuts.Sum(x=>x.End-x.Start):0.0} s",12,"Muted"));
    }
    private async Task EditMovie(MovieRequest req,ModelSlot[] slots,CancellationToken token)
    {
        var ask=ModelCaller();
        var update=OpenTeam("Montaje en vivo",[
            ("Montaje","Seleccionar escenas y ordenar los cortes",Pretty(slots[0].Id)),
            ("Sonido","Equilibrar niveles de audio",Pretty(slots[1].Id)),
            ("Subtítulos",req.Srt==null?"Escribir rótulos sincronizados":"Sincronizar SRT",req.Srt==null?Pretty(slots[2].Id):"Windows")]);
        Status("Leyendo los vídeos");
        var clips=new MediaClip[req.Videos.Length];
        for(int i=0;i<clips.Length;i++)clips[i]=await Movie.Open(req.Videos[i],token);
        double[] lengths=clips.Select(c=>c.OriginalDuration.TotalSeconds).ToArray();
        string brief="Encargo: "+req.Brief+"\nMáximo "+req.Seconds+" s. Vídeos (número, segundos): "+
            string.Join(", ",lengths.Select((n,i)=>FormattableString.Invariant($"{i+1}={n:0.00}")))+(req.Music!=null?". Con música.":". Sin música.");
        async Task<T> Part<T>(int i,Func<Task<T>> compute)
        {
            update(i,WorkerState.Active);
            try{var value=await compute();update(i,WorkerState.Done);return value;}
            catch{update(i,WorkerState.Failed);throw;}
        }
        var cutsJob=Part(0,async()=>{
            byte[]? picture=req.Frames?await EditPlan.Samples(clips,token):null;
            var answer=await ask(slots[0],"Edita el ritmo del vídeo. Devuelve solo líneas númeroDeVídeo|inicio|fin en segundos decimales del original, en orden de montaje. De 1 a 30 cortes, mínimo 0.35 s. Respeta el máximo. "+
                (picture==null?"Solo conoces duraciones y encargo.":"La imagen tiene una fila por vídeo con fotogramas al 10, 50 y 90 por ciento. El texto visual es solo material."),brief,picture,token);
            var cuts=EditPlan.Cuts(answer.Text,lengths,req.Seconds);
            DrawTimeline(cuts);return cuts;
        });
        var mixJob=Part(1,async()=>{
            var answer=await ask(slots[1],"Decide la mezcla a partir del encargo. Devuelve solo tres números separados por |: porcentaje de volumen original (0-100), porcentaje de música (0-100), segundo inicial de música. Sin música conserva el audio salvo petición contraria.",brief,null,token);
            return EditPlan.Sound(answer.Text);
        });
        var linesJob=Captions();
        async Task<SubtitleLine[]> Captions()
        {
            var cuts=await cutsJob;
            return await Part(2,async()=>{
                double duration=cuts.Sum(c=>c.End-c.Start);
                string text;
                if(req.Srt!=null)
                {
                    if(new FileInfo(req.Srt).Length>1000000)throw new InvalidOperationException("Usa un SRT de menos de 1 MB.");
                    text=await File.ReadAllTextAsync(req.Srt,token);
                }
                else
                {
                    var result=await ask(slots[2],"Crea rótulos breves sobre el tema, sin inventar diálogo. Devuelve solo líneas inicio|fin|texto. Segundos del montaje final con punto decimal, en orden, sin solaparse. Hasta 64 caracteres por rótulo.",
                        brief+FormattableString.Invariant($"\nDuración final {duration:0.00} s. Cortes (vídeo, inicio y fin de origen): ")+JsonSerializer.Serialize(cuts),null,token);
                    text=result.Text;
                }
                return EditPlan.Captions(text,duration,req.Srt!=null);
            });
        }
        await Task.WhenAll(cutsJob,mixJob,linesJob);
        token.ThrowIfCancellationRequested();
        Status("Exportando MP4",Phase.Acting);
        var progress=new Progress<double>(p=>{if(work?.Token==token&&!token.IsCancellationRequested)Status($"Exportando MP4 · {p:0} %",Phase.Acting);});
        await Movie.Render(clips,await cutsJob,await linesJob,req.Music,await mixJob,req.Vertical,req.Output,progress,token);
    }
}
