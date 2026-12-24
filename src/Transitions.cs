// Native port of the motion tokens in Jakub Antalik's transitions.dev
// skills/transitions-dev/_root.css @ b5a62e1. Also compiled by the WinForms installer.
namespace Orbita
{
    internal static class Transitions
    {
        internal const int Stagger=40, Press=80, HoverIn=120, HoverOut=200, Quick=150, Fast=250,
            Resize=300, Toast=350, Progress=400, Reveal=500;
        internal const double ModalScale=.96, DropScale=.97, PressScale=.97, IconScale=.95;
        internal static void Sound(string cue)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using(var audio=typeof(Transitions).Assembly.GetManifestResourceStream("Orbita."+cue+".wav"))
                    {
                        if(audio==null)return;
                        using(var player=new System.Media.SoundPlayer(audio))player.PlaySync();
                    }
                }
                catch(System.Exception) { /* Audio output is optional. */ }
            });
        }
        private static double Cubic(double t,double a,double b)
        {
            double u=1-t;
            return 3*u*u*t*a+3*u*t*t*b+t*t*t;
        }
        // CSS timing functions map elapsed time through x before sampling y.
        public static double Curve(double time,double x1,double y1,double x2,double y2)
        {
            if(time<=0)return 0;
            if(time>=1)return 1;
            double lo=0,hi=1;
            for(int i=0;i<16;i++)
            {
                double t=(lo+hi)*.5;
                if(Cubic(t,x1,x2)<time)lo=t;else hi=t;
            }
            return Cubic((lo+hi)*.5,y1,y2);
        }
        public static double Smooth(double t){return Curve(t,.22,1,.36,1);}
        public static double Bounce(double t){return Curve(t,.34,1.35,.64,1);}
    }
}
