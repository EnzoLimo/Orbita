using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Orbita;

// In-memory preview. Coordinates always stay in physical pixels until drawn.
internal static class PointerPreview
{
    internal static byte[] Mark(Shot shot,Point start,Point? end=null)
    {
        if(!shot.Area.Contains(start)||end is {} last&&!shot.Area.Contains(last))
            throw new InvalidOperationException("El punto queda fuera de la ventana.");
        var zone=Rectangle.Union(new(start,new Size(1,1)),new(end??start,new Size(1,1)));
        zone.Inflate(235,100);
        var part=shot.Crop(zone);
        using var bytes=new MemoryStream(part.Png);
        using var bitmap=new Bitmap(bytes);
        using var g=Graphics.FromImage(bitmap);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float size=Math.Clamp(part.Width/42f,10,33);
        PointF Locate(Point p)=>new((p.X-part.Area.Left)*(float)part.Width/part.Area.Width,
                                      (p.Y-part.Area.Top)*(float)part.Height/part.Area.Height);
        void Dot(Point p, Color color)
        {
            PointF c=Locate(p);
            var box=new RectangleF(c.X-size,c.Y-size,2*size,2*size);
            using var shadow=new Pen(Color.FromArgb(216,12,21,29),size*.56f);
            using var ring=new Pen(color,size*.27f);
            using var paint=new SolidBrush(color);
            g.DrawEllipse(shadow,box);
            g.DrawEllipse(ring,box);
            g.FillEllipse(Brushes.Black,c.X-size*.31f,c.Y-size*.31f,size*.62f,size*.62f);
            g.FillEllipse(paint,c.X-size*.2f,c.Y-size*.2f,size*.4f,size*.4f);
        }
        if(end is {} to)
        {
            using var path=new Pen(Color.FromArgb(242,175,93),size*.25f){DashStyle=DashStyle.Dash};
            g.DrawLine(path,Locate(start),Locate(to));
            Dot(to,Color.FromArgb(255,188,102));
        }
        Dot(start,Color.FromArgb(62,255,215));
        using var output=new MemoryStream();
        bitmap.Save(output,ImageFormat.Png);
        return output.ToArray();
    }

    internal static bool SamePoint(Shot before,Shot after,Point point)
    {
        if(before.Area!=after.Area || before.Width!=after.Width || before.Height!=after.Height || !after.Area.Contains(point))return false;
        var sample=new Rectangle(point.X-35,point.Y-28,71,57);
        using var first=new MemoryStream(before.Crop(sample).Png);
        using var second=new MemoryStream(after.Crop(sample).Png);
        using var a=new Bitmap(first);
        using var b=new Bitmap(second);
        if(a.Size!=b.Size)return false;
        int changed=0,count=0;
        for(int y=0;y<a.Height;y+=2)
            for(int x=0;x<a.Width;x+=2)
            {
                var p=a.GetPixel(x,y);
                var q=b.GetPixel(x,y);
                if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>55)changed++;
                count++;
            }
        return changed<=count*.025;
    }
}
