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
2. Choisis un fond, ou dépose un fichier directement sur l'écran.

Ferme la fenêtre : le fond continue. L'icône près de l'horloge (barre des menus sur Mac) sert à rouvrir Vitrail ou à le quitter. Ton fond d'écran d'origine n'est jamais modifié : il revient dès que tu quittes.

Vitrail s'ouvre avec l'ordinateur. Un interrupteur dans la fenêtre permet de l'éviter.

**Formats :** MP4 et MOV (H.264) partout, ainsi que GIF, JPG et PNG. Les autres vidéos dépendent de ce que ton système sait lire. Le son est toujours coupé.

## Léger

- 54 Ko sur Windows, 0,5 Mo sur Mac. Aucune dépendance : Vitrail utilise les lecteurs vidéo déjà présents dans le système.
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
