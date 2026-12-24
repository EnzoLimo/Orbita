namespace Orbita;

internal partial class MainWindow
{
    private readonly List<string> gptModels=[];
    private readonly PersonalAgent[] clients=[new()];
    private readonly Dictionary<string,(string Id,string[] Models)> sessions=new();
    private bool claudeApproved;
    private string providerNote="";
    private static readonly string[] roles=["General","Código","Revisión","Imágenes","Investigación","Síntesis"];
    private string Pretty(string id)
    {
        var split=id.Split(':',2);
        if(split.Length==2&&split[0].StartsWith("API-"))
            return split[1]+" · "+(apis.FirstOrDefault(a=>a.Prefix==split[0]+":")?.Display??"Desconectada")+" API";
        return split.Length==1?(id=="auto"?"Automático":id):split[0] switch{
            "GPT"=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(split[1].Replace("gpt-","GPT-").Replace("-astra"," Astra").Replace("-terra"," Terra").Replace("-sol"," Sol").Replace("-luna"," Luna")),
            "Anthropic"=>"Claude "+CultureInfo.InvariantCulture.TextInfo.ToTitleCase(split[1]),
            "Google"=>"Gemini · vuelve a elegir",
            "GeminiWeb"=>WebLinked?"Gemini web":"Gemini web · vincular",
            _=>split[1]+" · volver a elegir"};
    }
    private List<string> Available()
    {
        List<string> items=["auto"];
        if(WebLinked)items.Add(GeminiWeb.Id);
        items.AddRange(gptModels.Select(m=>"GPT:"+m));
        foreach(var api in apis.Where(x=>x.Enabled))items.AddRange(api.Catalog.Select(id=>api.Prefix+id));
        foreach(var client in clients)
            if(sessions.TryGetValue(client.Name,out var user))items.AddRange(user.Models.Select(m=>client.Prefix+m));
        return items;
    }
    private void ModelsPage()
    {
        Heading("Cuentas y modelos","Elige una cuenta o conecta una API. Las API tienen facturación independiente y vuelven a estar en pausa al reiniciar Órbita.");
        Row("ChatGPT",ChatReady?$"Activo · {gptModels.Count} modelos del plan":CanApprove?"Sesión iniciada · falta confirmar el uso de la cuota.":"Elige tu cuenta personal o de trabajo.",
            Btn(ChatReady?"Cuenta":CanApprove?"Confirmar uso":"Iniciar sesión",()=>ShowPage("ChatGPT"),ChatReady?"Ghost":"Primary"));
        if(providerNote!="")Row("Conexión",providerNote,loginWork==null?Buttons():Btn("Cancelar",()=>loginWork?.Cancel(),"Ghost"));
        Row("Claude","Claude.ai abre tu cuenta web. Para utilizar Claude con los agentes, Anthropic requiere una API compatible con facturación independiente.",
            Buttons(Btn("Conectar API",()=>AddApi("Claude")),Btn("Abrir Claude.ai",()=>WebChat("https://claude.ai/"),"Ghost")));
        ApiRows();
        Heading("Selección automática","Usa + para combinar modelos. En paralelo cada uno responde por su cuenta. Por etapas comparte la respuesta anterior. Las API solo se usan si eliges el modelo o asignas una regla explícita.");
        var active=Available();
        foreach(var role in roles)
        {
            var ids=active.ToList();
            var saved=Options.Routes.GetValueOrDefault(role,"auto");
            if(!ids.Contains(saved))ids.Add(saved);
            Row(role,"",Choice("Modelo para "+role,ids.Select(v=>Pretty(v)+(v!=saved||active.Contains(v)?"":" · desconectado")),ids.IndexOf(saved),i=>Options.Routes[role]=ids[i],244));
        }
    }
}
