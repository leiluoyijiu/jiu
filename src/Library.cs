using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Xml.Linq;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace JuYin
{
    enum Order { Sequential, ListLoop, SingleLoop, Shuffle }
    class Track : INotifyPropertyChanged
    {
        public string Path { get; private set; }
        readonly int paletteIndex;
        public string Title { get; private set; }
        public string Artist { get; private set; }
        public double Seconds { get; private set; }
        public string Length { get { return Seconds>0 ? Time(Seconds) : "--:--"; } }
        public string Hint { get { return Path; } }
        public string Subtitle { get { return Failed ? "无法播放，请检查文件或格式" : Artist; } }
        public ImageSource Image { get; private set; }
        public ImageSource Thumbnail { get; private set; }
        public bool Favorite { get; private set; }
        public bool Active { get; private set; }
        public bool Failed { get; private set; }
        public int Index { get; set; }
        public string Number { get { return (Index+1).ToString("00"); } }
        bool inspected;
        public static string Time(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "--:--";
            var t=TimeSpan.FromSeconds(Math.Max(0,Math.Floor(seconds)));
            return t.TotalHours>=1 ? ((int)t.TotalHours)+t.ToString(@"\:mm\:ss") : t.ToString(@"mm\:ss");
        }
        public Track(string path, bool favorite, int index)
        {
            Path=path; Favorite=favorite; Index=index;
            paletteIndex=Art.PaletteIndex(path);
            Title=System.IO.Path.GetFileNameWithoutExtension(path);
            if (String.IsNullOrWhiteSpace(Title)) Title=System.IO.Path.GetFileName(path);
            Artist="本地音乐";
            int split=Title.IndexOf(" - ",StringComparison.Ordinal);
            if (split>0 && split+3<Title.Length)
            {
                Artist=Title.Substring(0,split).Trim();
                Title=Title.Substring(split+3).Trim();
            }
            Image=Art.RecordCovers[paletteIndex];
            Thumbnail=Art.NoteIcons[paletteIndex];
        }
        public void SetFavorite(bool value) { Favorite=value; Notify("Favorite"); }
        public void SetActive(bool value) { Active=value; Notify("Active"); }
        public void SetError(bool value) { Failed=value; Notify("Failed","Subtitle"); }
        public void SetDuration(double duration)
        {
            if (duration<=0) return;
            Seconds=duration; Notify("Length","Seconds");
        }
        public void UpdateIndex(int index) { Index=index; Notify("Number"); }
        public async Task ReadTags()
        {
            if (inspected) return;
            inspected=true;
            try
            {
                var data=await Task.Run(async delegate {
                    var file=await StorageFile.GetFileFromPathAsync(Path);
                    return await file.Properties.GetMusicPropertiesAsync();
                });
                if (!string.IsNullOrWhiteSpace(data.Title)) Title=data.Title.Trim();
                if (!string.IsNullOrWhiteSpace(data.Artist)) Artist=data.Artist.Trim();
                if (Seconds<=0) SetDuration(data.Duration.TotalSeconds);
                Notify("Title","Artist","Subtitle");
            }
            catch(Exception) { /* A tag reader failure need not indicate a playback error. */ }
        }
        bool readingThumb, readingFull, checkedThumb, missingFullCover;
        public async Task ReadCover(bool large)
        {
            if (large ? readingFull || missingFullCover || Image!=Art.RecordCovers[paletteIndex] : readingThumb || checkedThumb) return;
            if (large) readingFull=true;
            else readingThumb=true;
            try
            {
                var picture=await Task.Run(async delegate {
                    var file=await StorageFile.GetFileFromPathAsync(Path);
                    using (var thumb=await file.GetThumbnailAsync(ThumbnailMode.MusicView,large ? 680u : 96u,ThumbnailOptions.None))
                    {
                        if (thumb==null || thumb.Type!=ThumbnailType.Image || thumb.Size==0 || thumb.Size>12000000) return null;
                        using(var reader=new DataReader(thumb))
                        {
                            var size=await reader.LoadAsync((uint)thumb.Size);
                            var bytes=new byte[size]; reader.ReadBytes(bytes);
                            return Art.Decode(bytes,large ? 680 : 96);
                        }
                    }
                });
                if (large)
                {
                    if (picture==null) missingFullCover=true;
                    else if (Active) { Image=picture; Notify("Image"); }
                }
                else if (picture!=null)
                {
                    Thumbnail=picture;
                    Notify("Thumbnail");
                }
            }
            catch(Exception) { }
            finally { if (large) readingFull=false; else { readingThumb=false; checkedThumb=true; } }
        }
        public void UnloadCover() { Image=Art.RecordCovers[paletteIndex]; }
        public event PropertyChangedEventHandler PropertyChanged;
        void Notify(params string[] names)
        {
            if (PropertyChanged!=null) foreach(string n in names) PropertyChanged(this,new PropertyChangedEventArgs(n));
        }
    }

    class SongList : ObservableCollection<Track>
    {
        public void AddMany(IEnumerable<Track> tracks, bool replace)
        {
            if(replace) Items.Clear();
            foreach(var track in tracks) Items.Add(track);
            OnPropertyChanged(new PropertyChangedEventArgs("Count"));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
        }
    }

    class Playlist
    {
        public readonly SongList Songs=new SongList();
        public Track Current { get; private set; }
        public Order Mode { get; private set; }
        public bool Finished { get; private set; }
        public bool FavoritesOnly;
        readonly Random rng=new Random();
        readonly List<Track> bag=new List<Track>();
        readonly Stack<Track> previous=new Stack<Track>(), upcoming=new Stack<Track>();
        public void InvalidateOrder()
        {
            Finished=false; bag.Clear(); previous.Clear(); upcoming.Clear();
        }
        public void ChangeMode(Order mode)
        {
            Mode=mode;
            InvalidateOrder();
        }
        public void Choose(Track song,bool navigated)
        {
            if(!navigated) InvalidateOrder();
            Finished=false;
            if(Current==song) return;
            if(Current!=null) { Current.SetActive(false); Current.UnloadCover(); }
            Current=song;
            if(song!=null) song.SetActive(true);
        }
        public Track Next(bool backwards,bool automatic)
        {
            var list=Songs.Where(x=>!FavoritesOnly || x.Favorite).ToList();
            if(list.Count==0) return null;
            int i=list.IndexOf(Current);
            if (i<0 || (Finished && !backwards)) return list[0];
            if (Mode==Order.SingleLoop && automatic) return Current;
            if (Mode==Order.Shuffle && list.Count>1)
            {
                if (backwards && previous.Count>0)
                {
                    upcoming.Push(Current); return previous.Pop();
                }
                if (!backwards && upcoming.Count>0)
                {
                    previous.Push(Current); return upcoming.Pop();
                }
                if (bag.Count==0) bag.AddRange(list.Where(t=>t!=Current));
                int j=rng.Next(bag.Count);
                Track target=bag[j]; bag.RemoveAt(j);
                if (previous.Count>=Math.Max(200,list.Count*2)) previous.Clear();
                previous.Push(Current);
                return target;
            }
            if(automatic && Mode==Order.Sequential && i==list.Count-1)
            {
                Finished=true; return null;
            }
            return list[(i+list.Count+(backwards ? -1 : 1))%list.Count];
        }
        public void Reindex()
        {
            InvalidateOrder();
            for(int i=0;i<Songs.Count;i++) Songs[i].UpdateIndex(i);
        }
    }

    static class Files
    {
        public const string Types="*.mp3;*.flac;*.wav;*.m4a;*.aac;*.wma;*.ogg;*.opus;*.aif;*.aiff;*.alac;*.mka;*.mp2;*.weba;*.oga;*.ac3;*.amr";
        static readonly HashSet<string> formats=new HashSet<string>(Types.Split(';').Select(s=>s.Substring(1)),StringComparer.OrdinalIgnoreCase);
        public static List<string> Scan(string[] items)
        {
            var paths=new List<string>();
            var folders=new Queue<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string item in items)
            {
                if(Directory.Exists(item)) folders.Enqueue(item);
                else if(formats.Contains(Path.GetExtension(item)) && File.Exists(item)) paths.Add(Path.GetFullPath(item));
            }
            while(folders.Count>0)
            {
                string dir=folders.Dequeue();
                if(!seen.Add(dir)) continue;
                try
                {
                    foreach(string file in Directory.GetFiles(dir).OrderBy(s=>s,StringComparer.CurrentCultureIgnoreCase))
                        if(formats.Contains(Path.GetExtension(file))) paths.Add(file);
                    foreach(string child in Directory.GetDirectories(dir).OrderBy(s=>s,StringComparer.CurrentCultureIgnoreCase))
                    {
                        try { if ((File.GetAttributes(child)&System.IO.FileAttributes.ReparsePoint)==0) folders.Enqueue(child); }
                        catch(Exception) { }
                    }
                }
                catch(Exception) { }
            }
            return paths;
        }
        public static bool Load(string path, Playlist list, out double volume, out bool mute, out double position)
        {
            volume=0.65; mute=false; position=0;
            try
            {
                XElement root=XElement.Load(path);
                volume=Math.Max(0,Math.Min(1,(double?)root.Attribute("volume")??0.65));
                if (double.IsNaN(volume)) volume=.65;
                mute=(bool?)root.Attribute("mute")??false;
                int mode=(int?)root.Attribute("mode")??0;
                if(mode>=0 && mode<=3) list.ChangeMode((Order)mode);
                var savedSongs=root.Elements("song").ToArray();
                int selected=(int?)root.Attribute("current")??0;
                Track current=null;
                for(int i=0;i<savedSongs.Length;i++)
                {
                    var el=savedSongs[i];
                    string file=(string)el.Attribute("path")??"";
                    // Older versions stored bundled songs as sample indexes without file paths.
                    if (!Path.IsPathRooted(file)) continue;
                    var song=new Track(file,(bool?)el.Attribute("favorite")??false,list.Songs.Count);
                    list.Songs.Add(song);
                    if(i==selected) current=song;
                }
                list.Choose(current ?? list.Songs.FirstOrDefault(),false);
                position=current==null ? 0 : (double?)root.Attribute("position")??0;
                if (!(position>0 && position<TimeSpan.MaxValue.TotalSeconds)) position=0;
                return true;
            }
            catch(Exception) { return false; }
        }
        public static bool Save(string path,Playlist list,double volume,bool mute,double position)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var root=new XElement("player",
                    new XAttribute("volume",volume),new XAttribute("mute",mute),
                    new XAttribute("mode",(int)list.Mode),new XAttribute("current",list.Songs.IndexOf(list.Current)),
                    new XAttribute("position",position),
                    list.Songs.Select(song=>new XElement("song",
                        new XAttribute("path",song.Path),
                        new XAttribute("favorite",song.Favorite))));
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                root.Save(temp);
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
                return true;
            }
            catch(Exception) { return false; }
        }
    }
}



