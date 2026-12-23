namespace Llano.Core;

public sealed class AudioBands
{
    private readonly Channel[] channels;
    private readonly int windowFrames;
    private int frames;

    public AudioBands(int sampleRate, int channelCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        ArgumentOutOfRangeException.ThrowIfLessThan(channelCount, 1);
        channels = Enumerable.Range(0, channelCount).Select(_ => new Channel(sampleRate)).ToArray();
        windowFrames = sampleRate / 50;
    }

    public AudioLevels Levels { get; private set; }
    private AudioLevels peaks;

    public AudioLevels TakePeaks()
    {
        var result = peaks;
        peaks = default;
        return result;
    }

    public void AddFrame(ReadOnlySpan<float> samples)
    {
        if (samples.Length != channels.Length) throw new ArgumentException("Canaux audio incompatibles.", nameof(samples));
        for (int i = 0; i < samples.Length; i++)
            channels[i].Add(float.IsFinite(samples[i]) ? Math.Clamp(samples[i], -1, 1) : 0);

        if (++frames != windowFrames) return;
        double bass = 0, vocal = 0, treble = 0;
        foreach (var channel in channels)
        {
            bass = Math.Max(bass, Math.Sqrt(channel.BassEnergy / frames));
            vocal = Math.Max(vocal, Math.Sqrt(channel.VocalEnergy / frames));
            treble = Math.Max(treble, Math.Sqrt(channel.TrebleEnergy / frames));
            channel.Clear();
        }
        Levels = new(Math.Max(bass, Levels.Bass * 0.78), Math.Max(vocal, Levels.Vocal * 0.78),
            Math.Max(treble, Levels.Treble * 0.78));
        peaks = new(Math.Max(bass, peaks.Bass), Math.Max(vocal, peaks.Vocal), Math.Max(treble, peaks.Treble));
        frames = 0;
    }

    private sealed class Channel(int sampleRate)
    {
        private readonly Filter bassHigh = new(35, sampleRate, highPass: true);
        private readonly Filter bassLow = new(160, sampleRate, highPass: false);
        private readonly Filter vocalHigh = new(300, sampleRate, highPass: true);
        private readonly Filter vocalLow = new(3200, sampleRate, highPass: false);
        private readonly Filter trebleHigh = new(3300, sampleRate, highPass: true);

        public double BassEnergy { get; private set; }
        public double VocalEnergy { get; private set; }
        public double TrebleEnergy { get; private set; }

        public void Add(float sample)
        {
            double bass = bassLow.Process(bassHigh.Process(sample));
            double vocal = vocalLow.Process(vocalHigh.Process(sample));
            double treble = trebleHigh.Process(sample);
            BassEnergy += bass * bass;
            VocalEnergy += vocal * vocal;
            TrebleEnergy += treble * treble;
        }

        public void Clear() => BassEnergy = VocalEnergy = TrebleEnergy = 0;
    }

    private sealed class Filter
    {
        private readonly double b0, b1, a1, a2;
        private double z1, z2;

        public Filter(int cutoff, int rate, bool highPass)
        {
            double omega = 2 * Math.PI * cutoff / rate;
            double cosine = Math.Cos(omega);
            double alpha = Math.Sin(omega) / Math.Sqrt(2);
            double a0 = 1 + alpha;
            b0 = (highPass ? 1 + cosine : 1 - cosine) / (2 * a0);
            b1 = (highPass ? -2 : 2) * b0;
            a1 = -2 * cosine / a0;
            a2 = (1 - alpha) / a0;
        }

        public double Process(double input)
        {
            double output = b0 * input + z1;
            z1 = b1 * input - a1 * output + z2;
            z2 = b0 * input - a2 * output;
            return output;
        }
    }
}
