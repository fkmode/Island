# Island : document de passation

Pour toute personne ou IA qui reprend le projet. Les maquettes de référence sont dans `docs/previews/` (à ouvrir dans Chrome ou Edge) :
`animation-preview.html` (animations, 2 styles, 2 écrans) et `settings-preview.html` (fenêtre de réglages). Elles font foi pour le rendu.

## 1. Vision et objectifs
- Une pilule type « Dynamic Island » sur PC, **cachée au repos**. Elle sort du bord haut comme une goutte, se détache, flotte, puis se rétracte.
- Lecteur : contrôle de la musique en cours (Spotify, navigateurs, etc.) via SMTC. Pas de lecteur intégré pour l'instant.
- Priorités : **léger** (aucun traitement au repos, peu de RAM), **fluide** (ressorts), **fiable** (2 écrans, DPI, plein écran).
- Cibles à vérifier sur machine réelle : CPU ≈ 0 % au repos, RAM modeste, pas de réveil inutile.

## 2. Stack et pourquoi
C# / .NET 8, WPF. Accès direct à SMTC, fenêtres transparentes, bonne reprise par une IA. WinForms n'est utilisé que pour
l'icône de zone de notification et la liste des écrans. Installateur et mises à jour : **Velopack** (Setup.exe, delta, GitHub Releases).
Rejeté : Electron (trop lourd), WinUI 3 (fenêtre transparente et sans activation plus pénibles), Rust/Tauri (plus dur à reprendre).

## 3. Architecture (src/Island)
| Fichier | Rôle |
|---|---|
| Program.cs | Point d'entrée : Velopack en premier, instance unique (une 2e instance demande à la 1re d'ouvrir les réglages) |
| App.cs | Câblage : réglages, média, fenêtre, icône, hook souris, raccourcis, règles d'affichage. Implémente `ISettingsHost` |
| SettingsWindow.xaml(.cs) | Fenêtre de réglages WPF : styles dans le XAML, pages construites en code (Row/Group/Tg/Seg/Sl) |
| ISettingsHost.cs | Contrat entre la fenêtre de réglages et l'application (elle ne touche ni la pilule ni Windows directement) |
| HotkeyCombo.cs / HotkeyService.cs | Raccourcis globaux : texte « Ctrl+Alt+I » <-> RegisterHotKey sur une fenêtre « message seulement » |
| Theme.cs | Thème clair/sombre et couleur d'accentuation Windows |
| Log.cs | Journal `%APPDATA%\Island\island.log` (512 Ko, ne lève jamais) |
| MediaNames.cs | Identifiant d'application SMTC -> nom lisible |
| MediaService.cs | SMTC par événements (titre, état, position, pochette). Contrôles lecture/suivant/précédent. Filtre par application (`IsEnabled`) |
| IslandWindow.xaml(.cs) | Fenêtre de la pilule, ressorts, séquences d'apparition/disparition, contenu |
| TopEdgeHook.cs | Hook souris bas niveau : détecte le bord haut (ou bas, `Bottom`) de chaque écran, sans allocation |
| Tray.cs | Icône de notification, menu, lancement avec Windows (clé Run de HKCU) |
| Settings.cs | Réglages JSON dans %APPDATA%\Island\settings.json : bornes vérifiées au chargement, écriture atomique, `IsNew` au 1er lancement |
| Updates.cs | Mise à jour Velopack depuis GitHub Releases (`CheckAsync` puis `ApplyAsync`, canal stable/préversion) |
| Native.cs | P/Invoke (styles de fenêtre, DPI par écran, état plein écran, hook, raccourcis, couleur de barre de titre, touches de volume, langue de Windows) |
| Loc.cs | Français/anglais : `Loc.T("texte français")` renvoie la traduction ; dictionnaire `En`. Langue « auto » = langue d'affichage de Windows |
| GlassMath.cs | Rendu du verre sur des pixels BGRA (flou, réfraction, dispersion, teinte). Pur : testable sans WPF |
| CoverColor.cs | Couleur dominante d'une pochette (pur, testable) |
| AppIcons.cs | Icône de l'application source (retrouvée par son exécutable, meilleur effort) |
| Assets/Island.ico | Icône de l'application (exécutable, installateur, zone de notification) |

## 4. Animation (spécification, identique à la maquette)
Ressorts : `a = (cible − x)·k − v·c`, intégrés par sous-pas de 4 ms, durée réelle × `Speed`. Boucle active **seulement** pendant un mouvement
(`CompositionTarget.Rendering` abonné puis désabonné). Modes `[k, c]` : 0 floraison `[220, 17]`, 1 chute douce `[90, 12]`, 2 serré `[200, 26]`.
`c` est divisé par √Bounce (hors mode 2). Étirement vertical : `v = clamp(vitesseTop/1400, ±0.2)`, ScaleX = 1 − 0.6v, ScaleY = 1 + v.

Apparition (goutte), t en ms :
- 0 : bosse 54×16 à top −30 → −3 (mode 2), bosse du bord de largeur max(80, 0.7·W).
- 170 : chute, largeur max(40, 0.3·W), hauteur H+10, top = marge+6 (mode 1).
- 420 : la bosse du bord se rétracte (le fil casse). 640 : floraison vers W×H, top = marge (mode 0 ; top en mode 1).
- 760 : contenu en fondu (180 ms). Sans effet de goutte : floraison directe puis fondu.
Disparition : inverse (étroite → monte → bosse du bord → sort).
Tailles : compacte 200×34, étendue 270×126 (DIP, avant le facteur Size). Marge haute par défaut 12.
Déclencheurs : nouveau titre en lecture → étendue (ShowSeconds, 4 s) ; souris au bord haut → compacte, repli 1,4 s après avoir quitté la pilule ;
clic sur la pilule → bascule compacte/étendue. Pas d'affichage si plein écran / jeu / présentation (SHQueryUserNotificationState).

## 5. Choix techniques à ne pas casser
- Fenêtre : `AllowsTransparency`, `ShowActivated=False`, styles `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` (pas de focus volé, pas dans Alt-Tab). Cachée = `Hide()` : zéro coût.
- DPI : manifeste PerMonitorV2. On place la fenêtre avec `SetWindowPos` en pixels, taille calculée avec le DPI de l'écran visé (`GetDpiForMonitor`).
- Le « slime » est dessiné en **géométrie** (fil en courbes de Bézier). La maquette web utilise un filtre SVG, qui n'existe pas en WPF.
- SMTC : `Position` est donnée à l'instant `LastUpdatedTime`. On la recale à la réception et on interpole localement ; pas de lecture en boucle.
- Pochette décodée en 96 px de large (RAM). Titre/pochette relus seulement sur `MediaPropertiesChanged`.
- Le callback du hook souris doit rester minuscule (Windows le coupe s'il est lent) : il ne fait que comparer des rectangles puis lève un événement.

## 6. Feuille de route
- **v0.1 (ici)** : pilule noire, goutte, musique SMTC, 2 écrans, bord haut, plein écran, icône, installateur, mises à jour.
- **v0.2 Fenêtre de réglages (ici)** : pages Général, Apparence, Animation, Performance, Écrans, Médias, À propos ; raccourcis globaux ; écrans activables avec position gauche/centre/droite ;
  sources multimédias activables ; qualité « Économe » (30 images/s) ; réduction des animations ; mise à jour manuelle ; journal. Pas encore réel : style Verre liquide, déformation du fond (désactivés dans l'interface), langue.
- **v0.3 (ici)** : style Verre liquide (teinte + fond flouté + réfraction au bord + reflet + contour iridescent), position haut/bas, couleur et arrondi, barre de progression cliquable,
  défilement des titres longs, molette = volume, raccourcis suivant/précédent, couleur de la pochette, pochette de remplacement, icône de l'application source, source prioritaire,
  recherche dans les réglages (`Ctrl+F`), anglais, barre de défilement fine, contraste élevé, annonce Narrateur, icône, signature facultative.
  Verre : pas d'acrylique DWM (impossible avec une fenêtre `AllowsTransparency`) ; on capture l'écran sous la pilule avec `CopyFromScreen`, qui ignore les fenêtres en couches (donc la pilule elle-même),
  puis `GlassMath.Render` floute/déforme/teinte sur le processeur (≈ 8 ms à 100 %, ≈ 16 ms à 150 % d'échelle). Économe = pas de verre ; Équilibré = une capture quand les ressorts sont posés ; Fidèle = toutes les 110 ms.
- **v0.4 Notifications et minuteur** : écouter les notifications Windows (`UserNotificationListener`, autorisation requise), carte compacte, minuteur.
- **v0.5 Deux bulles** (musique + minuteur) avec fil qui se rompt ; cascade du contenu avec flou.
- Plus tard : zone de clic précise de la pilule (fenêtre transparente qui intercepte les clics), tests automatiques dans la CI, winget, ARM64, export/import des réglages.

## 7. Pièges connus
- Pas d'affichage au-dessus d'un plein écran exclusif : normal, on masque.
- La fenêtre fait 380 DIP de large et `WinH` de haut (= (distance au bord + 140) × taille + 8, voir `IslandWindow.WinH`) : elle peut intercepter des clics sous elle pendant l'affichage. Piste : style `WS_EX_TRANSPARENT` hors de la pilule.
- Position basse : la racine est retournée par une `MatrixTransform` et le contenu est re-retourné ; le verre est lui aussi retourné avant d'être posé (`FlipRows`). Si un texte apparaît à l'envers, regarder `ApplyAppearance`.
- Défilement des titres : les `TextBlock` sont dans un `Canvas` exprès. Dans un `StackPanel`, la mise en page ajoute un rognage (LayoutClip) qui suit la `RenderTransform` et le texte défilant disparaîtrait.
- Traductions : tout texte visible passe par `Loc.T` / `T()`. `python scripts/check-translations.py` liste les textes sans traduction anglaise.
- Les navigateurs annoncent parfois le titre en retard ou sans durée : afficher sans barre dans ce cas.
- SmartScreen avertit tant que l'installateur n'est pas signé.
- Velopack : la version du paquet NuGet et celle de l'outil `vpk` doivent rester alignées (1.2.161 partout).

## 8. Première compilation de la v0.3 (à lire)
La v0.1 a compilé et s'est publiée. Les v0.2 et v0.3 ont été écrites sans compilateur Windows : seule la logique pure (Settings, HotkeyCombo, MediaNames, Loc, GlassMath, CoverColor : 61 vérifications) a été testée,
plus la syntaxe C#, le XAML bien formé, la cohérence des noms/clés XAML-code et la couverture des traductions.
Points les plus susceptibles de ne pas compiler ou de se comporter autrement : `info.TargetFullRelease.Version` (Velopack), `AutomationPeer.RaiseNotificationEvent` (WPF), l'option `--icon` de `vpk pack`,
le gabarit du `ScrollBar` (si les barres restent classiques, le style implicite n'est pas appliqué dans les gabarits : le mettre dans `ScrollViewer.Resources`), `UIElementAutomationPeer.FromElement`. Attends-toi à quelques erreurs mineures au premier `dotnet build` : ambiguïtés de noms entre WPF et WinForms
(on a désactivé les `using` implicites et qualifié les types WinForms), signature exacte de l'API Velopack, `GithubSource`. Corrige-les une par une, une erreur à la fois.
Puis vérifier à la main : (1) titre qui change → la pilule sort ; (2) toucher le haut de chaque écran ; (3) boutons précédent/lecture/suivant ; (4) lecture plein écran → rien ne s'affiche ;
(5) 2 écrans avec échelles différentes (125 % et 100 %) ; (6) CPU au repos dans le Gestionnaire des tâches ; (7) mise à jour entre deux versions ;
(8) Verre liquide : le fond sous la pilule est flou, le bord déformé, rien ne clignote, et la pilule n'apparaît pas dans sa propre capture ; (9) position basse avec barre des tâches en bas : texte à l'endroit, pilule au-dessus de la barre ;
(10) titre très long : il défile ; clic sur la barre : le titre saute à cet endroit ; molette : le volet de volume de Windows apparaît ; (11) Narrateur annonce le titre et les pages des réglages ; (12) mode contraste élevé ;
(13) anglais : changer la langue dans Général, tout le menu et les réglages changent ; (14) recherche : `Ctrl+F`, taper « volume », cliquer un résultat.

## 9. Règles de design (anti « style IA »)
Résultat d'une recherche : police Inter, dégradés violet-bleu, fond crème, lueurs sur fond sombre, bordure colorée sur le côté d'une carte, cartes à ombre + bordure + fond,
coins très arrondis partout, icône dans un cercle coloré, noms comme « John Doe », chiffres ronds inventés, emojis et étincelles, mouvement décoratif, états manquants, pas de focus visible.
À suivre : police Segoe UI Variable, une seule teinte (accentuation Windows), listes plates à traits fins, états réels (vide, chargement, désactivé), contour de focus visible, textes concrets.

## 10. Prompts prêts pour une autre IA
1. « Lis HANDOFF.md et le code de src/Island. Compile mentalement et corrige les erreurs de build probables sans changer l'architecture. »
2. « Implémente la fenêtre de réglages WPF fidèle à docs/previews/settings-preview.html, branchée sur Settings.cs, sans bibliothèque d'interface externe. »
3. « Ajoute les notifications Windows (v0.4) en suivant la section 6 : carte compacte, autorisation UserNotificationListener, aucune consommation quand rien ne se passe. »
4. « Mesure et réduis la consommation au repos : liste ce qui s'exécute quand la pilule est cachée et supprime tout réveil inutile. »
