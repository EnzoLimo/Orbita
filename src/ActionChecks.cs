namespace Orbita;

internal static partial class Diagnostics
{
    private sealed class Scenario(string id)
    {
        internal LocalDesk Desk=ExampleDesk();
        internal readonly Simulation View=new();
        internal readonly List<(string Prompt,string Data)> Model=[];
        internal readonly List<ToolServer> Servers=[new("activo","http://127.0.0.1:3333/mcp"),new("oculto","http://127.0.0.1:4444/mcp",false)];
        internal readonly List<(string Title,string Content)> Reviews=[];
        internal string Text="Nueva transcripción.";
        internal Resource? Material=null;
        internal async Task<string> Call(object data,CancellationToken ct=default)
        {
            // Exercise the production router and local effects. Replace only user interaction,
            // physical devices and the model's HTTP handler.
            var profile=new Profile{Desk=Desk,Servers=Servers};
            var desktop=new PracticeDesktop();
            using var transport=new ModelTransport{Answer=prompt=>{
                const string marker="\nSolicitud del usuario\n";
                const string material="Material de referencia\n";
                int split=prompt.IndexOf(marker,StringComparison.Ordinal);
                if(split<0)throw new InvalidDataException("Faltan instrucciones para el modelo.");
                int source=prompt.IndexOf(material,StringComparison.Ordinal);
                Model.Add((prompt[(split+marker.Length)..],source<0?"":prompt[(source+material.Length)..split]));
                return "Respuesta sintética "+Model.Count;
            }};
            using var brain=new Brain(transport);
            var runner=new Agent(View,profile,brain,Task.FromResult(new List<Installed>()),desktop)
                {SessionFactory=_=>throw new InvalidOperationException("Una acción local intentó usar un conector.")};
            var previous=View.OnReview;
            View.OnReview=p=>{
                if(p.LocalOperation!="")Reviews.Add((p.Title,p.Content));
                previous?.Invoke(p);
            };
            try
            {
                var resource=id=="circleback_card_connect"&&Text!=""?new Resource("acta.txt",Text):Material;
                var value=await runner.Run("local "+id+" "+JsonSerializer.Serialize(data),Mode.Agent,null,resource,"",ct);
                if(!runner.PrivateResult||brain.Loaded||desktop.Events.Count!=0)
                    throw new InvalidDataException("El resultado salió de la ruta privada.");
                return value;
            }
            finally{View.OnReview=previous;}
        }
        internal string Snapshot()=>JsonSerializer.Serialize(Desk)+JsonSerializer.Serialize(Servers);
    }
    private static async Task Case(string id,object input,Func<Scenario,string,bool> verify,object? invalid,string success,string rejection,
        Action<Scenario>? setup=null,string limit="",Action<Scenario>? badSetup=null)
    {
        try
        {
            var good=new Scenario(id);
            setup?.Invoke(good);
            string output=await good.Call(input);
            bool ok=verify(good,output);
            if(ok)Exercised(id,input);
            var bad=new Scenario(id);
            setup?.Invoke(bad);badSetup?.Invoke(bad);
            var before=bad.Snapshot();
            bool rejected;
            if(invalid is CancellationToken cancelled)
                rejected=await Fails<OperationCanceledException>(()=>bad.Call(input,cancelled));
            else if(invalid==null)
            {
                bad.View.Accept=false;
                rejected=await Fails<OperationCanceledException>(()=>bad.Call(input));
            }
            else rejected=await Fails<InvalidOperationException>(()=>bad.Call(invalid));
            bool unchanged=before==bad.Snapshot()&&bad.View.Saved==null;
            Proof(id,ok&&rejected&&unchanged,success,ok&&rejected&&unchanged?rejection:
                $"efecto={ok}, rechazo={rejected}, sin cambios={unchanged} · {rejection}",limit);
        }
        catch(Exception e){Proof(id,false,success,e.GetType().Name+" · "+e.Message.Limit(180),limit);}
    }
    private static async Task MeetingsCases()
    {
        void Seed(Scenario s)
        {
            s.Desk.Meetings.Add(new("m2","Distractor","Otra persona trabaja.",DateTime.Today.AddDays(-12)));
            s.Desk.Commitments.Add(new("otro","m2","Otra","Luis","No coincide",true));
        }
        const string ai="Recuperación local. Modelo sustituido en la prueba.";
        await Case("circleback_ask",new{question="¿Qué hará?",person="maria",search_terms=new[]{"guion"},meeting="reunion",since="ayer",until="hoy"},
            (s,r)=>s.Model.Count==1&&s.Model[0].Prompt.Contains("¿Qué hará?")&&s.Model[0].Data.Contains("guion")&&!s.Model[0].Data.Contains("Otra persona"),
            new{question="x",since="2027-01-01",until="2020-01-01"},"Selecciona fecha, persona y términos y entrega el pasaje a la consulta.","Intervalo invertido.",Seed,ai);
        await Case("circleback_recap",new{meeting="reunion",date="hoy",person="María"},
            (s,r)=>s.Model.Single().Data.Contains("Guion")&&!s.Model[0].Data.Contains("Otra persona")&&s.Model[0].Prompt.Contains("decisiones"),
            new{meeting="reunion",date="ayer"},"Resumen con acuerdos solo de la fecha y participante pedidos.","Fecha que excluye la reunión.",Seed,ai);
        await Case("circleback_action_items",new{person="María",status="open",meeting="Viernes",search="Detalle",since="ayer"},
            (s,r)=>r.Contains("[acuerdo]")&&!r.Contains("[otro]")&&s.Reviews.Count==0,new{status="fantasma"},"Filtra por persona, estado, texto, reunión y fecha.","Estado inexistente.",Seed);
        await Case("circleback_meetings",new{person="María",query="guion",since="ayer",until="hoy"},
            (s,r)=>r.Contains("[reunion]")&&!r.Contains("[m2]"),new{since="fecha imposible"},"Devuelve la reunión correspondiente y excluye una anterior.","Fecha imposible.",Seed);
        await Case("circleback_prep",new{meeting="reunion"},(s,r)=>s.Model.Single().Prompt.Contains("agenda")&&s.Model[0].Data.Contains("Detalle")&&!s.Model[0].Data.Contains("Luis"),
            new{meeting="ausente"},"Prepara agenda a partir de pendientes y transcripción correctos.","Reunión inexistente.",Seed,ai);
        await Case("circleback_add_action_item",new{meeting="reunion",title="Filmar",assignee="Nora",description="Toma dos"},
            (s,r)=>s.Desk.Commitments.Last() is {MeetingId:"reunion",Person:"Nora",Description:"Toma dos",Title:"Filmar",Done:false}&&s.Reviews.Count==1,
            null,"Añade un acuerdo con responsable y descripción.","Revisión rechazada.");
        await Case("circleback_complete_action_item",new{meeting="reunion",item="acuerdo",done=true},
            (s,r)=>s.Desk.Commitments.Single().Done,new{meeting="reunion",item="equivocado"},"Marca hecho el acuerdo solicitado.","Identificador inexistente.");
        await Case("circleback_card_open",new{meeting_id="reunion",tab="actions"},
            (s,r)=>r.Contains("[acuerdo]")&&!r.Contains("hará el guion"),new{tab="saltar"},"La pestaña de acuerdos excluye la transcripción.","Pestaña desconocida.");
        await Case("circleback_card_transcript",new{meeting_id="reunion",around="guion",from=6,highlight="video"},
            (s,r)=>r.Contains("【video】")&&!r.Contains("María"),new{meeting_id="reunion",from=5000},"Abre un pasaje desde el desplazamiento y marca el término.","Desplazamiento excesivo.");
        await Case("circleback_card_connect",new{action="Rodaje"},
            (s,r)=>s.Desk.Meetings.Last() is {Title:"Rodaje",Transcript:"Nueva transcripción."}&&s.Reviews.Count==1,
            new{action="Rodaje"},"Importa texto y crea la reunión local.","Falta transcripción.",null,"Importación de archivos locales. Sin cuenta Circleback.",s=>s.Text="");
        await Case("circleback_card_toggle",new{id="acuerdo"},(s,r)=>s.Desk.Commitments.Single().Done,
            new{id="acuerdo",done="desconocido"},"Invierte el estado guardado.","Valor no booleano.");
        await Case("circleback_card_run",new{tool="circleback_add_action_item",args=new{meeting="reunion",title="Luz"}},
            (s,r)=>s.Desk.Commitments.Last().Title=="Luz"&&s.Reviews.Count==1,
            new{tool="circleback_card_run"},"Ejecuta la acción anidada, conserva la revisión y añade el acuerdo.","Recursión denegada.");
    }
    private static async Task DocumentCases(string output)
    {
        void More(Scenario s)=>s.Desk.Papers.Add(new("a2","Ajeno","Otro texto",DateTime.Today.AddDays(-30)));
        await Case("googledocs_open",new{document="doc"},(s,r)=>s.Desk.OpenPaper=="doc"&&r=="Hola Perú",
            new{document="nadie"},"Selecciona el documento activo y recupera el contenido.","Documento inexistente.",More);
        await Case("googledocs_new",new{title="Nuevo",content="Línea 1\nLínea 2"},
            (s,r)=>s.Desk.Papers.Last() is {Title:"Nuevo",Body:"Línea 1\nLínea 2"}&&s.Desk.PaperHistory.Last().Original==null&&s.Desk.OpenPaper==s.Desk.Papers.Last().Id,
            null,"Crea texto multilínea y un cambio reversible.","Confirmación denegada.");
        await Case("googledocs_find",new{query="hola",days=3},(s,r)=>r.Contains("[doc]")&&!r.Contains("[a2]"),new{days=-1},
            "Filtra texto y fecha, excluye el documento antiguo.","Días negativos.",More);
        await Case("googledocs_read",new{document="a2"},(s,r)=>r=="Otro texto"&&s.Desk.OpenPaper=="",new{document="perdido"},
            "Lee exactamente el documento pedido sin cambiar la selección.","Documento inexistente.",More);
        await Case("googledocs_polish",new{document="doc",original="Perú",instruction="Abrevia"},
            (s,r)=>s.Desk.Papers[0].Body=="Hola Respuesta sintética 1"&&s.Model.Single().Data=="Perú"&&s.Model[0].Prompt.Contains("Abrevia"),
            new{original="Perú",replacement="a",instruction="b"},"Sustituye solo el fragmento elegido con el resultado de la instrucción.","Sustitución e instrucción simultáneas.",null,"Modelo simulado para la sugerencia. Sustitución real en memoria.");
        await Case("googledocs_insert",new{text="mundo ",before="Perú",label="Lugar",inline=true},
            (s,r)=>s.Desk.Papers[0].Body=="Hola mundo Perú"&&s.Reviews.Single().Content.StartsWith("Lugar"),new{text="x",before="Hola",after="Perú"},
            "Inserción en línea con ancla y etiqueta revisada.","Anclas incompatibles.");
        await Case("googledocs_delete",new{passage="Hola ",label="Saludo"},(s,r)=>s.Desk.Papers[0].Body=="Perú"&&s.Reviews[0].Content.StartsWith("Saludo"),
            new{passage="No existe"},"Borra exactamente el fragmento seleccionado.","Pasaje inexistente.");
        await Case("googledocs_format",new{changes=new object[]{new{original="Hola",replacement="Viva"},new{font="Arial",font_size=17}},
            line_spacing=150,first_line_indent=20,tidy=true,blank_lines=0,summary="Estilo"},
            (s,r)=>s.Desk.Papers.Single() is {Body:"Viva Perú",Font:"Arial",Size:17,Spacing:150,Indent:20}&&s.Reviews.Single().Content.StartsWith("Estilo"),
            new{changes=new object[]{new{font="Arial"},new{font_size=500}}},"Aplica un lote validado de texto y estilo, con resumen de revisión.","Un elemento inválido no aplica el anterior.",
            s=>s.Desk.Papers[0]=s.Desk.Papers[0] with{Body="  Hola    Perú  "});
        await Case("googledocs_download",new{document="doc",format="docx",folder=output},(s,r)=>
        {
            if(s.View.Saved==null||s.View.SavedFolder!=Path.GetFullPath(output)||s.View.SavedFormat!="docx")return false;
            using var archive=new System.IO.Compression.ZipArchive(new MemoryStream(s.View.Saved));
            using var doc=archive.GetEntry("word/document.xml")!.Open();
            return System.Xml.Linq.XDocument.Load(doc).Root!.Value=="Hola Perú";
        },new{format="exe"},"Genera DOCX, verifica su XML y entrega la carpeta al destino de guardado.","Formato no permitido.",null,"DOCX escrito y leído en carpeta aislada. Selector simulado.");
        await Case("googledocs_rename",new{new_title="Estudio"},(s,r)=>s.Desk.Papers[0].Title=="Estudio"&&s.Desk.PaperHistory.Last().Original!.Title=="Ensayo",
            new{new_title=" "},"Cambia título y guarda el anterior.","Título vacío.");
        await Case("googledocs_undo",new{document="doc"},(s,r)=>s.Desk.Papers[0].Body=="Antes"&&s.Desk.PaperHistory.Count==0,
            new{document="a2"},"Restaura el cuerpo anterior del documento elegido.","Documento sin revisión previa.",More);
        await Case("googledocs_card_open",new{doc_id="a2"},(s,r)=>r=="Otro texto"&&s.Desk.OpenPaper=="a2",new{doc_id="falso"},
            "La tarjeta activa el documento por ID.","ID inexistente.",More);
        await Case("googledocs_card_undo",new{edit_id="edicion"},(s,r)=>s.Desk.Papers[0].Body=="Antes"&&s.Desk.PaperHistory.Single().Id=="segundo",
            new{edit_id="caducado"},"Deshace una edición por ID y conserva la de otro documento.","Edición desconocida.",
            s=>{More(s);s.Desk.PaperHistory.Add(new("segundo","a2",null));});
        await Case("googledocs_card_file",new{file_id="doc",action="download"},(s,r)=>s.View.SavedName=="Ensayo"&&s.View.Saved?.Length>200,
            new{file_id="doc",action="upload"},"La tarjeta exporta el archivo correcto.","Operación de archivo inválida.",null,"DOCX escrito y leído en carpeta aislada. Selector simulado.");
        foreach(string id in new[]{"googledocs_download","googledocs_card_file"})
        {
            var scenario=new Scenario(id);
            var v=scenario.View;
            v.ExportRoot=Path.Combine(output,"copias-"+Guid.NewGuid().ToString("N"));
            object args=id=="googledocs_download"?new{document="doc",folder="Órbita",format="docx"}:new{file_id="doc",action="guardar en órbita"};
            string folder=Path.Combine(v.ExportRoot,"Exportaciones");
            bool spoken=false;
            v.OnReview=p=>spoken=VoiceDialog.CanSpeak(p);
            v.Accept=false;
            bool blocked=await Fails<OperationCanceledException>(()=>scenario.Call(args))&&!Directory.Exists(folder);
            v.Accept=true;
            string result=await scenario.Call(args);
            string file=Directory.GetFiles(folder).Single();
            bool ok=blocked&&spoken&&v.Saved==null&&result.EndsWith(file,StringComparison.Ordinal);
            using(var archive=System.IO.Compression.ZipFile.OpenRead(file))
            using(var stream=archive.GetEntry("word/document.xml")!.Open())
                ok&=System.Xml.Linq.XDocument.Load(stream).Root!.Value=="Hola Perú";
            var saved=File.ReadAllBytes(file);
            ok&=await Fails<IOException>(()=>LocalExport.Write(file,"docx",[1],false,default))&&
                await Fails<OperationCanceledException>(()=>LocalExport.Write(file,"docx",[2],true,new CancellationToken(true)))&&
                await Fails<InvalidOperationException>(()=>LocalExport.Write(file,"txt",[3],true,default))&&
                File.ReadAllBytes(file).SequenceEqual(saved)&&Directory.GetFiles(folder).Length==1;
            scenario.Desk.Papers[0]=scenario.Desk.Papers[0] with{Body="contraseña de ejemplo"};
            v.Accept=false;
            ok&=await Fails<OperationCanceledException>(()=>scenario.Call(args))&&!spoken;
            Check("Disco · "+id+" · XML real, revisión, privacidad, colisión, extensión y cancelación",ok);
            if(!ok)evidence[id][2]="FALLO";
            File.Delete(file);Directory.Delete(folder);Directory.Delete(v.ExportRoot);
        }
    }
}
