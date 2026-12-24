using System.Drawing;
using System.Runtime.InteropServices;

namespace Orbita;

// Only active while executing a reviewed operation. React to physical input without collecting it.
internal sealed class Takeover : IDisposable
{
    private delegate nint Hook(int code, nint message, nint information);
    [DllImport("user32",SetLastError=true)] private static extern nint SetWindowsHookExW(int kind, Hook callback, nint module, uint thread);
    [DllImport("user32")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint information);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
    private readonly Hook mouse, keys;
    private readonly nint pointer, keyboard;
    private readonly CancellationTokenSource stop;
    public CancellationToken Token => stop.Token;

    public Takeover(CancellationToken token)
    {
        stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        mouse = (code, message, data) => Check(code, message, data, 12, 1);
        keys = (code, message, data) => Check(code, message, data, 8, 0x10);
        pointer = SetWindowsHookExW(14, mouse, GetModuleHandle(null), 0);
        keyboard = SetWindowsHookExW(13, keys, GetModuleHandle(null), 0);
        if (pointer == 0 || keyboard == 0)
        {
            Dispose();
            throw new InvalidOperationException("No se pudo activar la parada por intervención manual.");
        }
    }
    private nint Check(int code, nint message, nint data, int offset, int injected)
    {
        if (code >= 0 && (Marshal.ReadInt32(data,offset) & injected) == 0 && !stop.IsCancellationRequested)
            _ = stop.CancelAsync();
        return CallNextHookEx(0,code,message,data);
    }
    public void Dispose()
    {
        if (pointer != 0) UnhookWindowsHookEx(pointer);
        if (keyboard != 0) UnhookWindowsHookEx(keyboard);
        stop.Dispose();
        GC.KeepAlive(mouse);
        GC.KeepAlive(keys);
    }
}

internal static class Input
{
    [DllImport("ole32")] private static extern int OleGetClipboard(out System.Runtime.InteropServices.ComTypes.IDataObject? data);
    [DllImport("ole32")] private static extern int OleSetClipboard(System.Runtime.InteropServices.ComTypes.IDataObject? data);
    [DllImport("user32")] internal static extern uint GetClipboardSequenceNumber();

    public static async Task WaitReleased(CancellationToken token)
    {
        for(int i=0; i<25 && (Keys.Modifiers || Keys.Down(1) || Keys.Down(2)); i++)
            await Task.Delay(45, token);
        if (Keys.Modifiers || Keys.Down(1) || Keys.Down(2))
            throw new InvalidOperationException("Suelta las teclas modificadoras y vuelve a intentarlo.");
    }

    public static async Task<bool> Paste(WindowRef target, Preferences settings, string text, Field expected, CancellationToken token,CopyTicket? ticket=null)
    {
        if(!settings.Edit||!settings.Control)throw new InvalidOperationException("El permiso de escritura cambió.");
        if (text.Length == 0 || text.Length > 50000) throw new InvalidOperationException("Solo se insertan textos de 1 a 50.000 caracteres.");
        await WaitReleased(token);
        Windows.Validate(target, settings,true,true);
        using var guard = new Takeover(token);
        var actual = await Task.Run(() => Accessibility.Focus(target,true), guard.Token)
            .WaitAsync(TimeSpan.FromSeconds(3),guard.Token);
        Accessibility.CheckField(actual, expected);
        Windows.Validate(target, settings,true,true);
        guard.Token.ThrowIfCancellationRequested();
        async Task<bool> Verify()
        {
            try
            {
                await Task.Delay(115,guard.Token);
                return await Task.Run(()=>Accessibility.InsertionMatches(target,settings,expected,text),guard.Token)
                    .WaitAsync(TimeSpan.FromMilliseconds(1100),guard.Token);
            }
            catch(Exception ex) when(ex is not OutOfMemoryException){return false;}
        }
        if(ticket!=null)
        {
            if(!settings.Prompts || !ticket.Valid(GetClipboardSequenceNumber(),Environment.TickCount64))
                throw new InvalidOperationException("El portapapeles cambió antes de pegar.");
            guard.Token.ThrowIfCancellationRequested();
            Keys.Send(Keys.Chord([17,86]));
            return await Verify();
        }
        // Short inserts leave the system clipboard untouched. Line breaks never simulate sending a chat.
        if (text.Length <= 120 && !text.Any(c => c is '\n' or '\r' or '\t'))
        {
            Keys.Send(Keys.Characters(text));
            return await Verify();
        }
        if (OleGetClipboard(out var previous) < 0)
            throw new InvalidOperationException("El portapapeles está ocupado. Usa Copiar cuando esté libre.");
        uint owned = 0;
        try
        {
            guard.Token.ThrowIfCancellationRequested();
            System.Windows.Clipboard.SetText(text.ReplaceLineEndings("\r\n"));
            owned = GetClipboardSequenceNumber();
            Windows.Validate(target, settings,true,true);
            guard.Token.ThrowIfCancellationRequested();
            if (GetClipboardSequenceNumber() != owned || Windows.FocusOf(target) != expected.Handle)
                throw new InvalidOperationException("El destino o el portapapeles cambió antes de pegar.");
            Keys.Send(Keys.Chord([17,86]));
            await Task.Delay(400);
        }
        finally
        {
            if (owned != 0 && owned == GetClipboardSequenceNumber())
            {
                for(int i = 0; i < 5 && owned == GetClipboardSequenceNumber(); i++)
                {
                    if (OleSetClipboard(previous) >= 0) break;
                    await Task.Delay(40);
                }
            }
            if (previous != null && Marshal.IsComObject(previous)) Marshal.ReleaseComObject(previous);
        }
        return await Verify();
    }

    public static async Task Shortcut(WindowRef target, Preferences settings, string chord, CancellationToken token)
    {
        if(!settings.Control)throw new InvalidOperationException("Se desactivó el control del escritorio.");
        var keys = Keys.Parse(chord);
        await WaitReleased(token);
        using var guard = new Takeover(token);
        var field = await Task.Run(() => Accessibility.Focus(target), guard.Token).WaitAsync(TimeSpan.FromSeconds(3),guard.Token);
        Accessibility.CheckField(field, null, false);
        Windows.Validate(target,settings,true,true);
        guard.Token.ThrowIfCancellationRequested();
        Keys.Send(Keys.Chord(keys));
    }

    public static Native.Input Absolute(System.Drawing.Point point, Rectangle desktop)
    {
        if (!desktop.Contains(point)) throw new InvalidOperationException("El punto no está en el escritorio.");
        return new() {
            MouseFlags = 0xC001,
            X = (int)Math.Floor((point.X - desktop.X + 0.5) * 65536 / desktop.Width),
            Y = (int)Math.Floor((point.Y - desktop.Y + 0.5) * 65536 / desktop.Height)
        };
    }
    private static Native.Input Mouse(uint flags, int data = 0) => new() { MouseFlags=flags, Data=data };

    public static async Task Pointer(WindowRef target, Preferences settings, string action, System.Drawing.Point at,
        System.Drawing.Point? end, int amount, Rectangle original, CancellationToken token)
    {
        await WaitReleased(token);
        using var guard = new Takeover(token);
        var desktop = System.Windows.Forms.SystemInformation.VirtualScreen;
        void Check(System.Drawing.Point where)
        {
            guard.Token.ThrowIfCancellationRequested();
            if(!settings.Control)throw new InvalidOperationException("Se desactivó el control del escritorio.");
            Windows.Validate(target,settings,true,true);
            if (Windows.Bounds(target) != original || !original.Contains(where) || !Windows.At(target,where))
                throw new InvalidOperationException("El punto se movió o está cubierto por otra ventana.");
        }
        async Task Move(System.Drawing.Point destination, bool dragging)
        {
            Check(destination);
            if (!Native.GetCursorPos(out var from)) throw new InvalidOperationException("Windows no informó la posición del puntero.");
            int steps = Math.Clamp(settings.Pace / 28, 4, 32);
            for (var step = 1; step <= steps; step++)
            {
                guard.Token.ThrowIfCancellationRequested();
                double t = (double)step/steps;
                double ease = t*t*(3 - 2*t);
                var next = new System.Drawing.Point((int)Math.Round(from.X+(destination.X-from.X)*ease),
                                     (int)Math.Round(from.Y+(destination.Y-from.Y)*ease));
                if (dragging) Check(next);
                else Windows.Validate(target,settings);
                Keys.Send(Absolute(next,desktop));
                await Task.Delay(16,guard.Token);
            }
            Check(destination);
            if (!Native.GetCursorPos(out var current) || Math.Abs(current.X-destination.X)>2 || Math.Abs(current.Y-destination.Y)>2)
                throw new InvalidOperationException("El puntero no llegó a su destino.");
        }
        await Move(at,false);
        if(action is "clic" or "derecho" or "doble" or "arrastrar")
        {
            await Task.Run(()=>{
                Accessibility.CheckPoint(target,at);
                if(end.HasValue)Accessibility.CheckPoint(target,end.Value);
            },guard.Token).WaitAsync(TimeSpan.FromSeconds(2),guard.Token);
        }
        Check(at);
        switch(action)
        {
            case "mover": return;
            case "clic": Keys.Send(Mouse(2), Mouse(4)); break;
            case "doble": Keys.Send(Mouse(2), Mouse(4), Mouse(2), Mouse(4)); break;
            case "derecho": Keys.Send(Mouse(8), Mouse(16)); break;
            case "desplazar": Keys.Send(Mouse(0x800,Math.Clamp(amount,-12,12)*120)); break;
            case "arrastrar" when end.HasValue:
                Check(end.Value);
                Keys.Send(Mouse(2));
                try { await Move(end.Value,true); }
                finally { Keys.Send(Mouse(4)); }
                break;
            default: throw new InvalidOperationException("Operación de puntero desconocida.");
        }
    }
}
