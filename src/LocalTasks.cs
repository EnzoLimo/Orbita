namespace Orbita;

internal record WorkList(string Id,string Title);
internal record WorkItem(string Id,string ListId,string Title,string Notes,string Due,string Priority,bool Done=false);
internal record TaskSnapshot(string Id,List<WorkList> Lists,List<WorkItem> Items);
internal sealed partial class LocalDesk
{
    public List<WorkList> Lists {get;set;}=[new("principal","Principal")];
    public List<WorkItem> Items {get;set;}=[];
    public TaskSnapshot? BeforeTask {get;set;}
    public List<TaskSnapshot> TaskHistory {get;set;}=[];
    internal static string TaskView(Args a)=>a.Option("view","pending","lists","listas","completed","hechas","today","hoy","overdue","vencidas","all","todos","pending","pendientes");
    internal static string TaskSort(Args a)=>a.Option("sort","due","title","titulo","priority","prioridad","manual","orden","due","fecha");
    private static string Priority(Args a)=>a.Option("priority","","alta","media","baja","high","medium","low","1","2","3","normal");
    private WorkList WorkListOf(string name)=>name==""?Lists[0]:Pick(Lists,name,x=>x.Id,x=>x.Title,"lista");
    internal static string TaskDateString(string text,DateTime date)
    {
        if(text=="")return "";
        if(DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var result))return result.ToString("yyyy-MM-dd");
        return TextUtil.Key(text) switch{"hoy"=>date.ToString("yyyy-MM-dd"),"manana"=>date.AddDays(1).ToString("yyyy-MM-dd"),
            _=>throw new InvalidOperationException("Usa hoy, mañana o una fecha AAAA-MM-DD.")};
    }
    public static string Describe(WorkItem item)=>(item.Done?"☑ ":"☐ ")+item.Title+
        (item.Due==""?"":" · "+item.Due)+(item.Priority==""?"":" · "+item.Priority)+"  ["+item.Id+"]"+(item.Notes==""?"":"\n  "+item.Notes);
    internal static IEnumerable<WorkItem> Ordered(IEnumerable<WorkItem> items,string sort)
    {
        return TextUtil.Key(sort) switch {
            "title" or "titulo"=>items.OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase),
            "priority" or "prioridad"=>items.OrderBy(x=>TextUtil.Key(x.Priority) switch{"alta" or "high" or "1"=>0,"media" or "medium" or "2"=>1,_=>2}),
            "manual" or "orden"=>items,
            _=>items.OrderBy(x=>x.Done).ThenBy(x=>x.Due==""?"9999-12-31":x.Due)
        };
    }
    public async Task<string> TasksAsync(string id,Args args,Func<string,string,Task> accept,DateTime? taskDate=null)
    {
        var date=taskDate??DateTime.Today;
        string DateString(string text)=>TaskDateString(text,date);
        string listName=args.Get("list","list_id");
        var selected=listName==""?null:WorkListOf(listName);
        var filtered=Items.Where(x=>selected==null||x.ListId==selected.Id).ToArray();
        var nextItems=Items.ToList();
        var nextLists=Lists.ToList();
        string report;
        switch(id)
        {
            case "googletasks_show":case "googletasks_read":case "googletasks_card_sync":case "googletasks_next":case "googletasks_card_sort":
                var type=TaskView(args);
                if(type is "listas" or "lists")return Join(Lists.Select(x=>$"{x.Title} · {x.Id}"));
                var query=filtered.Where(x=>type switch{
                    "completed" or "hechas"=>x.Done,
                    "today" or "hoy"=>!x.Done && x.Due==date.ToString("yyyy-MM-dd"),
                    "overdue" or "vencidas"=>!x.Done && x.Due.Length>0 && string.CompareOrdinal(x.Due,date.ToString("yyyy-MM-dd"))<0,
                    _=>id!="googletasks_next"&& (type is "all" or "todos"||args.Flag("include_completed",id is "googletasks_card_sync" or "googletasks_card_sort"))||!x.Done
                });
                var ordered=Ordered(query,TaskSort(args)).ToArray();
                if(id=="googletasks_card_sort"&&args.Flag("move"))
                {
                    if(selected==null)throw new InvalidOperationException("Elige la lista que quieres reordenar.");
                    nextItems.RemoveAll(x=>x.ListId==selected.Id);
                    nextItems.AddRange(ordered);
                    report="Nuevo orden · "+selected.Title+"\n"+Join(ordered.Select(Describe));
                    break;
                }
                return Join(ordered.Take(id=="googletasks_next"?1:500).Select(x=>WorkListOf(x.ListId).Title+"   "+Describe(x)),"No hay tareas en esta vista.");
            case "googletasks_new_list":
                string title=args.Need("title").Limit(180);
                if(Lists.Any(x=>TextUtil.Key(x.Title)==TextUtil.Key(title)))throw new InvalidOperationException("Esa lista ya existe.");
                var added=new WorkList(Id(),title);
                nextLists.Add(added);
                report="Nueva lista · "+added.Title;
                break;
            case "googletasks_add":case "googletasks_card_add":
                if(args.Has("tasks")&&args.Get("tasks").TrimStart().FirstOrDefault()!='[')throw new InvalidOperationException("tasks debe ser una lista.");
                var entries=args.ArrayValue("tasks");
                if(entries.Count>0&&args.Has("title"))throw new InvalidOperationException("Usa title o tasks, no ambos.");
                if(entries.Count>30)throw new InvalidOperationException("Añade hasta 30 tareas a la vez.");
                var insert=new List<WorkItem>();
                void Add(Args row)
                {
                    if(row!=args)row.Only("list","title","due","notes","priority");
                    string Field(string key)=>row.Present(key)?row.Get(key):args.Get(key);
                    var group=row.Has("list")?WorkListOf(row.Need("list")):selected??Lists[0];
                    var notes=Field("notes");
                    if(row.Need("title").Length>500||notes.Length>5000)throw new InvalidOperationException("Título o notas demasiado largos.");
                    insert.Add(new(Id(),group.Id,row.Need("title"),notes,DateString(Field("due")),Priority(row.Present("priority")?row:args)));
                }
                if(entries.Count>0)
                {
                    foreach(var node in entries)
                        Add(node is System.Text.Json.Nodes.JsonObject obj?new(obj):new(new(){["title"]=node?.ToString()}));
                }
                else Add(args);
                nextItems.AddRange(insert);
                report="Añadir tareas\n"+Join(insert.Select(x=>WorkListOf(x.ListId).Title+" · "+Describe(x).Replace("  ["+x.Id+"]","")));
                break;
            case "googletasks_complete":case "googletasks_card_toggle":case "googletasks_update":case "googletasks_delete":
                args.Exclusive("task","tasks","task_id");
                string scope=args.Option("scope","selected","one","selected","tasks","task","all","list","today","overdue","pending","completed");
                var keys=args.Many("tasks");
                if(keys.Length>30)throw new InvalidOperationException("Modifica hasta 30 tareas por lote.");
                WorkItem[] targets;
                if(scope is "all" or "list" or "today" or "overdue" or "pending" or "completed")
                {
                    if(args.Has("task")||args.Has("tasks")||scope=="list"&&selected==null)
                        throw new InvalidOperationException("El alcance global no admite tareas individuales y list requiere una lista.");
                    string today=date.ToString("yyyy-MM-dd");
                    targets=filtered.Where(x=>scope switch{
                        "today"=>x.Due==today,"overdue"=>x.Due!=""&&string.CompareOrdinal(x.Due,today)<0,
                        "pending"=>!x.Done,"completed"=>x.Done,_=>true
                    }).Where(x=>x.Done!=args.Flag("done",true)).ToArray();
                    if(targets.Length==0||targets.Length>100)throw new InvalidOperationException("El alcance debe cambiar entre 1 y 100 tareas.");
                }
                else
                {
                    if(keys.Length==0)keys=[args.Need("task","task_id")];
                    if(scope is "one" or "task"&&keys.Length!=1)throw new InvalidOperationException("Ese alcance solo permite una tarea.");
                    targets=keys.Select(k=>Pick(filtered,k,x=>x.Id,x=>x.Title,"tarea")).DistinctBy(x=>x.Id).ToArray();
                }
                var updated=new List<string>();
                foreach(var item in targets)
                {
                    if(id=="googletasks_delete")
                    {
                        nextItems.Remove(item);
                        updated.Add("Eliminar · "+Describe(item));
                        continue;
                    }
                    var revised=item;
                    if(id=="googletasks_update")
                    {
                        if(args.Flag("clear_notes")&&args.Has("notes"))throw new InvalidOperationException("Elige reemplazar o borrar las notas.");
                        string notes=args.Flag("clear_notes")?"":args.Present("notes")?args.Get("notes"):item.Notes;
                        if(args.Get("append_notes") is {Length:>0} append)notes=(notes+"\n"+append).Trim();
                        if(notes.Length>5000||args.Get("title").Length>500)throw new InvalidOperationException("Reduce el texto de la tarea.");
                        revised=item with{Title=args.Get("title") is {Length:>0} t?t.Limit(500):item.Title,Notes=notes.Limit(5000),
                            ListId=args.Get("move_to") is {Length:>0} dest?WorkListOf(dest).Id:item.ListId,
                            Due=args.Present("due")?DateString(args.Get("due")):item.Due,Priority=args.Present("priority")?Priority(args):item.Priority};
                        if(revised==item)throw new InvalidOperationException("No se indicó ningún cambio de tarea.");
                    }
                    else revised=item with{Done=args.Flag("done",id=="googletasks_complete"||!item.Done)};
                    nextItems[nextItems.IndexOf(item)]=revised;
                    updated.Add("Actualizar · "+WorkListOf(revised.ListId).Title+"\n"+Describe(revised));
                }
                report=(args.Has("from")?"Origen · "+args.Get("from").Limit(64)+"\n":"")+Join(updated);
                break;
            case "googletasks_undo":case "googletasks_card_undo":
                var old=BeforeTask??throw new InvalidOperationException("No hay un cambio de tareas para deshacer.");
                if(args.Get("undo_id") is {Length:>0} undo && old.Id!=undo)throw new InvalidOperationException("El último cambio es diferente.");
                await accept("Deshacer el último cambio de tareas",$"Se restaurarán {old.Items.Count} tareas en {old.Lists.Count} listas.");
                if(BeforeTask!=old)throw new InvalidOperationException("Las tareas cambiaron antes de deshacer.");
                Items=old.Items;Lists=old.Lists;BeforeTask=TaskHistory.LastOrDefault();
                if(TaskHistory.Count>0)TaskHistory.RemoveAt(TaskHistory.Count-1);
                return "Último cambio de tareas deshecho.";
            default:throw new InvalidOperationException("Acción de tareas no disponible.");
        }
        if(nextItems.Count>2000||nextLists.Count>200||report.Length>30000||nextItems.Sum(t=>t.Title.Length+t.Notes.Length)>1200000)throw new InvalidOperationException("Reduce el tamaño de la colección o de esta operación.");
        var previousItems=Items;var previousLists=Lists;
        await accept("Aplicar cambios en tareas",report);
        if(Items!=previousItems||Lists!=previousLists)throw new InvalidOperationException("Las tareas cambiaron durante la revisión.");
        if(BeforeTask!=null)TaskHistory.Add(BeforeTask);
        while(TaskHistory.Count>=12||TaskHistory.Sum(s=>s.Items.Sum(t=>t.Title.Length+t.Notes.Length))>1200000)TaskHistory.RemoveAt(0);
        BeforeTask=new(Id(),Lists,Items);
        Items=nextItems;Lists=nextLists;
        return report+"\nCambio · "+BeforeTask.Id;
    }
}
