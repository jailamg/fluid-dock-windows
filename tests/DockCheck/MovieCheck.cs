using System.IO;
using Windows.Media.Editing;
using Windows.Storage;

/// <summary>Opens a finished film as any player would: its length, size and streams, and some pictures from it.</summary>
static class MovieCheck
{
    public static async Task<int> Run(string film, string folder, double[] seconds)
    {
        var file = await StorageFile.GetFileFromPathAsync(film);
        var about = await file.Properties.GetVideoPropertiesAsync();
        var profile = await Windows.Media.MediaProperties.MediaEncodingProfile.CreateFromFileAsync(file);
        Console.WriteLine($"{about.Duration.TotalSeconds:0.00} s, {about.Width} x {about.Height}, {profile.Video.Subtype} {(double)profile.Video.FrameRate.Numerator / profile.Video.FrameRate.Denominator:0.##} per second, sound {profile.Audio?.Subtype} {profile.Audio?.SampleRate} Hz {profile.Audio?.ChannelCount} ch");
        var one = new MediaComposition();
        one.Clips.Add(await MediaClip.CreateFromFileAsync(file));
        Directory.CreateDirectory(folder);
        foreach (var t in seconds)
        {
            using var picture = await one.GetThumbnailAsync(TimeSpan.FromSeconds(t), (int)about.Width, (int)about.Height, VideoFramePrecision.NearestFrame);
            using var to = File.Create(Path.Combine(folder, FormattableString.Invariant($"{t:00.00}.png")));
            await picture.AsStreamForRead().CopyToAsync(to);
        }
        return 0;
    }
}
