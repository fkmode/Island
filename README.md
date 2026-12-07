# Island

Une pilule animée en haut de l'écran pour Windows 11 : cachée au repos, elle sort du bord quand une musique démarre,
quand on touche le haut de l'écran, ou (plus tard) pour une notification. Contrôle de la musique via Windows (SMTC).

**État : v0.3.** La v0.1 compile et s'installe. Les v0.2 et v0.3 (fenêtre de réglages, verre liquide, position basse, recherche, anglais…) ont été écrites sans compilateur
Windows sous la main : le premier build de la CI peut demander une correction ou deux (voir HANDOFF.md, section « Première compilation de la v0.3 »).

## Compiler et installer

### Option A : GitHub (recommandé)
1. Crée un dépôt GitHub vide (ex. `island`), puis dans ce dossier :
   `git init && git add . && git commit -m "v0.1" && git branch -M main && git remote add origin https://github.com/TOI/island.git && git push -u origin main`
2. Les mises à jour lisent les versions du dépôt `fkmode/Island` (constante `Repo` dans `src/Island/Updates.cs`) : change-la si ton dépôt s'appelle autrement.
3. Onglet **Actions** : le workflow `ci` compile à chaque push. Lis les erreurs s'il y en a.
4. Publie une version : `git tag v0.3.0 && git push --tags`. Le workflow `release` crée l'installateur.
5. Onglet **Releases** : télécharge `Island-win-Setup.exe`, lance-le. Les versions suivantes se mettent à jour toutes seules.

### Option B : sur ton PC
Prérequis : SDK .NET 8. Lancer : `dotnet run --project src/Island`.
Installateur local : `powershell -File scripts/pack-local.ps1` (résultat dans `Releases/`).

## Utilisation
Island n'a pas de fenêtre principale : il vit dans la zone de notification (icône près de l'horloge, parfois derrière la flèche **^**).
**Réglages** : clic droit sur l'icône puis « Réglages… ». Relancer Island (menu Démarrer) ouvre aussi les réglages de l'instance déjà active,
et ils s'ouvrent tout seuls au tout premier lancement.
Raccourcis globaux par défaut : `Ctrl+Alt+I` (afficher/masquer la pilule), `Ctrl+Alt+Espace` (lecture/pause), `Ctrl+Alt+Droite` / `Ctrl+Alt+Gauche` (piste suivante/précédente). Modifiables dans Réglages, Général.
Sur la pilule : clic sur la barre de progression = se placer dans le titre ; molette = volume du système ; clic sur la pilule = agrandir/réduire.
Réglages : `Ctrl+F` cherche dans tous les réglages. La langue de l'interface suit Windows (français ou anglais), modifiable dans Général.
Style **Verre liquide** : fond de la pilule flouté et déformé au bord (capture de l'écran sous la pilule, seulement quand elle est visible). Qualité Économe = pas de verre, 30 images/s ;
Équilibré = capture une fois à l'apparition ; Fidèle = environ 9 captures par seconde.
Données : `%APPDATA%\Island\` (`settings.json`, `island.log`). Un `settings.json` illisible est copié en `settings.json.bad` avant d'être remplacé.
Windows affichera un avertissement SmartScreen au premier lancement tant que l'installateur n'est pas signé (voir ci-dessous).

## Signer l'installateur
Le workflow `release` signe tout seul si deux secrets existent (Réglages du dépôt > Secrets and variables > Actions) :
`WINDOWS_CERT_PFX_BASE64` (le fichier `.pfx` encodé en base64 : `[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))`) et `WINDOWS_CERT_PASSWORD`.
Sans ces secrets, l'installateur est publié non signé, comme avant. En local : `scripts/pack-local.ps1 -CertPath cert.pfx -CertPassword "..."`.
Où trouver un certificat : Azure Trusted Signing (abonnement, simple à brancher sur GitHub), SignPath Foundation (gratuit pour l'open source), ou un certificat de signature de code classique.
Même signé, SmartScreen peut avertir quelques semaines tant que la réputation du fichier se construit (sauf certificat EV).
