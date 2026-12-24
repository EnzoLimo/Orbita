using System.Windows.Automation;

namespace Orbita;

// A single, explicitly paired browser document. No tab switching, keystrokes or clipboard.
internal sealed class GeminiWeb
{
    internal const string Id="GeminiWeb:current";
    internal const string Home="https://gemini.google.com/app";
    private readonly WindowRef window;
    private readonly Preferences settings;
    private readonly int[] documentId;
    private readonly SemaphoreSlim serial=new(1);
    private readonly CancellationTokenSource lifetime=new();
    private string path;
    private int completed;
    private const string Changed="La pestaña de Gemini cambió. Abre un chat nuevo y vuelve a vincularlo en Modelos.";
    private const string Unsupported="El navegador no expone los controles de Gemini. Prueba con una ventana de Chrome o Edge en un chat nuevo.";
    internal void Disconnect()=>lifetime.Cancel();
    internal bool Connected=>!lifetime.IsCancellationRequested;
    internal bool TabAvailable()
    {
        if(!serial.Wait(0))return true;
        try{Page();return Connected;}
        catch{return false;}
        finally{serial.Release();}
    }
    private GeminiWeb(WindowRef w,Preferences prefs,AutomationElement doc,string address)
    {
        window=w;settings=prefs;documentId=doc.GetRuntimeId();path=address;
    }
    internal static string? PathOf(string? value)
    {
        if(value==null)return null;
        if(value.StartsWith("gemini.google.com/",StringComparison.Ordinal))value="https://"+value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||
            uri.Host!="gemini.google.com"||uri.UserInfo!=""||uri.Fragment!=""||uri.Query!="")return null;
        var p=uri.AbsolutePath.TrimEnd('/');
        return Regex.IsMatch(p,@"^/(u/\d+/)?app(/[a-zA-Z0-9_-]+)?$")?p:null;
    }
    internal static bool SameChat(string current,string next,int turn)=>
        current==next||turn==0&&current.EndsWith("/app",StringComparison.Ordinal)&&next.StartsWith(current+"/",StringComparison.Ordinal);
    private static PropertyCondition TypeOf(ControlType type)=>new(AutomationElement.ControlTypeProperty,type);
    private static IEnumerable<AutomationElement> Find(AutomationElement root,Condition what)=>
        root.FindAll(TreeScope.Descendants,what).Cast<AutomationElement>();
    private static ValuePattern? Value(AutomationElement item)=>
        item.TryGetCurrentPattern(ValuePattern.Pattern,out var value)?(ValuePattern)value:null;
    private static (AutomationElement Doc,string Address) ReadPage(WindowRef w,Preferences prefs)
    {
        Windows.Validate(w,prefs,false);
        if(Native.IsIconic(w.Handle))throw new InvalidOperationException("Mantén visible la pestaña de Gemini en su ventana.");
        var root=AutomationElement.FromHandle(w.Handle);
        var docs=Find(root,TypeOf(ControlType.Document)).Where(d=>!d.Current.IsOffscreen).Take(2).ToArray();
        if(docs.Length!=1)throw new InvalidOperationException(Unsupported);
        var location=Value(docs[0])?.Current.Value;
        var address=PathOf(location);
        if(address==null)
        {
            if(!string.IsNullOrWhiteSpace(location))throw new InvalidOperationException(Changed);
            // Only the browser's address bar, never an editable field inside web content.
            foreach(var bar in Find(root,TypeOf(ControlType.Edit)))
            {
                if(bar.Current.IsOffscreen||!Regex.IsMatch(TextUtil.Key(bar.Current.Name),@"^(address and search bar|barra de direcciones|search or enter web address)"))continue;
                var parent=TreeWalker.RawViewWalker.GetParent(bar);
                while(parent!=null&&!Automation.Compare(parent,root)&&parent.Current.ControlType!=ControlType.Document)
                    parent=TreeWalker.RawViewWalker.GetParent(parent);
                if(parent==null||!Automation.Compare(parent,root))continue;
                if(bar.Current.HasKeyboardFocus)break;
                address=PathOf(Value(bar)?.Current.Value);break;
            }
        }
        if(address==null)throw new InvalidOperationException(Changed);
        return (docs[0],address);
    }
    private static string Label(AutomationElement e)=>TextUtil.Key(e.Current.Name??"").Trim();
    private static ValuePattern Composer(AutomationElement doc)
    {
        var editors=Find(doc,TypeOf(ControlType.Edit)).Where(e=>!e.Current.IsOffscreen&&e.Current.IsEnabled&&!e.Current.IsPassword&&
            Regex.IsMatch(Label(e),@"^(enter a prompt|ask gemini|type a prompt|prompt for gemini|introduce (una |tu )?(peticion|pregunta|instruccion)|escribe (algo|una|tu|aqui)|pregunta(le)? a gemini|habla con gemini)")).Take(2).ToArray();
        if(editors.Length!=1||Value(editors[0]) is not {} box||box.Current.IsReadOnly)
            throw new InvalidOperationException(Unsupported);
        return box;
    }
    private static AutomationElement[] Buttons(AutomationElement doc)=>Find(doc,TypeOf(ControlType.Button))
        .Where(b=>!b.Current.IsOffscreen&&b.Current.IsEnabled).ToArray();
    private static bool Busy(AutomationElement[] buttons)=>buttons.Any(b=>Regex.IsMatch(Label(b),@"^(detener|parar|stop)( |$)"));
    private static AutomationElement[] Replies(AutomationElement doc)
    {
        var cache=new CacheRequest();
        cache.Add(AutomationElement.AutomationIdProperty);
        cache.Add(AutomationElement.ClassNameProperty);
        using var active=cache.Activate();
        var blocks=Find(doc,new OrCondition(TypeOf(ControlType.Group),TypeOf(ControlType.Custom),TypeOf(ControlType.Text),TypeOf(ControlType.Pane))).ToArray();
        var messages=blocks.Where(e=>e.Cached.AutomationId.StartsWith("message-content-id-",StringComparison.Ordinal)).ToArray();
        return messages.Length>0?messages:blocks.Where(e=>Regex.IsMatch(e.Cached.ClassName,@"\bmarkdown-main-panel\b")).ToArray();
    }
    private static string Extract(AutomationElement reply)
    {
        if(reply.TryGetCurrentPattern(TextPattern.Pattern,out var pattern))
            return ((TextPattern)pattern).DocumentRange.GetText(32000).Trim();
        return string.Join("\n",Find(reply,TypeOf(ControlType.Text)).Select(x=>x.Current.Name)).Trim().Limit(32000);
    }
    internal static GeminiWeb Connect(Preferences prefs)
    {
        var windows=Windows.List(prefs).Where(w=>w.ProcessName is "chrome" or "msedge" or "brave" &&
            w.Title.Contains("Gemini",StringComparison.OrdinalIgnoreCase)&&!Native.IsIconic(w.Handle)).ToArray();
        if(windows.Length!=1)throw new InvalidOperationException("Deja un único chat nuevo de Gemini visible en Chrome, Edge o Brave.");
        var (doc,address)=ReadPage(windows[0],prefs);
        if(!address.EndsWith("/app",StringComparison.Ordinal)||Replies(doc).Length!=0||
            !string.IsNullOrWhiteSpace(Composer(doc).Current.Value)||Busy(Buttons(doc)))
            throw new InvalidOperationException("Vincula un chat de Gemini nuevo y vacío.");
        if(Find(doc,new OrCondition(TypeOf(ControlType.Hyperlink),TypeOf(ControlType.Button)))
            .Any(e=>!e.Current.IsOffscreen&&Label(e) is "iniciar sesion" or "sign in" or "acceder"))
            throw new InvalidOperationException("Inicia sesión en Google antes de vincular Gemini.");
        return new GeminiWeb(windows[0],prefs,doc,address);
    }
    private AutomationElement Page(bool sent=false)
    {
        var (doc,address)=ReadPage(window,settings);
        if(!documentId.SequenceEqual(doc.GetRuntimeId())||!(sent?SameChat(path,address,completed):path==address))
            throw new InvalidOperationException(Changed);
        if(sent)path=address;
        return doc;
    }
    internal Task<string> Ask(string text,CancellationToken token)=>Task.Run(async ()=>{
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(120));
        var ct=timeout.Token;
        bool entered=false,started=false;
        try
        {
            await serial.WaitAsync(ct);
            entered=true;
            var doc=Page();
            var input=Composer(doc);
            if(Busy(Buttons(doc))||Replies(doc).Length!=completed||!string.IsNullOrWhiteSpace(input.Current.Value))
                throw new InvalidOperationException("Hay contenido en Gemini. Revisa la pestaña antes de continuar.");
            Page();ct.ThrowIfCancellationRequested();
            input.SetValue(text);
            started=true;
            for(int n=0;;n++)
            {
                await Task.Delay(120,ct);
                doc=Page();
                var send=Buttons(doc).Where(b=>Label(b) is "enviar" or "enviar mensaje" or "enviar peticion" or "send" or "send message" or "submit").ToArray();
                if(send.Length==1&&Composer(doc).Current.Value.Trim().ReplaceLineEndings()==text.Trim().ReplaceLineEndings()&&
                    send[0].TryGetCurrentPattern(InvokePattern.Pattern,out var invoke))
                {
                    Page();ct.ThrowIfCancellationRequested();
                    ((InvokePattern)invoke).Invoke();
                    break;
                }
                if(n>=12)throw new InvalidOperationException("No pude enviar el texto. Revisa el borrador de Gemini y vuelve a vincular.");
            }
            string last="";
            int stable=0;
            while(true)
            {
                await Task.Delay(450,ct);
                doc=Page(true);
                if(Busy(Buttons(doc))){stable=0;continue;}
                var replies=Replies(doc);
                if(replies.Length>completed+1)throw new InvalidOperationException(Changed);
                if(replies.Length!=completed+1)continue;
                var answer=Extract(replies[^1]);
                stable=answer!=""&&answer==last?stable+1:0;
                last=answer;
                if(stable<2)continue;
                Page(true);ct.ThrowIfCancellationRequested();
                completed++;started=false;
                return answer;
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(OperationCanceledException){throw new InvalidOperationException("Gemini dejó de responder o se desvinculó. Revisa la pestaña.");}
        catch(InvalidOperationException){throw;}
        catch{throw new InvalidOperationException(Unsupported);}
        finally
        {
            if(started)Disconnect(); // Never mistake a late response for the next turn.
            if(entered)serial.Release();
        }
    },token);
}
