using Windows.Media.Editing;
using NAudio.Wave;
using System.Windows;

namespace Orbita;
internal partial class MainWindow
{
    internal void TeamExample(string dir,Action<string,bool> check)
    {
        if(!testing)throw new InvalidOperationException();
        void Render(string name)=>OrbitGlyph.Export(OrbitGlyph.Render((FrameworkElement)Content,970,710),Path.Combine(dir,name+".png"));
        SetMode(Mode.Look);
        OpenTeam("Oculto",[("a","a","a"),("b","b","b")]);
        check("Fuera de Agente no aparecen cursores ni montaje",TeamTools.Visibility==Visibility.Collapsed&&TeamBoard.Visibility==Visibility.Collapsed);
        SetMode(Mode.Agent);
        OpenTeam("Solo",[("a","a","a")]);
        check("Un modelo sin equipo no activa la vista",TeamBoard.Visibility==Visibility.Collapsed);
        Render("Inicio");
        ChooseMovie([new("GPT:gpt-6.1-terra"),new("Google:gemini-helium-low"),new("Anthropic:sonnet")],Path.Combine(dir,"Opciones.png"));
        check("Las órdenes del escritorio mantienen un único control",!UseModels("abre calculadora",Mode.Agent,null));
        check("Una tarea compuesta puede delegarse",UseModels("Crea un plan y estima el tiempo",Mode.Agent,null));
        var update=OpenTeam("Equipo en vivo",[("Investigación","Comparar enfoques","Gemini"),("Desarrollo","Implementar la solución","Claude"),("Revisión","Probar los casos límite","ChatGPT"),("Coordinación","Integrar la entrega","ChatGPT")]);
        update(0,WorkerState.Done);update(1,WorkerState.Active);update(2,WorkerState.Active);
        check("Un cursor por agente",lanes.Count==4&&teamDone==1&&TeamBoard.Visibility==Visibility.Visible);
        Render("Equipo");
        var editing=OpenTeam("Montaje en vivo",[("Montaje","Ordenar los cortes","Claude"),("Sonido","Mezclar el audio","Gemini"),("Subtítulos","Escribir rótulos","ChatGPT")]);
        update(0,WorkerState.Done);
        check("Ignora estados de la tarea anterior",teamDone==0);
        editing(0,WorkerState.Done);editing(1,WorkerState.Active);editing(2,WorkerState.Active);
        DrawTimeline([new(0,0,2),new(1,3,7),new(0,2,5)]);
        Render("Edicion");
        CloseTeam();
        check("Cierre del panel",lanes.Count==0&&TeamBoard.Visibility==Visibility.Collapsed);
    }
}
internal static partial class Diagnostics
{
    private static async Task CheckMovie(string dir)
    {
        using(var view=new MainWindow(new Vault(Path.Combine(dir,"demo")),true))view.TeamExample(dir,Check);
        var jobs=Team.Parse("EQUIPO|Guion|Construye un esquema\nEQUIPO|Edición|Evalúa el ritmo");
        Check("Decisión del coordinador",jobs.Length==2&&Team.Parse("Hola").Length==0&&Team.Parse("EQUIPO|A|x").Length==0);
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int count=0;
        var merged=await Team.Solve(jobs,async(i,p,t)=>{
            if(i==2)return p.Contains("idea 0")&&p.Contains("idea 1")?"final":"incompleto";
            if(Interlocked.Increment(ref count)==2)gate.TrySetResult();
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(3),t);
            return "idea "+i;
        },(_,_)=>{},default);
        Check("Especialistas simultáneos y síntesis",merged=="final");
        var partial=await Team.Solve(jobs,(i,p,t)=>i==0?throw new InvalidOperationException():Task.FromResult("parcial"),(_,_)=>{},default);
        Check("Fallo parcial identificado",partial.Contains("Guion")&&partial.Contains("parcial"));
        try{await Team.Solve(jobs,(i,p,t)=>Task.FromResult("x"),(_,_)=>{},new CancellationToken(true));Check("Cancelar",false);}
        catch(OperationCanceledException){Check("Cancelación del equipo",true);}
        var cuts=EditPlan.Cuts("1|0.3|1.5\n2|0.8|2\n5|10|30\n1|-5|10",[3,3],3);
        Check("Descarta cortes inválidos",cuts.Length==2);
        var subs=EditPlan.Captions("1\n00:00:00,000 --> 00:00:01,000\nÓrbita · Una idea\n\n2\n00:00:01,300 --> 00:00:02,350\nTres agentes",2.4,true);
        Check("Importación SRT y rótulos",subs.Length==2&&EditPlan.Captions("0|3|Título",2.4,false).Single().End==2.4);
        var tones=Path.Combine(dir,"tono.wav");
        using(var audio=new WaveFileWriter(tones,new WaveFormat(44100,16,1)))
            for(int n=0;n<132300;n++)audio.WriteSample((float)Math.Sin(n*Math.PI*880/44100)*0.05f);
        string output=Path.Combine(dir,"Montaje-"+Guid.NewGuid().ToString("N")[..6]+".mp4");
        MediaClip[] clips=[MediaClip.CreateFromColor(global::Windows.UI.Color.FromArgb(255,25,100,142),TimeSpan.FromSeconds(3)),
            MediaClip.CreateFromColor(global::Windows.UI.Color.FromArgb(255,182,72,90),TimeSpan.FromSeconds(3))];
        await Movie.Render(clips,cuts,subs,tones,EditPlan.Sound("80|35|0.1"),true,output,null,default);
        var result=await Movie.Open(output,default);
        Check("Montaje MP4 · dos cortes y pista de sonido",Math.Abs(result.OriginalDuration.TotalSeconds-2.4)<0.2&&result.EmbeddedAudioTracks.Count>0);
        var preview=await EditPlan.Samples([result],default);
        File.WriteAllBytes(Path.Combine(dir,"Muestra.png"),preview);
        Check("Muestra para el agente de montaje",preview.Length>256);
        var recut=Path.Combine(dir,"Recorte-"+Guid.NewGuid().ToString("N")[..6]+".mp4");
        await Movie.Render([result],[new(0,1.35,2.25),new(0,0.15,1.05)],[],null,new(0.6,0,0),false,recut,null,default);
        var reopened=await Movie.Open(recut,default);
        Check("Reordenar dos tramos de archivo y exportar horizontal",Math.Abs(reopened.OriginalDuration.TotalSeconds-1.8)<0.2&&reopened.GetVideoEncodingProperties().Width==1280);
        try{await Movie.Render(clips,cuts,subs,null,new(1,0,0),false,output,null,default);Check("Conserva el destino",false);}
        catch(InvalidOperationException){Check("Conserva el destino",File.Exists(output));}
    }
}
