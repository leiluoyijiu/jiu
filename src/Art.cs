using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JuYin
{
    static class Art
    {
        public static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
        // Palette shared by the small note and the larger record artwork.
        static readonly Color[] Tints={
            Color.FromRgb(255,221,197), Color.FromRgb(220,235,212),
            Color.FromRgb(218,231,249), Color.FromRgb(234,223,246),
            Color.FromRgb(248,220,225), Color.FromRgb(211,236,231)
        };
        static readonly Color[] Accents={
            Color.FromRgb(180,77,46), Color.FromRgb(64,104,68),
            Color.FromRgb(47,88,149), Color.FromRgb(104,73,148),
            Color.FromRgb(149,64,94), Color.FromRgb(40,105,97)
        };
        public static readonly ImageSource[] RecordCovers=new ImageSource[Tints.Length];
        public static readonly ImageSource[] NoteIcons=new ImageSource[Tints.Length];

        public static int PaletteIndex(string path)
        {
            // Use the file name so sorting the queue or restarting cannot change its color.
            uint hash=2166136261;
            foreach(char letter in Path.GetFileName(path).ToUpperInvariant())
                hash=unchecked((hash^letter)*16777619);
            return (int)(hash % (uint)Tints.Length);
        }
        public static BitmapImage Decode(byte[] data,int width)
        {
            using(var stream=new MemoryStream(data))
            {
                var bmp=new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.StreamSource=stream;
                bmp.DecodePixelWidth=width;
                bmp.EndInit(); bmp.Freeze();
                return bmp;
            }
        }
        public static void Init()
        {
            var note=Geometry.Parse("M 45,66 C 37,66 29,71 29,79 C 29,86 36,90 44,89 C 53,88 59,83 59,75 L 59,44 C 70,46 78,53 78,62 C 78,67 76,72 73,76 C 88,68 88,55 81,46 C 74,37 63,34 59,25 L 51,25 L 51,67 C 49,66 47,66 45,66 Z");
            for(int i=0;i<Tints.Length;i++)
            {
                var square=new RectangleGeometry(new Rect(0,0,112,112));
                var thumb=new DrawingGroup();
                using(var draw=thumb.Open())
                {
                    draw.DrawGeometry(new SolidColorBrush(Tints[i]),null,square);
                    draw.DrawGeometry(new SolidColorBrush(Accents[i]),null,note);
                }
                var icon=new DrawingImage(thumb);
                icon.Freeze(); NoteIcons[i]=icon;

                var cover=new DrawingGroup();
                using(var draw=cover.Open())
                {
                    var white=Color.FromArgb(140,255,255,255);
                    var background=new LinearGradientBrush(Tints[i],Blend(Tints[i],Colors.White,.42),135);
                    draw.DrawGeometry(background,null,square);
                    var center=new Point(56,56);
                    var sheen=new LinearGradientBrush(Blend(Accents[i],Colors.Black,.30),Accents[i],46);
                    draw.DrawEllipse(new SolidColorBrush(Color.FromArgb(37,30,22,18)),null,new Point(56,59),37,37);
                    draw.DrawEllipse(sheen,new Pen(new SolidColorBrush(Blend(Accents[i],Colors.Black,.42)),.6),center,37,37);
                    var groove=new Pen(new SolidColorBrush(Color.FromArgb(42,255,255,255)),.48);
                    for(double radius=33;radius>=18;radius-=2.1)
                        draw.DrawEllipse(null,groove,center,radius,radius);
                    draw.DrawEllipse(new SolidColorBrush(Tints[i]),new Pen(new SolidColorBrush(white),.52),center,14,14);
                    draw.DrawEllipse(null,new Pen(new SolidColorBrush(Accents[i]),.42),center,11.2,11.2);
                    draw.DrawEllipse(new SolidColorBrush(Accents[i]),null,center,1.9,1.9);
                }
                var record=new DrawingImage(cover);
                record.Freeze(); RecordCovers[i]=record;
            }
        }
        static Color Blend(Color from,Color to,double amount)
        {
            return Color.FromRgb(
                (byte)(from.R+(to.R-from.R)*amount),
                (byte)(from.G+(to.G-from.G)*amount),
                (byte)(from.B+(to.B-from.B)*amount));
        }
        // Radial groove texture and a pair of angled light reflections on the LP.
        public static ImageSource Vinyl()
        {
            const int n=768;
            byte[] pixels=new byte[n*n*4];
            var noise=new Random(2026);
            for(int y=0;y<n;y++) for(int x=0;x<n;x++)
            {
                double dx=x-(n-1)*.5,dy=y-(n-1)*.5;
                double r=Math.Sqrt(dx*dx+dy*dy), t=Math.Atan2(dy,dx);
                double reflection=Math.Pow(Math.Abs(Math.Cos(t+.69)),14)+.46*Math.Pow(Math.Abs(Math.Cos(t-1.15)),26);
                double groove=5*Math.Cos(r*1.61)+3*Math.Cos(.37*r)+2*Math.Cos(.16*r);
                if(r<164 || r>373 || (r+12)%54<5) groove=-5;
                int v=(int)(26+reflection*47+groove+noise.NextDouble()*4);
                if(r>379) v=18;
                if(r>=376 && r<=378) v=78;
                int k=(y*n+x)*4;
                pixels[k]=(byte)(v+3); pixels[k+1]=(byte)v; pixels[k+2]=(byte)(v-1);
                pixels[k+3]=(byte)(Math.Max(0,Math.Min(1,384-r))*255);
            }
            var bitmap=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
