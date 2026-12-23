namespace Llano.Core;

public static class FanCurve
{
    public static byte Target(double load, double? temperature, int minimum, int maximum)
    {
        double demand = Math.Clamp((load - 15) / 75, 0, 1);
        if (temperature is double degrees)
            demand = Math.Max(demand, Math.Clamp((degrees - 45) / 40, 0, 1));

        return (byte)Math.Round(minimum + (maximum - minimum) * demand);
    }

    public static byte Next(byte current, byte target)
    {
        if (target >= current) return target;
        if (current - target <= 3) return current;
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
