using Llano.Core;

var initial = CoolerState.Parse([0, 0x80, 40, 0, 0x81, 3, 2, 127, 0x52]);
Check(initial.FanSetting == 40 && initial.Lighting.Mode == 0x81, "Décodage de l’état");
Check(initial.EncodeLighting(new(0, PaletteColor.Blue, 2, 127))
    .SequenceEqual(new byte[] { 0, 0, 40, 0, 0, 1, 2, 127, 85 }), "Commande et somme de contrôle");
Throws(() => CoolerState.Parse([0, 0x80, 40, 0, 0x81, 3, 2, 127, 0x53]), "Rapport corrompu");
Throws(() => (initial with { Powered = false }).EncodeLighting(initial.Lighting), "Appareil éteint");
Check(CoolerState.StatusQuery().SequenceEqual(Convert.FromHexString("00800000000000007F")), "Demande d’état");

// Reports before and after the brightness change in 20_brightness_255_to_127.
var physical = CoolerState.Parse(Convert.FromHexString("00880100030400FF70"));
var dimmed = CoolerState.Parse(Convert.FromHexString("008801000304007FF0"));
Check(physical.EncodeLighting(dimmed.Lighting).SequenceEqual(Convert.FromHexString("000001000304007F78")),
    "Commande d’éclairage en contrôle physique issue de la capture");
var manual = new FakeCooler(physical);
var manualSession = new LightingSession(manual);
manualSession.Apply(_ => dimmed.Lighting);
Check(manual.State == dimmed, "Luminosité confirmée en contrôle physique");
manualSession.Restore();
Check(manual.State == physical, "Restauration en contrôle physique");

manual = new FakeCooler(physical);
manualSession = new LightingSession(manual);
manualSession.Apply(lighting => lighting.Solid(PaletteColor.Blue, 100));
Check(manual.State.PhysicalControl && manual.State.FanSetting == physical.FanSetting &&
    manual.State.Lighting == new Lighting(0, PaletteColor.Blue, 0, 100), "Couleur et ventilation avec la molette");
manualSession.Restore();
Check(manual.State == physical, "Restauration de l’animation et de la couleur initiales");

var fake = new FakeCooler(initial);
var session = new LightingSession(fake);
session.Apply(lighting => lighting.Solid(PaletteColor.Orange, 100));
Check(fake.State.Lighting == new Lighting(0, PaletteColor.Orange, 2, 100), "Application de l’effet");
session.Apply(lighting => lighting);
Check(fake.Writes == 1, "Pas de renvoi d’une valeur identique");
fake.State = fake.State with { FanSetting = 58 };
session.Restore();
Check(fake.State == initial with { FanSetting = 58 }, "Restauration et préservation de la nouvelle consigne");

fake = new FakeCooler(initial) { AfterWrite = state => state with { FanSetting = 50 } };
session = new LightingSession(fake);
Throws(() => session.Apply(lighting => lighting.Solid(PaletteColor.Red, 100)), "Changement de consigne détecté");
session.Restore();
Check(fake.State == initial with { FanSetting = 50 }, "Restauration après échec de vérification");

fake = new FakeCooler(initial);
session = new LightingSession(fake);
session.Apply(lighting => lighting.Solid(PaletteColor.Orange, 100));
fake.State = fake.State with { Lighting = new(0, PaletteColor.Blue, 2, 70) };
Throws(session.Restore, "Conflit avec un autre contrôleur");
Check(fake.Writes == 1, "Pas de restauration après un changement externe");

fake = new FakeCooler(initial) { AfterWrite = state => state with { PhysicalControl = true } };
session = new LightingSession(fake);
Throws(() => session.Apply(lighting => lighting.Solid(PaletteColor.Orange, 100)), "Changement de mode détecté");
session.Restore();
Check(fake.State == initial with { PhysicalControl = true }, "Restauration sans reprendre la main sur la molette");

fake = new FakeCooler(initial with { Powered = false });
session = new LightingSession(fake);
Throws(() => session.Apply(lighting => lighting.Solid(PaletteColor.Orange, 100)), "Appareil éteint lors de l’essai");
Check(fake.Writes == 0, "Aucune commande de réglage vers un appareil éteint");

foreach (PaletteColor color in Enum.GetValues<PaletteColor>())
    Check(Effects.ScreenColor([Effects.Swatch(color), Effects.Swatch(color), new(220, 220, 220)], PaletteColor.Blue) == color,
        $"Couleur dominante {color}");
Check(Effects.ScreenColor([new(120, 120, 120)], PaletteColor.Purple) == PaletteColor.Purple, "Écran gris");
var bass = Tone(75);
var vocal = Tone(1000);
Check(bass.Bass > bass.Vocal * 4 && vocal.Vocal > vocal.Bass * 4, "Séparation des bandes audio");
Check(new MusicLight().Update(Effect.Bass, bass, PaletteColor.Blue, 120, 5, 8, 3, 80, 0.25).Brightness >
    new MusicLight().Update(Effect.Bass, vocal, PaletteColor.Blue, 120, 5, 8, 3, 80, 0.25).Brightness,
    "La luminosité suit la bande sélectionnée");
var quiet = new MusicLight().Update(Effect.Bass, new(0.01, 0), PaletteColor.Blue, 120, 25, 8, 30, 80, 0.25);
Check(quiet.Brightness == 30 && quiet.Color == PaletteColor.Blue, "Seuil et luminosité de repos personnalisés");
foreach (Effect mode in new[] { Effect.Bass, Effect.Vocal })
{
    var reactive = new MusicLight();
    var beat = mode == Effect.Bass ? new AudioLevels(0.018, 0) : new AudioLevels(0, 0.018);
    var first = reactive.Update(mode, beat, PaletteColor.Blue, 220, 5, 8, 3, 80, 0.25);
    Check(first.Brightness >= 190 && first.Color != PaletteColor.Blue, $"Contraste et changement de couleur · {mode}");
    var resting = reactive.Update(mode, default, PaletteColor.Blue, 220, 5, 8, 3, 80, 0.5);
    Check(resting.Brightness <= 30, $"Retour au repos · {mode}");
    var second = reactive.Update(mode, beat, PaletteColor.Blue, 220, 5, 8, 3, 80, 0.25);
    Check(second.Color != first.Color && second.Brightness >= 190, $"Deuxième accent visible · {mode}");
}
Check((Effect)3 == Effect.Mixed && (Effect)4 == Effect.Spectrum, "Migration des profils enregistrés");
byte MixedBrightness(AudioLevels sound) =>
    new MusicLight().Update(Effect.Mixed, sound, PaletteColor.Blue, 220, 5, 8, 3, 80, 0.25).Brightness;
byte mixedBass = MixedBrightness(new(0.01, 0));
byte mixedVoice = MixedBrightness(new(0, 0.01));
Check(mixedBass > 70 && mixedVoice > 70, "Mixte réagit aux basses et à la voix indépendamment");
Check(MixedBrightness(new(0.01, 0.01)) > Math.Max(mixedBass, mixedVoice), "Mixte combine les deux bandes");
Check(MixedBrightness(new(0, 0, 1)) == 11, "Mixte ignore les aigus isolés");
var audioWindow = new AudioBands(48000, 1);
Span<float> frame = stackalloc float[1];
for (int i = 0; i < 12000; i++)
{
    frame[0] = i < 2880 ? (float)(0.20 * Math.Sin(2 * Math.PI * 85 * i / 48000)) : 0;
    audioWindow.AddFrame(frame);
}
Check(audioWindow.TakePeaks().Bass > 0.1 && audioWindow.TakePeaks() == default, "Un accent bref survit entre deux commandes");
Check(Effects.SpectrumColor(Tone(6000), PaletteColor.Red) == PaletteColor.Blue, "Spectre aigu");
Check(Effects.TemperatureColor(80) == PaletteColor.Red, "Couleur de température");

var takeover = CoolerState.Parse(Convert.FromHexString("00880100000000FF77"));
Check(takeover.EncodeFan(40, takeControl: true).SequenceEqual(Convert.FromHexString("00012800000000FFD7")),
    "Prise en main explicite issue de la capture");
Throws(() => takeover.EncodeFan(40, takeControl: false), "Aucune reprise automatique de la molette");
var curve = FanCurve.Default;
Check(curve.Target(35) == 1 && curve.Target(55) == 1, "Consigne basse jusqu’au premier seuil");
Check(curve.Target(60) == 3 && curve.Target(70) == 22 && curve.Target(85) == 85 &&
    curve.Target(95) == 85, "Montée progressive sur la température seule");
var customCurve = new FanCurve(3, 70, 60, 90);
Check(customCurve.Target(50) == 3 && customCurve.Target(90) == 70,
    "Plancher, plafond et seuils réglables");
Check(new FanCurve(-10, -5, 80, 45).Normalized() == new FanCurve(1, 1, 40, 45),
    "Normalisation des réglages et séparation minimale des seuils");
Check(FanCurve.Next(70, 30) == 65 && FanCurve.Next(30, 70) == 70, "Ralentissement progressif");
Check(FanCurve.Next(4, 1) == 1, "Retour exact à la vitesse de repos");

var fanDevice = new FanCooler(takeover);
var fan = new FanSession(fanDevice);
Check(fan.Start(40) && fanDevice.State.FanSetting == 40, "Activation de la ventilation automatique");
Check(fan.Update(55) && fanDevice.State.FanSetting == 55 && fanDevice.Commands.SequenceEqual(new byte[] { 1, 0 }),
    "Mise à jour après une prise de contrôle unique");
Check(fan.Restore() && fanDevice.State.FanSetting == takeover.FanSetting, "Restauration de la consigne");
Check(fanDevice.State.Lighting == takeover.Lighting, "Préservation de l’éclairage pendant la ventilation automatique");

fanDevice = new FanCooler(takeover);
fan = new FanSession(fanDevice);
Check(fan.Start(40), "Activation avant un tour de molette");
fanDevice.State = fanDevice.State with { PhysicalControl = true, FanSetting = 25 };
Check(!fan.Update(75) && !fan.Restore() && fanDevice.Commands.Count == 1 && fanDevice.State.FanSetting == 25,
    "L’automatique cède au réglage physique");
Console.WriteLine("Vérifications réussies. Protocole HID, restauration, molette, courbe de ventilation, palette et audio.");

static AudioLevels Tone(int frequency)
{
    var bands = new AudioBands(48000, 2);
    Span<float> stereo = stackalloc float[2];
    for (int i = 0; i < 48000; i++)
    {
        stereo[0] = (float)(0.25 * Math.Sin(2 * Math.PI * frequency * i / 48000));
        stereo[1] = -stereo[0];
        bands.AddFrame(stereo);
    }
    return bands.Levels;
}

static void Check(bool success, string name)
{
    if (!success) throw new InvalidOperationException(name);
}

static void Throws(Action action, string name)
{
    try { action(); }
    catch (IOException) { return; }
    throw new InvalidOperationException(name);
}

sealed class FakeCooler(CoolerState initial) : ICoolerTransport
{
    public CoolerState State { get; set; } = initial;
    public int Writes { get; private set; }
    public Func<CoolerState, CoolerState>? AfterWrite { get; init; }
    public CoolerState Read() => State;
    public void Write(byte[] report)
    {
        if (report[0] != 0 || report[1] != 0 || report[2] != State.FanSetting || report[3] != 0)
            throw new InvalidOperationException("La commande a touché un champ protégé.");
        State = State with { Lighting = new(report[4], (PaletteColor)report[5], report[6], report[7]) };
        if (AfterWrite is { } change) State = change(State);
        Writes++;
    }
}

sealed class FanCooler(CoolerState initial) : ICoolerTransport
{
    public CoolerState State { get; set; } = initial;
    public List<byte> Commands { get; } = [];
    public CoolerState Read() => State;
    public void Write(byte[] report)
    {
        Commands.Add(report[1]);
        var current = State;
        if (report[3] != 0 || !report.AsSpan(4, 4)
                .SequenceEqual(current.EncodeLighting(current.Lighting).AsSpan(4, 4)))
            throw new InvalidOperationException("La ventilation a écrasé l’éclairage.");
        State = current with { FanSetting = report[2], PhysicalControl = report[1] == 0 && current.PhysicalControl };
    }
}
