# Llano V12 Ultra Enhanced

Projet d’application Windows indépendante pour piloter l’éclairage du refroidisseur llano V12 Ultra sans modifier sa ventilation.

## Modes envisagés

- **Ambient Light** reprend la couleur dominante de l’écran dans la palette disponible.
- **Bass** module la luminosité au rythme des graves.
- **Vocal** réagit aux fréquences associées à la voix.
- **Hybrid** combine la couleur de l’écran et les variations d’intensité liées au son.

## Premiers essais sur Windows

1. Fermer Myth.Cool pour éviter que deux applications pilotent le même appareil.
2. Identifier le périphérique USB HID et lire son état sans envoyer de commande de réglage.
3. Relever les réglages initiaux, tester une couleur puis la luminosité et vérifier que la consigne du ventilateur reste inchangée.
4. Restaurer l’éclairage initial et vérifier la persistance des réglages avant de tester les effets continus.

Le dépôt contient uniquement ce plan de développement. La palette, la fréquence de mise à jour et le comportement du matériel restent à vérifier.
