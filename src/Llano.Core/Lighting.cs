namespace Llano.Core;

public enum PaletteColor : byte { Red, Blue, Green, Purple, Orange }
// Persisted profile values use these ordinals. Mixed replaces the former Hybrid slot.
public enum Effect { Ambient, Bass, Vocal, Mixed, Spectrum, Solid, Breathing, Gradient, Chase, Off, Temperature }
public readonly record struct Rgb(byte R, byte G, byte B);
public readonly record struct AudioLevels(double Bass, double Vocal, double Treble = 0);

public static class Effects
{
    private static readonly Rgb[] Colors =
    [
        new(255, 54, 65), new(63, 135, 255), new(72, 218, 112),
        new(171, 90, 245), new(255, 155, 44),
    ];

    public static Rgb Swatch(PaletteColor color) => Colors[(int)color];

    public static PaletteColor ScreenColor(ReadOnlySpan<Rgb> pixels, PaletteColor previous)
    {
        Span<int> votes = stackalloc int[Colors.Length];
        votes.Clear();
        foreach (var pixel in pixels)
        {
            int max = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
            int min = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
            if (max < 30 || max - min < 24) continue;
            votes[(int)Closest(pixel, max, min)] += max - min;
        }

        var winner = previous;
        for (int i = 0; i < votes.Length; i++)
            if (votes[i] > votes[(int)winner]) winner = (PaletteColor)i;
        return votes[(int)winner] > votes[(int)previous] * 1.15 ? winner : previous;
    }

    private static PaletteColor Closest(Rgb pixel, int max, int min)
    {
        int winner = 0;
        double best = double.MaxValue;
        for (int i = 0; i < Colors.Length; i++)
        {
            var color = Colors[i];
            int top = Math.Max(color.R, Math.Max(color.G, color.B));
            int bottom = Math.Min(color.R, Math.Min(color.G, color.B));
            double r = (pixel.R - min) / (double)(max - min) - (color.R - bottom) / (double)(top - bottom);
            double g = (pixel.G - min) / (double)(max - min) - (color.G - bottom) / (double)(top - bottom);
            double b = (pixel.B - min) / (double)(max - min) - (color.B - bottom) / (double)(top - bottom);
            double distance = r * r + g * g + b * b;
            if (distance < best) (winner, best) = (i, distance);
        }
        return (PaletteColor)winner;
    }

    public static PaletteColor SpectrumColor(AudioLevels audio, PaletteColor previous)
    {
        if (Math.Max(audio.Bass, Math.Max(audio.Vocal, audio.Treble)) < 0.008) return previous;
        if (audio.Bass >= audio.Vocal && audio.Bass >= audio.Treble) return PaletteColor.Orange;
        return audio.Vocal >= audio.Treble ? PaletteColor.Purple : PaletteColor.Blue;
    }

    public static PaletteColor TemperatureColor(double degrees) => degrees switch
    {
        < 45 => PaletteColor.Blue,
        < 60 => PaletteColor.Green,
        < 75 => PaletteColor.Orange,
        _ => PaletteColor.Red,
    };

}
