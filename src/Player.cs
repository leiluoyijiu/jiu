using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using System.Reflection;

[assembly:AssemblyTitle("橘音音乐播放器")]
[assembly:AssemblyDescription("橘音 · 本地音乐播放器")]
[assembly:AssemblyProduct("橘音")]
[assembly:AssemblyVersion("1.0.0.0")]

namespace JuYin
{
    class Player
    {
        [STAThread] static void Main(string[] args)
        {
            try
            {
                var app=new Application();
                Art.Init();
                var player=new Player(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JuYinPlayer","library.xml"));
                if(args.Length>0) player.Window.Loaded+=async delegate { await player.Import(args); };
                app.Run(player.Window);
            }
            catch(Exception e)
            {
                MessageBox.Show("橘音无法继续运行。\n"+e.GetBaseException().Message,"橘音",MessageBoxButton.OK,MessageBoxImage.Error);
            }
        }
        internal readonly Window Window;
        internal readonly Playlist Queue=new Playlist();
        internal Audio Audio;
        readonly string store;
        readonly Slider seek,volume;
        readonly ListBox songs;
        readonly TextBox search;
        readonly System.ComponentModel.ICollectionView view;
        readonly DispatcherTimer clock=new DispatcherTimer(),toast=new DispatcherTimer(),save=new DispatcherTimer();
        readonly string[] modes={"顺序播放","列表循环","单曲循环","随机播放"};
        bool muted, updating, dragging, scanning, closing, reading;
        double resume;
        readonly Queue<Track> tags=new Queue<Track>();
        readonly HashSet<Track> failures=new HashSet<Track>();
        string query="";
        public Player(string path)
        {
            store=path;
            using(var stream=Art.Resource("Main.xaml")) Window=(Window)XamlReader.Load(stream);
            using(var stream=Art.Resource("JuYin.ico")) Window.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width-32);
            Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height-32);
            Window.MinWidth=Math.Min(Window.MinWidth,Window.Width);
            Window.MinHeight=Math.Min(Window.MinHeight,Window.Height);
            Find<Image>("Disc").Source=Art.Vinyl();
            seek=Find<Slider>("Seek");
            volume=Find<Slider>("VolumeSlider");
            search=Find<TextBox>("Search");
            songs=Find<ListBox>("Songs");
            double level;
            Files.Load(store,Queue,out level,out muted,out resume);
            volume.Value=level;
            view=CollectionViewSource.GetDefaultView(Queue.Songs);
            view.Filter=item=>{
                var song=(Track)item;
                return (!Queue.FavoritesOnly || song.Favorite) && (query.Length==0 ||
                    song.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    song.Artist.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    Path.GetFileName(song.Path).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0);
            };
            songs.ItemsSource=view;
            Wire();
            UpdateOrder();
            UpdateVolume();
            RefreshList();
            ShowSong();
            clock.Interval=TimeSpan.FromMilliseconds(170);
            clock.Tick+=delegate { if(Audio!=null && Audio.Ready && !dragging) ShowPosition(Audio.Position); };
            clock.Start();
            toast.Interval=TimeSpan.FromSeconds(3);
            toast.Tick+=delegate {toast.Stop(); Visible("Toast",false);};
            save.Interval=TimeSpan.FromMilliseconds(600);
            save.Tick+=delegate {save.Stop(); Save();};
            Window.Closed+=delegate { Close(); };
            // Start media inspection only after WPF enters its dispatcher loop.
            // At construction time an await can resume on a worker thread.
            Window.Loaded+=OnLoaded;
        }
        void OnLoaded(object sender,RoutedEventArgs e)
        {
            Window.Loaded-=OnLoaded;
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                if(closing) return;
                ScrollToCurrent();
                if(Queue.Current!=null) ShowCover(Queue.Current);
                Metadata(Queue.Songs.OrderByDescending(song=>song==Queue.Current));
                LoadThumbs();
            }));
        }
        internal T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
        void Visible(string name,bool visible) { Find<UIElement>(name).Visibility=visible ? Visibility.Visible : Visibility.Collapsed; }
        void Text(string name,string text) { Find<TextBlock>(name).Text=text; }
        void Icon(string name,string geometry) { Find<System.Windows.Shapes.Path>(name).Data=(Geometry)Window.Resources[geometry]; }
        void Click(string name,Action action) { Find<Button>(name).Click+=delegate {action();}; }
        void Notice(string value)
        {
            if(closing) return;
            Text("Notice",value); Visible("Toast",true); toast.Stop(); toast.Start();
        }
        void Dirty() {if(!closing){save.Stop();save.Start();}}
        void Save()
        {
            if(!Files.Save(store,Queue,volume.Value,muted,Audio!=null && !Queue.Finished ? Audio.Position : resume))
                Notice("暂时无法保存播放列表，请检查本地存储空间。");
        }
        internal void Close()
        {
            if(closing) return;
            closing=true; clock.Stop(); toast.Stop(); save.Stop();
            Save(); Release();
        }
        static T Parent<T>(DependencyObject node) where T:DependencyObject
        {
            for(;node!=null;node=VisualTreeHelper.GetParent(node))
                if(node is T) return (T)node;
            return null;
        }
        void Wire()
        {
            Click("Min",()=>Window.WindowState=WindowState.Minimized);
            Click("Max",Maximize); Click("Exit",()=>Window.Close());
            Window.StateChanged+=delegate {
                bool big=Window.WindowState==WindowState.Maximized;
                Find<Grid>("Frame").Margin=big ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4) : new Thickness(0);
                Find<Button>("Max").ToolTip=big ? "还原" : "最大化";
                Find<System.Windows.Shapes.Path>("MaxIcon").Data=Geometry.Parse(big ? "M0,3 H9 V12 H0 Z M3,3 V0 H12 V9 H9" : "M0,0 H11 V11 H0 Z");
            };
            Window.MouseLeftButtonDown+=(s,e)=>{
                var target=e.OriginalSource as DependencyObject;
                if(Parent<ButtonBase>(target)!=null || Parent<TextBox>(target)!=null ||
                    Parent<ListBox>(target)!=null || Parent<Slider>(target)!=null) return;
                Keyboard.ClearFocus();
                if(e.ClickCount==2) Maximize();
                else if(e.LeftButton==MouseButtonState.Pressed) Window.DragMove();
            };
            Window.PreviewKeyDown+=KeyDown;
            Click("Prev",()=>Move(true,false));
            Click("NextBtn",()=>Move(false,false));
            Click("PlayBtn",Toggle);
            Click("OrderBtn",OrderMenu);
            Click("Like",()=>Favorite(Queue.Current));
            Click("Mute",Mute);
            Click("Import",Pick);
            Click("DropButton",Pick);
            Click("ImportMenu",delegate {
                var menu=Menu();
                Add(menu,"导入音乐文件",Pick);
                Add(menu,"导入文件夹",PickDirectory);
                Popup(menu,"ImportMenu",false);
            });
            Click("ListMenu",Options);
            Click("Locate",delegate { Filter(false); search.Clear(); ScrollToCurrent(); });
            Click("All",()=>Filter(false));
            Click("Fav",()=>Filter(true));
            Click("ResetSearch",()=>search.Clear());
            search.TextChanged+=delegate {
                query=search.Text.Trim();
                Visible("Placeholder",search.Text.Length==0); Visible("ResetSearch",search.Text.Length>0);
                RefreshList();
            };
            songs.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
                var button=e.OriginalSource as Button;
                if(button==null || !(button.DataContext is Track)) return;
                var song=(Track)button.DataContext;
                if((string)button.Tag=="heart") Favorite(song);
                else SongMenu(song,button);
                e.Handled=true;
            }));
            Track lastClick=null; DateTime clickedAt=DateTime.MinValue;
            songs.PreviewMouseLeftButtonUp+=(s,e)=>{
                var target=e.OriginalSource as DependencyObject;
                var row=Parent<ListBoxItem>(target);
                if(row==null || Parent<Button>(target)!=null || !(row.DataContext is Track)) return;
                var song=(Track)row.DataContext;
                if(lastClick==song && (DateTime.UtcNow-clickedAt).TotalMilliseconds<Forms.SystemInformation.DoubleClickTime && Audio!=null && Audio.Playing) {e.Handled=true;return;}
                lastClick=song; clickedAt=DateTime.UtcNow;
                if(song==Queue.Current && !Queue.Finished) Toggle(); else Select(song,true,false);
                e.Handled=true;
            };
            songs.PreviewMouseRightButtonUp+=(s,e)=>{
                var row=Parent<ListBoxItem>(e.OriginalSource as DependencyObject);
                if(row==null) return;
                SongMenu((Track)row.DataContext,null);
                e.Handled=true;
            };
            songs.ItemContainerGenerator.StatusChanged+=delegate {
                if(songs.ItemContainerGenerator.Status==GeneratorStatus.ContainersGenerated) LoadThumbs();
            };
            songs.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>LoadThumbs()));
            Window.PreviewDragOver+=(s,e)=>{
                bool files=e.Data.GetDataPresent(DataFormats.FileDrop);
                Visible("DragHint",files); e.Effects=files ? DragDropEffects.Copy : DragDropEffects.None; e.Handled=true;
            };
            Window.PreviewDragLeave+=delegate { Visible("DragHint",false); };
            Window.PreviewDrop+=async (s,e)=>{
                Visible("DragHint",false); e.Handled=true;
                if(e.Data.GetDataPresent(DataFormats.FileDrop)) await Import((string[])e.Data.GetData(DataFormats.FileDrop));
            };
            volume.ValueChanged+=delegate { muted=false; UpdateVolume(); Dirty(); };
            EnableDrag(volume,false);
            EnableDrag(seek,true);
            seek.ValueChanged+=delegate {
                if(updating) return;
                Text("Elapsed",Track.Time(seek.Value));
                if(!dragging) SeekTo(seek.Value);
            };
        }
        void EnableDrag(Slider slider,bool playback)
        {
            Action<MouseEventArgs> update=e=>{
                double portion=(e.GetPosition(slider).X-6)/Math.Max(1,slider.ActualWidth-12);
                slider.Value=slider.Minimum+Math.Max(0,Math.Min(1,portion))*(slider.Maximum-slider.Minimum);
            };
            slider.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(playback) dragging=true;
                slider.CaptureMouse(); update(e); e.Handled=true;
            };
            slider.PreviewMouseMove+=(s,e)=>{ if(slider.IsMouseCaptured) { update(e); e.Handled=true; } };
            slider.PreviewMouseLeftButtonUp+=(s,e)=>{ if(slider.IsMouseCaptured) {update(e); slider.ReleaseMouseCapture(); e.Handled=true;} };
            slider.LostMouseCapture+=delegate { if(playback && dragging) {dragging=false; SeekTo(slider.Value);} };
        }
        void Maximize() {Window.WindowState=Window.WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;}
        void KeyDown(object s,KeyEventArgs e)
        {
            bool ctrl=(Keyboard.Modifiers & ModifierKeys.Control)!=0;
            if(e.Key==Key.O && ctrl) Pick();
            else if(e.Key==Key.F && ctrl) {search.Focus();search.SelectAll();}
            else if(e.Key==Key.Escape) {search.Clear(); Keyboard.ClearFocus();}
            else if(search.IsKeyboardFocusWithin)
            {
                if(e.Key!=Key.Enter || songs.Items.Count==0) return;
                Select((Track)songs.Items[0],true,false); Keyboard.ClearFocus();
            }
            else if(e.Key==Key.Space || e.Key==Key.MediaPlayPause) { if(!e.IsRepeat) Toggle(); }
            else if(e.Key==Key.MediaNextTrack || (ctrl && e.Key==Key.Right)) Move(false,false);
            else if(e.Key==Key.MediaPreviousTrack || (ctrl && e.Key==Key.Left)) Move(true,false);
            else if(e.Key==Key.Right || e.Key==Key.Left) SeekTo(seek.Value+(e.Key==Key.Right ? 5 : -5));
            else if(e.Key==Key.M) Mute();
            else if(e.Key==Key.Enter && songs.IsKeyboardFocusWithin && songs.SelectedItem is Track && !(Keyboard.FocusedElement is Button))
                Select((Track)songs.SelectedItem,true,false);
            else return;
            e.Handled=true;
        }
        void Mute()
        {
            if(volume.Value==0) {volume.Value=.65; muted=false;}
            else muted=!muted;
            UpdateVolume(); Dirty();
        }
        void UpdateVolume()
        {
            Icon("VolIcon",muted || volume.Value==0 ? "Muted" : "Volume");
            volume.Opacity=muted ? .55 : 1;
            volume.ToolTip="音量  "+Math.Round(volume.Value*100)+"%";
            if(Audio!=null) Audio.SetVolume(volume.Value,muted);
        }
        void UpdateOrder()
        {
            Text("OrderLabel",modes[(int)Queue.Mode]);
            Icon("OrderIcon","Mode"+(int)Queue.Mode);
        }
        internal void ChangeOrder(Order order)
        {
            Queue.ChangeMode(order); UpdateOrder(); Dirty();
        }
        void OrderMenu()
        {
            var menu=Menu();
            for(int i=0;i<modes.Length;i++)
            {
                var mode=(Order)i;
                Add(menu,modes[i],()=>ChangeOrder(mode)).IsChecked=mode==Queue.Mode;
            }
            Popup(menu,"OrderBtn",true);
        }
        ContextMenu Menu()
        {
            return new ContextMenu {Style=(Style)Window.Resources[typeof(ContextMenu)],HasDropShadow=false};
        }
        MenuItem Add(ContextMenu menu,string text,Action action)
        {
            var item=new MenuItem {Header=text,Style=(Style)Window.Resources[typeof(MenuItem)]};
            item.Click+=delegate {action();};
            menu.Items.Add(item); return item;
        }
        void Popup(ContextMenu menu,string anchor,bool above)
        {
            menu.PlacementTarget=Find<Button>(anchor);
            menu.Placement=above ? PlacementMode.Top : PlacementMode.Bottom;
            if(!above) menu.HorizontalOffset=-119;
            menu.IsOpen=true;
        }
        void SongMenu(Track song,Button button)
        {
            var menu=Menu();
            Add(menu,"从头播放",()=>Select(song,true,false));
            Add(menu,song.Favorite ? "取消喜欢" : "添加到我喜欢",()=>Favorite(song));
            Add(menu,"从列表移除",()=>Remove(song));
            menu.PlacementTarget=button;
            menu.Placement=button==null ? PlacementMode.MousePoint : PlacementMode.Bottom;
            if(button!=null) menu.HorizontalOffset=-119;
            menu.IsOpen=true;
        }
        void Options()
        {
            var menu=Menu();
            Add(menu,"按歌名排序",delegate {
                var sorted=Queue.Songs.OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
                Queue.Songs.AddMany(sorted,true);
                Queue.Reindex(); RefreshList(); Dirty();
            }).IsEnabled=Queue.Songs.Count>1;
            Add(menu,"清空播放列表",delegate {
                if(MessageBox.Show(Window,"从播放列表移除所有歌曲和喜欢标记？\n电脑上的音乐文件会保留。","清空播放列表",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
                Release(); Queue.Songs.Clear(); Queue.Choose(null,false); tags.Clear(); failures.Clear();
                resume=0; search.Clear(); Filter(false); ShowSong(); Dirty();
            }).IsEnabled=Queue.Songs.Count>0;
            Popup(menu,"ListMenu",false);
        }
        void Filter(bool favorite)
        {
            if(Queue.FavoritesOnly!=favorite) Queue.InvalidateOrder();
            Queue.FavoritesOnly=favorite; RefreshList();
        }
        internal void Favorite(Track song)
        {
            if(song==null) return;
            song.SetFavorite(!song.Favorite);
            if(Queue.FavoritesOnly) {Queue.InvalidateOrder(); RefreshList();}
            Dirty();
        }
        internal void Remove(Track song)
        {
            bool play=Audio!=null && Audio.Playing;
            int i=Queue.Songs.IndexOf(song);
            if(i<0) return;
            Queue.Songs.RemoveAt(i); Queue.Reindex();
            if(Queue.Current==song)
            {
                var next=Queue.Songs.Skip(i).Concat(Queue.Songs.Take(i)).FirstOrDefault(x=>!Queue.FavoritesOnly || x.Favorite);
                Select(next ?? Queue.Songs.FirstOrDefault(),play && next!=null,false);
            }
            RefreshList(); Dirty();
        }

        void Pick()
        {
            var dialog=new OpenFileDialog {
                Title="选择音乐文件",Multiselect=true,CheckFileExists=true,
                Filter="音乐文件|"+Files.Types+"|所有文件|*.*"
            };
            if(dialog.ShowDialog(Window)==true) StartImport(dialog.FileNames);
        }
        void PickDirectory()
        {
            using(var dialog=new Forms.FolderBrowserDialog {Description="选择音乐文件夹（包含子文件夹）",ShowNewFolderButton=false})
                if(dialog.ShowDialog()==Forms.DialogResult.OK) StartImport(new[]{dialog.SelectedPath});
        }
        async void StartImport(string[] paths) { await Import(paths); }
        internal async Task Import(string[] paths)
        {
            if(scanning){Notice("正在读取文件，请稍后再试。");return;}
            scanning=true;
            try
            {
                var scan=Task.Run(()=>Files.Scan(paths));
                if(await Task.WhenAny(scan,Task.Delay(350))!=scan) Notice("正在查找音乐文件…");
                var found=await scan;
                if(closing) return;
                AddToLibrary(found);
            }
            catch(Exception ex) { Notice("导入失败，请检查文件路径。"+ex.Message); }
            finally { scanning=false; }
        }
        void AddToLibrary(List<string> found)
        {
            var seen=new HashSet<string>(Queue.Songs.Select(x=>x.Path),StringComparer.OrdinalIgnoreCase);
            var added=found.Where(x=>seen.Add(x)).ToList();
            if(added.Count==0)
            {
                Notice(found.Count==0 ? "没有找到可导入的音乐。请尝试 MP3、FLAC、WAV 或 M4A 文件。" : "这些歌曲已在播放列表中");
                return;
            }
            Queue.InvalidateOrder();
            search.Clear(); Filter(false);
            var tracks=added.Select((file,i)=>new Track(file,false,Queue.Songs.Count+i)).ToArray();
            Queue.Songs.AddMany(tracks,false);
            if(Queue.Current==null) Select(tracks[0],false,false);
            RefreshList();
            songs.ScrollIntoView(tracks[0]);
            Metadata(tracks); Dirty();
            Notice("已导入 "+added.Count+" 首音乐"+(found.Count!=added.Count ? "，跳过 "+(found.Count-added.Count)+" 个重复文件" : ""));
        }
        async void Metadata(IEnumerable<Track> tracks)
        {
            foreach(var t in tracks) tags.Enqueue(t);
            if(reading || tags.Count==0) return;
            reading=true;
            while(!closing && tags.Count>0)
            {
                var t=tags.Dequeue();
                await t.ReadTags();
                if(closing) return;
                if(t==Queue.Current) ShowSong();
                if(query.Length>0) RefreshList();
            }
            reading=false;
        }
        async void LoadThumbs()
        {
            if(closing || !Window.IsLoaded) return;
            var panel=GetPanel(songs);
            if(panel==null) return;
            var rows=panel.Children.OfType<ListBoxItem>().Select(row=>row.DataContext as Track).Where(t=>t!=null).ToArray();
            foreach(var t in rows) { if(closing) return; await t.ReadCover(false); }
        }
        static VirtualizingStackPanel GetPanel(DependencyObject root)
        {
            if(root is VirtualizingStackPanel) return (VirtualizingStackPanel)root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var item=GetPanel(VisualTreeHelper.GetChild(root,i));
                if(item!=null) return item;
            }
            return null;
        }
        void RefreshList()
        {
            view.Refresh();
            int count=songs.Items.Count;
            Text("Count",count+" 首");
            Visible("Empty",count==0);
            Text("EmptyHint",query.Length>0 ? "没有找到匹配的歌曲" : Queue.FavoritesOnly ? "点击歌曲旁的爱心，收藏喜欢的音乐" : "还没有歌曲，点击「导入音乐」开始");
            Visible("AllLine",!Queue.FavoritesOnly); Visible("FavLine",Queue.FavoritesOnly);
            foreach(string name in new[]{"All","Fav"})
            {
                bool active=(name=="Fav")==Queue.FavoritesOnly;
                Find<Button>(name).Foreground=active ? Window.Foreground : (Brush)Window.Resources["Soft"];
                Find<Button>(name).FontWeight=active ? FontWeights.Bold : FontWeights.Normal;
            }
        }
        void ScrollToCurrent()
        {
            if(Queue.Current!=null && view.Contains(Queue.Current)) songs.ScrollIntoView(Queue.Current);
        }
        void ShowSong()
        {
            Track song=Queue.Current;
            Text("NowTitle",song==null ? "未选择歌曲" : song.Title);
            Text("NowArtist",song==null ? "导入本地音乐开始播放" : song.Subtitle);
            Find<Grid>("Now").DataContext=song;
            Find<ImageBrush>("Cover").ImageSource=song==null ? Art.RecordCovers[0] : song.Image;
            Find<Button>("Like").IsEnabled=song!=null;
            Find<Button>("Locate").IsEnabled=song!=null;
            Find<Button>("Prev").IsEnabled=Find<Button>("NextBtn").IsEnabled=song!=null;
            UpdateDuration();
            UpdateButton();
            if(song!=null && Window.IsLoaded && !closing) ShowCover(song);
        }
        async void ShowCover(Track song)
        {
            await song.ReadCover(true);
            if(!closing && Queue.Current==song) Find<ImageBrush>("Cover").ImageSource=song.Image;
        }
        void UpdateButton() { Icon("PlayIcon",Audio!=null && Audio.Playing ? "Pause" : "Play"); }
        void UpdateDuration()
        {
            double d=Queue.Current==null ? 0 : Queue.Current.Seconds;
            updating=true;
            seek.IsEnabled=d>0;
            seek.Maximum=d>0 ? d : 1; Text("Duration",Track.Time(d));
            updating=false;
            ShowPosition(Audio==null ? resume : Audio.Position);
        }
        void ShowPosition(double position)
        {
            updating=true; seek.Value=position; Text("Elapsed",Track.Time(position)); updating=false;
        }
        internal void SeekTo(double seconds)
        {
            if(Queue.Current==null || !seek.IsEnabled) return;
            resume=Math.Max(0,Math.Min(seconds,seek.Maximum));
            if(Queue.Finished) Queue.InvalidateOrder();
            if(Audio!=null) Audio.Position=resume;
            ShowPosition(resume);
        }
        internal void Toggle()
        {
            if(Queue.Songs.Count==0) {Pick();return;}
            if(Audio!=null && Audio.Playing) Audio.Pause();
            else if(Queue.Current==null || Queue.Finished || (Queue.FavoritesOnly && !Queue.Current.Favorite && Queue.Songs.Any(t=>t.Favorite)))
            {
                if(!Queue.Songs.Any(t=>!Queue.FavoritesOnly || t.Favorite)) Filter(false);
                Select(Queue.Songs.First(t=>!Queue.FavoritesOnly || t.Favorite),true,false);
            }
            else if(Audio==null) {failures.Clear(); Start();}
            else Audio.Play();
            UpdateButton();
        }
        internal void Move(bool back,bool automatic)
        {
            var next=Queue.Next(back,automatic);
            if(next!=null) Select(next,true,true);
            else
            {
                if(!automatic) Notice("先点爱心添加喜欢的歌曲");
                if(automatic)
                {
                    Release(); resume=0;
                    ShowPosition(0); UpdateButton(); Dirty();
                }
            }
        }
        internal void Select(Track song,bool play,bool navigated)
        {
            failures.Clear();
            Release();
            Queue.Choose(song,navigated);
            resume=0;
            if(song!=null) song.SetError(false);
            ShowSong();
            if(song!=null && play) Start();
            ScrollToCurrent(); Dirty();
        }
        void Release() { if(Audio!=null) { Audio.Dispose(); Audio=null; } }
        void Start()
        {
            Track song=Queue.Current;
            if(song==null) return;
            song.SetError(false);
            Audio=new Audio();
            Audio.Opened+=delegate {
                failures.Clear(); resume=0;
                song.SetDuration(Audio.Duration);
                UpdateDuration(); UpdateButton();
            };
            Audio.Ended+=delegate {
                if(Queue.Mode==Order.SingleLoop && (!Queue.FavoritesOnly || song.Favorite))
                {
                    Audio.Position=0; Audio.Play(); UpdateButton();
                }
                else Move(false,true);
            };
            Audio.Failed+=delegate {
                song.SetError(true); failures.Add(song);
                Release(); resume=0; ShowSong();
                Notice("无法播放《"+song.Title+"》，请检查文件是否存在及系统是否支持该格式。");
                if(Queue.Mode==Order.SingleLoop) return;
                if(!Queue.Songs.Any(t=>!failures.Contains(t) && (!Queue.FavoritesOnly || t.Favorite))) return;
                Track next=null;
                for(int i=0;i<=Queue.Songs.Count;i++)
                {
                    next=Queue.Next(false,true);
                    if(next==null || !failures.Contains(next)) break;
                    Queue.Choose(next,true);
                }
                if(next!=null && !failures.Contains(next))
                {
                    Queue.Choose(next,true); ShowSong(); ScrollToCurrent(); Start();
                }
            };
            Audio.Open(song,true,resume,volume.Value,muted);
            Text("NowArtist",song.Subtitle);
            UpdateButton();
        }
    }
}


