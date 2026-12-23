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
Check(Effects.Brightness(Effect.Bass, bass, 120, 8) > Effects.Brightness(Effect.Bass, vocal, 120, 8),
    "La luminosité suit la bande sélectionnée");
Check(Effects.Brightness(Effect.Vocal, new(1, 1), 120, 24) == 120, "Plafond de luminosité");
Check(Effects.Brightness(Effect.Hybrid, default, 120, 8) == 12, "Luminosité au repos");
Check(Effects.Brightness(Effect.Ambient, default, 120, 8) == 120, "Luminosité fixe pour Ambient Light");
Console.WriteLine("Vérifications réussies. Protocole, sécurité du ventilateur, palette et bandes audio.");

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
