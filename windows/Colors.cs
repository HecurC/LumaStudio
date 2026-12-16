using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luma
{
    internal static class Colors
    {
        public static Color Hsv(double hue, double sat, double value)
        {
            double h = ((hue % 360) + 360) % 360 / 60.0;
            double v = value * 255, p = v * (1-sat);
            double q = v * (1-sat*(h-Math.Floor(h))), t = v+p-q;
            switch ((int)h)
            {
                case 0: return Rgb(v,t,p);
                case 1: return Rgb(q,v,p);
                case 2: return Rgb(p,v,t);
                case 3: return Rgb(p,q,v);
                case 4: return Rgb(t,p,v);
                default: return Rgb(v,p,q);
            }
        }
        static Color Rgb(double r, double g, double b)
        {
            return Color.FromRgb((byte)Math.Round(r),(byte)Math.Round(g),(byte)Math.Round(b));
        }
        public static void Position(Color c, out double hue, out double sat)
        {
            double max = Math.Max(c.R,Math.Max(c.G,c.B));
            double diff = max - Math.Min(c.R,Math.Min(c.G,c.B));
            sat = max == 0 ? 0 : diff/max;
            if (diff == 0) hue = 0;
            else if (max == c.R) hue = 60 * (c.G-c.B)/diff;
            else if (max == c.G) hue = 60 * (2+(c.B-c.R)/diff);
            else hue = 60 * (4+(c.R-c.G)/diff);
        }
        public static BitmapSource Wheel(int n)
        {
            byte[] data = new byte[n*n*4];
            for (int y=0; y<n; y++) for (int x=0; x<n; x++)
            {
                double dx = x+0.5-n/2.0, dy = y+0.5-n/2.0;
                double radius = Math.Sqrt(dx*dx+dy*dy);
                if (radius > n/2.0) continue;
                Color c = Hsv(Math.Atan2(dy,dx)*180/Math.PI-60, radius*2/n, 1);
                int k=(y*n+x)*4;
                data[k]=c.B; data[k+1]=c.G; data[k+2]=c.R;
                data[k+3]=(byte)(255*Math.Min(1,n/2.0-radius));
            }
            return BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,data,n*4);
        }
        public static Color Effect(int mode, Color basis, double position)
        {
            double factor = (1-Math.Cos(position*2*Math.PI))/2;
            if (mode==1) return Hsv(360*position,1,1);
            if (mode==2) return Hsv(189+108*factor,0.94,1);
            if (mode==3)
            {
                double intensity = 0.14+0.86*factor;
                return Rgb(basis.R*intensity,basis.G*intensity,basis.B*intensity);
            }
            return basis;
        }
    }
}

