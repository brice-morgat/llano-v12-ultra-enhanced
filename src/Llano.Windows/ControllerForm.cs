using System.Diagnostics;

namespace LlanoEnhanced;

internal sealed class ControllerForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(17, 21, 28);
    private static readonly Color Surface = Color.FromArgb(27, 33, 43);
    private static readonly Color Muted = Color.FromArgb(174, 188, 206);
    private static readonly Color Accent = Color.FromArgb(153, 222, 181);
    private readonly ComboBox effect = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly TrackBar maximum = new() { Minimum = 15, Maximum = 100, Value = 50, TickFrequency = 25, Width = 250 };
    private readonly TrackBar sensitivity = new() { Minimum = 1, Maximum = 24, Value = 8, TickFrequency = 4, Width = 250 };
    private readonly Label output = new() { AutoSize = true, ForeColor = Muted, Text = "Aperçu arrêté" };
    private readonly Panel swatch = new() { Width = 500, Height = 50, BackColor = Canvas, Margin = new(0, 7, 0, 7) };
    private readonly TextBox report = new()
    {
        Multiline = true, ReadOnly = true, Width = 570, Height = 78, ScrollBars = ScrollBars.Vertical,
        BackColor = Canvas, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
        Text = "Branche le Llano, ferme Myth.Cool, puis lance la détection.",
    };
    private readonly Button preview = ButtonFor("Démarrer l’aperçu");
    private readonly Button detect = ButtonFor("Détecter le Llano");
    private readonly Button pulse = ButtonFor("Tester l’éclairage");
    private readonly Button hardware = ButtonFor("Activer sur le Llano");
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private TaskCompletionSource? operation;
    private bool running, qualified, closePending, allowClose;
    private HidDevice? device;
    private WindowsHid? connection;
    private LightingSession? session;
    private PlaybackAudio? playback;
    private ScreenSampler? screen;
    private PaletteColor color = PaletteColor.Blue;
    private (PaletteColor Color, byte Brightness)? sent;
    private double filteredBrightness;

    public ControllerForm()
    {
        Text = "Llano V12 Ultra Enhanced 0.1.1";
        Font = new("Segoe UI", 10);
        BackColor = Canvas;
        ForeColor = Color.White;
        ClientSize = new(680, 692);
        MinimumSize = new(620, 530);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new(24, 16, 16, 10),
        };
        Controls.Add(layout);

        var headline = LabelFor("Llano V12 Ultra Enhanced", 22, Color.White);
        headline.Font = new("Segoe UI", 22, FontStyle.Bold);
        layout.Controls.Add(headline);
        layout.Controls.Add(LabelFor("Éclairage du refroidisseur · prototype Windows", 10, Muted));

        effect.Items.AddRange(["Ambient Light", "Music Light · Basses", "Music Light · Voix", "Hybride"]);
        effect.SelectedIndex = 0;
        var settings = Section("Effet et aperçu");
        settings.Controls.Add(Row(effect, preview));
        settings.Controls.Add(Row(LabelFor("Luminosité maximale", 10, Muted), maximum));
        settings.Controls.Add(Row(LabelFor("Sensibilité audio", 10, Muted), sensitivity));
        settings.Controls.Add(swatch);
        settings.Controls.Add(output);
        layout.Controls.Add(settings);

        var usb = Section("Refroidisseur USB");
        usb.Controls.Add(Row(detect, pulse, hardware));
        usb.Controls.Add(report);
        layout.Controls.Add(usb);
        layout.Resize += (_, _) =>
        {
            int width = Math.Max(445, layout.ClientSize.Width - layout.Padding.Horizontal - 28);
            settings.Width = usb.Width = width;
            swatch.Width = report.Width = width - 32;
        };

        effect.SelectedIndexChanged += (_, _) => RefreshButtons();
        preview.Click += async (_, _) => await Guarded(running ? StopPreview : StartPreview);
        detect.Click += async (_, _) => await Guarded(Detect);
        pulse.Click += async (_, _) => await Guarded(TestLight);
        hardware.Click += async (_, _) => await Guarded(session is null ? Connect : Disconnect);
        timer.Tick += async (_, _) => { if (operation is null && running) await Guarded(UpdatePreview, isTick: true); };
        FormClosing += OnWindowClosing;
        RefreshButtons();
    }

    private Effect Mode => (Effect)effect.SelectedIndex;

    private async Task Guarded(Func<Task> action, bool isTick = false)
    {
        while (operation is { } pending)
        {
            if (isTick) return;
            await pending.Task;
            if (closePending) return;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        operation = completion;
        if (!isTick) RefreshButtons();
        try { await action(); }
        catch (Exception error)
        {
            qualified = false;
            string message = error.Message;
            try { await StopPreview(); }
            catch (Exception restoreError) { message += Environment.NewLine + restoreError.Message; }
            report.Text = message;
        }
        finally
        {
            operation = null;
            completion.SetResult();
            RefreshButtons();
            if (closePending && !IsDisposed) BeginInvoke(Close);
        }
    }

    private Task StartPreview()
    {
        if (Mode != Effect.Ambient) playback = new PlaybackAudio();
        if (Mode is Effect.Ambient or Effect.Hybrid) screen = new ScreenSampler();
        running = true;
        color = Mode == Effect.Vocal ? PaletteColor.Purple : PaletteColor.Blue;
        filteredBrightness = 0;
        timer.Start();
        return Task.CompletedTask;
    }

    private async Task StopPreview()
    {
        timer.Stop();
        running = false;
        try { await Disconnect(); }
        finally
        {
            playback?.Dispose();
            playback = null;
            screen?.Dispose();
            screen = null;
            swatch.BackColor = Canvas;
            output.Text = "Aperçu arrêté";
        }
    }

    private async Task Detect()
    {
        device = null;
        qualified = false;
        var devices = await Task.Run(WindowsHid.Find);
        var matches = devices.Where(candidate => candidate.Supported).ToArray();
        if (matches.Length != 1)
        {
            report.Text = matches.Length > 1 ? "Plusieurs interfaces compatibles. Branche un seul Llano."
                : devices.Count == 0 ? "Llano introuvable. Vérifie le câble USB de données."
                : "Interface détectée, révision ou format non pris en charge." + Environment.NewLine +
                    string.Join(Environment.NewLine, devices.Select(candidate => candidate.Description));
            return;
        }

        var target = matches[0];
        device = target;
        try
        {
            var state = await Task.Run(() =>
            {
                using var transport = new WindowsHid(target);
                return transport.Read();
            });
            string instruction = state.Powered ? "Prêt pour le test d’éclairage." : "Allume le Llano avant le test.";
            report.Text = string.Join(Environment.NewLine, target.Description, StateLine(state), instruction);
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            report.Text = string.Join(Environment.NewLine, target.Description, error.Message);
        }
    }

    private async Task TestLight()
    {
        if (device is not { } target) return;
        qualified = false;
        report.Text = "Essai d’éclairage en cours. Observe la vitesse sur l’afficheur du Llano.";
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
        qualified = true;
        report.Text = $"Confirmations USB · couleur {readings.colorMs:F0} ms · luminosité {readings.brightnessMs:F0} ms" +
            Environment.NewLine + "Éclairage restauré. Vérifie aussi la vitesse affichée." +
            Environment.NewLine + StateLine(readings.final);
    }

    private async Task Connect()
    {
        if (!running || !qualified || device is not { } target) return;
        connection = await Task.Run(() => new WindowsHid(target));
        session = new(connection);
        sent = null;
        report.Text = "Effet actif sur le Llano. L’arrêt restaure l’éclairage initial si le contrôleur en a toujours la main.";
    }

    private async Task Disconnect()
    {
        if (session is not { } active) return;
        session = null;
        try
        {
            await Task.Run(active.Restore);
            report.Text = "Effet USB arrêté. Éclairage initial vérifié.";
        }
        finally
        {
            connection?.Dispose();
            connection = null;
        }
    }

    private async Task UpdatePreview()
    {
        var currentMode = Mode;
        var sampler = screen;
        var previousColor = color;
        if (sampler is not null) color = await Task.Run(() => sampler.Color(previousColor));
        var levels = playback?.Levels() ?? default;
        byte limit = (byte)(maximum.Value * 255 / 100);
        byte target = Effects.Brightness(currentMode, levels, limit, sensitivity.Value);
        filteredBrightness = target >= filteredBrightness ? target : 0.4 * filteredBrightness + 0.6 * target;
        byte brightness = (byte)Math.Round(Math.Min(limit, filteredBrightness));
        var rgb = Effects.Swatch(color);
        swatch.BackColor = Color.FromArgb(rgb.R * brightness / 255, rgb.G * brightness / 255, rgb.B * brightness / 255);
        output.Text = $"Luminosité {Math.Round(brightness * 100.0 / 255)} %";
        if (playback is not null)
            output.Text += $"   ·   Basses {levels.Bass:P0}   ·   Voix {levels.Vocal:P0}";

        if (closePending || session is not { } active ||
            sent is { } last && last.Color == color && Math.Abs(last.Brightness - brightness) < 10) return;

        var selectedColor = color;
        await Task.Run(() => active.Apply(lighting => lighting.Solid(selectedColor, brightness)));
        sent = (color, brightness);
    }

    private async void OnWindowClosing(object? sender, FormClosingEventArgs args)
    {
        if (allowClose) return;
        args.Cancel = true;
        timer.Stop();
        if (operation is not null)
        {
            closePending = true;
            return;
        }
        closePending = false;
        await Guarded(StopPreview);
        timer.Dispose();
        allowClose = true;
        BeginInvoke(Close);
    }

    private void RefreshButtons()
    {
        preview.Text = running ? "Arrêter l’aperçu" : "Démarrer l’aperçu";
        hardware.Text = session is null ? "Activer sur le Llano" : "Arrêter l’effet USB";
        bool available = operation is null;
        preview.Enabled = available;
        effect.Enabled = !running && available;
        sensitivity.Enabled = Mode != Effect.Ambient;
        detect.Enabled = available && session is null;
        pulse.Enabled = available && session is null && device is not null;
        hardware.Enabled = available && (session is not null || running && qualified);
    }

    private static string StateLine(CoolerState state) =>
        $"Consigne ventilateur {state.FanSetting} % · " +
        (state.Powered ? state.PhysicalControl ? "contrôle physique" : "contrôle PC" : "appareil éteint");

    private static FlowLayoutPanel Section(string title)
    {
        var panel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(12),
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Surface,
            Margin = new(0, 12, 0, 0), MinimumSize = new(535, 0),
        };
        panel.Controls.Add(LabelFor(title, 14, Accent));
        return panel;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 5, 0, 0) };
        row.Controls.AddRange(controls);
        return row;
    }

    private static Label LabelFor(string text, int size, Color foreground) =>
        new() { Text = text, AutoSize = true, Font = new("Segoe UI", size), ForeColor = foreground, Margin = new(0, 4, 8, 3) };

    private static Button ButtonFor(string text)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, MinimumSize = new(145, 34), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(41, 54, 65), ForeColor = Color.White, Margin = new(0, 0, 6, 3),
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(77, 102, 117);
        return button;
    }
}
