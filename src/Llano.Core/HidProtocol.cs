namespace Llano.Core;

public readonly record struct Lighting(byte Mode, PaletteColor Color, byte AnimationSpeed, byte Brightness)
{
    public Lighting Solid(PaletteColor color, byte brightness) => this with { Mode = 0, Color = color, Brightness = brightness };
}

public readonly record struct CoolerState(bool PhysicalControl, byte FanSetting, bool Powered, Lighting Lighting)
{
    public static byte[] StatusQuery() => [0, 0x80, 0, 0, 0, 0, 0, 0, 0x7f];

    public static CoolerState Parse(byte[] report)
    {
        if (report.Length != 9 || report[0] != 0 || report[1] is not (0x80 or 0x88) ||
            report[2] > 100 || report[3] > 1 || (report[4] & 0x7f) > 3 ||
            report[5] > 4 || report[6] > 3 || Checksum(report) != report[8])
            throw new IOException("Réponse HID inattendue. " + Convert.ToHexString(report));

        return new(report[1] == 0x88, report[2], report[3] == 0,
            new(report[4], (PaletteColor)report[5], report[6], report[7]));
    }

    public void EnsurePowered()
    {
        if (!Powered)
            throw new IOException("Allume le refroidisseur, puis relance le test d’éclairage.");
    }

    public byte[] EncodeLighting(Lighting lighting)
    {
        EnsurePowered();
        // Command 0x00 updates lighting in both control modes. Command 0x01 can take over the fan.
        return Encode(0, FanSetting, lighting);
    }

    public byte[] EncodeFan(byte target, bool takeControl)
    {
        EnsurePowered();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(target, (byte)100);
        if (PhysicalControl && !takeControl)
            throw new IOException("La molette contrôle le ventilateur.");
        return Encode(PhysicalControl ? (byte)1 : (byte)0, target, Lighting);
    }

    private static byte[] Encode(byte command, byte fan, Lighting lighting)
    {
        byte[] report = [0, command, fan, 0, lighting.Mode, (byte)lighting.Color,
            lighting.AnimationSpeed, lighting.Brightness, 0];
        report[8] = Checksum(report);
        return report;
    }

    private static byte Checksum(byte[] report)
    {
        int sum = 0;
        for (int i = 1; i < 8; i++) sum += report[i];
        return (byte)(255 - (sum & 255));
    }
}

public interface ICoolerTransport
{
    CoolerState Read();
    void Write(byte[] report);
}

public sealed class LightingSession(ICoolerTransport transport)
{
    private Lighting? original;
    private Lighting? confirmed;
    private Lighting? attempted;

    public void Apply(Func<Lighting, Lighting> select)
    {
        var current = transport.Read();
        current.EnsurePowered();
        if (confirmed is { } previous && current.Lighting != previous)
            throw new IOException("L’éclairage a changé depuis la dernière commande. Effet arrêté.");

        original ??= current.Lighting;
        var target = select(current.Lighting);
        confirmed ??= current.Lighting;
        if (current.Lighting == target) return;

        attempted = target;
        SetAndVerify(current, target);
        confirmed = target;
        attempted = null;
    }

    public void Restore()
    {
        if (original is not { } initial || confirmed is null) return;
        var current = transport.Read();
        if (current.Lighting == initial) return;
        if (current.Lighting != confirmed && current.Lighting != attempted)
            throw new IOException("L’éclairage a changé depuis la dernière commande. Restauration ignorée.");

        SetAndVerify(current, initial);
        confirmed = initial;
        attempted = null;
    }

    private void SetAndVerify(CoolerState observed, Lighting target)
    {
        transport.Write(observed.EncodeLighting(target));
        for (int i = 0; i < 3; i++)
        {
            Thread.Sleep(45);
            var result = transport.Read();
            if (result.PhysicalControl != observed.PhysicalControl || result.Powered != observed.Powered ||
                result.FanSetting != observed.FanSetting)
                throw new IOException("La consigne du ventilateur ou le mode de contrôle a changé pendant le test.");
            if (result.Lighting == target) return;
        }
        throw new IOException("Le Llano n’a pas confirmé le réglage de l’éclairage.");
    }
}
