namespace Orbita;

internal static partial class Diagnostics
{
    private static readonly Dictionary<string,string[]> evidence=new();
    private static readonly Dictionary<string,HashSet<string>> supplied=new();
    private static readonly Dictionary<string,string> samples=new();
    private static readonly HashSet<string> delivered=new();
    private static readonly HashSet<string> googleProof=new();
    private static void Exercised(string id,object input)
    {
        samples.TryAdd(id,JsonSerializer.Serialize(input));
        if(!supplied.TryGetValue(id,out var args))supplied.Add(id,args=new());
        foreach(var item in JsonSerializer.SerializeToElement(input).EnumerateObject())args.Add(item.Name);
    }
    private static void Proof(string id,bool pass,string effect,string negative,string limit="")
    {
        string[] values=[Operation.All[id].Group,id,pass?"OK":"FALLO",limit==""?"Local":"Parcial",effect,negative,limit==""?"Datos sintéticos. Sin sesión externa.":limit];
        evidence.Add(id,values);
        Check("Efecto y rechazo · "+id+(pass?"":" · "+negative),pass);
    }
    private static void WriteProofs(string folder)
    {
        var header="Familia\tAcción\tPrueba\tAlcance\tEfecto observado\tCaso negativo\tLímites\tCampos usados en casos positivos\tCampos sin prueba positiva\tDespacho MCP de prueba\tOtra interfaz de prueba\tNúmero de voz\tNombre por voz";
        string[] Row(string key)
        {
            var fields=Operation.All[key].Fields;
            var used=supplied.GetValueOrDefault(key)??[];
            return [..evidence[key],string.Join(", ",fields.Where(used.Contains)),string.Join(", ",fields.Where(k=>!used.Contains(k))),delivered.Contains(key)?"Entregado, denegado y revocado en simulación":"Sin verificar",
                googleProof.Contains(key)?"Google HTTP simulado":key is "claude_issues" or "claude_prs"?"GitHub HTTP simulado":"",
                VoiceActions.Index(Operation.All[key]).ToString(),VoiceActions.Title(Operation.All[key])];
        }
        var lines=Operation.All.Keys.Where(evidence.ContainsKey).Select(k=>string.Join("\t",Row(k).Select(s=>s.ReplaceLineEndings(" ").Replace('\t',' '))));
        File.WriteAllLines(Path.Combine(folder,"Acciones.tsv"),lines.Prepend(header),new UTF8Encoding(true));
    }
}
