using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Media.Transcoding;
using Windows.Media.MediaProperties;

class EncodeTest {
    static void Main(string[] args) { foreach(var arg in args) foreach (var ext in new[]{".m4a",".flac"}) {try {Run(Path.GetFullPath(arg),ext).GetAwaiter().GetResult();} catch (Exception ex) { Console.WriteLine(ext+" "+ex.Message); } } }
    static async Task Run(string path,string ext) {
        var src=await StorageFile.GetFileFromPathAsync(path);
        var dst=await (await src.GetParentAsync()).CreateFileAsync(Path.GetFileNameWithoutExtension(path)+ext, CreationCollisionOption.ReplaceExisting);
        var p=ext==".flac" ? MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High) : MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High);
        if(ext!=".flac") p.Audio.Bitrate=128000; p.Audio.SampleRate=44100; p.Audio.ChannelCount=2;
        var prep=await new MediaTranscoder().PrepareFileTranscodeAsync(src,dst,p);
        if(!prep.CanTranscode) throw new Exception(prep.FailureReason.ToString());
        await prep.TranscodeAsync();
        Console.WriteLine(dst.Path+" "+(await dst.Properties.GetMusicPropertiesAsync()).Duration);
    }
}

