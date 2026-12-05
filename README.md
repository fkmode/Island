# Island

Une pilule animée en haut de l'écran pour Windows 11 : cachée au repos, elle sort du bord quand une musique démarre,
quand on touche le haut de l'écran, ou (plus tard) pour une notification. Contrôle de la musique via Windows (SMTC).

**État : v0.1, jamais compilée.** Le code a été écrit sans compilateur sous la main. Le premier build sur GitHub (ou sur ton PC)
peut demander quelques corrections ; voir HANDOFF.md, section « Première compilation ».

## Compiler et installer

### Option A : GitHub (recommandé)
1. Crée un dépôt GitHub vide (ex. `island`), puis dans ce dossier :
   `git init && git add . && git commit -m "v0.1" && git branch -M main && git remote add origin https://github.com/TOI/island.git && git push -u origin main`
2. Ouvre `src/Island/Updates.cs` et remplace `YOUR-USER/island` par ton dépôt. Commit et push.
3. Onglet **Actions** : le workflow `ci` compile à chaque push. Lis les erreurs s'il y en a.
4. Publie une version : `git tag v0.1.0 && git push --tags`. Le workflow `release` crée l'installateur.
5. Onglet **Releases** : télécharge `Island-win-Setup.exe`, lance-le. Les versions suivantes se mettent à jour toutes seules.

### Option B : sur ton PC
Prérequis : SDK .NET 8. Lancer : `dotnet run --project src/Island`.
Installateur local : `powershell -File scripts/pack-local.ps1` (résultat dans `Releases/`).

## Utilisation
Icône dans la zone de notification : afficher/masquer, lancer avec Windows, ouvrir les réglages, mise à jour, quitter.
Les réglages sont dans `%APPDATA%\Island\settings.json` (la fenêtre de réglages arrive en v0.2).
Windows affichera un avertissement SmartScreen au premier lancement : l'installateur n'est pas signé.
