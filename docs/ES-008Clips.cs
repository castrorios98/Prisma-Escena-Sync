using System;
using System.Threading.Tasks;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.UI;

class Clips {
    static async Task Generate() {
        var dir=await StorageFolder.GetFolderFromPathAsync(AppDomain.CurrentDomain.BaseDirectory);
        foreach(string name in new[]{"A","AS","B","BS"}) {
            var file=await dir.CreateFileAsync(name+".mp4",CreationCollisionOption.FailIfExists);
            var composition=new MediaComposition();
            var color=name=="A"?Colors.Red:name=="B"?Colors.Blue:name=="AS"?Colors.Lime:Colors.Yellow;
            composition.Clips.Add(MediaClip.CreateFromColor(color,TimeSpan.FromSeconds(name=="BS"?2:4)));
            var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Qvga);
            profile.Audio=null;
            if(name.StartsWith("B")) { profile.Video.Width=320; profile.Video.Height=180; }
            var result=await composition.RenderToFileAsync(file,MediaTrimmingPreference.Precise,profile);
            Console.WriteLine(name+" "+result);
            if(result!=TranscodeFailureReason.None) throw new Exception(result.ToString());
        }
    }
    [MTAThread] static int Main() {
        try { Generate().GetAwaiter().GetResult(); return 0; }
        catch(Exception e) { Console.WriteLine(e); return 1; }
    }
}
