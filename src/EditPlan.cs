using System.Drawing;
using System.Drawing.Imaging;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;

namespace Orbita;

internal static class EditPlan
{
    private static bool Number(string raw,out double value)=>double.TryParse(raw.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
    private static string[] Lines(string text)=>text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    internal static Cut[] Cuts(string answer,double[] lengths,int seconds)
    {
        var cuts=new List<Cut>();
        double left=seconds;
        foreach(var line in Lines(answer))
        {
            var v=line.Split('|');
            if(v.Length!=3||!int.TryParse(v[0],out int n)||n<1||n>lengths.Length||
               !Number(v[1],out var start)||!Number(v[2],out var end))continue;
            end=Math.Min(Math.Min(end,lengths[n-1]),start+left);
            if(end-start<0.35)continue;
            cuts.Add(new(n-1,start,end));left-=end-start;
            if(left<0.35||cuts.Count==30)break;
        }
        if(cuts.Count==0)throw new InvalidOperationException("El agente no devolvió cortes válidos. Prueba indicando qué tramos conservar.");
        return cuts.ToArray();
    }
    internal static Mix Sound(string answer)
    {
        var v=answer.Trim().Split('|');
        if(v.Length!=3||!Number(v[0],out var a)||!Number(v[1],out var b)||!Number(v[2],out var t)||a>100||b>100||t>36000)
            throw new InvalidOperationException("El agente no devolvió niveles de sonido válidos.");
        return new(a/100,b/100,t);
    }
    internal static SubtitleLine[] Captions(string text,double duration,bool srt)
    {
        if(srt)
        {
            static double Time(string s)=>TimeSpan.ParseExact(s.Replace(',','.'),@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture).TotalSeconds;
            text=string.Join("\n",Regex.Split(text.Trim().ReplaceLineEndings("\n"),@"\n\s*\n").Select(block=>{
                var m=Regex.Match(block,@"(?s)(\d\d:\d\d:\d\d[,.]\d\d\d)\s*-->\s*(\d\d:\d\d:\d\d[,.]\d\d\d)[^\n]*\n(.+)");
                return !m.Success?"":FormattableString.Invariant($"{Time(m.Groups[1].Value)}|{Time(m.Groups[2].Value)}|{m.Groups[3].Value.ReplaceLineEndings(" ")}");
            }));
        }
        var lines=new List<SubtitleLine>();
        foreach(var row in Lines(text))
        {
            var v=row.Split('|',3,StringSplitOptions.TrimEntries);
            if(v.Length!=3||!Number(v[0],out var a)||!Number(v[1],out var b)||v[2].Length==0)continue;
            a=Math.Max(a,lines.LastOrDefault()?.End??0);
            b=Math.Min(b,duration);
            if(b-a<0.15)continue;
            lines.Add(new(a,b,v[2].Limit(120)));
            if(lines.Count>=120)break;
        }
        if(lines.Count==0)throw new InvalidOperationException("No hay subtítulos válidos dentro del montaje.");
        return lines.ToArray();
    }
    internal static async Task<byte[]> Samples(MediaClip[] clips,CancellationToken ct)
    {
        using var bitmap=new Bitmap(600,clips.Length*116);
        using var draw=Graphics.FromImage(bitmap);
        for(int i=0;i<clips.Length;i++)
        {
            var timeline=new MediaComposition();
            timeline.Clips.Add(clips[i].Clone());
            for(int j=0;j<3;j++)
            {
                var point=TimeSpan.FromSeconds(timeline.Duration.TotalSeconds*(1+4*j)/10);
                using var frame=await timeline.GetThumbnailAsync(point,200,0,VideoFramePrecision.NearestFrame).AsTask(ct);
                using var bytes=frame.AsStreamForRead();
                using var image=Image.FromStream(bytes);
                double scale=Math.Min(200.0/image.Width,116.0/image.Height);
                int w=(int)(image.Width*scale),h=(int)(image.Height*scale);
                draw.DrawImage(image,j*200+(200-w)/2,i*116+(116-h)/2,w,h);
            }
        }
        using var data=new MemoryStream();
        bitmap.Save(data,ImageFormat.Png);
        return data.ToArray();
    }
}
