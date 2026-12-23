using System.Text.Json;
using Microsoft.Win32;

namespace LlanoEnhanced;

internal sealed record LightProfile(
    Effect Mode = Effect.Ambient, PaletteColor Color = PaletteColor.Blue, int Maximum = 65, int Sensitivity = 8,
    int Minimum = 5, int Threshold = 3, int Release = 80, int Speed = 1, string Program = "")
{
    internal LightProfile Normalized() => this with
    {
        Mode = Enum.IsDefined(Mode) ? Mode : Effect.Ambient,
        Color = Enum.IsDefined(Color) ? Color : PaletteColor.Blue,
        Maximum = Math.Clamp(Maximum, 1, 100),
        Sensitivity = Math.Clamp(Sensitivity, 1, 24),
        Minimum = Math.Clamp(Minimum, 0, 100),
        Threshold = Math.Clamp(Threshold, 0, 100),
        Release = Math.Clamp(Release, 10, 100),
        Speed = Math.Clamp(Speed, 0, 3),
        Program = Program ?? "",
    };
}

internal sealed record Preferences(
    LightProfile[]? Profiles = null, int Profile = 0, bool AutoProfiles = false, bool AutoLight = false,
    int FanQuiet = 1, int FanMax = 85, string AudioOutputId = "", int FanStartDegrees = 55, int FanFullDegrees = 85)
{
    internal FanCurve Curve => new(FanQuiet, FanMax, FanStartDegrees, FanFullDegrees);

    private static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LlanoEnhanced", "settings.json");

    internal static Preferences Load(out string? error)
    {
        error = null;
        try
        {
            return (File.Exists(Path) ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path)) ?? new() : new Preferences())
                .Normalized();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            error = "Réglages remplacés par les valeurs par défaut. " + exception.Message;
            return new Preferences().Normalized();
        }
    }

    internal Preferences Normalized()
    {
        LightProfile[] defaults = [new(), new(Effect.Mixed, Maximum: 75), new(Effect.Bass, Maximum: 90)];
        if (Profiles is { } profiles)
            for (int i = 0; i < Math.Min(defaults.Length, profiles.Length); i++)
                defaults[i] = profiles[i]?.Normalized() ?? defaults[i];

        var curve = Curve.Normalized();
        return this with
        {
            Profiles = defaults,
            Profile = Math.Clamp(Profile, 0, defaults.Length - 1),
            FanQuiet = curve.Quiet,
            FanMax = curve.Maximum,
            FanStartDegrees = curve.StartDegrees,
            FanFullDegrees = curve.FullDegrees,
            AudioOutputId = AudioOutputId ?? "",
        };
    }

    internal void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        string temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, Path, overwrite: true);
    }
}

internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "LlanoEnhanced";
    private static string Command => $"\"{Application.ExecutablePath}\" --background";

    internal static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    internal static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, Command);
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
