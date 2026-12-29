using System.IO;
using System.Media;

namespace JiaohaoOS.Services;

/// <summary>程序化合成音效（内存 WAV），零外部资源，支持装逼模式增强和弦。</summary>
public static class SoundEngine
{
    public enum Kind { Click, Switch, Launch, FlexOn, FlexOff }

    public static void Play(Kind kind, bool enhanced)
    {
        try
        {
            var (freqs, duration, gain) = kind switch
            {
                Kind.Click => (new[] { 660.0 }, 0.06, 0.10),
                Kind.Switch => (new[] { 520.0, 780.0 }, 0.14, 0.12),
                Kind.Launch => (new[] { 440.0, 660.0, 880.0 }, 0.18, 0.12),
                Kind.FlexOn => (new[] { 330.0, 440.0, 554.0, 659.0, 880.0 }, 0.45, 0.16),
                Kind.FlexOff => (new[] { 660.0, 440.0, 330.0 }, 0.22, 0.11),
                _ => (new[] { 600.0 }, 0.06, 0.10)
            };
            if (enhanced) gain *= 1.4;
            using var ms = BuildWav(freqs, duration, gain, enhanced);
            using var player = new SoundPlayer(ms);
            player.Play();
        }
        catch { /* 无声卡时静默 */ }
    }

    private static MemoryStream BuildWav(double[] freqs, double duration, double gain, bool shimmer)
    {
        const int rate = 22050;
        int samples = (int)(rate * duration);
        var ms = new MemoryStream(44 + samples * 2);
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            bw.Write(new char[] { 'R', 'I', 'F', 'F' });
            bw.Write(36 + samples * 2);
            bw.Write(new char[] { 'W', 'A', 'V', 'E' });
            bw.Write(new char[] { 'f', 'm', 't', ' ' });
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(rate);
            bw.Write(rate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(new char[] { 'd', 'a', 't', 'a' });
            bw.Write(samples * 2);
            for (int i = 0; i < samples; i++)
            {
                double t = (double)i / rate;
                double env = Math.Sin(Math.PI * Math.Min(1.0, t / duration));
                double v = 0;
                foreach (var f in freqs)
                    v += Math.Sin(2 * Math.PI * f * t) / freqs.Length;
                if (shimmer) v += 0.25 * Math.Sin(2 * Math.PI * (freqs[^1] * 1.5) * t);
                short s = (short)(Math.Max(-1, Math.Min(1, v * env * gain)) * short.MaxValue);
                bw.Write(s);
            }
        }
        ms.Position = 0;
        return ms;
    }
}
