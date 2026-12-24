using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Media.Transcoding;
using Windows.Media.MediaProperties;

class Encode {
    static void Main(string[] args) { foreach(var arg in args) Run(Path.GetFullPath(arg)).GetAwaiter().GetResult(); }
    static async Task Run(string path) {
        var src=await StorageFile.GetFileFromPathAsync(path);
        var dst=await (await src.GetParentAsync()).CreateFileAsync(Path.GetFileNameWithoutExtension(path)+".mp3", CreationCollisionOption.ReplaceExisting);
        var p=MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High);
        p.Audio.Bitrate=128000; p.Audio.SampleRate=44100; p.Audio.ChannelCount=2;
        var prep=await new MediaTranscoder().PrepareFileTranscodeAsync(src,dst,p);
        if(!prep.CanTranscode) throw new Exception(prep.FailureReason.ToString());
        await prep.TranscodeAsync();
        Console.WriteLine(dst.Path+" "+(await dst.Properties.GetMusicPropertiesAsync()).Duration);
    }
}
