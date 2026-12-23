using System.Diagnostics;

namespace LlanoEnhanced;

internal sealed partial class ControllerForm : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 450 };
    private readonly Telemetry telemetry = new();
    private readonly LightProfile[] profiles;
    private readonly bool background;
    private TaskCompletionSource? operation;
    private HidDevice? device;
    private WindowsHid? connection;
    private LightingSession? lighting;
    private FanSession? fan;
    private PlaybackAudio? playback;
    private ScreenSampler? screen;
    private Effect? inputMode;
    private Lighting? lastSent;
    private PaletteColor lastColor = PaletteColor.Blue;
    private long lastFanPoll, lastProfilePoll, lastLightCheck;
    private long lastAudioRender;
    private MusicLight music = new();
    private int activeProfile, preferredProfile;
    private string audioOutputId, captureOutputId = "";
    private int audioOutputRevision, captureOutputRevision;
    private bool previewing, configuring, quitting, allowClose;

    internal ControllerForm(bool background)
    {
        this.background = background;
        var preferences = Preferences.Load(out string? error);
        profiles = preferences.Profiles!;
        activeProfile = preferredProfile = preferences.Profile;
        audioOutputId = preferences.AudioOutputId;
        BuildUi();
        autoProfiles.Checked = preferences.AutoProfiles;
        autoLight.Checked = preferences.AutoLight;
        startup.Checked = WindowsStartup.IsEnabled();
        fanMin.Value = preferences.FanQuiet;
        fanMax.Value = preferences.FanMax;
        fanStartDegrees.Value = preferences.FanStartDegrees;
        fanFullDegrees.Value = preferences.FanFullDegrees;
        fanCurveView.UpdateCurve(CurrentFanCurve, null);
        RefreshAudioOutputs();
        ShowProfile(activeProfile);
        WireEvents();
        if (error is not null) usbStatus.Text = error;
        RefreshControls();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (background)
        {
            Hide();
            Opacity = 1;
        }
        timer.Start();
        await Run(Detect, usbStatus);
        if (device is not null && autoLight.Checked && !quitting) await Run(StartLighting, usbStatus);
    }

    internal void ShowWindow()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void WireEvents()
    {
        Shown += (_, _) => tray.Visible = true;
        FormClosing += (_, e) =>
        {
            if (allowClose || e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = true;
            Hide();
        };
        tray.DoubleClick += (_, _) => ShowWindow();
        trayOpen.Click += (_, _) => ShowWindow();
        trayLight.Click += async (_, _) => await ToggleLight();
        trayFan.Click += async (_, _) => await Run(StopFan, fanStatus);
        trayQuit.Click += async (_, _) => await Quit();
        hide.Click += (_, _) => Hide();
        exit.Click += async (_, _) => await Quit();
        detect.Click += async (_, _) => await Run(Detect, usbStatus);
        pulse.Click += async (_, _) => await Run(TestLight, usbStatus);
        apply.Click += async (_, _) => await ToggleLight();
        preview.Click += async (_, _) => await Run(TogglePreview, usbStatus);
        fanButton.Click += async (_, _) => await Run(fan is null ? StartFan : StopFan, fanStatus);

        profile.SelectedIndexChanged += (_, _) =>
        {
            if (configuring) return;
            preferredProfile = profile.SelectedIndex;
            ShowProfile(preferredProfile);
            QueueSave();
        };
        foreach (var combo in new[] { effect, palette })
            combo.SelectedIndexChanged += (_, _) => ProfileEdited();
        foreach (var field in new[] { maximum, minimum, sensitivity, threshold, release, speed })
            field.ValueChanged += (_, _) => ProfileEdited();
        program.TextChanged += (_, _) => ProfileEdited();
        autoLight.CheckedChanged += (_, _) => QueueSave();
        refreshAudio.Click += (_, _) => RefreshAudioOutputs();
        audioOutput.SelectedIndexChanged += (_, _) =>
        {
            if (configuring || audioOutput.SelectedItem is not AudioOutput selected) return;
            audioOutputId = selected.Id;
            audioOutputRevision++;
            QueueSave();
        };
        autoProfiles.CheckedChanged += (_, _) =>
        {
            if (!autoProfiles.Checked) ShowProfile(preferredProfile);
            QueueSave();
        };
        fanMin.ValueChanged += (_, _) =>
        {
            if (fanMin.Value > fanMax.Value) fanMax.Value = fanMin.Value;
            FanCurveEdited();
        };
        fanMax.ValueChanged += (_, _) =>
        {
            if (fanMax.Value < fanMin.Value) fanMin.Value = fanMax.Value;
            FanCurveEdited();
        };
        fanStartDegrees.ValueChanged += (_, _) =>
        {
            if (fanStartDegrees.Value + 5 > fanFullDegrees.Value)
                fanFullDegrees.Value = fanStartDegrees.Value + 5;
            FanCurveEdited();
        };
        fanFullDegrees.ValueChanged += (_, _) =>
        {
            if (fanFullDegrees.Value - 5 < fanStartDegrees.Value)
                fanStartDegrees.Value = fanFullDegrees.Value - 5;
            FanCurveEdited();
        };
        startup.CheckedChanged += (_, _) =>
        {
            if (configuring) return;
            try { WindowsStartup.Set(startup.Checked); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                configuring = true;
                startup.Checked = !startup.Checked;
                configuring = false;
                usbStatus.Text = "Démarrage Windows. " + error.Message;
            }
        };
        saveTimer.Tick += (_, _) => SaveNow();
        timer.Tick += async (_, _) =>
        {
            if (operation is null && !quitting) await Run(Tick, usbStatus, refresh: false);
        };
    }

    private async Task Run(Func<Task> action, Control status, bool refresh = true)
    {
        while (operation is { } pending) await pending.Task;
        if (quitting) return;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        operation = completion;
        if (refresh) RefreshControls();
        try { await action(); }
        catch (Exception error) { Report(status, error.Message); }
        finally
        {
            operation = null;
            completion.SetResult();
            RefreshControls();
        }
    }

    private async Task Tick()
    {
        UpdateProfileForForeground();
        bool fanTransfer = false;
        if ((fan is not null || tabs.SelectedIndex == 1) &&
            (lastFanPoll == 0 || Stopwatch.GetElapsedTime(lastFanPoll).TotalSeconds >= 1))
        {
            lastFanPoll = Stopwatch.GetTimestamp();
            var temperature = telemetry.ReadTemperature();
            ShowTelemetry(temperature);
            if (fan is not null)
            {
                fanTransfer = true;
                try { await UpdateFan(temperature); }
                catch (Exception error)
                {
                    string cleanup = await TryStop(StopFan);
                    Report(fanStatus, error.Message + cleanup);
                }
            }
        }

        if (!previewing && lighting is null) return;
        try { await RenderEffect(fanTransfer); }
        catch (Exception error)
        {
            string cleanup = await TryStop(StopLighting);
            if (previewing)
            {
                previewing = false;
                ReleaseInputs();
            }
            Report(usbStatus, error.Message + cleanup);
        }
    }

    private async Task Detect()
    {
        if (lighting is not null || fan is not null) return;
        var devices = await Task.Run(WindowsHid.Find);
        var matches = devices.Where(candidate => candidate.Supported).ToArray();
        device = matches.Length == 1 ? matches[0] : null;
        if (device is not { } target)
        {
            usbStatus.Text = matches.Length > 1 ? "Plusieurs interfaces compatibles. Branche un seul Llano."
                : devices.Count == 0 ? "Llano introuvable. Vérifie le câble USB de données."
                : "Interface détectée, révision ou format non pris en charge." + Environment.NewLine +
                    string.Join(Environment.NewLine, devices.Select(candidate => candidate.Description));
            return;
        }

        try
        {
            var state = await Task.Run(() =>
            {
                using var transport = new WindowsHid(target);
                return transport.Read();
            });
            usbStatus.Text = string.Join(Environment.NewLine, target.Description, StateLine(state),
                state.Powered ? "Prêt à appliquer un effet." : "Allume le Llano avant d’appliquer un effet.");
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            usbStatus.Text = string.Join(Environment.NewLine, target.Description, error.Message);
        }
    }

    private async Task<HidDevice> RequireDevice()
    {
        if (device is null) await Detect();
        return device ?? throw new IOException(usbStatus.Text);
    }

    private async Task<WindowsHid> OpenConnection()
    {
        if (connection is not null) return connection;
        var target = await RequireDevice();
        try
        {
            connection = await Task.Run(() => new WindowsHid(target));
            return connection;
        }
        catch
        {
            device = null;
            throw;
        }
    }

    private void CloseIdleConnection()
    {
        if (lighting is not null || fan is not null) return;
        connection?.Dispose();
        connection = null;
    }

    private Task ToggleLight() => Run(lighting is null ? StartLighting : StopLighting, usbStatus);

    private async Task StartLighting()
    {
        if (lighting is not null) return;
        var transport = await OpenConnection();
        lighting = new(transport);
        lastSent = null;
        lastLightCheck = 0;
        lastColor = profiles[activeProfile].Color;
        inputMode = null;
        try
        {
            await RenderEffect(skipUsb: false);
            usbStatus.Text = profiles[activeProfile].Mode == Effect.Temperature && lastSent is null
                ? "En attente d’un capteur de température LibreHardwareMonitor."
                : "Éclairage actif sur le Llano.";
        }
        catch (Exception error)
        {
            string cleanup = await TryStop(StopLighting);
            throw new IOException(error.Message + cleanup, error);
        }
    }

    private async Task StopLighting()
    {
        var active = lighting;
        lighting = null;
        lastSent = null;
        try
        {
            if (active is not null)
            {
                await Task.Run(active.Restore);
                usbStatus.Text = "Effet arrêté. Éclairage initial restauré.";
            }
        }
        catch
        {
            device = null;
            throw;
        }
        finally
        {
            CloseIdleConnection();
            if (!previewing) ReleaseInputs();
            RefreshControls();
        }
    }

    private Task TogglePreview()
    {
        previewing = !previewing;
        if (!previewing && lighting is null) ReleaseInputs();
        return Task.CompletedTask;
    }

    private static bool UsesAudio(Effect mode) => mode is Effect.Bass or Effect.Vocal or Effect.Mixed or Effect.Spectrum;

    private void PrepareInputs(Effect mode, PaletteColor color)
    {
        bool outputChanged = captureOutputId != audioOutputId || captureOutputRevision != audioOutputRevision;
        if (inputMode == mode && (!UsesAudio(mode) || !outputChanged)) return;
        if (outputChanged)
        {
            playback?.Dispose();
            playback = null;
        }
        if (!UsesAudio(mode))
        {
            playback?.Dispose();
            playback = null;
        }
        else
        {
            playback ??= new PlaybackAudio(audioOutputId);
            captureOutputId = audioOutputId;
            captureOutputRevision = audioOutputRevision;
        }
        if (mode != Effect.Ambient)
        {
            screen?.Dispose();
            screen = null;
        }
        else screen ??= new ScreenSampler();
        lastColor = color;
        music = new MusicLight();
        lastAudioRender = 0;
        inputMode = mode;
    }

    private void ReleaseInputs()
    {
        playback?.Dispose();
        playback = null;
        screen?.Dispose();
        screen = null;
        inputMode = null;
        swatch.BackColor = Canvas;
        live.Text = "Aperçu arrêté";
    }

    private async Task RenderEffect(bool skipUsb)
    {
        var settings = profiles[activeProfile];
        PrepareInputs(settings.Mode, settings.Color);
        var levels = playback?.Levels() ?? default;
        bool dark = false;
        if (screen is { } sampler)
        {
            var previous = lastColor;
            (lastColor, dark) = await Task.Run(() => sampler.Sample(previous));
        }
        else if (settings.Mode != Effect.Spectrum) lastColor = settings.Color;

        string? extra = null;
        bool haveSource = true;
        if (settings.Mode == Effect.Temperature)
        {
            double? temperature = telemetry.ReadTemperature()?.Degrees;
            dark = !temperature.HasValue;
            haveSource = temperature.HasValue;
            if (temperature is double degrees) lastColor = Effects.TemperatureColor(degrees);
            extra = temperature is double value ? $"{value:F0} °C" : "Capteur de température indisponible";
        }
        else if (playback is not null) extra = $"Basses {levels.Bass:P0}   ·   Voix {levels.Vocal:P0}";

        int limit = (int)Math.Round(settings.Maximum * 255 / 100.0);
        byte brightness = settings.Mode == Effect.Off ? (byte)0 : (byte)limit;
        if (UsesAudio(settings.Mode))
        {
            double elapsed = lastAudioRender == 0 ? 0.25 : Stopwatch.GetElapsedTime(lastAudioRender).TotalSeconds;
            lastAudioRender = Stopwatch.GetTimestamp();
            var sample = music.Update(settings.Mode, levels, lastColor, limit, settings.Minimum,
                settings.Sensitivity, settings.Threshold, settings.Release, Math.Max(elapsed, 0.001));
            lastColor = sample.Color;
            brightness = sample.Brightness;
        }
        if (dark) brightness = 0;
        byte mode = settings.Mode switch
        {
            Effect.Breathing => 1,
            Effect.Gradient => 2,
            Effect.Chase => 3,
            _ => brightness == 0 ? (byte)0x80 : (byte)0,
        };

        var rgb = Effects.Swatch(lastColor);
        swatch.BackColor = Color.FromArgb(rgb.R * brightness / 255, rgb.G * brightness / 255, rgb.B * brightness / 255);
        live.Text = $"Luminosité {Math.Round(brightness * 100.0 / 255)} %" +
            (extra is null ? "" : "   ·   " + extra);

        if (quitting || skipUsb || !haveSource || lighting is not { } active) return;
        var next = new Lighting(mode, lastColor, (byte)(3 - settings.Speed), brightness);
        int delta = UsesAudio(settings.Mode) ? 3 : 1;
        if (lastSent is { } previousLighting && previousLighting.Mode == next.Mode && previousLighting.Color == next.Color &&
            previousLighting.AnimationSpeed == next.AnimationSpeed && Math.Abs(previousLighting.Brightness - brightness) < delta)
        {
            if (Stopwatch.GetElapsedTime(lastLightCheck).TotalSeconds >= 3)
            {
                await Task.Run(() => active.Apply(current => current));
                lastLightCheck = Stopwatch.GetTimestamp();
            }
            return;
        }
        await Task.Run(() => active.Apply(current => next.Mode switch
        {
            0x80 => current with { Mode = (byte)(current.Mode | 0x80) },
            2 or 3 => next with { Color = current.Color },
            _ => next,
        }));
        lastSent = next;
        lastLightCheck = Stopwatch.GetTimestamp();
        if (usbStatus.Text.StartsWith("En attente", StringComparison.Ordinal))
            usbStatus.Text = "Éclairage actif sur le Llano.";
    }

    private async Task StartFan()
    {
        if (fan is not null) return;
        fanStatus.Text = "Recherche d’un capteur de température…";
        var temperature = await telemetry.WaitForTemperature();
        ShowTelemetry(temperature);
        if (temperature is null)
            throw new IOException("Aucune température disponible. Ouvre LibreHardwareMonitor pour publier un capteur CPU ou GPU.");
        var transport = await OpenConnection();
        var active = new FanSession(transport);
        fan = active;
        try
        {
            byte target = CurrentFanCurve.Target(temperature.Degrees);
            if (!await Task.Run(() => active.Start(target))) throw new IOException("Le Llano a conservé le contrôle du ventilateur.");
            fanStatus.Text = $"Ventilation automatique active · consigne initiale {target} %.";
            lastFanPoll = Stopwatch.GetTimestamp();
        }
        catch (Exception error)
        {
            string cleanup = await TryStop(StopFan);
            throw new IOException(error.Message + cleanup, error);
        }
    }

    private async Task UpdateFan(TemperatureReading? temperature)
    {
        if (fan is not { } active) return;
        if (temperature is null)
            throw new IOException("Température indisponible. Ventilation automatique arrêtée.");
        byte desired = CurrentFanCurve.Target(temperature.Degrees);
        if (!await Task.Run(() => active.Update(desired)))
        {
            fan = null;
            CloseIdleConnection();
            Report(fanStatus, "Ventilation automatique arrêtée. Le Llano a repris la main.");
            RefreshControls();
            return;
        }
        fanStatus.Text = $"Ventilation automatique · cible {desired} % à {temperature.Degrees:F0} °C.";
    }

    private FanCurve CurrentFanCurve => new FanCurve(fanMin.Value, fanMax.Value,
        fanStartDegrees.Value, fanFullDegrees.Value).Normalized();

    private void FanCurveEdited()
    {
        ShowTelemetry(telemetry.ReadTemperature());
        QueueSave();
    }

    private async Task StopFan()
    {
        var active = fan;
        fan = null;
        try
        {
            if (active is not null)
            {
                bool restored = await Task.Run(active.Restore);
                fanStatus.Text = restored
                    ? "Ventilation auto arrêtée. Consigne initiale restaurée. Tourne la molette pour reprendre la main."
                    : "Ventilation auto arrêtée. Le Llano a repris la main.";
            }
        }
        finally
        {
            CloseIdleConnection();
            RefreshControls();
        }
    }

    private void ShowTelemetry(TemperatureReading? temperature)
    {
        fanSensors.Text = temperature is { } reading ? $"{reading.Degrees:F0} °C   ·   {reading.Source}" :
            "Température indisponible. Capteur CPU ou GPU requis.";
        fanCurveView.UpdateCurve(CurrentFanCurve, temperature?.Degrees);
    }

    private void UpdateProfileForForeground()
    {
        if (!autoProfiles.Checked || lastProfilePoll != 0 && Stopwatch.GetElapsedTime(lastProfilePoll).TotalSeconds < 2)
            return;
        lastProfilePoll = Stopwatch.GetTimestamp();
        var foreground = Telemetry.ForegroundProgram();
        if (foreground is null) return;
        int match = Array.FindIndex(profiles, candidate => string.Equals(candidate.Program, foreground, StringComparison.OrdinalIgnoreCase));
        int next = match < 0 ? preferredProfile : match;
        if (next != activeProfile) ShowProfile(next);
    }

    private void ShowProfile(int slot)
    {
        configuring = true;
        activeProfile = slot;
        var settings = profiles[slot];
        profile.SelectedIndex = slot;
        effect.SelectedIndex = (int)settings.Mode;
        palette.SelectedIndex = (int)settings.Color;
        maximum.Value = settings.Maximum;
        sensitivity.Value = settings.Sensitivity;
        minimum.Value = settings.Minimum;
        threshold.Value = settings.Threshold;
        release.Value = settings.Release;
        speed.Value = settings.Speed;
        program.Text = settings.Program;
        configuring = false;
        RefreshControls();
    }

    private void ProfileEdited()
    {
        if (configuring) return;
        string application = program.Text.Trim();
        if (application.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) application = application[..^4];
        profiles[activeProfile] = new((Effect)effect.SelectedIndex, (PaletteColor)palette.SelectedIndex,
            maximum.Value, sensitivity.Value, minimum.Value, threshold.Value, release.Value, speed.Value, application);
        RefreshControls();
        QueueSave();
    }

    private void QueueSave()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void RefreshAudioOutputs()
    {
        configuring = true;
        try
        {
            var outputs = AudioOutput.Available().ToList();
            if (!outputs.Any(output => output.Id == audioOutputId))
                outputs.Add(new(audioOutputId, "Sortie enregistrée indisponible"));
            audioOutput.Items.Clear();
            audioOutput.Items.AddRange(outputs.Cast<object>().ToArray());
            audioOutput.SelectedIndex = outputs.FindIndex(output => output.Id == audioOutputId);
            audioOutputRevision++;
        }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Report(usbStatus, "Impossible de lister les sorties audio Windows. " + error.Message);
        }
        finally { configuring = false; }
    }

    private void SaveNow()
    {
        saveTimer.Stop();
        try
        {
            new Preferences(profiles, preferredProfile, autoProfiles.Checked, autoLight.Checked,
                fanMin.Value, fanMax.Value, audioOutputId, fanStartDegrees.Value, fanFullDegrees.Value).Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Report(usbStatus, "Réglages non enregistrés. " + error.Message);
        }
    }

    private async Task Quit()
    {
        if (quitting) return;
        quitting = true;
        timer.Stop();
        while (operation is { } pending) await pending.Task;
        string fanError = await TryStop(StopFan);
        string lightError = await TryStop(StopLighting);
        ReleaseInputs();
        SaveNow();
        if (fanError.Length > 0 || lightError.Length > 0)
            MessageBox.Show(this, (fanError + lightError).Trim(), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        tray.Dispose();
        trayMenu.Dispose();
        hints.Dispose();
        timer.Dispose();
        saveTimer.Dispose();
        allowClose = true;
        Close();
    }

    private void Report(Control status, string message)
    {
        status.Text = message;
        if (!Visible) tray.ShowBalloonTip(4000, "Llano Enhanced", message, ToolTipIcon.Info);
    }

    private static async Task<string> TryStop(Func<Task> stop)
    {
        try { await stop(); return ""; }
        catch (Exception error) { return Environment.NewLine + "Restauration USB. " + error.Message; }
    }

    private static string StateLine(CoolerState state) =>
        $"Consigne ventilateur {state.FanSetting} % · " +
        (state.Powered ? state.PhysicalControl ? "contrôle physique" : "contrôle PC" : "appareil éteint");
}
