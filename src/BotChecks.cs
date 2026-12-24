namespace Orbita;

internal static partial class Diagnostics
{
    private static async Task BotCases()
    {
        await Case("grokbot_show",new{bot="grupo"},(s,r)=>r.Contains("[grupo]")&&r.Contains("general, codigo")&&!r.Contains("[codigo]"),
            new{bot="noexiste"},"Devuelve el perfil y miembros del bot solicitado.","Bot inexistente.");
        await Case("grokbot_list",new{},(s,r)=>s.Desk.Helpers.All(h=>r.Contains("["+h.Id+"]"))&&r.Contains("Equipo"),
            AlreadyStopped,"Resuelve el conjunto de los tres perfiles locales.","Interrupción antes de enumerar.");
        await Case("get_grokbots",new{},(s,r)=>
        {
            using var json=JsonDocument.Parse(r);
            return json.RootElement.GetArrayLength()==3&&json.RootElement[2].GetProperty("Members").GetArrayLength()==2;
        },AlreadyStopped,"Entrega perfiles estructurados con miembros del grupo.","Cancelación previa.");
        await Case("grokbot_help",new{page="thread"},(s,r)=>r.StartsWith("grokbot_thread")&&r.Contains("limit"),
            new{page="falso"},"Obtiene la ficha de hilo con parámetros.","Ficha de ayuda inexistente.");
        await Case("grokbot_thread",new{bot="general",limit=1,show="assistant"},(s,r)=>r.Contains("[tercera]")&&!r.Contains("[segunda]")&&!r.Contains("texto previo"),
            new{bot="general",limit=50},"Limita por bot y autor con una sola respuesta.","Límite fuera de rango.",HistorySeed);
        await Case("grokbot_send",new{addressedAs="general",task="Discutan",recipientIds=new[]{"general","codigo"},newGroup=true,groupName="Foro",files=new[]{"guia.txt"}},
            (s,r)=>s.Desk.Helpers.Last().Name=="Foro"&&s.Desk.Helpers.Last().Id==s.Desk.Threads.Last().Owner&&s.Model.Count==2&&s.Model.All(m=>m.Data.Contains("Texto adjunto")),
            new{task="Mensaje",newGroup=true,groupName="Prueba",recipientIds=new[]{"general"}},
            "Crea un grupo con los destinatarios y conserva dos respuestas y el adjunto.","Grupo insuficiente.",WithFile,LocalModel);
        await Case("grokbot_card_send",new{group="grupo",message="Opiniones",members=new[]{"codigo","general"},attachments=new[]{"guia.txt"},heldFiles=new[]{"aux"}},(s,r)=>
            s.Desk.Threads.Last().Owner=="grupo"&&s.Desk.Threads.Last().Entries.First().Files.SequenceEqual(["guia.txt","extra.txt"])&&
            s.Model.Count==2&&s.Model[0].Data.Contains("guardado")&&s.Model[0].Prompt.Contains("Código"),
            new{bot="general",message="p",heldFiles=new[]{"inexistente"}},"Envía desde la tarjeta con archivo del clip y archivo en memoria.","Adjunto en memoria inexistente.",
            s=>{WithFile(s);s.Desk.CacheFiles("hilo","primera",[new("extra.txt","guardado")],"aux");},LocalModel);
        await Case("grokbot_create",new{name="Prensa",label="Fotos",description="Foto",notifications=false,color="azul",shape="círculo"},
            (s,r)=>s.Desk.Helpers.Last() is {Label:"Fotos",Guide:"Foto",Notifications:false,Color:"azul",Shape:"círculo"},
            new{name="General"},"Conserva atributos y preferencia de avisos.","Nombre duplicado.");
        await Case("grokbot_card_snapshot",new{bot="general",beforeSeq=3},(s,r)=>r.Contains("primero")&&r.Contains("segundo")&&!r.Contains("tercero"),
            new{bot="general",beforeSeq=-2},"Recorta la instantánea a los mensajes anteriores al límite.","Secuencia negativa.",HistorySeed);
        await Case("grokbot_card_seen",new{bot="general",entryId="segunda"},(s,r)=>s.Desk.Threads[0].LastSeen=="segunda"&&!s.Desk.Threads[0].Seen,
            new{bot="general",entryId="inexistente"},"Marca hasta el mensaje señalado y conserva pendiente el posterior.","Mensaje inexistente.",HistorySeed);
        await Case("grokbot_card_image",new{bot="general",entryId="segunda",index=1},(s,r)=>s.View.Count==1&&s.View.Saved?.SequenceEqual(s.Desk.LastImages["hilo/segunda/1"])==true,
            new{bot="general",entryId="primera",index=1},"Entrega la imagen exacta por entrada e índice.","La imagen no corresponde a otra entrada.",
            s=>{HistorySeed(s);s.Desk.LastImages["hilo/segunda/1"]=TestImage().Png;s.View.OnReview=p=>s.View.Saved=p.Preview;},"Imagen sintética y vista simulada.");
        await Case("grokbot_card_action",new{bot="general",entryId="tercera",action="elegir",values=new[]{2,4},custom="Priorizar"},
            (s,r)=>s.Desk.Threads[0].LastDecision.Contains("Priorizar")&&s.Desk.Threads[0].LastDecision.Contains("2")&&s.Desk.Threads[0].DecisionEntry=="tercera",
            new{bot="general",entryId="primera",action="elegir"},"Vincula los valores y respuesta personalizada a la tarjeta actual.","Tarjeta obsoleta.",HistorySeed,LocalThread);
        await Case("grokbot_card_group_edit",new{group="grupo",members=new[]{"codigo","general"},name="Cine"},
            (s,r)=>s.Desk.Helpers.Last() is {Name:"Cine",Id:"grupo"}&&s.Desk.Helpers.Last().Members.First()=="codigo",
            new{group="grupo",members=new[]{"grupo","general"}},"Edita miembros y título sin cambiar el identificador.","Ciclo de grupo.");
        await Case("grokbot_card_group_create",new{members=new[]{"general","codigo"},groupName="Consejo",newGroup=true,heldFiles=new[]{"archivo"}},
            (s,r)=>s.Desk.Helpers.Last().Name=="Consejo"&&s.Desk.Threads.Last().Entries.Single().Files.Single()=="dato.txt",
            new{members=new[]{"general","codigo"},groupName="Consejo",newGroup=false},"Adjunta material al nuevo grupo.","Creación desactivada.",
            s=>s.Desk.CacheFiles("hilo","primera",[new("dato.txt","ejemplo")],"archivo"));
        await Case("grokbot_card_entry",new{bot="general",entryId="segunda",offset=3,version=1},(s,r)=>r=="undo",
            new{bot="general",entryId="segunda",version=2},"Lee la versión indicada desde el carácter seleccionado.","Versión no coincidente.",HistorySeed);
        await Case("grokbot_reconnect",new{},(s,r)=>s.Desk.Reconnects==1&&s.Desk.OpenThread=="hilo",
            new{},"Revalida los propietarios y recupera el último hilo activo.","Bloquea restauración de hilos huérfanos.",
            s=>s.Desk.OpenThread="cerrado","Restauración de sesión local. Sin reconexión al proveedor.",s=>s.Desk.Helpers.RemoveAt(0));
        await Case("grokbot_reply_check",new{bot="general",since=2},(s,r)=>r.Contains("tercero")&&!r.Contains("segundo")&&!r.Contains("primero"),
            new{bot="general",since="cursor-malo"},"Recupera solo la respuesta posterior al cursor.","Cursor desconocido.",HistorySeed);
    }
}
