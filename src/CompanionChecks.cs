namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task CompanionCases(string output)
    {
        foreach(var op in Operation.All.Values.Where(t=>Agent.IsCompanion(t.Id)))
        {
            string id=op.Id;
            try
            {
                using var brain=new Brain();using var web=new RepositoryMock();
                var p=new Profile{Desk=ExampleDesk()};var ui=new Simulation();
                p.Desk.Threads[0]=p.Desk.Threads[0] with{Folder="prueba/repo"};
                var desk=new PracticeDesktop();desk.Active=desk.Editor;
                var agent=new Agent(ui,p,brain,Task.FromResult(new List<Installed>()),desk){TestRepository=web};
                async Task<string> Run(object data,Resource? attachment=null)
                {
                    string answer=await agent.Run("local "+id+" "+JsonSerializer.Serialize(data),Mode.Agent,desk.Active,attachment,"",default);
                    Exercised(id,data);return answer;
                }
                if(Agent.IsViewer(id))
                {
                    object args=op.Group=="bot"?new{bot="general"}:id=="cue_screen"?new{agent_id="general",task_id="hilo",viewer_part="right",wake=false,from="panel"}:new{task_id="hilo"};
                    string value=await Run(args);
                    bool effect=ui.Captures==2&&value.Contains("2 imágenes")&&ui.FrameWidth==(id=="cue_screen"?330:660)&&
                        ui.ViewerLabel.Contains(op.Group=="bot"?"General":"Ideas")&&ui.Count==1;
                    bool extra=true;
                    if(id=="cue_screen")
                    {
                        ui.BlockFrames=true;
                        var viewer=Run(args);
                        extra=agent.TryStopExtension("local cue_screen {\"task_id\":\"hilo\",\"stop\":true}")&&await Fails<OperationCanceledException>(()=>viewer);
                        if(extra)Exercised(id,new{task_id="hilo",stop=true});
                        ui.BlockFrames=false;
                    }
                    p.Options.Vision=false;
                    bool denied=await Fails<InvalidOperationException>(()=>Run(args))&&ui.Captures==2;
                    if(id=="cue_computer")
                    {
                        p.Options.Vision=true;
                        await Run(new{agent="general",from="prueba"});
                        extra&=ui.Captures==4&&ui.ViewerLabel.Contains("prueba")&&ui.ViewerLabel.Contains("General");
                        await Run(new{agent_id="codigo",from="visor"});
                        extra&=ui.Captures==6&&ui.ViewerLabel.Contains("Código");
                    }
                    Proof(id,effect&&denied&&extra,"Identifica el destino y procesa dos cuadros"+(id=="cue_screen"?" recortados a la mitad. También cancela el visor activo.":" del destino."),"Permiso de visión revocado. Cero cuadros nuevos.","Ventana y visualizador simulados. Sin captura real ni escritorio remoto.");
                }
                else if(id is "claude_issues" or "claude_prs")
                {
                    bool pr=id=="claude_prs";
                    string data=await Run(pr?new{session_id="hilo",show="closed",open=8}:new{folder="prueba/repo"});
                    bool effect=web.Count==1&&(pr?web.LastUrl.Contains("/pulls?state=closed")&&desk.Events.Last()=="url https://github.com/prueba/repo/pull/8"&&data.Contains("#8 · Propuesta"):
                        web.LastUrl.Contains("/issues?state=open")&&data.Contains("#4 · Pendiente")&&!data.Contains("#8"));
                    bool error=await Fails<InvalidOperationException>(()=>Run(new{folder="../ajeno"}))&&web.Count==1;
                    ui.Accept=false;
                    error&=await Fails<OperationCanceledException>(()=>Run(new{folder="prueba/repo"}))&&web.Count==1;
                    if(pr)
                    {
                        ui.Accept=true;
                        string list=await Run(new{session="hilo",folder="prueba/repo",show="all",open=false});
                        effect&=web.LastUrl.Contains("state=all")&&list.Contains("#8")&&desk.Events.Count==1;
                        error&=await Fails<InvalidOperationException>(()=>Run(new{session="hilo",folder="otro/repo"}))&&web.Count==2;
                    }
                    Proof(id,effect&&error,pr?"Resuelve carpeta de la sesión, filtra cerradas y deriva la URL de la propuesta 8.":"GET de incidencias sin mezclar propuestas.","Ruta inválida y denegación antes del GET.","API GitHub y apertura simuladas. Sin red.");
                }
                else if(id=="cue_open")
                {
                    string copied=await Run(new{agent="general",url="https://example.org/nota",copy=true});
                    bool effect=agent.Draft==copied&&desk.Events.Count==0;
                    await Run(new{agent="general",url="https://example.org/nota"});
                    effect&=desk.Events.SequenceEqual(["url https://example.org/nota"]);
                    bool error=await Fails<InvalidOperationException>(()=>Run(new{url="http://localhost/"}))&&desk.Events.Count==1;
                    Proof(id,effect&&error,"Prepara el enlace sin abrirlo y despacha HTTPS una vez tras revisión.","Rechazo de enlace local inseguro.","Navegador simulado. copy prepara un borrador, sin modificar portapapeles.");
                }
                else if(id=="grokbot_card_upload")
                {
                    byte[] all=Encoding.UTF8.GetBytes("Ñandú\nSegunda parte");
                    object Chunk(int at,byte[] buffer)=>new{bot="general",uploadId="datos1",name="guia.txt",type="text/plain",offset=at,total=all.Length,chunk=Convert.ToBase64String(buffer)};
                    await Run(Chunk(0,all[..4]));
                    bool effect=p.Desk.UploadCount==1&&ui.Count==0&&p.Desk.Threads[0].Entries.Count==1;
                    bool error=await Fails<InvalidOperationException>(()=>Run(Chunk(0,all[..4])));
                    await Run(Chunk(4,all[4..]));
                    effect&=p.Desk.UploadCount==0&&ui.Count==1&&p.Desk.Threads[0].Entries.Last().Text.EndsWith(Encoding.UTF8.GetString(all));
                    error&=await Fails<InvalidOperationException>(()=>Run(Chunk(0,all)))&&ui.Count==1&&p.Desk.Threads[0].Entries.Count==2;
                    var copy=JsonSerializer.Deserialize<LocalDesk>(JsonSerializer.Serialize(p.Desk))!;
                    var replay=Args.Parse(op,JsonSerializer.Serialize(Chunk(0,all)));
                    error&=await Fails<InvalidOperationException>(()=>copy.UploadFile(replay,null,ui,default))&&copy.Threads[0].Entries.Count==2;
                    await Run(new{bot="general",name="foto.png"},new("ejemplo","",TestImage()));
                    effect&=p.Desk.LastImages.Count>=2&&p.Desk.Threads[0].Entries.Last().Files[0]=="foto.png";
                    Proof(id,effect&&error,"Ensambla UTF-8 en dos partes, añade una entrada y asocia un PNG a su mensaje.","Desfase y reutilización de carga completada, incluso tras restaurar.","Memoria local. Sin subir archivos a un proveedor.");
                }
                else
                {
                    var row=p.Desk.Threads[0];
                    row.Entries.Add(new("Autor","<script>dato</script>",DateTime.Now,[]));
                    bool page=id=="manus_publish";
                    await Run(page?new{task_id="hilo",visibility="private",website_id="salida"}:new{query="Ideas"});
                    string body=Encoding.UTF8.GetString(ui.Saved!);
                    bool effect=ui.Count==1&&(page?ui.SavedName=="salida"&&ui.SavedFormat=="html"&&body.Contains("&lt;script&gt;dato")&&!body.Contains("<script>"):
                        ui.SavedFormat=="txt"&&body.Contains("Resultado A")&&body.Contains("Autor"));
                    string file=Path.Combine(output,Guid.NewGuid().ToString("N")+"."+ui.SavedFormat);
                    await LocalExport.Write(file,ui.SavedFormat,ui.Saved!,false,default);
                    effect&=await File.ReadAllTextAsync(file)==body;
                    File.Delete(file);
                    ui.Saved=null;
                    bool error=await Fails<InvalidOperationException>(()=>Run(page?new{visibility="public"}:new{query="inexistente"}))&&ui.Saved==null;
                    if(!page)
                    {
                        await Run(new{task_id="hilo"});
                        effect&=ui.Saved!=null&&Encoding.UTF8.GetString(ui.Saved)==body;
                    }
                    Proof(id,effect&&error,page?"Exporta HTML privado con nombre de sitio y contenido escapado.":"Exporta TXT con intervenciones del hilo correcto.",
                        page?"Se bloquea visibilidad pública en modo local.":"No se exporta un hilo inexistente.","Archivo escrito y leído en carpeta aislada. Sin publicación, enlace ni envío.");
                }
            }
            catch(Exception e){Proof(id,false,"Prueba interrumpida",e.Message,"No probado en el equipo real.");}
        }
    }
}
