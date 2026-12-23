using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LlanoEnhanced;

internal sealed record HidDevice(string Path, ushort Revision, ushort Page, ushort Usage,
    ushort Input, ushort Output, ushort Feature)
{
    internal bool Supported => (Revision, Page, Usage, Input, Output, Feature) == (0x1601, 0xff00, 1, 65, 65, 9);
    internal string Description => $"374A:B101 · rév. {Revision:X4} · usage {Page:X4}/{Usage:X4} · rapports {Input}/{Output}/{Feature} octets";
}

internal sealed class WindowsHid : ICoolerTransport, IDisposable
{
    private const string Prefix = @"\\?\hid#vid_374a&pid_b101";
    private readonly SafeFileHandle handle;

    internal WindowsHid(HidDevice target)
    {
        if (!target.Supported) throw new IOException("Révision ou descripteur HID non pris en charge.");
        handle = Open(target.Path, 0xc0000000);
        if (handle.IsInvalid || Inspect(handle, target.Path) != target)
        {
            handle.Dispose();
            throw new IOException("Impossible d’ouvrir l’interface HID vérifiée. Ferme Myth.Cool et relance la détection.");
        }
    }

    internal static IReadOnlyList<HidDevice> Find()
    {
        HidD_GetHidGuid(out var guid);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (CM_Get_Device_Interface_List_Size(out uint size, ref guid, null, 0) != 0 || size > 524288)
                throw new IOException("Windows n’a pas pu énumérer les interfaces HID.");
            var list = new char[size];
            uint result = CM_Get_Device_Interface_List(ref guid, null, list, size, 0);
            if (result == 0x1a) continue;
            if (result != 0) throw new IOException($"Énumération HID interrompue (code {result:X}).");

            var devices = new List<HidDevice>();
            foreach (var path in new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
                using var candidate = Open(path, 0);
                if (Inspect(candidate, path) is { } device) devices.Add(device);
            }
            return devices;
        }
        throw new IOException("Les interfaces USB changent pendant la détection.");
    }

    private static HidDevice? Inspect(SafeFileHandle candidate, string path)
    {
        var attributes = new HidAttributes { Size = Marshal.SizeOf<HidAttributes>() };
        if (candidate.IsInvalid || !HidD_GetAttributes(candidate, ref attributes) ||
            attributes.Vendor != 0x374a || attributes.Product != 0xb101 ||
            !HidD_GetPreparsedData(candidate, out var data)) return null;
        try
        {
            if (HidP_GetCaps(data, out var caps) != 0x00110000) return null;
            return new(path, attributes.Revision, caps.UsagePage, caps.Usage, caps.Input, caps.Output, caps.Feature);
        }
        finally { HidD_FreePreparsedData(data); }
    }

    public CoolerState Read()
    {
        Transfer(CoolerState.StatusQuery(), write: true, "demande d’état");
        Thread.Sleep(15);
        var report = new byte[9];
        Transfer(report, write: false, "lecture de l’état");
        return CoolerState.Parse(report);
    }

    public void Write(byte[] report) => Transfer(report, write: true, "réglage de l’éclairage");

    private void Transfer(byte[] report, bool write, string operation)
    {
        using var thread = OpenThread(1, false, GetCurrentThreadId());
        if (thread.IsInvalid) throw new IOException("Impossible de préparer le délai maximal USB.");
        var timeout = new System.Threading.Timer(_ => CancelSynchronousIo(thread), null, 1000, 100);
        bool success;
        int error;
        try
        {
            success = write ? HidD_SetFeature(handle, report, report.Length) : HidD_GetFeature(handle, report, report.Length);
            error = Marshal.GetLastWin32Error();
        }
        finally
        {
            // Complete the callback before this thread can start another transfer.
            timeout.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        if (!success) throw new Win32Exception(error, $"Échec HID pendant l’opération « {operation} » (erreur Windows {error}).");
    }

    public void Dispose() => handle.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct HidAttributes
    {
        internal int Size;
        internal ushort Vendor, Product, Revision;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct HidCaps
    {
        internal ushort Usage, UsagePage, Input, Output, Feature;
    }

    private static SafeFileHandle Open(string path, uint access) => CreateFile(path, access, 3, 0, 3, 0, 0);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeWaitHandle OpenThread(uint access, bool inherit, uint threadId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelSynchronousIo(SafeWaitHandle thread);
    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List_Size(out uint size, ref Guid guid, string? device, uint flags);
    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List(ref Guid guid, string? device, [Out] char[] list,
        uint size, uint flags);
    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HidAttributes attributes);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out nint data);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(nint data, out HidCaps caps);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, [In] byte[] report, int length);
}
