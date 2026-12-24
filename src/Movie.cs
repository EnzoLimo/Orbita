using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using System.Drawing;
using System.Drawing.Imaging;

namespace Orbita;

internal record Cut(int Clip,double Start,double End);
internal record SubtitleLine(double Start,double End,string Text);
internal record Mix(double Original,double Music,double Offset);
internal static class Movie
{
    internal static async Task<MediaClip> Open(string path,CancellationToken ct)=>
        await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(path).AsTask(ct)).AsTask(ct);

    private static void DrawCaption(string file,string text,int width,int height)
    {
        using var image=new Bitmap(width,height);
        using var g=Graphics.FromImage(image);
        g.Clear(Color.FromArgb(230,12,16,22));
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var rule=new SolidBrush(Color.FromArgb(88,234,212));
        g.FillRectangle(rule,0,0,6,height);
        using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisWord};
        for(int size=height/3;size>=12;size-=2)
        {
            using var font=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel);
            if(g.MeasureString(text,font,width-36).Height>height-8&&size>13)continue;
            g.DrawString(text,font,Brushes.White,new RectangleF(18,3,width-36,height-6),format);break;
        }
        image.Save(file,ImageFormat.Png);
    }

    internal static async Task Render(MediaClip[] clips,Cut[] cuts,SubtitleLine[] lines,string? music,Mix mix,
        bool vertical,string output,IProgress<double>? progress,CancellationToken ct)
    {
        if(File.Exists(output))throw new InvalidOperationException("Elige otro nombre para conservar el archivo existente.");
        var timeline=new MediaComposition();
        foreach(var cut in cuts)
        {
            var source=clips[cut.Clip].Clone();
            source.TrimTimeFromStart=TimeSpan.FromSeconds(cut.Start);
            source.TrimTimeFromEnd=source.OriginalDuration-TimeSpan.FromSeconds(cut.End);
            source.Volume=mix.Original;
            timeline.Clips.Add(source);
        }
        if(music!=null)
        {
            var file=await StorageFile.GetFileFromPathAsync(music).AsTask(ct);
            var track=await BackgroundAudioTrack.CreateFromFileAsync(file).AsTask(ct);
            if(mix.Offset>0&&mix.Offset<track.OriginalDuration.TotalSeconds)track.TrimTimeFromStart=TimeSpan.FromSeconds(mix.Offset);
            if(track.TrimmedDuration>timeline.Duration)track.TrimTimeFromEnd=track.TrimmedDuration-timeline.Duration;
            track.Volume=mix.Music;
            timeline.BackgroundAudioTracks.Add(track);
        }
        int w=vertical?720:1280,h=vertical?1280:720;
        var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        profile.Video.Width=(uint)w;
        profile.Video.Height=(uint)h;
        var scratch=Directory.CreateTempSubdirectory("Orbita-Montaje-");
        string partial=Path.Combine(Path.GetDirectoryName(output)!,"Orbita-"+Guid.NewGuid().ToString("N")+".mp4");
        var generated=new List<string>();
        try
        {
            if(lines.Length>0)
            {
                int width=w*9/10;
                var layer=new MediaOverlayLayer();
                foreach(var line in lines)
                {
                    ct.ThrowIfCancellationRequested();
                    string png=Path.Combine(scratch.FullName,generated.Count+".png");
                    generated.Add(png);
                    DrawCaption(png,line.Text,width,112);
                    var image=await StorageFile.GetFileFromPathAsync(png).AsTask(ct);
                    var caption=await MediaClip.CreateFromImageFileAsync(image,TimeSpan.FromSeconds(line.End-line.Start)).AsTask(ct);
                    layer.Overlays.Add(new MediaOverlay(caption){Delay=TimeSpan.FromSeconds(line.Start),
                        Position=new global::Windows.Foundation.Rect((w-width)/2,h*0.82-56,width,112),Opacity=1});
                }
                timeline.OverlayLayers.Add(layer);
            }
            using(File.Create(partial)){}
            var outputFile=await StorageFile.GetFileFromPathAsync(partial).AsTask(ct);
            var reason=await timeline.RenderToFileAsync(outputFile,MediaTrimmingPreference.Precise,profile).AsTask(ct,progress);
            ct.ThrowIfCancellationRequested();
            if(reason!=TranscodeFailureReason.None||new FileInfo(partial).Length<512)
                throw new InvalidOperationException("Windows no pudo exportar el vídeo. Revisa los códecs. "+reason);
            File.Move(partial,output);
        }
        finally
        {
            timeline.OverlayLayers.Clear();
            timeline.BackgroundAudioTracks.Clear();
            timeline.Clips.Clear();
            foreach(var file in generated.Append(partial))try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
            try{scratch.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
