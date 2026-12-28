using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

/// <summary>An MP4 from pictures and sound, with what Windows has for it.</summary>
sealed class Movie : IDisposable
{
    private readonly BlockingCollection<byte[]> _pictures = new(10);
    private readonly ConcurrentBag<byte[]> _spare = [];
    private readonly int _wide, _high;
    private readonly Task _work;

    public Movie(string path, int wide, int high, int rate, short[] sound)
    {
        (_wide, _high) = (wide, high);
        var picture = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Nv12, (uint)wide, (uint)high);
        (picture.FrameRate.Numerator, picture.FrameRate.Denominator) = ((uint)rate, 1);
        var (video, audio) = (new VideoStreamDescriptor(picture), new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(48000, 2, 16)));
        var source = new MediaStreamSource(video, audio) { BufferTime = TimeSpan.Zero, Duration = TimeSpan.FromSeconds(sound.Length / 96000.0), CanSeek = false };
        source.Starting += (_, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
        var (shown, heard) = (0L, 0);
        source.SampleRequested += (_, e) =>
        {
            if (e.Request.StreamDescriptor is VideoStreamDescriptor)
            {
                if (!_pictures.TryTake(out var one, Timeout.Infinite)) return; // no more: the end
                var sample = MediaStreamSample.CreateFromBuffer(one.AsBuffer(), TimeSpan.FromTicks(shown * 10_000_000 / rate));
                sample.Duration = TimeSpan.FromTicks(10_000_000 / rate);
                sample.Processed += (_, _) => _spare.Add(one);
                shown++;
                e.Request.Sample = sample;
            }
            else
            {
                var count = Math.Min(4096, sound.Length - heard);
                if (count <= 0) return;
                var part = new byte[count * 2];
                Buffer.BlockCopy(sound, heard * 2, part, 0, part.Length);
                var sample = MediaStreamSample.CreateFromBuffer(part.AsBuffer(), TimeSpan.FromTicks(heard / 2 * 10_000_000L / 48000));
                sample.Duration = TimeSpan.FromTicks(count / 2 * 10_000_000L / 48000);
                heard += count;
                e.Request.Sample = sample;
            }
        };
        _work = Task.Run(async () =>
        {
            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
            (profile.Video.Width, profile.Video.Height, profile.Video.Bitrate) = ((uint)wide, (uint)high, 7_000_000);
            (profile.Video.FrameRate.Numerator, profile.Video.FrameRate.Denominator) = ((uint)rate, 1);
            profile.Audio = AudioEncodingProperties.CreateAac(48000, 2, 192_000);
            using var file = File.Create(path);
            using var stream = file.AsRandomAccessStream();
            var ready = await new MediaTranscoder { HardwareAccelerationEnabled = true }.PrepareMediaStreamSourceTranscodeAsync(source, stream, profile);
            if (!ready.CanTranscode) throw new InvalidOperationException("Windows cannot make this film: " + ready.FailureReason);
            await ready.TranscodeAsync();
        });
    }

    // Between two shades of a soft back, points of both: without them the shades would show as rings.
    private static readonly int[] Grain = [.. Enumerable.Range(0, 4096).Select(_ => Random.Shared.Next(-160, 416))];

    /// <summary>One picture, 4 bytes for every point; made into what the encoder takes, in the colours of HD video.</summary>
    public void Add(byte[] bgra)
    {
        if (!_spare.TryTake(out var to)) to = new byte[_wide * _high * 3 / 2];
        var (wide, high) = (_wide, _high);
        Parallel.For(0, high / 2, pair =>
        {
            for (var y = pair * 2; y < pair * 2 + 2; y++)
                for (int x = 0, i = y * wide * 4; x < wide; x++, i += 4)
                    to[y * wide + x] = (byte)((47 * bgra[i + 2] + 157 * bgra[i + 1] + 16 * bgra[i] + 4096 + Grain[(y & 63) * 64 + (x & 63)]) >> 8);
            for (var x = 0; x < wide; x += 2)
            {
                int i = pair * 2 * wide * 4 + x * 4, j = i + wide * 4;
                int b = bgra[i] + bgra[i + 4] + bgra[j] + bgra[j + 4], g = bgra[i + 1] + bgra[i + 5] + bgra[j + 1] + bgra[j + 5], r = bgra[i + 2] + bgra[i + 6] + bgra[j + 2] + bgra[j + 6];
                var at = wide * high + pair * wide + x;
                to[at] = (byte)((-26 * r - 86 * g + 112 * b + 131584) >> 10);
                to[at + 1] = (byte)((112 * r - 102 * g - 10 * b + 131584) >> 10);
            }
        });
        while (!_pictures.TryAdd(to, 500)) if (_work.IsCompleted) _work.GetAwaiter().GetResult(); // says why it stopped
    }

    public void Finish() { _pictures.CompleteAdding(); _work.GetAwaiter().GetResult(); }
    public void Dispose() { if (!_pictures.IsAddingCompleted) _pictures.CompleteAdding(); }
}

/// <summary>The music, worked out note by note: nothing here is anybody else's.</summary>
static class Tune
{
    private const int Rate = 48000;

    public static short[] Play(double seconds, double bar, List<(double At, string Kind, double Pitch)> sounds)
    {
        var count = (int)(seconds * Rate);
        var (left, right, wet) = (new double[count], new double[count], new double[count]);
        var random = new Random(5);
        double Hertz(int note) => 440 * Math.Pow(2, (note - 69) / 12.0);

        void Add(double at, double length, double loud, double side, double echo, Func<double, double> wave)
        {
            var from = (int)(at * Rate);
            for (var i = 0; i < length * Rate && from + i < count; i++)
            {
                if (from + i < 0) continue;
                var v = wave((double)i / Rate) * loud;
                left[from + i] += v * (1 - Math.Max(0, side)); right[from + i] += v * (1 + Math.Min(0, side)); wet[from + i] += v * echo;
            }
        }
        double Sin(double hertz, double t) => Math.Sin(2 * Math.PI * hertz * t);
        // A soft plucked tine
        void Pluck(double at, int note, double loud, double side = 0) { var h = Hertz(note); Add(at, 1.9, loud, side, 0.5, t => Math.Min(1, t * 400) * (Math.Exp(-t * 3.4) * Sin(h, t) + 0.28 * Math.Exp(-t * 9) * Sin(h * 2, t) + 0.16 * Math.Exp(-t * 22) * Sin(h * 5.4, t))); }
        void Pad(double at, double length, int note, double loud) { var h = Hertz(note); Add(at, length + 0.8, loud, 0, 0.6, t => Math.Min(1, t / 0.7) * Math.Min(1, Math.Max(0, (length + 0.8 - t) / 0.8)) * (Sin(h, t) + 0.6 * Sin(h * 1.004, t) + 0.25 * Sin(h * 2.002, t)) * (0.85 + 0.15 * Sin(0.6, t))); }
        void Bass(double at, int note, double loud) { var h = Hertz(note); Add(at, 0.9, loud, 0, 0, t => Math.Min(1, t * 120) * Math.Exp(-t * 3.2) * (Sin(h, t) + 0.3 * Sin(h * 2, t))); }
        void Kick(double at) => Add(at, 0.32, 0.34, 0, 0, t => Math.Exp(-t * 13) * Math.Sin(2 * Math.PI * (48 * t + 5.2 * (1 - Math.Exp(-t * 32)))));
        void Hat(double at, double loud) { double last = 0; Add(at, 0.07, loud, 0.25, 0.1, t => { var n = random.NextDouble() * 2 - 1; var v = n - last; last = n; return v * Math.Exp(-t * 70); }); }

        // Four chords: D, B minor, G, A
        int[][] chords = [[50, 57, 62, 66, 69, 76], [47, 54, 62, 66, 69, 74], [43, 55, 59, 62, 66, 74], [45, 57, 61, 64, 69, 71]];
        int[] walk = [2, 4, 3, 5, 4, 3, 5, 4], tune = [81, 0, 78, 0, 76, 78, 0, 0, 74, 0, 76, 78, 0, 81, 0, 0, 83, 0, 81, 0, 78, 0, 76, 0, 76, 0, 78, 0, 76, 0, 0, 0];
        var beat = bar / 4;
        var bars = (int)Math.Ceiling(seconds / bar);
        for (var b = 0; b < bars; b++)
        {
            var (t, chord, last) = (b * bar, chords[b % 4], b >= 30);
            if (last) chord = chords[0];
            foreach (var n in chord[1..4]) Pad(t, bar, n, 0.022);
            if (b == 31) break;
            for (var i = 0; i < 8; i++) if (b >= 2 || i % 2 == 0) Pluck(t + i * beat / 2, chord[walk[i]] + (b % 8 >= 4 && i % 4 == 3 ? 12 : 0), last ? 0.05 : 0.075, i % 2 == 0 ? -0.35 : 0.35);
            if (b >= 5 && b < 30)
            {
                Bass(t, chord[0], 0.17); Bass(t + 2.5 * beat, chord[0], 0.11);
                for (var i = 0; i < 4; i++) { Kick(t + i * beat); Hat(t + (i + 0.5) * beat, 0.045); }
            }
            if (b >= 10 && b < 30) for (var i = 0; i < 8; i++) if (tune[b % 4 * 8 + i] is > 0 and var n) Pluck(t + i * beat / 2, n, 0.085);
            if (b >= 23 && b < 28) for (var i = 0; i < 16; i++) Hat(t + i * beat / 4, 0.02);
        }
        foreach (var (at, kind, pitch) in sounds)
            switch (kind)
            {
                case "tap": Add(at, 0.05, 0.12, 0, 0.1, t => Math.Exp(-t * 110) * Sin(1250 * pitch, t)); break;
                case "pop": Add(at, 0.2, 0.16, 0, 0.3, t => Math.Exp(-t * 24) * Math.Sin(2 * Math.PI * pitch * (300 * t + 900 * t * t * 2))); break;
                case "drop": Add(at, 0.3, 0.2, 0, 0.5, t => Math.Exp(-t * 17) * Math.Sin(2 * Math.PI * pitch * (520 * t + 2600 * t * t))); break;
                case "burst": for (var i = 0; i < 7; i++) { var (d, h) = (i * 0.035, 500 + random.NextDouble() * 900); Add(at + d, 0.2, 0.09, random.NextDouble() - 0.5, 0.5, t => Math.Exp(-t * 26) * Math.Sin(2 * Math.PI * (h * t + 2400 * t * t))); } break;
                case "rise": Add(at, 0.6, 0.16, 0, 0.6, t => Math.Sin(Math.PI * Math.Min(1, t / 0.6)) * Math.Sin(2 * Math.PI * pitch * (130 * t + 260 * t * t))); break;
                case "chime": for (var i = 0; i < 3; i++) Pluck(at + i * 0.07, new[] { 86, 90, 93 }[i], 0.06, i - 1); break;
            }

        // A room: a few echoes that feed back
        foreach (var (delay, keep, into) in new[] { (1557, 0.78, left), (1617, 0.77, right), (1491, 0.79, left), (1422, 0.78, right), (1277, 0.79, left), (1356, 0.78, right) })
        {
            var (line, soft) = (new double[delay], 0.0);
            for (var i = 0; i < count; i++) { var o = line[i % delay]; soft = o * 0.65 + soft * 0.35; line[i % delay] = wet[i] + soft * keep; into[i] += o * 0.085; }
        }
        for (var from = 0; from < count; from += Rate * 5)
        {
            var part = Enumerable.Range(from, Math.Min(Rate * 5, count - from)).ToList();
            Console.Write($"{from / Rate}s: {20 * Math.Log10(Math.Sqrt(part.Average(i => left[i] * left[i] + right[i] * right[i]) / 2) * 1.35 + 1e-9):0} dB, most {part.Max(i => Math.Max(Math.Abs(left[i]), Math.Abs(right[i]))) * 1.35:0.00} | ");
        }
        Console.WriteLine();
        var to = new short[count * 2];
        for (var i = 0; i < count; i++)
        {
            var fade = Math.Min(1, (count - i) / (Rate * 1.4));
            to[i * 2] = (short)(Math.Tanh(left[i] * 1.35 * fade) * 30000); to[i * 2 + 1] = (short)(Math.Tanh(right[i] * 1.35 * fade) * 30000);
        }
        return to;
    }
}
