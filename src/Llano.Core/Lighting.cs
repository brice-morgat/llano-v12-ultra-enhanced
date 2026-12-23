namespace Llano.Core;

public enum PaletteColor : byte { Red, Blue, Green, Purple, Orange }
public enum Effect { Ambient, Bass, Vocal, Hybrid }
public readonly record struct Rgb(byte R, byte G, byte B);
public readonly record struct AudioLevels(double Bass, double Vocal);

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

    public static byte Brightness(Effect effect, AudioLevels audio, int maximum, int sensitivity)
    {
        if (effect == Effect.Ambient) return (byte)maximum;
        double level = effect switch
        {
            Effect.Bass => audio.Bass,
            Effect.Vocal => audio.Vocal,
            _ => Math.Max(audio.Bass, audio.Vocal),
        };
        double response = Math.Clamp((level - 0.008) * sensitivity, 0, 1);
        return (byte)Math.Round(maximum * (0.10 + 0.90 * Math.Sqrt(response)));
    }
}
