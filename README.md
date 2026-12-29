<p align="center"><img src="icone.png" width="112" alt=""></p>
<h1 align="center">Vitrail</h1>
<p align="center"><b>Des fonds d'écran animés, sans tout ce qui gâche les autres.</b><br>Tes vidéos et tes images en fond d'écran, écran par écran, sur Windows et Mac.<br>Gratuit. Sans pub, sans compte, sans télémétrie.</p>

<p align="center">
  <a href="https://github.com/youcefKNL/vitrail/releases/latest/download/Vitrail-Windows.exe"><b>⬇ Télécharger pour Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/youcefKNL/vitrail/releases/latest/download/Vitrail-Mac.dmg"><b>⬇ Télécharger pour Mac</b></a>
</p>

<p align="center"><img src="docs/vitrail.png" width="820" alt="Vitrail : la fenêtre de réglages, et un écran vertical avec les capteurs du PC et les horaires de prière"></p>

<p align="center"><i>A free, lightweight live wallpaper app for Windows and macOS. <a href="#in-english">Read in English</a></i></p>

## Pourquoi Vitrail

- **Prêt en deux clics.** Tu choisis un écran, tu cliques sur une vidéo. C'est fini.
- **Chaque écran a son décor.** Horizontal, vertical ou petit écran de contrôle dans le boîtier : l'image remplit toujours le cadre.
- **Il se fait oublier.** Un jeu ou une fenêtre en plein écran ? La vidéo se met en pause. Et Vitrail revient tout seul avec l'ordinateur.
- **Rien ne sort de chez toi.** Ni compte, ni statistiques. Vitrail ne se connecte que pour demander à GitHub s'il existe une nouvelle version.
- **Toujours à jour.** Les nouvelles versions s'installent toutes seules, sans rien te demander ni t'interrompre.
- **Il revient toujours.** Un plantage ou un nouveau pilote graphique ? Vitrail se relance tout seul (Windows).
- **Ton écran de contrôle, enfin utile** *(Windows)*. Températures, charges, mémoire, horaires de prière : tu choisis quoi afficher et tu le poses à la souris, au pixel près.
- **Le curseur ne s'y perd plus** *(Windows)*. Interdis-lui un écran d'un seul interrupteur.

| | Windows | Mac |
|---|:-:|:-:|
| Vidéos, GIF et images, écran par écran | ✓ | ✓ |
| Bibliothèque et glisser-déposer | ✓ | ✓ |
| Coller le lien d'une vidéo (YouTube et la plupart des sites) | ✓ | ✓ |
| Un seul fond étendu sur plusieurs écrans | ✓ | ✓ |
| Ton fond, en image fixe, sur l'écran verrouillé (au choix) | ✓ | ✓ |
| Pause automatique, ouverture au démarrage | ✓ | ✓ |
| Widgets capteurs et horaires de prière | ✓ | |
| Blocage du curseur | ✓ | |

## Installer

**Windows 10 et 11.** Ouvre `Vitrail-Windows.exe` : il s'installe, se lance et pose un raccourci sur le bureau, sans droits administrateur.
Windows peut afficher « Windows a protégé votre ordinateur », car l'appli n'a pas de signature payante. Clique sur *Informations complémentaires*, puis *Exécuter quand même*.

**Mac, macOS 13 et plus, Apple Silicon et Intel.** Ouvre `Vitrail-Mac.dmg` et glisse Vitrail dans Applications.
Au premier lancement, macOS le bloque pour la même raison. Va dans *Réglages Système › Confidentialité et sécurité*, puis clique sur *Ouvrir quand même*.

## Utiliser

1. Clique sur un écran.
2. Ajoute tes vidéos et tes images à la bibliothèque, puis clique sur celle que tu veux. Tu peux aussi déposer un fichier directement sur l'écran.

**Un seul fond sur plusieurs écrans** : choisis-les à côté de *Étendre le fond sur*. Les autres, comme un écran de contrôle, gardent le leur. Pour deux écrans côte à côte, prends une image ou une vidéo très large, par exemple en 3840 × 1080 : une vidéo ordinaire sera coupée en haut et en bas.

Ferme la fenêtre : le fond continue. L'icône près de l'horloge (barre des menus sur Mac) sert à rouvrir Vitrail ou à le quitter. Ton fond d'écran d'origine revient dès que tu quittes.

Vitrail s'ouvre avec l'ordinateur. Un interrupteur dans la fenêtre permet de l'éviter.

**Formats :** MP4 et MOV (H.264) partout, ainsi que GIF, JPG et PNG. Les autres vidéos dépendent de ce que ton système sait lire. Le son est toujours coupé.

## Widgets (Windows)

Onglet *Widgets* : active-les écran par écran, puis clique sur *Placer sur l'écran* et fais-les glisser à la souris ou au doigt. Le coin bleu ou la molette change la taille, les flèches déplacent au pixel près.

- **Capteurs du PC** : coche les mesures voulues parmi les températures, les charges, la VRAM, la RAM, le ventilateur et le disque. La température du processeur, le point chaud et la puissance de la carte graphique passent par *Vitrail Capteurs*, un petit lecteur à part, à activer une fois avec les droits administrateur. Il ne tourne que si l'une de ces mesures est affichée.
- **Horaires de prière** : calculés sur ton ordinateur pour ta ville, ou lus dans le calendrier de ta mosquée. Tu peux ajouter le son de l'adhan et choisir les prières où il sonne.

Le calendrier est un fichier texte, une ligne par jour, **en heure d'hiver toute l'année** (Vitrail ajoute l'heure d'été) :

```
# Nom de la mosquée
01/01;06:49;08:42;12:55;14:47;17:08;19:20
```

## Bloquer le curseur (Windows)

Choisis un écran secondaire et active *Bloquer le curseur* : la souris ne peut plus y entrer. Le tactile continue d'y marcher, et l'écran principal reste toujours libre.

## Léger

- 4,5 Mo sur Windows, presque tout pour le lecteur de capteurs, qui n'est installé que si tu l'actives, 0,5 Mo sur Mac. Aucune dépendance : Vitrail utilise les lecteurs vidéo déjà présents dans le système.
- Quand une fenêtre couvre tout l'écran, la vidéo se met en pause.

## Vie privée

Aucune statistique, aucun compte. Vitrail va sur internet dans deux cas. D'abord, au lancement puis toutes les six heures, Vitrail demande à GitHub le numéro de la dernière version, et l'installe si elle est plus récente, après avoir vérifié son empreinte. Rien sur toi ni sur tes fonds n'est envoyé ; GitHub voit seulement ton adresse IP, comme tout site. Ensuite, quand tu colles le lien d'une vidéo : au premier lien, Vitrail récupère sur GitHub les outils libres [yt-dlp](https://github.com/yt-dlp/yt-dlp) et [QuickJS](https://github.com/quickjs-ng/quickjs), puis contacte le site de la vidéo. Elle est rangée dans le dossier *Vitrail* de tes vidéos. Ne télécharge que ce que tu as le droit de télécharger, et respecte les règles du site.
Seuls le chemin de tes fonds et tes réglages sont enregistrés, sur ton ordinateur.

## Désinstaller

Windows : *Paramètres › Applications › Vitrail*. Mac : quitte Vitrail et mets-le à la corbeille.

## Compiler

- Windows, sans rien installer : `powershell -ExecutionPolicy Bypass -File windows\construire.ps1`
- Mac, avec les outils Xcode : `mac/construire.sh`

Pousser une étiquette `v1.2.3` fabrique et publie les deux versions (penser à changer le numéro dans `windows/Program.cs` et `mac/Info.plist`).

## Composants tiers

Vitrail Capteurs utilise [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 (MPL 2.0) et le pilote [PawnIO](https://github.com/namazso/PawnIO) 2.2.0 (GPL 2 ou ultérieure), fournis sans modification. Licences dans `windows/lecteur/licences`.

## Licence

**Gratuit pour un usage personnel. Tous droits réservés.** Vente, usage commercial, copie, modification, redistribution et entraînement d'IA interdits sans accord écrit : voir [LICENSE](LICENSE). Les composants tiers gardent leur propre licence.

Une idée, un bug ? [Ouvre un ticket](https://github.com/youcefKNL/vitrail/issues). Et si Vitrail te plaît, une étoile aide les autres à le trouver.

## In English

**Vitrail is a free, lightweight live wallpaper app for Windows 10/11 and macOS 13+.** Set a video (MP4, MOV), an animated GIF or a picture as your desktop background, with a different one on each monitor, vertical screens included. No ads, no account, no telemetry: the app only goes online to check GitHub for a new version, and to fetch a video when you paste its link.

- Pauses when a window covers the screen, starts with your computer, updates itself.
- Windows: drag-and-drop desktop widgets for your sensor panel (CPU and GPU temperature, load, VRAM, RAM, fan) and prayer times with adhan.
- Optional still picture of your wallpaper on the lock screen.
- Span one wallpaper across several monitors, leaving the others alone.
- Windows: lock the mouse cursor out of a secondary monitor.

A simple alternative if Lively Wallpaper or Wallpaper Engine is more than you need. The interface is in French. Free for personal use, all rights reserved: no resale, redistribution or AI training. Vitrail is not affiliated with these products.
