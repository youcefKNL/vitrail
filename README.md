<p align="center"><img src="icone.png" width="112" alt=""></p>
<h1 align="center">Vitrail</h1>
<p align="center">Une vidéo ou une image en fond d'écran, écran par écran.<br>Windows et Mac. Sans pub, sans compte, sans télémétrie.</p>

<p align="center">
  <a href="https://github.com/youcefKNL/vitrail/releases/latest/download/Vitrail-Windows.exe"><b>Télécharger pour Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/youcefKNL/vitrail/releases/latest/download/Vitrail-Mac.dmg"><b>Télécharger pour Mac</b></a>
</p>

<p align="center"><img src="docs/windows.png" width="560" alt="La fenêtre de Vitrail : les écrans, le fond choisi et l'ouverture au démarrage"></p>

## Installer

**Windows 10 et 11.** Ouvre `Vitrail-Windows.exe` : il s'installe et se lance, sans droits administrateur.
Windows peut afficher « Windows a protégé votre ordinateur », car l'appli n'a pas de signature payante. Clique sur *Informations complémentaires*, puis *Exécuter quand même*.

**macOS 13 et plus, Apple Silicon et Intel.** Ouvre `Vitrail-Mac.dmg` et glisse Vitrail dans Applications.
Au premier lancement, macOS le bloque pour la même raison. Va dans *Réglages Système › Confidentialité et sécurité*, puis clique sur *Ouvrir quand même*.

## Utiliser

1. Clique sur un écran.
2. Ajoute tes vidéos et tes images à la bibliothèque, puis clique sur celle que tu veux. Tu peux aussi déposer un fichier directement sur l'écran.

Ferme la fenêtre : le fond continue. L'icône près de l'horloge (barre des menus sur Mac) sert à rouvrir Vitrail ou à le quitter. Ton fond d'écran d'origine n'est jamais modifié : il revient dès que tu quittes.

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

Vitrail ne contient aucun code réseau : ni statistiques, ni recherche de mises à jour. Les nouvelles versions se téléchargent ici.
Seuls le chemin de tes fonds et tes réglages sont enregistrés, sur ton ordinateur.

## Désinstaller

Windows : *Paramètres › Applications › Vitrail*. Mac : quitte Vitrail et mets-le à la corbeille.

## Compiler

- Windows, sans rien installer : `powershell -ExecutionPolicy Bypass -File windows\construire.ps1`
- Mac, avec les outils Xcode : `mac/construire.sh`

Pousser une étiquette `v1.2.3` fabrique et publie les deux versions (penser à changer le numéro dans `windows/Program.cs` et `mac/Info.plist`).

## Composants tiers

Vitrail Capteurs utilise [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 (MPL 2.0) et le pilote [PawnIO](https://github.com/namazso/PawnIO) 2.2.0 (GPL 2 ou ultérieure), fournis sans modification. Licences dans `windows/lecteur/licences`.
