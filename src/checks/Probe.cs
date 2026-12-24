using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Media.Playback;
using Windows.Media.Core;

class Probe {
    static void Main(string[] args) {Run(Path.GetFullPath(args[0])).GetAwaiter().GetResult();}
    static async Task Run(string path) {
        var src = await StorageFile.GetFileFromPathAsync(path);
        var info = await src.Properties.GetMusicPropertiesAsync();
        Console.WriteLine(info.Title + " / " + info.Duration);
        using (var player=new MediaPlayer()) {
            player.IsMuted=true;
            player.MediaOpened+=(s,e)=>Console.WriteLine("OPEN "+s.PlaybackSession.NaturalDuration);
            player.MediaEnded+=(s,e)=>Console.WriteLine("END");
            player.MediaFailed+=(s,e)=>Console.WriteLine("FAIL "+e.ErrorMessage);
            player.CommandManager.IsEnabled=false;
            player.Source=MediaSource.CreateFromStorageFile(src);
            player.Play();
            for(int i=0;i<5;i++){
                await Task.Delay(250);
                Console.WriteLine(player.PlaybackSession.PlaybackState+" "+player.PlaybackSession.Position);
            }
        }
    }
}


