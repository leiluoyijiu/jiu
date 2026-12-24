using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;

namespace JuYin
{
    static class Checks
    {
        static Application app;
        static Player p;
        static readonly string temp=Path.GetFullPath("checks\\test-run");
        static readonly string path=Path.Combine(temp,"settings.xml");
        [STAThread] static int Main()
        {
            Console.OutputEncoding=Encoding.UTF8;
            app=new Application();
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            app.Dispatcher.BeginInvoke(new Action(Go));
            return app.Run();
        }
        static async void Go()
        {
            try
            {
                Directory.CreateDirectory(temp);
                if(File.Exists(path)) File.Delete(path);
                Art.Init();
                await CheckArtwork();
                await CheckStartupWithSavedTrack();
                p=new Player(path);

                Snapshot(p,1010,676,"preview");
                Snapshot(p,802,532,"small");
                Click("Mute");
                Verify(p.Queue.Current==null && p.Queue.Songs.Count==0,"empty on first run");
                string systemAudio=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Media","Alarm01.wav");
                var fixtures=Enumerable.Range(0,4).Select(i=>Path.Combine(temp,"mode-"+i+".wav")).ToArray();
                // Load a legacy library with a bundled entry ahead of an imported song.
                File.Copy(systemAudio,fixtures[0],true);
                var legacy=new System.Xml.Linq.XElement("player",new System.Xml.Linq.XAttribute("current",1),
                    new System.Xml.Linq.XAttribute("position",2),
                    new System.Xml.Linq.XElement("song",new System.Xml.Linq.XAttribute("sample",0)),
                    new System.Xml.Linq.XElement("song",new System.Xml.Linq.XAttribute("path",fixtures[0]),
                        new System.Xml.Linq.XAttribute("favorite",true)));
                legacy.Save(path);
                var migrated=new Playlist();
                double volume,position;
                bool mute;
                Verify(Files.Load(path,migrated,out volume,out mute,out position) &&
                    migrated.Songs.Count==1 && migrated.Current.Path==fixtures[0] &&
                    migrated.Current.Favorite && position==2,"skip legacy samples and keep imported state");
                foreach(var fixture in fixtures) File.Copy(systemAudio,fixture,true);
                await p.Import(fixtures);
                Click("PlayBtn");
                await Playing();
                Console.WriteLine("Imported file playing "+p.Audio.Position+" / "+p.Audio.Duration);
                Click("PlayBtn");
                await Task.Delay(250);
                var pos=p.Audio.Position;
                await Task.Delay(250);
                Verify(Math.Abs(p.Audio.Position-pos)<.09,"pause");
                Click("PlayBtn");
                await Playing();
                for(int i=1;i<=3;i++) {
                    Click("NextBtn");await Playing();
                    Verify(p.Queue.Current.Index==i,"track "+(i+1));
                }
                await End();
                await Wait(()=>p.Audio==null && p.Queue.Finished,"sequential stop");
                Click("PlayBtn"); await Playing();
                Verify(p.Queue.Current.Index==0,"restart after end");
                p.ChangeOrder(Order.SingleLoop); var a=p.Audio;
                await End();
                await Wait(()=>p.Audio==a && a.Position<2 && a.Playing,"single loop");
                await Task.Delay(600);
                Verify(a.Position>.28 && a.Position<3,"single loop advanced "+a.Position);
                p.ChangeOrder(Order.ListLoop);
                Click("Prev"); await Playing();
                Verify(p.Queue.Current.Index==3,"previous wrap");
                await End();
                await Wait(()=>p.Queue.Current.Index==0,"list loop");
                await Playing();
                p.ChangeOrder(Order.Shuffle);
                var history=new System.Collections.Generic.List<int>{0};
                for(int i=1;i<4;i++) {
                    if(i==1){await End(); await Wait(()=>p.Queue.Current.Index!=0,"shuffle ended");}
                    else Click("NextBtn");
                    await Playing(); history.Add(p.Queue.Current.Index);
                }
                Verify(history.Distinct().Count()==4,"shuffle permutation");
                Click("Prev"); await Playing();
                Verify(history[2]==p.Queue.Current.Index,"shuffle previous");
                Click("NextBtn");await Playing();
                Verify(history[3]==p.Queue.Current.Index,"shuffle forward");
                p.ChangeOrder(Order.Sequential);
                foreach(var fixture in p.Queue.Songs.ToArray()) p.Remove(fixture);
                string wav=Path.Combine(temp,"测试歌手 - 海风 #1.wav");
                string mp3=Path.Combine(temp,"演奏者 - 橘子.mp3");
                File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Media","Alarm01.wav"),wav,true);
                File.Copy("checks\\sample.mp3",mp3,true);
                await p.Import(new[]{wav,mp3,wav,path});
                Verify(p.Queue.Songs.Count==2 && p.Audio==null,"import / dedup");
                await p.Import(new[]{wav,mp3});
                Verify(p.Queue.Songs.Count==2,"folder & duplicate path");
                Click("PlayBtn");await Playing();
                Verify(p.Audio.Duration>5 && p.Audio.Duration<6,"WAV playback");
                await End();
                await Wait(()=>p.Queue.Current.Index==1,"auto next");
                await Playing();
                Verify(p.Audio.Duration>5,"MP3 playback");
                Click("Like"); Click("Fav");
                Verify(p.Find<ListBox>("Songs").Items.Count==1,"favorites");
                Click("All");p.Find<TextBox>("Search").Text="海风";
                Verify(p.Find<ListBox>("Songs").Items.Count==1,"search");
                Click("ResetSearch");
                p.SeekTo(2);await Task.Delay(500);
                Verify(p.Audio.Position>1.9 && p.Audio.Position<3.5,"seek");
                p.ChangeOrder(Order.SingleLoop);
                Snapshot(p,1010,676,"imported");
                p.Close();p=new Player(path);
                Verify(p.Queue.Current.Favorite && p.Queue.Current.Path==mp3 && p.Queue.Mode==Order.SingleLoop,"restore state");
                Click("PlayBtn");await Playing();await Task.Delay(300);
                Verify(p.Audio.Position>=1.9,"restore position");
                p.Remove(p.Queue.Current);
                await Playing();
                Verify(File.Exists(mp3) && p.Queue.Current.Path==wav,"remove without deleting");
                p.Remove(p.Queue.Current);
                Verify(p.Audio==null && p.Queue.Songs.Count==0,"empty queue");
                Snapshot(p,1010,676,"empty");
                p.Close();p=new Player(path);
                Verify(p.Queue.Songs.Count==0,"persist empty");
                p.ChangeOrder(Order.Sequential);
                var bad=Path.Combine(temp,"bad.mp3");
                File.WriteAllText(bad,"not playable");
                await p.Import(new[]{bad,wav});
                Click("PlayBtn");
                await Wait(()=>p.Queue.Current.Path==wav,"skip corrupt");
                await Playing();
                for(int j=0;j<8;j++) Click("NextBtn");
                await Playing();
                p.Close();
                p=new Player(path);
                if(File.Exists("checks\\sample.m4a") && File.Exists("checks\\sample.flac"))
                {
                    string folder=Path.Combine(temp,"formats");
                    Directory.CreateDirectory(folder);
                    File.Copy("checks\\sample.flac",Path.Combine(folder,"A.FLAC"),true);
                    File.Copy("checks\\sample.m4a",Path.Combine(folder,"B.m4a"),true);
                    p.Queue.Choose(null,false); p.Queue.Songs.Clear();
                    await p.Import(new[]{folder});
                    Verify(p.Queue.Songs.Count==2,"folder import");
                    Click("PlayBtn"); await Playing();
                    Verify(p.Queue.Current.Path.EndsWith(".FLAC") && p.Audio.Duration>4,"FLAC playback");
                    Click("NextBtn"); await Playing();
                    Verify(p.Queue.Current.Path.EndsWith(".m4a") && p.Audio.Duration>4,"M4A playback");
                }
                p.Close();
                Console.WriteLine("ALL OK");
                app.Shutdown(0);
            }
            catch(Exception e)
            {
                Console.WriteLine(e.ToString());
                if(p!=null)Console.WriteLine("Audio: "+(p.Audio==null ? "-" : p.Audio.Position+" "+p.Audio.Playing)+" / "+p.Find<TextBlock>("Notice").Text);
                app.Shutdown(1);
            }
        }
        static async Task CheckStartupWithSavedTrack()
        {
            string savedPath=Path.Combine(temp,"startup.xml");
            string audioPath=Path.GetFullPath("checks\\sample.wav");
            var savedQueue=new Playlist();
            var track=new Track(audioPath,true,0);
            savedQueue.Songs.Add(track);
            savedQueue.Choose(track,false);
            Verify(Files.Save(savedPath,savedQueue,.65,true,1),"save a library for startup");

            // Simulate construction before Application.Run installs a WPF synchronization context.
            var previous=System.Threading.SynchronizationContext.Current;
            Player startup;
            try
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(null);
                startup=new Player(savedPath);
            }
            finally
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(previous);
            }

            try
            {
                Verify(startup.Queue.Current.Favorite &&
                    startup.Find<TextBlock>("NowTitle").Text==track.Title,"render saved track during startup");
                Verify(startup.Queue.Current.Seconds==0,"defer startup metadata until the window loads");
                // Exercise the startup handler on the dispatcher without popping up a test window.
                startup.Window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                await Wait(()=>startup.Queue.Current.Seconds>0 &&
                    startup.Find<TextBlock>("Duration").Text!="00:00","update startup metadata on the UI thread");
                startup.Window.Close();
                var reloaded=new Playlist();
                double volume,position;
                bool mute;
                Verify(Files.Load(savedPath,reloaded,out volume,out mute,out position) &&
                    reloaded.Current.Path==audioPath && reloaded.Current.Favorite,"close the player and keep its library");
            }
            finally { startup.Close(); }
        }
        static async Task CheckArtwork()
        {
            string untagged=Path.GetFullPath("checks\\sample.mp3");
            var withoutCover=new Track(untagged,false,0);
            var originalIcon=withoutCover.Thumbnail;
            var originalCover=withoutCover.Image;
            withoutCover.UpdateIndex(5);
            await withoutCover.ReadCover(false);
            withoutCover.SetActive(true);
            await withoutCover.ReadCover(true);
            Verify(withoutCover.Thumbnail==originalIcon && withoutCover.Image==originalCover &&
                new Track(untagged,false,8).Thumbnail==originalIcon,"stable default artwork without a tag");

            byte[] artwork;
            using(var buffer=new MemoryStream())
            {
                var bitmap=new RenderTargetBitmap(240,240,96,96,PixelFormats.Pbgra32);
                var visual=new DrawingVisual();
                using(var drawing=visual.RenderOpen())
                    drawing.DrawRectangle(Brushes.SteelBlue,null,new Rect(0,0,240,240));
                bitmap.Render(visual);
                var jpeg=new JpegBitmapEncoder();
                jpeg.Frames.Add(BitmapFrame.Create(bitmap));
                jpeg.Save(buffer);
                artwork=buffer.ToArray();
            }
            var payload=Encoding.ASCII.GetBytes("\0image/jpeg\0\u0003\0").Concat(artwork).ToArray();
            int tagSize=10+payload.Length;
            var header=new byte[]{73,68,51,3,0,0,(byte)(tagSize>>21),(byte)(tagSize>>14 & 127),
                (byte)(tagSize>>7 & 127),(byte)(tagSize & 127)};
            int size=payload.Length;
            var frame=new byte[]{65,80,73,67,(byte)(size>>24),(byte)(size>>16),(byte)(size>>8),(byte)size,0,0};
            string tagged=Path.Combine(temp,"cover-"+Guid.NewGuid().ToString("N")+".mp3");
            try
            {
                File.WriteAllBytes(tagged,header.Concat(frame).Concat(payload).Concat(File.ReadAllBytes(untagged)).ToArray());
                var withCover=new Track(tagged,false,0);
                withCover.SetActive(true);
                await withCover.ReadCover(false);
                await withCover.ReadCover(true);
                Verify(withCover.Thumbnail is BitmapSource && withCover.Image is BitmapSource,"embedded MP3 art in list and deck");
            }
            finally { File.Delete(tagged); }
        }
        static void Click(string name) {
            var b=p.Find<Button>(name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        }
        static async Task End()
        {
            var audio=p.Audio;
            p.SeekTo(audio.Duration-.65);
            await Wait(()=>audio.Position>audio.Duration-1.3 && audio.Position>0,"seek near end");
        }
        static async Task Playing() { await Wait(()=>p.Audio!=null && p.Audio.Playing && p.Audio.Ready && p.Audio.Position>.09,"playback"); }
        static async Task Wait(Func<bool> test,string name)
        {
            for(int i=0;i<120 && !test();i++) await Task.Delay(60);
            Verify(test(),name);
        }
        static void Verify(bool ok,string name)
        {
            if(!ok) throw new Exception("Failed: "+name);
            Console.WriteLine("OK "+name);
        }
        static void Snapshot(Player player,int w,int h,string name)
        {
            var root=(Grid)player.Window.Content;
            root.Measure(new Size(w,h)); root.Arrange(new Rect(0,0,w,h)); root.UpdateLayout();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var output=File.Create("checks\\"+name+".png"))png.Save(output);
        }
    }
}

