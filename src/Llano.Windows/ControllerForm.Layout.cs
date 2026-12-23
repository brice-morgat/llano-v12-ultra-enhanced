namespace LlanoEnhanced;

internal sealed partial class ControllerForm
{
    private static readonly Color Canvas = Color.FromArgb(17, 21, 28);
    private static readonly Color Surface = Color.FromArgb(27, 33, 43);
    private static readonly Color Muted = Color.FromArgb(185, 198, 215);
    private static readonly Color Accent = Color.FromArgb(153, 222, 181);
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly ComboBox profile = Choice("Bureau", "Jeux", "Musique");
    private readonly ComboBox effect = Choice("Ambient Light", "Music Light · Basses", "Music Light · Voix", "Hybride",
        "Spectre audio", "Couleur fixe", "Respiration", "Dégradé", "Poursuite", "Éteint", "Température");
    private readonly ComboBox palette = Choice("Rouge", "Bleu", "Vert", "Violet", "Orange");
    private readonly ComboBox audioOutput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440 };
    private readonly Button refreshAudio = ButtonFor("Actualiser");
    private readonly NumericUpDown maximum = Number(1, 100);
    private readonly NumericUpDown minimum = Number(0, 100);
    private readonly NumericUpDown sensitivity = Number(1, 24);
    private readonly NumericUpDown threshold = Number(0, 100);
    private readonly NumericUpDown release = Number(10, 100);
    private readonly NumericUpDown speed = Number(0, 3);
    private readonly NumericUpDown fanMin = Number(10, 100);
    private readonly NumericUpDown fanMax = Number(10, 100);
    private readonly TextBox program = new() { Width = 170, MaxLength = 100, PlaceholderText = "Ex. Spotify.exe" };
    private readonly CheckBox startup = Check("Ouvrir Llano Enhanced à la connexion Windows");
    private readonly CheckBox autoLight = Check("Appliquer l’éclairage au lancement de l’application");
    private readonly CheckBox autoProfiles = Check("Choisir le profil selon l’application au premier plan");
    private readonly Label live = Caption("Aperçu arrêté");
    private readonly Label fanSensors = Caption("Mesure de charge CPU…");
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
        Text = "Llano V12 Ultra Enhanced 1.0";
        Icon = SystemIcons.Application;
        Font = new("Segoe UI", 10);
        BackColor = Canvas;
        ForeColor = Color.White;
        ClientSize = new(760, 665);
        MinimumSize = new(650, 540);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        if (background) Opacity = 0;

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
        lightPage.Controls.Add(Row(Field("Luminosité max. (%)", maximum), Field("Repos (% du max.)", minimum),
            Field("Sensibilité audio", sensitivity)));
        lightPage.Controls.Add(Row(Field("Seuil audio", threshold), Field("Retour au repos (%)", release),
            Field("Vitesse animation", speed)));
        lightPage.Controls.Add(swatch);
        lightPage.Controls.Add(live);
        lightPage.Controls.Add(Row(apply, preview, pulse));
        lightPage.Controls.Add(usbStatus);

        var fanPage = Page("Ventilation");
        fanPage.Controls.Add(Caption("La ventilation automatique ajuste la consigne du refroidisseur selon la charge CPU."));
        fanPage.Controls.Add(Caption("Elle tient aussi compte de la température si LibreHardwareMonitor la publie."));
        fanPage.Controls.Add(Row(Field("Consigne minimale (%)", fanMin), Field("Consigne maximale (%)", fanMax)));
        fanPage.Controls.Add(fanSensors);
        fanPage.Controls.Add(fanButton);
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
        palette.Enabled = mode is Effect.Bass or Effect.Vocal or Effect.Solid or Effect.Breathing;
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
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Margin = new(0, 0, 0, 2) };
        combo.Items.AddRange(values);
        return combo;
    }

    private static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new(0, 7, 0, 7) };

    private static NumericUpDown Number(int min, int max) => new()
    {
        Minimum = min, Maximum = max, Width = 95, Margin = new(0, 0, 0, 2),
    };

    private static TextBox StatusBox(string text) => new()
    {
        Text = text, Multiline = true, ReadOnly = true, Width = 540, Height = 85, ScrollBars = ScrollBars.Vertical,
        BackColor = Canvas, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
        Margin = new(0, 8, 0, 0),
    };

    private static Button ButtonFor(string text) => new()
    {
        Text = text, AutoSize = true, MinimumSize = new(115, 34), FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(41, 54, 65), ForeColor = Color.White, Margin = new(0, 0, 8, 3),
    };
}
