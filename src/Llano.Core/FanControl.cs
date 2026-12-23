namespace Llano.Core;

public readonly record struct FanCurve(int Quiet, int Maximum, int StartDegrees, int FullDegrees)
{
    public static FanCurve Default => new(1, 85, 55, 85);

    public FanCurve Normalized()
    {
        int quiet = Math.Clamp(Quiet, 1, 100);
        int hot = Math.Clamp(FullDegrees, 45, 100);
        return new(quiet, Math.Clamp(Maximum, quiet, 100), Math.Clamp(StartDegrees, 30, hot - 5), hot);
    }

    public byte Target(double temperature)
    {
        double demand = Math.Clamp((temperature - StartDegrees) / (FullDegrees - StartDegrees), 0, 1);
        return (byte)Math.Round(Quiet + (Maximum - Quiet) * demand * demand);
    }

    public static byte Next(byte current, byte target)
    {
        if (target >= current) return target;
        return (byte)Math.Max(target, current - 5);
    }
}

public sealed class FanSession(ICoolerTransport transport)
{
    private byte? original;
    private byte? confirmed;
    private byte? attempted;

    public bool Start(byte target)
    {
        var current = transport.Read();
        current.EnsurePowered();
        original = current.FanSetting;
        confirmed = current.FanSetting;
        return SetAndVerify(current, target, takeControl: true);
    }

    public bool Update(byte desired)
    {
        var current = transport.Read();
        if (!Owns(current))
        {
            Forget();
            return false;
        }
        byte next = FanCurve.Next(current.FanSetting, desired);
        return next == current.FanSetting || SetAndVerify(current, next, takeControl: false);
    }

    public bool Restore()
    {
        if (original is not byte initial) return false;
        var current = transport.Read();
        if (!Owns(current))
        {
            Forget();
            return false;
        }
        bool restored = current.FanSetting == initial || SetAndVerify(current, initial, takeControl: false);
        Forget();
        return restored;
    }

    private bool Owns(CoolerState state) => state.Powered && !state.PhysicalControl &&
        (state.FanSetting == confirmed || state.FanSetting == attempted);

    private bool SetAndVerify(CoolerState current, byte setting, bool takeControl)
    {
        attempted = setting;
        transport.Write(current.EncodeFan(setting, takeControl));
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Thread.Sleep(55);
            var result = transport.Read();
            if (!result.Powered || !takeControl && result.PhysicalControl)
            {
                Forget();
                return false;
            }
            if (!result.PhysicalControl && result.FanSetting == setting)
            {
                confirmed = setting;
                attempted = null;
                if (result.Lighting != current.Lighting)
                    throw new IOException("L’éclairage a changé pendant le réglage de la ventilation.");
                return true;
            }
        }
        throw new IOException("Le Llano n’a pas confirmé la consigne du ventilateur.");
    }

    private void Forget() => (original, confirmed, attempted) = (null, null, null);
}
