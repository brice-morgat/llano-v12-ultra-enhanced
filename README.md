# Llano V12 Ultra Enhanced

Application Windows x64 pour synchroniser l’éclairage du llano V12 Ultra avec l’écran ou le son du PC et piloter le ventilateur du refroidisseur. Elle fonctionne indépendamment de Myth.Cool.

## Utilisation

1. Décompresse l’archive Windows et ouvre `LlanoEnhanced.exe`. Branche le Llano via un câble USB de données et ferme complètement Myth.Cool.
2. Choisis un effet dans **Éclairage** et clique sur **Appliquer l’effet**. Le bouton **Aperçu** fonctionne aussi sans refroidisseur. Tu peux utiliser **Tester l’éclairage** pour vérifier la couleur, la luminosité et la restauration.
3. Dans **Ventilation**, définis les limites de la courbe, puis active la ventilation automatique si tu souhaites que le PC pilote le ventilateur du Llano. Un tour de molette rend la main au refroidisseur. L’arrêt de la ventilation automatique restaure la consigne d’origine si l’application la contrôle toujours.
4. **Masquer** ou fermer la fenêtre laisse tourner l’application dans la zone de notification. Utilise **Quitter** pour arrêter les effets et restaurer les réglages USB. Le menu de l’icône permet aussi d’arrêter l’effet ou la ventilation automatique.

| Mode | Comportement |
| --- | --- |
| Ambient Light | Utilise la couleur dominante de l’écran principal. Une image presque noire éteint les LED. |
| Music Light · Basses | Fait pulser la luminosité et change de couleur sur les accents de la bande 35–160 Hz. |
| Music Light · Voix | Fait pulser la luminosité et change de couleur sur les accents de la bande 300–3 200 Hz, qui inclut aussi certains instruments. |
| Hybride | Combine la couleur de l’écran et les variations d’intensité des basses. |
| Spectre audio | Change de couleur selon la bande audio dominante. |
| Couleur fixe, respiration, dégradé et poursuite | Utilisent les modes intégrés du refroidisseur. |
| Éteint | Coupe l’éclairage pendant que l’effet est actif. |
| Température | Colore le Llano selon le capteur CPU ou GPU le plus chaud publié par LibreHardwareMonitor. |

Le son provient de la sortie Windows via WASAPI. Choisis la sortie utilisée par le lecteur audio dans **Réglages** si elle diffère de la sortie Windows par défaut. L’application conserve les pics courts entre les mises à jour USB et ajuste le contraste à partir du niveau récent du son. Les modes audio permettent de régler la sensibilité, le seuil, le niveau de repos, le plafond et la vitesse de retour au repos. L’application utilise les cinq couleurs disponibles sur le périphérique. Les animations intégrées utilisent la vitesse du périphérique.

### Profils et démarrage Windows

Les trois profils **Bureau**, **Jeux** et **Musique** mémorisent leurs réglages. Pour une sélection automatique, associe un nom d’exécutable à un profil dans **Réglages** et active l’option liée à l’application au premier plan. Le profil choisi manuellement est utilisé pour les autres applications. La configuration se trouve dans `%LOCALAPPDATA%\LlanoEnhanced\settings.json`.

Le lancement à la connexion Windows est facultatif. Active aussi **Appliquer l’éclairage au lancement de l’application** pour retrouver ton effet si le Llano est disponible. La ventilation automatique s’active depuis son propre bouton.

### Ventilation et température

La courbe utilise la charge CPU Windows et, si LibreHardwareMonitor publie ses capteurs via WMI, la température CPU/GPU. La consigne augmente avec la charge puis baisse progressivement. La ventilation se règle en pourcentage. Les RPM se lisent sur l’afficheur du refroidisseur. Le mode Température attend une lecture valide avant d’appliquer sa couleur.

L’application identifie le périphérique `374A:B101` avec la révision `1601`, l’usage `FF00/0001` et les tailles de rapports attendues. Chaque commande conserve les réglages de l’autre fonction et vérifie les valeurs relues. La restauration automatique dépend d’une connexion USB encore disponible et de la valeur présente sur le périphérique au moment de l’arrêt.

Le changement de couleur, de luminosité et la restauration en mode molette ont été confirmés physiquement en 0.1.1. La ventilation automatique de la 1.0 a été vérifiée sur des rapports simulés et les captures de référence. Elle reste à valider sur le refroidisseur.

## Compilation

Depuis la racine du dépôt, avec le SDK .NET 8.

```powershell
dotnet run --project tests/Llano.Checks -c Release
dotnet publish src/Llano.Windows -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None
```

L’exécutable autonome se trouve dans `src/Llano.Windows/bin/Release/net8.0-windows/win-x64/publish`.

## Références

- [Rapports et captures du Llano V12 Ultra](https://github.com/tal0nmallorca/llano-control/blob/abacfc10f6ed80bedfae7308280f1c1c5a498055/docs/PROTOCOL.md)
- [Descripteur HID Windows et lecture du Feature Report](https://github.com/jsculli0n/llano-ultra-control/blob/c857e3b01e7e8e58b3bd84999a0e67be3a3cd429/src/Llano.App/HidCooler.cs)
- [Documentation WASAPI Loopback](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording)
