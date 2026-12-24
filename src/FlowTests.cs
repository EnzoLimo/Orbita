namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task FlowTests()
    {
        using var brain=new Brain();
        var profile=new Profile();
        var desk=new PracticeDesktop();
        var view=new Simulation();
        var agent=new Agent(view,profile,brain,Task.FromResult(new List<Installed>()),desk);
        Task<string> Send(string line)=>agent.Run(line,Mode.Agent,null,null,"",CancellationToken.None);
        await Send("Crea flujo Vídeo: Crea una tarea Ensayar | Crea documento Guion: Párrafo");
        var flow=profile.Desk.Flows.Single();
        Check("Flujos · crear y listar sin ejecutar",(await Send("Mis flujos")).Contains("Vídeo")&&flow.Next==0&&profile.Desk.Items.Count==0);
        view.OnReview=p=>{if(p.Content=="Crea documento Guion: Párrafo")view.Accept=false;};
        try{await Send("Ejecuta flujo Vídeo");}catch(OperationCanceledException){}
        Check("Flujos · pausa sin repetir pasos",profile.Desk.Items.Count==1&&flow.Next==1&&flow.Paused&&profile.Desk.Papers.Count==0&&agent.PrivateResult);
        view.OnReview=null;view.Accept=true;
        var restored=JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(profile))!;
        agent=new Agent(view,restored,brain,Task.FromResult(new List<Installed>()),desk);
        flow=restored.Desk.Flows.Single();
        await Send("Reintenta flujo Vídeo");
        Check("Flujos · reintentar después de reiniciar",restored.Desk.Items.Count==1&&flow.Next==2&&!flow.Paused&&restored.Desk.Papers.Single().Body=="Párrafo");
        await Send("Añade a flujo Vídeo: Completa la tarea Ensayar");
        await Send("Cancela flujo Vídeo");
        Check("Flujos · ampliar y detener cola",flow.Paused&&flow.Steps.Count==3&&!restored.Desk.Items.Single().Done);
        await Send("Continúa flujo "+flow.Id);
        await Send("Revisa flujo "+flow.Id);
        Check("Flujos · revisar finalización",flow.Seen&&restored.Desk.Items.Single().Done&&(await Send("Ver flujo Vídeo")).Contains("Revisado"));
        await Send("Crea flujo Prueba: Ejecuta flujo Vídeo");
        bool refused=false;
        try{await Send("Ejecuta flujo Prueba");}catch(InvalidOperationException){refused=true;}
        Check("Flujos · impedir llamadas recursivas",refused&&restored.Desk.Flows.Last().Paused&&desk.Events.Count==0&&!brain.Loaded);
    }
}
