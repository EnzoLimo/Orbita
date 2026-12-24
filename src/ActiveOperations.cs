namespace Orbita;

internal sealed partial class Agent
{
    private record InProgress(string Family,string TaskId,string Owner,bool Viewer,CancellationTokenSource Source);
    private volatile InProgress? currentOperation;
    internal static bool IsStopExtension(string command)
    {
        if(ExtensionCommand.Parse(command) is not {Route:"local"} call)return false;
        if(call.Id is "claude_stop" or "manus_stop" or "cue_stop")return true;
        if(call.Id is not ("cue_screen" or "claude_ctl"))return false;
        var args=Args.Parse(Operation.All[call.Id],call.Payload);
        return call.Id=="cue_screen"?args.Flag("stop"):args.Get("op")=="stop";
    }
    internal bool TryStopExtension(string command)
    {
        if(ExtensionCommand.Parse(command) is not {Route:"local"} call||
            call.Id is not ("claude_stop" or "manus_stop" or "cue_stop" or "cue_screen" or "claude_ctl"))return false;
        var op=Operation.All[call.Id];
        var args=Args.Parse(op,call.Payload);
        if(call.Id=="cue_screen"&&!args.Flag("stop")||call.Id=="claude_ctl"&&args.Get("op")!="stop")return false;
        var active=currentOperation;
        if(active==null||active.Family!=op.Group||call.Id=="cue_screen"&&!active.Viewer)return false;
        args.Exclusive("session_id","session","sid","task_id");
        var key=args.Get("session_id","session","sid","task_id");
        var owner=args.Get("agent","agent_id");
        if(key!=""&&key!=active.TaskId||owner!=""&&owner!=active.Owner)return false;
        try{_=active.Source.CancelAsync();}catch(ObjectDisposedException){return false;}
        return true;
    }
    private async Task<string> Track(Operation op,Args a,CancellationToken token,Func<CancellationToken,Task<string>> action)
    {
        if(currentOperation!=null)throw new InvalidOperationException("Ya hay una operación local en curso.");
        using var local=CancellationTokenSource.CreateLinkedTokenSource(token);
        string task=a.Get("task_id","session_id","sid","session");
        string owner=a.Get("agent","agent_id","bot");
        var selected=profile.Desk.Threads.LastOrDefault(t=>task==""||t.Id==task||t.Title==task);
        if(selected!=null&&(task!=""||op.Id is "claude_send" or "claude_answer" or "manus_send" or "cue_reply"))
        {
            task=selected.Id;
            if(owner=="")owner=selected.Owner;
        }
        currentOperation=new(op.Group,task,owner,IsViewer(op.Id),local);
        try{return await action(local.Token);}
        finally{currentOperation=null;}
    }
    private string ResolveOwner(Args args)
    {
        args.Exclusive("agent","agent_id","bot");
        string owner=args.Get("agent","agent_id","bot");
        var person=owner==""?null:profile.Desk.HelperOf(owner);
        string label=person?.Name??"";
        if(args.Has("task_id"))
        {
            var thread=LocalDesk.Pick(profile.Desk.Threads,args.Get("task_id"),x=>x.Id,x=>x.Title,"hilo");
            if(person!=null&&person.Id!=thread.Owner)throw new InvalidOperationException("El hilo pertenece a otro perfil.");
            label=thread.Title;
        }
        return (label==""?"":label+" · ")+(args.Has("from")?args.Get("from").Limit(80)+" · ":"");
    }
    private static Shot Region(Shot frame,string part)
    {
        if(part is "full" or "window")return frame;
        using var input=new MemoryStream(frame.Png);
        using var image=new System.Drawing.Bitmap(input);
        int w=image.Width,h=image.Height;
        System.Drawing.Rectangle rect=part switch{
            "left"=>new(0,0,w/2,h),"right"=>new(w/2,0,w-w/2,h),
            "top"=>new(0,0,w,h/2),"bottom"=>new(0,h/2,w,h-h/2),
            _=>throw new InvalidOperationException("Región desconocida.")
        };
        using var cut=image.Clone(rect,image.PixelFormat);
        return Vision.Encode(cut,rect);
    }
}
