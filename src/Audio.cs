using System;
using System.Windows.Threading;
using Windows.Storage;
using Windows.Media.Playback;
using Windows.Media.Core;

namespace JuYin
{
    // A new session per selection keeps late MediaEnded/MediaFailed events
    // from a previous file from affecting the current track.
    sealed class Audio : IDisposable
    {
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        MediaPlayer player;
        MediaSource source;
        bool disposed;
        double pendingPosition;
        public bool Ready {get;private set;}
        public bool Playing {get;private set;}
        public event Action Opened,Ended;
        public event Action<string> Failed;
        public double Duration {get {return Ready ? player.PlaybackSession.NaturalDuration.TotalSeconds : 0;}}
        public double Position
        {
            get {return Ready ? player.PlaybackSession.Position.TotalSeconds : pendingPosition;}
            set
            {
                pendingPosition=value;
                if(Ready && player.PlaybackSession.CanSeek)
                    player.PlaybackSession.Position=TimeSpan.FromSeconds(Math.Max(0,Math.Min(value,Duration)));
            }
        }
        public async void Open(Track song,bool play,double position,double volume,bool muted)
        {
            try
            {
                pendingPosition=position; Playing=play;
                player=new MediaPlayer();
                player.AutoPlay=false;
                player.CommandManager.IsEnabled=false;
                SetVolume(volume,muted);
                player.MediaOpened+=(sender,e)=>Post(delegate {
                    Ready=true;
                    if(pendingPosition>0 && pendingPosition<Duration) Position=pendingPosition;
                    if(Playing) player.Play();
                    if(Opened!=null) Opened();
                });
                player.MediaEnded+=(sender,e)=>Post(delegate {
                    if(!Playing) return;
                    Playing=false;
                    if(Ended!=null) Ended();
                });
                player.MediaFailed+=(sender,e)=>Post(delegate { Fail(e.ErrorMessage); });
                var file=await StorageFile.GetFileFromPathAsync(song.Path);
                if(disposed) return;
                source=MediaSource.CreateFromStorageFile(file);
                player.Source=source;
            }
            catch(Exception e) { Post(delegate { Fail(e.Message); }); }
        }
        void Post(Action action)
        {
            if(ui.HasShutdownStarted) return;
            ui.BeginInvoke(new Action(delegate {
                if(disposed) return;
                try { action(); }
                catch(Exception e) { if(!disposed) Fail(e.Message); }
            }));
        }
        void Fail(string error)
        {
            Ready=Playing=false;
            if(Failed!=null) Failed(error);
        }
        public void Play()
        {
            Playing=true;
            if(Ready) player.Play();
        }
        public void Pause()
        {
            Playing=false;
            if(Ready) player.Pause();
        }
        public void SetVolume(double volume,bool muted)
        {
            if(player==null) return;
            player.Volume=volume;
            player.IsMuted=muted;
        }
        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            Playing=Ready=false;
            if(player!=null) { player.Dispose(); player=null; }
            if(source!=null) { source.Dispose(); source=null; }
        }
    }
}
