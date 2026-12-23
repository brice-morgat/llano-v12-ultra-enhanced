namespace LlanoEnhanced;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var showExisting = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LlanoEnhanced.Show");
        using var instance = new Mutex(initiallyOwned: true, @"Local\LlanoEnhanced.Instance", out bool firstInstance);
        if (!firstInstance)
        {
            showExisting.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        using var form = new ControllerForm(args.Contains("--background", StringComparer.Ordinal));
        _ = form.Handle;
        var registration = ThreadPool.RegisterWaitForSingleObject(showExisting, (_, _) =>
        {
            if (form.IsHandleCreated && !form.IsDisposed)
                try { form.BeginInvoke(form.ShowWindow); }
                catch (InvalidOperationException) { }
        }, null, Timeout.Infinite, executeOnlyOnce: false);
        try { Application.Run(form); }
        finally { registration.Unregister(null); }
    }
}
