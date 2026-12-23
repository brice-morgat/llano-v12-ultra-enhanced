using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

namespace LlanoEnhanced;

internal sealed record TemperatureReading(double Degrees, string Source)
{
    internal long MeasuredAt { get; } = Stopwatch.GetTimestamp();
}

internal sealed class Telemetry
{
    private static readonly HashSet<string> SensorNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CPU Package", "Core (Tctl/Tdie)", "CPU (Tctl/Tdie)", "CPU (Tdie)", "CPU Die (average)", "GPU Core",
    };

    private static readonly string? NvidiaSmi = new[]
    {
        System.IO.Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe"),
    }.FirstOrDefault(path => System.IO.Path.IsPathFullyQualified(path) && File.Exists(path));

    private long lastTemperatureRequest;
    private Task<TemperatureReading?>? pending;
    private TemperatureReading? lastReading;

    internal TemperatureReading? ReadTemperature()
    {
        if (pending is { IsCompletedSuccessfully: true } completed)
        {
            if (completed.Result is { } reading) lastReading = reading;
            pending = null;
        }
        if (pending is null && (lastTemperatureRequest == 0 ||
            Stopwatch.GetElapsedTime(lastTemperatureRequest).TotalSeconds >= 3))
        {
            lastTemperatureRequest = Stopwatch.GetTimestamp();
            pending = Task.Run(() => QueryMonitor("LibreHardwareMonitor") ??
                QueryMonitor("OpenHardwareMonitor") ?? QueryNvidia());
        }

        return lastReading is { } recent && Stopwatch.GetElapsedTime(recent.MeasuredAt).TotalSeconds < 10
            ? recent : null;
    }

    internal async Task<TemperatureReading?> WaitForTemperature()
    {
        if (ReadTemperature() is { } current) return current;
        if (pending is { } probe)
        {
            try { await probe.WaitAsync(TimeSpan.FromSeconds(4)); }
            catch (TimeoutException) { return null; }
        }
        return ReadTemperature();
    }

    private static TemperatureReading? QueryMonitor(string provider)
    {
        try
        {
            using var search = new ManagementObjectSearcher(new ManagementScope(@"root" + provider),
                new ObjectQuery("SELECT Name, Value FROM Sensor WHERE SensorType = 'Temperature'"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(1) });
            using var readings = search.Get();
            TemperatureReading? hottest = null;
            foreach (ManagementObject reading in readings)
            {
                using (reading)
                    if (reading["Name"] is string name && SensorNames.Contains(name) &&
                        reading["Value"] is float value && Valid(value) && (hottest is null || value > hottest.Degrees))
                        hottest = new TemperatureReading(value, name + " · " + provider);
            }
            return hottest;
        }
        catch (Exception error) when (error is ManagementException or UnauthorizedAccessException or COMException or InvalidOperationException)
        {
            return null;
        }
    }

    private static TemperatureReading? QueryNvidia()
    {
        if (NvidiaSmi is null) return null;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(NvidiaSmi, "--query-gpu=temperature.gpu --format=csv,noheader,nounits")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(1500))
            {
                if (!process.HasExited) process.Kill();
                return null;
            }
            if (process.ExitCode != 0) return null;
            double? hottest = null;
            foreach (var line in output.GetAwaiter().GetResult().Split('\n'))
                if (double.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && Valid(value))
                    hottest = Math.Max(hottest ?? value, value);
            return hottest is double degrees ? new TemperatureReading(degrees, "GPU NVIDIA") : null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    private static bool Valid(double temperature) => double.IsFinite(temperature) && temperature is >= 5 and <= 125;

    internal static string? ForegroundProgram()
    {
        uint thread = GetWindowThreadProcessId(GetForegroundWindow(), out uint processId);
        if (thread == 0 || processId == 0) return null;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (process.Id == Environment.ProcessId) return null;
            return process.ProcessName;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
