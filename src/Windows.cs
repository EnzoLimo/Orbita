using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Orbita;

internal record WindowRef(nint Handle, int Pid, long Started, string ProcessName, string Title, string ClassName)
{
    public string Label => string.IsNullOrWhiteSpace(Title) ? ProcessName : Title.Limit(66);
    public override string ToString() => Label;
    public bool Same(WindowRef? other) => other != null && other.Pid == Pid &&
        other.Handle == Handle && other.Started == Started && other.ClassName == ClassName;
}

internal static class Windows
{
    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    {
        "CredentialUIBroker", "consent", "LockApp", "LogonUI", "winlogon", "SecurityHealthSystray",
        "SecHealthUI", "KeePass", "KeePassXC", "Bitwarden", "1Password", "LastPass", "Dashlane",
        "WindowsTerminal", "OpenConsole", "powershell", "powershell_ise", "pwsh", "cmd", "conhost",
        "regedit", "mmc", "Taskmgr", "mshta", "wscript", "cscript", "runas", "ComputerDefaults"
    };

    public static bool Allowed(string process, string title, Preferences settings)
    {
        if (Blocked.Contains(process) || Regex.IsMatch(title, @"(?i)\b(contraseñas?|passwords?|autenticación|authentication|iniciar sesión|sign in|one.time code|banking)\b")) return false;
        return !settings.Excluded.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(name => string.Equals(process, Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase));
    }

    public static WindowRef? Describe(nint window, Preferences options)
    {
        if (window == 0 || !Native.IsWindowVisible(window) || window == Native.GetShellWindow()) return null;
        Native.GetWindowThreadProcessId(window, out int id);
        if (id == Environment.ProcessId || id <= 0) return null;
        var title = new StringBuilder(512);
        Native.GetWindowText(window, title, title.Capacity);
        if (title.Length == 0) return null;
        var name = new StringBuilder(128);
        Native.GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") return null;
        if (Native.DwmGetWindowAttribute(window, 14, out int cloaked, 4) == 0 && cloaked != 0) return null;
        try
        {
            using var process = Process.GetProcessById(id);
            if (!Allowed(process.ProcessName, title.ToString(), options)) return null;
            return new(window, id, process.StartTime.ToFileTimeUtc(), process.ProcessName, title.ToString(), name.ToString());
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException) { return null; }
    }

    public static WindowRef? Current(Preferences settings) => Describe(Native.GetForegroundWindow(), settings);

    public static bool InOrbita()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out int id);
        return id == Environment.ProcessId;
    }
    public static List<WindowRef> List(Preferences settings)
    {
        var result = new List<WindowRef>();
        Native.EnumWindows((h, _) =>
        {
            if (Describe(h, settings) is { } item) result.Add(item);
            return true;
        }, 0);
        return result;
    }
    public static void Validate(WindowRef? window, Preferences prefs, bool foreground = true, bool sameTitle = false)
    {
        if (window == null) throw new InvalidOperationException("Elige una ventana de destino o abre una app.");
        var actual = Describe(window.Handle, prefs);
        if (!window.Same(actual) || sameTitle && window.Title != actual!.Title)
            throw new InvalidOperationException("La ventana cambió. Vuelve a elegir el destino.");
        if (foreground && (Native.GetForegroundWindow() != window.Handle || Native.IsIconic(window.Handle)))
            throw new InvalidOperationException("Cambió el foco. Se detuvo la acción para proteger tu trabajo.");
    }
    public static async Task ActivateAsync(WindowRef target, Preferences options, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target, options, false);
        if (Native.IsIconic(target.Handle)) Native.ShowWindowAsync(target.Handle, 9);
        Native.SetForegroundWindow(target.Handle);
        for (int retry = 0; retry < 12; retry++)
        {
            await Task.Delay(50, token);
            if (Native.GetForegroundWindow() == target.Handle && !Native.IsIconic(target.Handle)) break;
        }
        Validate(target, options);
    }
    public static Rectangle Bounds(WindowRef target)
    {
        if (Native.DwmGetWindowAttribute(target.Handle, 9, out Native.Area rect, 16) != 0 &&
            !Native.GetWindowRect(target.Handle, out rect)) throw new Win32Exception();
        return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }
    public static bool At(WindowRef target, Point point)
    {
        nint hit = Native.WindowFromPoint(point);
        return hit == target.Handle || Native.GetAncestor(hit, 2) == target.Handle;
    }
    public static nint FocusOf(WindowRef target)
    {
        var info = new Native.ThreadInfo { Size = Marshal.SizeOf<Native.ThreadInfo>() };
        uint tid = Native.GetWindowThreadProcessId(target.Handle, out _);
        return tid != 0 && Native.GetGUIThreadInfo(tid, ref info) ? info.Focus : 0;
    }
}

internal static class Native
{
    public delegate bool WindowCallback(nint h, nint data);
    [StructLayout(LayoutKind.Sequential)] public struct Area { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct ThreadInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, Menu, Move, Caret;
        public Area Rect;
    }
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Character;
        [FieldOffset(12)] public uint KeyFlags;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(16)] public int Data;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(32)] public nuint Extra;
    }
    [DllImport("user32")] public static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern nint GetShellWindow();
    [DllImport("user32")] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] public static extern bool IsZoomed(nint hwnd);
    [DllImport("user32")] public static extern bool ShowWindowAsync(nint hwnd, int code);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint hwnd, out int process);
    [DllImport("user32")] public static extern bool GetGUIThreadInfo(uint threadId, ref ThreadInfo info);
    [DllImport("user32", CharSet=CharSet.Unicode)] public static extern int GetWindowText(nint hwnd, StringBuilder buffer, int size);
    [DllImport("user32", CharSet=CharSet.Unicode)] public static extern int GetClassName(nint hwnd, StringBuilder buffer, int size);
    [DllImport("user32")] public static extern bool GetWindowRect(nint hwnd, out Area rect);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint hwnd, int key, out Area rect, int size);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint hwnd, int key, out int value, int size);
    [DllImport("user32")] public static extern nint WindowFromPoint(Point p);
    [DllImport("user32")] public static extern nint GetAncestor(nint hwnd, int type);
    [DllImport("user32")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32", SetLastError=true)] public static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32")] public static extern bool RegisterHotKey(nint handle, int id, uint modifiers, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint handle, int id);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [DllImport("user32")] public static extern bool PostMessage(nint hwnd, uint message, nint wp, nint lp);
    [DllImport("user32")] public static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("user32")] public static extern bool SetWindowPos(nint hwnd, nint z, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] public static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] public static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
}

internal static class Keys
{
    internal static bool VoiceNavigation(string chord)=>TextUtil.Key(chord).Replace("control+","ctrl+") is
        "ctrl+t" or "ctrl+tab" or "ctrl+shift+tab" or "ctrl+f" or "ctrl+inicio" or "ctrl+fin" or
        "pagedown" or "pageup" or "ctrl+mas" or "ctrl+menos" or "ctrl+0" or "tab" or "shift+tab";
    private static readonly Dictionary<string, ushort> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"]=17, ["control"]=17, ["alt"]=18, ["shift"]=16, ["mayus"]=16,
        ["enter"]=13, ["intro"]=13, ["entrar"]=13, ["tab"]=9, ["tabulador"]=9,
        ["esc"]=27, ["escape"]=27, ["espacio"]=32, ["space"]=32, ["retroceso"]=8,
        ["backspace"]=8, ["arriba"]=38, ["abajo"]=40, ["izquierda"]=37, ["derecha"]=39,
        ["up"]=38, ["down"]=40, ["left"]=37, ["right"]=39, ["supr"]=46, ["delete"]=46,
        ["inicio"]=36, ["home"]=36, ["fin"]=35, ["end"]=35, ["pageup"]=33, ["pagedown"]=34,
        ["mas"]=187, ["menos"]=189, ["plus"]=187, ["minus"]=189
    };
    public static ushort[] Parse(string text)
    {
        var parts = TextUtil.Key(text).Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length is 0 or > 4) throw new InvalidOperationException("Combinación de teclas no válida.");
        var keys = new List<ushort>();
        foreach (string part in parts)
        {
            ushort value;
            if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) value = char.ToUpperInvariant(part[0]);
            else if (part.StartsWith('f') && int.TryParse(part[1..], out var f) && f is >= 1 and <= 12) value = (ushort)(111 + f);
            else if (!Map.TryGetValue(part, out value)) throw new InvalidOperationException($"Tecla no admitida «{part}».");
            if (keys.Contains(value)) throw new InvalidOperationException("Tecla repetida.");
            keys.Add(value);
        }
        if (keys[^1] is 16 or 17 or 18 || keys.SkipLast(1).Any(k => k is not (16 or 17 or 18)))
            throw new InvalidOperationException("Usa modificadores y una tecla final, por ejemplo Ctrl+F.");
        return keys.ToArray();
    }
    public static (uint Flags, uint Key) ForShortcut(string value)
    {
        var keys = Parse(value);
        if (keys.Length < 2 && keys[0] is not (>= 112 and <= 123))
            throw new InvalidOperationException("Usa Ctrl, Alt o una tecla de función.");
        uint flags = 0x4000;
        if (keys.Contains((ushort)16)) flags |= 4;
        if (keys.Contains((ushort)17)) flags |= 2;
        if (keys.Contains((ushort)18)) flags |= 1;
        return (flags, keys[^1]);
    }
    public static Native.Input[] Chord(ushort[] codes)
    {
        Native.Input Key(ushort code, bool up) => new() {
            Type=1, Key=code, KeyFlags=(up ? 2u : 0u) | (code is >= 33 and <= 46 or >= 173 and <= 179 ? 1u : 0u)
        };
        return codes.Select(k => Key(k,false)).Concat(codes.Reverse().Select(k => Key(k,true))).ToArray();
    }
    public static Native.Input[] Characters(string text)
    {
        var result = new List<Native.Input>(text.Length * 2);
        foreach (char c in text)
        {
            if (c == '\n') { result.AddRange(Chord([13])); continue; }
            if (c == '\t') { result.AddRange(Characters("    ")); continue; }
            if (char.IsControl(c)) continue;
            result.Add(new() { Type=1, Character=c, KeyFlags=4 });
            result.Add(new() { Type=1, Character=c, KeyFlags=6 });
        }
        return result.ToArray();
    }
    public static Native.Input[] Releases(IEnumerable<Native.Input> sent)
    {
        var pending=new List<Native.Input>();
        foreach(var item in sent)
        {
            if(item.Type==1)
            {
                if((item.KeyFlags&2)==0)
                {
                    var up=item;
                    up.KeyFlags|=2;
                    pending.Add(up);
                }
                else pending.RemoveAll(k=>k.Type==1 && k.Key==item.Key && k.Character==item.Character);
            }
            else if(item.Type==0)
            {
                foreach(uint down in new uint[]{2,8,32})
                {
                    if((item.MouseFlags&down)!=0)pending.Add(new(){MouseFlags=down*2});
                    if((item.MouseFlags&(down*2))!=0)pending.RemoveAll(m=>m.Type==0 && m.MouseFlags==down*2);
                }
            }
        }
        pending.Reverse();
        return pending.ToArray();
    }
    public static void Send(params Native.Input[] inputs)
    {
        if (inputs.Length == 0) return;
        uint sent = Native.SendInput((uint)inputs.Length, inputs, 40);
        if (sent != inputs.Length)
        {
            var reset=Releases(inputs.Take((int)sent));
            if (reset.Length > 0) Native.SendInput((uint)reset.Length, reset, 40);
            throw new InvalidOperationException("Windows bloqueó parte de la entrada. Comprueba el destino.");
        }
    }
    public static bool Down(int code) => Native.GetAsyncKeyState(code) < 0;
    public static bool Modifiers => Down(16) || Down(17) || Down(18) || Down(91) || Down(92);
}
