using System.Drawing;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Automation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using GdiBitmap = System.Drawing.Bitmap;

namespace Orbita;

internal record Field(nint Handle, string Identity, bool Writable, bool Sensitive, string Selection, string Fingerprint = "");
internal record Spot(string Name, string Kind, Rectangle Area, string Source)
{
    public Point Center => new(Area.Left + Area.Width / 2, Area.Top + Area.Height / 2);
}
internal record Shot(byte[] Png, Rectangle Area, int Width, int Height, List<Spot> Words)
{
    public string Text => string.Join("\n", Words.Select(x => x.Name));
    public Point PointAt(int x, int y)
    {
        if (x is < 0 or > 1000 || y is < 0 or > 1000)
            throw new InvalidOperationException("El punto está fuera de la ventana.");
        return new(Area.Left + (Area.Width - 1) * x / 1000, Area.Top + (Area.Height - 1) * y / 1000);
    }
    public Shot Crop(Rectangle requested)
    {
        var part = Rectangle.Intersect(Area, requested);
        if (part.Width < 12 || part.Height < 12) throw new InvalidOperationException("Selecciona una zona más grande.");
        using var memory = new MemoryStream(Png);
        using var image = new GdiBitmap(memory);
        float sx = (float)Width / Area.Width;
        float sy = (float)Height / Area.Height;
        var local = Rectangle.Round(new RectangleF((part.Left - Area.Left) * sx, (part.Top - Area.Top) * sy, part.Width * sx, part.Height * sy));
        using var result = image.Clone(Rectangle.Intersect(local, new(0,0,Width,Height)), PixelFormat.Format24bppRgb);
        return Vision.Encode(result, part);
    }
}

internal static class Accessibility
{
    private static readonly TreeWalker Walker = TreeWalker.ControlViewWalker;
    private static string Name(AutomationElement element) => (element.Current.Name ?? "").Trim().Limit(180);

    public static Field Focus(WindowRef target, bool selected = false)
    {
        var winFocus = Windows.FocusOf(target);
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element == null || element.Current.ProcessId != target.Pid && !InWindow(element, target))
                return new(winFocus, "", false, true, "");
            if (element.Current.IsPassword) return new(winFocus, "", false, true, "");
            string identity = string.Join('.', element.GetRuntimeId()) + "|" + element.Current.AutomationId;
            var type = element.Current.ControlType;
            bool writable = type == ControlType.Edit || type == ControlType.Document || type == ControlType.ComboBox;
            string fingerprint = "";
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vp))
            {
                writable = !((ValuePattern)vp).Current.IsReadOnly;
                if (writable && selected)
                    fingerprint = ((ValuePattern)vp).Current.Value.GetHashCode(StringComparison.Ordinal).ToString();
            }
            string selection = "";
            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var tp))
            {
                var pattern = (TextPattern)tp;
                if (writable && pattern.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is true)
                    writable=false;
                if (selected && pattern.SupportedTextSelection != SupportedTextSelection.None)
                {
                    var range = pattern.GetSelection().FirstOrDefault();
                    selection = range?.GetText(24000) ?? "";
                    if (range != null)
                    {
                        var before = range.Clone();
                        before.MoveEndpointByUnit(System.Windows.Automation.Text.TextPatternRangeEndpoint.Start,
                            System.Windows.Automation.Text.TextUnit.Character, -48);
                        fingerprint += "|" + before.GetText(64).GetHashCode(StringComparison.Ordinal);
                    }
                }
            }
            return new(winFocus, identity, writable, false, selection, fingerprint);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException or NotSupportedException)
        { return new(winFocus, "", false, true, ""); }
    }

    private static bool InWindow(AutomationElement element, WindowRef target)
    {
        for (int count = 0; count < 15 && element != null; count++)
        {
            if (element.Current.NativeWindowHandle == target.Handle) return true;
            element = Walker.GetParent(element);
        }
        return false;
    }

    public static void CheckField(Field field, Field? original, bool requireEditable = true)
    {
        if (field.Sensitive || string.IsNullOrEmpty(field.Identity))
            throw new InvalidOperationException("El campo es privado o Windows no permite comprobar su identidad.");
        if (requireEditable && !field.Writable)
            throw new InvalidOperationException("Selecciona un campo de texto editable. Tu texto queda disponible para copiar.");
        if (original != null && (field.Handle != original.Handle || field.Identity != original.Identity ||
            field.Selection != original.Selection || field.Fingerprint != original.Fingerprint))
            throw new InvalidOperationException("Cambió el campo, la selección o el texto. Se conservó el resultado.");
    }

    public static void CheckPoint(WindowRef window,Point point)
    {
        var hit=AutomationElement.FromPoint(new System.Windows.Point(point.X,point.Y));
        if(hit==null || hit.Current.IsPassword || !hit.Current.IsEnabled ||
            hit.Current.ProcessId!=window.Pid && !InWindow(hit,window))
            throw new InvalidOperationException("El punto señalado es privado, está desactivado o pertenece a otra ventana.");
    }

    // Bound the read to the expected text. Never retry an uncertain paste.
    public static bool InsertionMatches(WindowRef target, Preferences options, Field original, string expected)
    {
        Windows.Validate(target,options);
        var field=Focus(target,true);
        if(!field.Writable || field.Sensitive || original.Handle!=field.Handle || original.Identity!=field.Identity ||
           field.Fingerprint==original.Fingerprint && original.Selection==field.Selection)return false;
        var item=AutomationElement.FocusedElement;
        if(item==null || item.Current.IsPassword || !InWindow(item,target) ||
            string.Join('.',item.GetRuntimeId())+"|"+item.Current.AutomationId!=original.Identity)return false;
        if(item.TryGetCurrentPattern(TextPattern.Pattern,out var tp))
        {
            var pattern=(TextPattern)tp;
            if(pattern.SupportedTextSelection!=SupportedTextSelection.None && pattern.GetSelection().FirstOrDefault() is {} range)
            {
                range.MoveEndpointByUnit(System.Windows.Automation.Text.TextPatternRangeEndpoint.Start,
                    System.Windows.Automation.Text.TextUnit.Character,-expected.Length-16);
                if(AtCaret(range.GetText(expected.Length*2+34),expected))return true;
            }
        }
        return item.TryGetCurrentPattern(ValuePattern.Pattern,out var val) && AtCaret(((ValuePattern)val).Current.Value,expected);
    }
    public static bool AtCaret(string previous,string expected)
        =>expected.Length>0 && previous.ReplaceLineEndings("\n").EndsWith(expected.ReplaceLineEndings("\n"),StringComparison.Ordinal);

    public static List<Spot> Controls(WindowRef target, CancellationToken cancel)
    {
        var result = new List<Spot>();
        var queue = new Queue<AutomationElement>();
        queue.Enqueue(AutomationElement.FromHandle(target.Handle));
        var bounds = Windows.Bounds(target);
        var watch = Stopwatch.StartNew();
        int visited = 0;
        while (queue.Count > 0 && result.Count < 140 && visited < 550 && watch.ElapsedMilliseconds < 2400)
        {
            cancel.ThrowIfCancellationRequested();
            var parent = queue.Dequeue();
            try
            {
                var child = Walker.GetFirstChild(parent);
                while (child != null && ++visited <= 550 && watch.ElapsedMilliseconds < 2400)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!child.Current.IsPassword && !child.Current.IsOffscreen)
                    {
                        var r = child.Current.BoundingRectangle;
                        string name = Name(child);
                        string kind = child.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                        if (child.Current.IsEnabled && name.Length > 0 && !r.IsEmpty && r.Width > 1 && r.Height > 1 &&
                            kind is not ("Pane" or "Window" or "Document" or "Group" or "ToolBar" or "TitleBar"))
                        {
                            var area = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                            if (bounds.IntersectsWith(area)) result.Add(new(name, kind, area, "Windows"));
                        }
                        if (kind is not ("Button" or "Text" or "Image")) queue.Enqueue(child);
                    }
                    child = Walker.GetNextSibling(child);
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { }
        }
        return result;
    }
    public static Spot? Find(IEnumerable<Spot> items, string desired)
    {
        string Normalize(string value) => Regex.Replace(TextUtil.Key(value), @"[^\p{L}\p{N}]+", " ").Trim();
        string key = Normalize(desired);
        if (key.Length == 0) return null;
        var matches = items.Select(x =>
        {
            string current = Normalize(x.Name);
            int rank = current == key ? 6 : current.StartsWith(key + " ") ? 4 :
                (" " + current + " ").Contains(" " + key + " ") ? 2 : 0;
            if (rank > 0 && x.Source == "Windows" && x.Kind != "Text") rank++;
            return (item: x, rank);
        }).Where(x => x.rank > 0).OrderByDescending(x => x.rank).ToList();
        if (matches.Count == 0) return null;
        var first = matches[0];
        if (matches.Skip(1).Any(x => x.rank == first.rank && !x.item.Area.IntersectsWith(first.item.Area)))
            throw new InvalidOperationException("Hay varios controles con ese nombre. Usa un nombre más específico o marca una zona.");
        return first.item;
    }
}

internal static class Vision
{
    public static Shot Grab(WindowRef target, Preferences options)
    {
        if (!options.Vision) throw new InvalidOperationException("Activa el acceso visual en Ajustes.");
        Windows.Validate(target, options, true, true);
        if (Accessibility.Focus(target).Sensitive) throw new InvalidOperationException("Ventana privada o campo no verificable.");
        if (!Native.GetWindowRect(target.Handle, out var rect)) throw new InvalidOperationException("La ventana ya no está disponible.");
        Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (bounds.Width < 40 || bounds.Height < 40 || (long)bounds.Width * bounds.Height > 48000000)
            throw new InvalidOperationException("Ajusta el tamaño de la ventana de destino.");
        using var original = new GdiBitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(original);
        var dc = graphics.GetHdc();
        bool ok;
        try { ok = Native.PrintWindow(target.Handle, dc, 2); }
        finally { graphics.ReleaseHdc(dc); }
        Windows.Validate(target, options, true, true);
        if (!ok || Flat(original))
            throw new InvalidOperationException("La app bloqueó la captura. Usa un recorte manual o adjunta una imagen.");
        var frame = Rectangle.Intersect(Windows.Bounds(target), bounds);
        if (frame.Width < 24 || frame.Height < 24) return Encode(original, bounds);
        using var cropped = original.Clone(new Rectangle(frame.X - bounds.X, frame.Y - bounds.Y, frame.Width, frame.Height), PixelFormat.Format24bppRgb);
        return Encode(cropped, frame);
    }
    private static bool Flat(GdiBitmap image)
    {
        var first = image.GetPixel(4,4);
        for (int x = 5; x < image.Width; x += Math.Max(1,image.Width / 40))
            for (int y = 5; y < image.Height; y += Math.Max(1,image.Height / 40))
                if (image.GetPixel(x,y) != first) return false;
        return true;
    }
    public static Shot Encode(GdiBitmap original, Rectangle bounds)
    {
        double factor = Math.Min(1, 1536d / Math.Max(original.Width, original.Height));
        using var reduced = new GdiBitmap(Math.Max(1,(int)(original.Width * factor)),
            Math.Max(1,(int)(original.Height * factor)), PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(reduced);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.White);
        g.DrawImage(original, new Rectangle(0,0,reduced.Width,reduced.Height));
        using var output = new MemoryStream();
        reduced.Save(output, ImageFormat.Png);
        return new(output.ToArray(), bounds, reduced.Width, reduced.Height, []);
    }
    public static Shot Load(string path)
    {
        if (new FileInfo(path).Length > 24_000_000) throw new InvalidOperationException("Elige una imagen de hasta 24 MB.");
        using var image = new GdiBitmap(path);
        if ((long)image.Width * image.Height > 48000000) throw new InvalidOperationException("La imagen tiene más de 48 megapíxeles.");
        return Encode(image, new(0,0,image.Width,image.Height));
    }
    public static Task<Shot> ReadAsync(Shot shot,CancellationToken token)=>Task.FromResult(shot); }