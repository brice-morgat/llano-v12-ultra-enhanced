using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

namespace LlanoEnhanced;

internal sealed class Telemetry
{
    private (ulong Idle, ulong Total)? baseline;
    private double? load;
    private long lastCpu;
    private long lastTemperature;
    private Task<double?>? temperatureQuery;
    private double? temperature;

    internal double? ReadLoad()
    {
        if (lastCpu != 0 && Stopwatch.GetElapsedTime(lastCpu).TotalMilliseconds < 900) return load;
        lastCpu = Stopwatch.GetTimestamp();
        if (!GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) return load = null;
        ulong total = kernel + user;
        var previous = baseline;
        baseline = (idle, total);
        if (previous is not { } old || total <= old.Total || idle < old.Idle) return load = null;
        return load = Math.Clamp(100 * (1 - (idle - old.Idle) / (double)(total - old.Total)), 0, 100);
    }

    internal double? ReadTemperature()
    {
        if (temperatureQuery is { IsCompletedSuccessfully: true } completed)
        {
            temperature = completed.Result;
            temperatureQuery = null;
        }

        if (temperatureQuery is null &&
            (lastTemperature == 0 || Stopwatch.GetElapsedTime(lastTemperature).TotalSeconds >= 4))
        {
            lastTemperature = Stopwatch.GetTimestamp();
            temperatureQuery = Task.Run(QueryTemperature);
        }
        return Stopwatch.GetElapsedTime(lastTemperature).TotalSeconds < 10 ? temperature : null;
    }

    private static double? QueryTemperature()
    {
        try
        {
            using var search = new ManagementObjectSearcher(new ManagementScope(@"root\LibreHardwareMonitor"),
                new ObjectQuery("SELECT Value FROM Sensor WHERE SensorType = 'Temperature' AND " +
                    "(Name = 'CPU Package' OR Name = 'Core (Tctl/Tdie)' OR Name = 'GPU Core')"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(2) });
            using var readings = search.Get();
            double? hottest = null;
            foreach (ManagementObject reading in readings)
            {
                using (reading)
                    if (reading["Value"] is float value && value is >= 0 and <= 125)
                        hottest = Math.Max(hottest ?? value, value);
            }
            return hottest;
        }
        catch (Exception error) when (error is ManagementException or UnauthorizedAccessException or COMException)
        {
            return null;
        }
    }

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

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
