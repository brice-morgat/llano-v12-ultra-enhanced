using System.Diagnostics;

namespace LlanoEnhanced;

internal sealed partial class ControllerForm
{
    private async Task TestLight()
    {
        if (lighting is not null || fan is not null) return;
        var target = await RequireDevice();
        usbStatus.Text = "Essai d’éclairage en cours. Observe la vitesse sur l’afficheur du Llano.";
        var readings = await Task.Run(() =>
        {
            using var transport = new WindowsHid(target);
            var baseline = transport.Read();
            baseline.EnsurePowered();
            var test = new LightingSession(transport);
            double colorMs, brightnessMs;
            try
            {
                var watch = Stopwatch.StartNew();
                test.Apply(lighting => lighting.Solid(lighting.Color == PaletteColor.Blue ? PaletteColor.Red : PaletteColor.Blue, 127));
                colorMs = watch.Elapsed.TotalMilliseconds;
                Thread.Sleep(1000);
                watch.Restart();
                test.Apply(lighting => lighting with { Brightness = 63 });
                brightnessMs = watch.Elapsed.TotalMilliseconds;
                Thread.Sleep(1000);
            }
            finally { test.Restore(); }

            Thread.Sleep(300);
            var final = transport.Read();
            if (final != baseline)
                throw new IOException("L’état final diffère de l’état initial. Vérifie le Llano avant de relancer la détection.");
            return (final, colorMs, brightnessMs);
        });
        usbStatus.Text = $"Confirmations USB · couleur {readings.colorMs:F0} ms · luminosité {readings.brightnessMs:F0} ms" +
            Environment.NewLine + "Éclairage restauré. Vérifie aussi la vitesse affichée." +
            Environment.NewLine + StateLine(readings.final);
    }
}
