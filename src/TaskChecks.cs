namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task TaskCases()
    {
        void Seed(Scenario s)
        {
            s.Desk.Lists.Add(new("otra","Otra lista"));
            s.Desk.Items.Add(new("dos","otra","Ajena","","2020-01-01","baja"));
            s.Desk.Items.Add(new("tres","principal","Antigua","","2020-01-01","baja",true));
            s.Desk.Items.Add(new("cuatro","principal","Alfa","","2021-01-01","media"));
        }
        await Case("googletasks_show",new{view="completed",list="principal"},
            (s,r)=>r.Contains("[tres]")&&!r.Contains("[uno]")&&!r.Contains("[dos]"),new{view="inventada"},"Separa completadas y respeta la lista.","Vista inexistente.",Seed);
        await Case("googletasks_next",new{list="principal"},(s,r)=>r.Contains("[cuatro]")&&!r.Contains("[tres]")&&!r.Contains("[dos]")&&!r.Contains("[uno]"),
            new{list="noexiste"},"Elige la primera pendiente por fecha sin cruzar listas.","Lista desconocida.",Seed);
        await Case("googletasks_complete",new{scope="list",list="principal",done=true},
            (s,r)=>s.Desk.Items.All(t=>t.Done==(t.ListId=="principal"))&&s.Reviews.Count==1,
            new{scope="list",task="uno"},"Completa solo pendientes del alcance de lista, en una revisión.","Selección incompatible con el alcance.",Seed);
        await Case("googletasks_add",new{list="principal",notes="común",priority="alta",due="2027-01-02",tasks=new object[]{"Estudiar",new{title="Archivar",list="otra",priority="baja"}}},
            (s,r)=>s.Desk.Items.Count==6&&s.Desk.Items[^2] is {Title:"Estudiar",ListId:"principal",Priority:"alta",Notes:"común"}&&
                s.Desk.Items.Last() is {Title:"Archivar",ListId:"otra",Priority:"baja",Due:"2027-01-02",Notes:"común"},
            new{tasks=new object[]{"Válida",new{title="Mala",due="2025-02-30"}}},
            "Lote con fecha y notas heredadas y lista y prioridad individuales.","Fecha imposible no genera media lista.",Seed);
        await Case("googletasks_update",new{task="uno",list="principal",title="Grabar",clear_notes=true,append_notes="Voz",move_to="otra",priority="media",due=""},
            (s,r)=>s.Desk.Items[0] is {Title:"Grabar",ListId:"otra",Notes:"Voz",Priority:"media",Due:""}&&s.Desk.BeforeTask!.Items[0].Notes=="Sin ruido",
            new{task="uno",notes="x",clear_notes=true},"Mueve, renombra, limpia fecha y concatena notas sobre un valor vacío.","Notas contradictorias.",Seed);
        await Case("googletasks_delete",new{task="uno",list="principal"},
            (s,r)=>s.Desk.Items.All(t=>t.Id!="uno")&&s.Desk.BeforeTask!.Items.Any(t=>t.Id=="uno"),
            null,"Elimina una tarea con copia reversible.","Revisión rechazada.",Seed);
        await Case("googletasks_new_list",new{title="Compras"},(s,r)=>s.Desk.Lists.Count==2&&s.Desk.Lists.Last().Title=="Compras",
            new{title="Principal"},"Crea una lista con ID nuevo.","Nombre duplicado.");
        await Case("googletasks_undo",new{},(s,r)=>s.Desk.Items.Count==0&&s.Desk.BeforeTask==null,null,
            "Restaura las listas y tareas anteriores.","Rechazar mantiene el último cambio.");
        await Case("googletasks_read",new{list="principal",include_completed=true},
            (s,r)=>r.Contains("[tres]")&&r.Contains("[uno]")&&!r.Contains("[dos]"),new{include_completed="tal vez"},"Lectura incluye completadas solo en la lista elegida.","Filtro no booleano.",Seed);
        await Case("googletasks_card_sync",new{},(s,r)=>new[]{"uno","dos","tres","cuatro"}.All(k=>r.Contains("["+k+"]"))&&s.Reviews.Count==0,
            new{},"Recarga la vista de las dos listas y estados.","Detección de referencia de lista ausente.",Seed,"Vista local. Transporte Google simulado por separado.",
            s=>s.Desk.Lists.RemoveAt(1));
        await Case("googletasks_card_toggle",new{task_id="tres",list_id="principal",done=false,from="tarjeta"},
            (s,r)=>!s.Desk.Items[2].Done&&s.Reviews[0].Content.Contains("tarjeta"),
            new{task_id="tres",list_id="otra"},"Reabre la tarea y presenta el origen.","Tarea fuera de la lista.",Seed);
        await Case("googletasks_card_add",new{list_id="otra",title="Dormir",due="2030-12-30"},
            (s,r)=>s.Desk.Items.Last() is {Title:"Dormir",ListId:"otra",Due:"2030-12-30"},new{title=" ",list_id="otra"},"Añade a la lista indicada con fecha exacta.","Título en blanco.",Seed);
        await Case("googletasks_card_undo",new{undo_id="cambio"},(s,r)=>s.Desk.Items.Count==0&&s.Desk.BeforeTask==null,
            new{undo_id="vencido"},"Deshace solo el cambio identificado.","ID de cambio vencido.");
        await Case("googletasks_card_sort",new{list_id="principal",sort="title",move=true},
            (s,r)=>s.Desk.Items.Select(x=>x.Id).SequenceEqual(["dos","cuatro","tres","uno"])&&s.Desk.BeforeTask!.Items[0].Id=="uno",
            new{sort="incorrecto",move=true,list_id="principal"},"Reordena físicamente una lista, conserva la otra y permite deshacer.","Clave de orden desconocida.",Seed);

        var many=new Scenario("googletasks_add");
        for(int i=0;i<16;i++)await many.Call(new{title="Tarea "+i});
        Check("Tareas · historial acotado",many.Desk.TaskHistory.Count==11);
        var undo=new Scenario("googletasks_undo"){Desk=many.Desk};
        for(int i=0;i<12;i++)await undo.Call(new{});
        Check("Tareas · deshacer consecutivo",undo.Desk.Items.Count==5&&undo.Desk.BeforeTask==null);
    }
}
