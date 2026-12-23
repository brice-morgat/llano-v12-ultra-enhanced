namespace Llano.Core;

public sealed class MusicLight
{
    private double recentPeak = 0.018;
    private double background;
    private double previousSignal;
    private double level;
    private double sinceAccent = 1;
    private int accent;

    public (PaletteColor Color, byte Brightness) Update(Effect mode, AudioLevels audio, PaletteColor baseColor,
        int maximum, int minimumPercent, int sensitivity, int threshold, int release, double elapsed)
    {
        double energy = mode switch
        {
            Effect.Bass => audio.Bass,
            Effect.Vocal => audio.Vocal,
            Effect.Mixed => Math.Sqrt(audio.Bass * audio.Bass + audio.Vocal * audio.Vocal),
            _ => Math.Max(audio.Treble, Math.Max(audio.Bass, audio.Vocal)),
        };

        // Hold detected accents across each USB update, then adapt to the track's recent peaks.
        double input = energy * sensitivity / 8.0;
        double gate = threshold / 1000.0;
        recentPeak = Math.Max(Math.Max(gate + 0.012, input), recentPeak * Math.Exp(-elapsed / 3.5));
        double relative = Math.Clamp((input - gate) / (recentPeak - gate), 0, 1);
        double accentEnergy = Math.Clamp((input - Math.Max(gate, background)) /
            Math.Max(0.003, background * 0.35), 0, 1);
        background += (input - background) * (1 - Math.Exp(-elapsed / 1.5));
        double signal = Math.Pow(relative, 0.70) * (0.50 + 0.50 * accentEnergy);

        sinceAccent += elapsed;
        if (sinceAccent >= 0.30 && signal >= 0.50 &&
            (previousSignal < 0.26 || signal - previousSignal >= 0.22))
        {
            accent = (accent + 1) % 5;
            sinceAccent = 0;
        }
        previousSignal = signal;

        double decay = Math.Pow(1 - release / 100.0, elapsed / 0.25);
        level = Math.Max(signal, level * decay);
        double floor = minimumPercent / 100.0;
        byte brightness = (byte)Math.Round(maximum * (floor + (1 - floor) * level));
        var color = mode switch
        {
            Effect.Bass or Effect.Vocal or Effect.Mixed => (PaletteColor)(((int)baseColor + accent) % 5),
            Effect.Spectrum => Effects.SpectrumColor(audio, baseColor),
            _ => baseColor,
        };
        return (color, brightness);
    }
}
