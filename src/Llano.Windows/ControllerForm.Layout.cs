namespace LlanoEnhanced;

internal sealed partial class ControllerForm
{
    private static readonly Color Canvas = Color.FromArgb(13, 19, 29);
    private static readonly Color Surface = Color.FromArgb(24, 34, 48);
    private static readonly Color Muted = Color.FromArgb(185, 198, 215);
    private static readonly Color Accent = Color.FromArgb(130, 230, 196);
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed,
        SizeMode = TabSizeMode.Fixed, ItemSize = new Size(125, 35) };
    private readonly ComboBox profile = Choice("Bureau", "Jeux", "Musique");
    private readonly ComboBox effect = Choice("Ambient Light", "Music Light · Basses", "Music Light · Voix", "Music Light · Mixte",
        "Spectre audio", "Couleur fixe", "Respiration", "Dégradé", "Poursuite", "Éteint", "Température");
    private readonly ComboBox palette = Choice("Rouge", "Bleu", "Vert", "Violet", "Orange");
    private readonly ComboBox audioOutput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440 };
    private readonly Button refreshAudio = ButtonFor("Actualiser");
    private readonly ToolTip hints = new() { InitialDelay = 350, ReshowDelay = 150, AutoPopDelay = 15000 };
    private SettingSlider maximum = null!, minimum = null!, sensitivity = null!, threshold = null!,
        release = null!, speed = null!, fanMin = null!, fanMax = null!, fanStartDegrees = null!, fanFullDegrees = null!;
    private readonly FanCurveView fanCurveView = new();
    private readonly TextBox program = new() { Width = 170, MaxLength = 100, PlaceholderText = "Ex. Spotify.exe" };
    private readonly CheckBox startup = Check("Ouvrir Llano Enhanced à la connexion Windows");
    private readonly CheckBox autoLight = Check("Appliquer l’éclairage au lancement de l’application");
    private readonly CheckBox autoProfiles = Check("Choisir le profil selon l’application au premier plan");
    private readonly Label live = Caption("Aperçu arrêté");
    private readonly Label fanSensors = Caption("Lecture de la température…");
    private readonly Panel swatch = new() { Width = 520, Height = 50, BackColor = Canvas, Margin = new(0, 5, 0, 5) };
    private readonly TextBox usbStatus = StatusBox("Recherche du Llano…");
    private readonly TextBox fanStatus = StatusBox("Ventilation automatique arrêtée.");
    private readonly Button apply = ButtonFor("Appliquer l’effet");
    private readonly Button preview = ButtonFor("Aperçu");
    private readonly Button detect = ButtonFor("Détecter le Llano");
    private readonly Button pulse = ButtonFor("Tester l’éclairage");
    private readonly Button fanButton = ButtonFor("Activer la ventilation auto");
    private readonly Button hide = ButtonFor("Masquer");
    private readonly Button exit = ButtonFor("Quitter");
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem trayOpen = new("Ouvrir Llano Enhanced");
    private readonly ToolStripMenuItem trayLight = new("Appliquer l’effet");
    private readonly ToolStripMenuItem trayFan = new("Arrêter la ventilation auto");
    private readonly ToolStripMenuItem trayQuit = new("Quitter");
    private readonly NotifyIcon tray = new() { Text = "Llano Enhanced", Icon = SystemIcons.Application };

    private void BuildUi()
    {
        Text = "Llano V12 Ultra Enhanced 1.1";
        Icon = SystemIcons.Application;
        Font = new("Segoe UI", 10);
        BackColor = Canvas;
        ForeColor = Color.White;
        ClientSize = new(760, 690);
        MinimumSize = new(650, 540);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        if (background) Opacity = 0;

        tabs.DrawItem += DrawTab;
        maximum = new("Luminosité max.", 1, 100, " %", "Plus haut : pics et effets fixes plus lumineux. Plus bas : lumière plus discrète.", hints);
        minimum = new("Luminosité au repos", 0, 100, " %", "Pourcentage du plafond de luminosité. Plus haut : les LED restent plus lumineuses entre les sons. À 0 %, elles peuvent s’éteindre.", hints);
        sensitivity = new("Sensibilité audio", 1, 24, "", "Plus haut : les sons faibles déclenchent plus facilement l’effet. Plus bas : seuls les passages plus forts ressortent.", hints);
        threshold = new("Seuil audio", 0, 100, "", "Plus haut : ignore davantage les sons faibles et le bruit de fond. Plus bas : réagit dès les premiers sons.", hints);
        release = new("Retour au repos", 10, 100, " %", "Plus haut : la lumière retombe plus vite après un accent. Plus bas : la lumière diminue plus progressivement.", hints);
        speed = new("Vitesse d’animation", 0, 3, "", "Plus haut : respiration, dégradé et poursuite plus rapides. Plus bas : animations plus lentes.", hints);
        fanMin = new("Consigne au repos", 1, 100, " %", "Plus haut : le ventilateur tourne plus vite même à froid. Plus bas : il reste plus discret sous le premier seuil.", hints);
        fanMax = new("Consigne maximale", 1, 100, " %", "Plus haut : refroidissement maximal renforcé. Plus bas : ventilation plafonnée à une vitesse plus discrète.", hints);
        fanStartDegrees = new("Début de montée", 30, 95, " °C", "Plus haut : reste plus longtemps à la consigne de repos. Plus bas : accélère dès une température plus fraîche.", hints);
        fanFullDegrees = new("Pleine consigne", 45, 100, " °C", "Plus haut : atteint la consigne maximale plus tard. Plus bas : atteint la consigne maximale plus tôt.", hints);

        foreach (var action in new[] { apply, fanButton })
        {
            action.BackColor = Accent;
            action.ForeColor = Canvas;
        }

        trayMenu.Items.AddRange([trayOpen, trayLight, trayFan, new ToolStripSeparator(), trayQuit]);
        tray.ContextMenuStrip = trayMenu;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new(20, 10, 20, 12), ColumnCount = 1, RowCount = 3,
        };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        Controls.Add(root);

        var header = Caption("Llano V12 Ultra Enhanced");
        header.ForeColor = Accent;
        header.Font = new("Segoe UI", 23, FontStyle.Bold);
        header.Margin = new(0, 4, 0, 10);
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(tabs, 0, 1);
        root.Controls.Add(Row(detect, hide, exit), 0, 2);

        var lightPage = Page("Éclairage");
        lightPage.Controls.Add(Row(Field("Profil", profile), Field("Effet", effect), Field("Couleur", palette)));
        lightPage.Controls.Add(swatch);
        lightPage.Controls.Add(live);
        lightPage.Controls.Add(Row(apply, preview, pulse));
        lightPage.Controls.Add(Row(maximum, minimum, sensitivity));
        lightPage.Controls.Add(Row(threshold, release, speed));
        lightPage.Controls.Add(usbStatus);

        var fanPage = Page("Ventilation");
        fanPage.Controls.Add(fanSensors);
        fanPage.Controls.Add(fanCurveView);
        fanPage.Controls.Add(Row(fanMin, fanMax, fanStartDegrees));
        fanPage.Controls.Add(Row(fanFullDegrees, fanButton));
        fanPage.Controls.Add(Caption("Tourne la molette du Llano pour reprendre la main."));
        fanPage.Controls.Add(fanStatus);

        var optionsPage = Page("Réglages");
        optionsPage.Controls.Add(startup);
        optionsPage.Controls.Add(autoLight);
        optionsPage.Controls.Add(autoProfiles);
        optionsPage.Controls.Add(Field("Exécutable associé au profil affiché", program));
        optionsPage.Controls.Add(Caption("Sortie écoutée dans les modes musique"));
        optionsPage.Controls.Add(Row(audioOutput, refreshAudio));
        optionsPage.Controls.Add(Caption("Les réglages s’enregistrent automatiquement. Masquer garde les effets actifs."));
    }

    private void RefreshControls()
    {
        bool available = operation is null && !quitting;
        var mode = profiles[activeProfile].Mode;
        apply.Text = lighting is null ? "Appliquer l’effet" : "Arrêter l’effet";
        trayLight.Text = apply.Text;
        trayLight.Enabled = !quitting;
        trayFan.Enabled = fan is not null && !quitting;
        preview.Text = previewing ? "Arrêter l’aperçu" : "Aperçu";
        fanButton.Text = fan is null ? "Activer la ventilation auto" : "Arrêter la ventilation auto";
        apply.Enabled = preview.Enabled = fanButton.Enabled = available;
        pulse.Enabled = available && lighting is null && fan is null && device is not null;
        detect.Enabled = available && lighting is null && fan is null;
        minimum.Enabled = sensitivity.Enabled = threshold.Enabled = release.Enabled = UsesAudio(mode);
        speed.Enabled = mode is Effect.Breathing or Effect.Gradient or Effect.Chase;
        palette.Enabled = mode is Effect.Bass or Effect.Vocal or Effect.Mixed or Effect.Solid or Effect.Breathing;
        maximum.Enabled = mode != Effect.Off;
    }

    private FlowLayoutPanel Page(string title)
    {
        var tab = new TabPage(title) { BackColor = Surface, ForeColor = ForeColor };
        tabs.TabPages.Add(tab);
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new(14),
            AutoScroll = true, WrapContents = false, BackColor = Surface,
        };
        tab.Controls.Add(flow);
        return flow;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 4, 0, 6) };
        row.Controls.AddRange(controls);
        return row;
    }

    private static FlowLayoutPanel Field(string title, Control control)
    {
        var field = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new(0, 0, 8, 0),
        };
        field.Controls.Add(Caption(title));
        field.Controls.Add(control);
        return field;
    }

    private static Label Caption(string text) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new(550, 0), ForeColor = Muted, Margin = new(0, 4, 8, 4),
    };

    private static ComboBox Choice(params string[] values)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Margin = new(0, 0, 0, 2),
            FlatStyle = FlatStyle.Flat, BackColor = Canvas, ForeColor = Color.White };
        combo.Items.AddRange(values);
        return combo;
    }

    private static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new(0, 7, 0, 7) };

    private void DrawTab(object? sender, DrawItemEventArgs e)
    {
        bool selected = e.Index == tabs.SelectedIndex;
        using var backgroundBrush = new SolidBrush(selected ? Surface : Canvas);
        e.Graphics.FillRectangle(backgroundBrush, e.Bounds);
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, Font, e.Bounds,
            selected ? Accent : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (selected)
        {
            using var underline = new Pen(Accent, 2);
            e.Graphics.DrawLine(underline, e.Bounds.Left + 8, e.Bounds.Bottom - 2,
                e.Bounds.Right - 8, e.Bounds.Bottom - 2);
        }
    }

    private static TextBox StatusBox(string text) => new()
    {
        Text = text, Multiline = true, ReadOnly = true, Width = 540, Height = 85, ScrollBars = ScrollBars.Vertical,
        BackColor = Canvas, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
        Margin = new(0, 8, 0, 0),
    };

    private static Button ButtonFor(string text) => new()
    {
        Text = text, AutoSize = true, MinimumSize = new(115, 34), FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(37, 57, 72), ForeColor = Color.White, Margin = new(0, 4, 8, 3),
        UseVisualStyleBackColor = false,
    };
}
