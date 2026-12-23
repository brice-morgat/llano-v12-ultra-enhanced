# Llano V12 Ultra Enhanced

Prototype Windows x64 pour synchroniser l’éclairage du refroidisseur llano V12 Ultra avec l’écran ou le son du PC. L’application utilise la palette de cinq couleurs du périphérique et lit sa consigne de ventilation avant chaque commande. Elle fonctionne indépendamment de Myth.Cool.

| Mode | Comportement |
| --- | --- |
| Ambient Light | Retient la couleur dominante de l’écran principal. |
| Music Light · Basses | Module la luminosité selon l’énergie dans la bande 35–160 Hz. |
| Music Light · Voix | Module la luminosité selon l’énergie dans la bande 300–3 200 Hz, qui inclut aussi certains instruments. |
| Hybride | Combine la couleur de l’écran et les variations d’intensité du son. |

L’aperçu fonctionne sans périphérique. Le son est capturé sur la sortie audio par WASAPI, en local. L’aperçu affiche l’intensité appliquée à la couleur choisie.

## Premier essai avec le Llano

1. Lance `LlanoEnhanced.exe`, branche le Llano via un câble USB de données et ferme complètement Myth.Cool.
2. Clique sur **Détecter le Llano**. L’application interroge le périphérique et affiche son état. Note la vitesse indiquée sur l’afficheur du refroidisseur.
3. Clique sur **Tester l’éclairage**. Observe si la couleur change, si l’éclairage baisse puis revient à son état initial, et si la vitesse affichée reste stable. Les délais de confirmation USB et la consigne sont affichés dans l’application.
4. Si l’essai réussit et que la ventilation est stable, démarre un aperçu et clique sur **Activer sur le Llano**. En arrêtant l’effet, l’application tente de restaurer les réglages d’origine si la dernière valeur correspond à celle qu’elle a envoyée.

L’application identifie le périphérique `374A:B101` avec la révision `1601`, l’usage `FF00/0001` et les tailles de rapports attendues. L’éclairage fonctionne en contrôle PC et en contrôle physique avec la molette. L’appareil doit être allumé. L’application vérifie la consigne et le mode de contrôle après chaque réglage et limite la fréquence d’envoi à quatre mises à jour par seconde. La consigne en pourcentage vient du rapport HID. Les RPM se lisent sur l’afficheur du refroidisseur.

La validation physique est en attente. L’essai vérifie le retour à l’état initial dans la même session USB. Le comportement lors d’un redémarrage du refroidisseur et la fréquence de mise à jour utilisable sur la durée restent à mesurer.

## Compilation

Depuis la racine du dépôt, avec le SDK .NET 8.

```powershell
dotnet run --project tests/Llano.Checks -c Release
dotnet publish src/Llano.Windows -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None
```

L’exécutable autonome se trouve dans `src/Llano.Windows/bin/Release/net8.0-windows/win-x64/publish`. Les vérifications automatisées couvrent les rapports HID simulés, la préservation des champs du ventilateur, la restauration, la palette et les bandes audio.

## Références

- [Rapports et captures du Llano V12 Ultra](https://github.com/tal0nmallorca/llano-control/blob/abacfc10f6ed80bedfae7308280f1c1c5a498055/docs/PROTOCOL.md)
- [Descripteur HID Windows et lecture du Feature Report](https://github.com/jsculli0n/llano-ultra-control/blob/c857e3b01e7e8e58b3bd84999a0e67be3a3cd429/src/Llano.App/HidCooler.cs)
- [Documentation WASAPI Loopback](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording)
