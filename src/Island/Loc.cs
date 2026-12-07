using System;
using System.Collections.Generic;

namespace Island;

/// Deux langues : le français (texte d'origine du code) et l'anglais. T("texte français") renvoie la traduction
/// quand la langue active est l'anglais, et le texte tel quel sinon (ou si la traduction manque).
public static class Loc
{
    public static bool English { get; private set; }

    /// pref : "auto" (langue d'affichage de Windows : français -> français, tout le reste -> anglais), "fr" ou "en".
    public static void Set(string pref)
    {
        if (pref == "en") English = true;
        else if (pref == "fr") English = false;
        else
        {
            try { English = (Native.GetUserDefaultUILanguage() & 0x3FF) != 0x0C; }      // 0x0C = français
            catch { English = false; }
        }
    }

    public static string T(string fr) => English && En.TryGetValue(fr, out var e) ? e : fr;

    public static string F(string fr, params object[] args) => string.Format(T(fr), args);

    static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Barre latérale et pages
        ["PRÉFÉRENCES"] = "PREFERENCES",
        ["SOURCES"] = "SOURCES",
        ["Général"] = "General",
        ["Apparence"] = "Appearance",
        ["Écrans"] = "Displays",
        ["Médias"] = "Media",
        ["À propos"] = "About",
        ["Rechercher dans les réglages"] = "Search settings",
        ["Démarrage, raccourcis et langue."] = "Startup, shortcuts and language.",
        ["Une interface calme : la matière se voit seulement quand elle apporte quelque chose."] = "A calm interface: material only shows when it adds something.",
        ["Le mouvement de la pilule : vitesse, rebond et goutte au bord de l’écran."] = "How the pill moves: speed, bounce and the drop at the screen edge.",
        ["Island reste léger : ces réglages décident quand il se met en veille."] = "Island stays light: these settings decide when it goes to sleep.",
        ["Choisis sur quels écrans la pilule peut apparaître, et où."] = "Choose which displays the pill can appear on, and where.",
        ["Quand la pilule se montre, et pour quelles applications."] = "When the pill shows up, and for which apps.",
        ["Version, mises à jour et journal."] = "Version, updates and log.",

        // Recherche
        ["Recherche"] = "Search",
        ["Aucun réglage ne correspond à « {0} »."] = "No setting matches “{0}”.",
        ["{0} résultat(s) pour « {1} »."] = "{0} result(s) for “{1}”.",

        // Général
        ["Démarrage"] = "Startup",
        ["Lancer Island avec Windows"] = "Start Island with Windows",
        ["La pilule reste cachée jusqu’au premier événement."] = "The pill stays hidden until the first event.",
        ["Icône dans la zone de notification"] = "Notification area icon",
        ["Nécessaire pour quitter l’application ou rouvrir ces réglages."] = "Needed to quit the app or reopen these settings.",
        ["Raccourcis globaux"] = "Global shortcuts",
        ["Afficher ou masquer la pilule"] = "Show or hide the pill",
        ["Fonctionne même quand une autre fenêtre est active."] = "Works even when another window is active.",
        ["Lecture et pause"] = "Play and pause",
        ["Piste suivante"] = "Next track",
        ["Piste précédente"] = "Previous track",
        ["Langue"] = "Language",
        ["Langue de l’interface"] = "Interface language",
        ["Automatique suit la langue d’affichage de Windows."] = "Automatic follows the Windows display language.",
        ["Automatique"] = "Automatic",
        ["Modifier"] = "Change",
        ["Annuler"] = "Cancel",
        ["Aucun"] = "None",
        ["indisponible"] = "unavailable",
        ["Appuyez sur les touches…"] = "Press the keys…",
        ["Déjà utilisé : choisis une autre combinaison"] = "Already in use: pick another combination",
        ["Maj"] = "Shift",
        ["Espace"] = "Space",
        ["Entrée"] = "Enter",
        ["Retour"] = "Backspace",
        ["Page haut"] = "Page Up",
        ["Page bas"] = "Page Down",
        ["Flèche gauche"] = "Left arrow",
        ["Flèche droite"] = "Right arrow",
        ["Flèche haut"] = "Up arrow",
        ["Flèche bas"] = "Down arrow",

        // Apparence
        ["Verre liquide"] = "Liquid glass",
        ["Reflets et profondeur"] = "Reflections and depth",
        ["Noir profond"] = "Deep black",
        ["Simple et discret"] = "Simple and discreet",
        ["Pilule"] = "Pill",
        ["Position"] = "Position",
        ["En bas, la pilule se pose au-dessus de la barre des tâches."] = "At the bottom, the pill sits above the taskbar.",
        ["Haut"] = "Top",
        ["Bas"] = "Bottom",
        ["Taille"] = "Size",
        ["Distance du bord"] = "Distance from edge",
        ["Arrondi des coins"] = "Corner roundness",
        ["Couleur de la pilule"] = "Pill color",
        ["Teinte du verre en style Verre liquide. Le texte s’adapte tout seul."] = "Glass tint in the Liquid glass style. Text adapts on its own.",
        ["Autre…"] = "Other…",
        ["Icône de l’application source"] = "Source app icon",
        ["Petite icône de Spotify, du navigateur… dans la pilule."] = "A small icon of Spotify, your browser… in the pill.",
        ["Effets"] = "Effects",
        ["Déformation du fond"] = "Background warp",
        ["Un effet de verre limité au contour de la pilule. Disponible avec le style Verre liquide."] = "A glass effect limited to the pill’s outline. Available with the Liquid glass style.",
        ["Qualité des effets"] = "Effects quality",
        ["Économe"] = "Saver",
        ["Équilibré"] = "Balanced",
        ["Fidèle"] = "Faithful",
        ["Animations limitées à 30 images par seconde, sans flou ni déformation du fond. Le plus économe."] = "Animations limited to 30 frames per second, no blur or background warp. Lightest on the CPU.",
        ["Le fond est capturé une fois quand la pilule apparaît. Protège la fluidité pendant les animations."] = "The background is captured once when the pill appears. Keeps animations smooth.",
        ["Le fond de la pilule est rafraîchi plusieurs fois par seconde. Plus fidèle, un peu plus gourmand."] = "The pill’s background refreshes several times per second. More faithful, a bit more demanding.",
        ["Couleurs"] = "Colors",
        ["Couleur d’accent Windows"] = "Windows accent color",
        ["Utilisée pour ces réglages et, sans pochette, pour la progression de la musique."] = "Used for these settings and, without cover art, for the music progress bar.",
        ["Couleur de la pochette"] = "Cover art color",
        ["La barre de progression prend la couleur dominante de la pochette."] = "The progress bar takes the cover art’s dominant color.",
        ["Titre en cours"] = "Current track",

        // Animation
        ["Mouvement"] = "Motion",
        ["Vitesse"] = "Speed",
        ["Rebond"] = "Bounce",
        ["Discret"] = "Subtle",
        ["Marqué"] = "Strong",
        ["Goutte au bord de l’écran"] = "Drop at the screen edge",
        ["La pilule sort du bord comme une goutte avant de se détacher."] = "The pill comes out of the edge like a drop before detaching.",
        ["Accessibilité"] = "Accessibility",
        ["Réduire les animations"] = "Reduce animations",
        ["Activé automatiquement : Windows a désactivé les effets d’animation."] = "Turned on automatically: Windows has animation effects disabled.",
        ["Supprime la goutte, les rebonds et le défilement des titres. Activé automatiquement si Windows coupe les effets d’animation."] = "Removes the drop, bounces and title scrolling. Turned on automatically if Windows disables animation effects.",
        ["Rejouer l’animation"] = "Replay animation",

        // Performance
        ["Veille"] = "Sleep",
        ["Suspendre quand la session est verrouillée"] = "Pause when the session is locked",
        ["La pilule ne s’affiche plus tant que Windows est verrouillé."] = "The pill doesn’t show while Windows is locked.",
        ["Mettre à jour la progression seulement quand la pilule est visible"] = "Update progress only while the pill is visible",
        ["Évite de réveiller le processeur pour rien."] = "Avoids waking the CPU for nothing.",

        // Écrans
        ["Écran {0}"] = "Display {0}",
        ["principal"] = "main",
        ["Afficher la pilule sur cet écran"] = "Show the pill on this display",
        ["Position horizontale"] = "Horizontal position",
        ["Centre"] = "Center",
        ["Gauche"] = "Left",
        ["Droite"] = "Right",
        ["Résolution"] = "Resolution",
        ["{0} × {1} · échelle {2} %"] = "{0} × {1} · scale {2}%",

        // Médias
        ["Déclenchement"] = "Triggers",
        ["Afficher au lancement d’une musique"] = "Show when a track starts",
        ["Durée d’affichage"] = "Display time",
        ["Afficher en touchant le bord de l’écran"] = "Show when touching the screen edge",
        ["Le bord haut, ou le bord bas si la pilule est en bas."] = "The top edge, or the bottom edge if the pill is at the bottom.",
        ["Masquer pendant les jeux et vidéos en plein écran"] = "Hide during full-screen games and videos",
        ["Windows ne permet pas d’afficher par-dessus un plein écran exclusif."] = "Windows doesn’t allow drawing over exclusive full-screen.",
        ["Molette sur la pilule : volume"] = "Mouse wheel on the pill: volume",
        ["Règle le volume du système, comme les touches de volume du clavier."] = "Adjusts the system volume, like the keyboard volume keys.",
        ["Applications détectées"] = "Detected apps",
        ["Aucune application détectée"] = "No app detected",
        ["Lance de la musique : l’application apparaîtra ici."] = "Play some music: the app will show up here.",
        ["Priorité"] = "Priority",
        ["Source prioritaire"] = "Preferred source",
        ["Quand plusieurs applications jouent en même temps, celle-ci passe devant."] = "When several apps play at once, this one takes priority.",
        ["Island lit les applications qui s’annoncent à Windows par les contrôles multimédias du système."] = "Island reads apps that announce themselves to Windows through the system media controls.",
        ["Lecture en cours"] = "Playing",
        ["En pause"] = "Paused",
        ["Inactif"] = "Inactive",

        // À propos et mises à jour
        ["Mises à jour"] = "Updates",
        ["Rechercher"] = "Check",
        ["Recherche…"] = "Checking…",
        ["Connexion au serveur de mises à jour…"] = "Connecting to the update server…",
        ["Canal"] = "Channel",
        ["Stable"] = "Stable",
        ["Préversion"] = "Pre-release",
        ["Les préversions peuvent être instables."] = "Pre-releases can be unstable.",
        ["Réglages et journal"] = "Settings and log",
        ["Utile si l’affichage se comporte mal."] = "Useful if the display misbehaves.",
        ["Ouvrir le dossier"] = "Open folder",
        ["Quitter Island"] = "Quit Island",
        ["Ferme la pilule et les raccourcis. Relancer l’application rouvre ces réglages."] = "Closes the pill and shortcuts. Relaunching the app reopens these settings.",
        ["Quitter"] = "Quit",
        ["Dernière vérification : jamais."] = "Last checked: never.",
        ["aujourd’hui"] = "today",
        ["le {0}"] = "on {0}",
        ["Dernière vérification : {0} à {1:HH} h {1:mm}."] = "Last checked: {0} at {1:HH}:{1:mm}.",
        ["Island est à jour. Vérifié à {0:HH} h {0:mm}."] = "Island is up to date. Checked at {0:HH}:{0:mm}.",
        ["Version {0} trouvée. Téléchargement, puis Island redémarre."] = "Version {0} found. Downloading, then Island restarts.",
        ["Mises à jour indisponibles : Island n’a pas été lancé depuis l’installateur."] = "Updates unavailable: Island wasn’t started from the installer.",
        ["Vérification impossible. Les détails sont dans le journal."] = "Couldn’t check. Details are in the log.",

        // Icône de notification, pilule, noms d'applications
        ["Réglages…"] = "Settings…",
        ["Lancer avec Windows"] = "Start with Windows",
        ["Rechercher une mise à jour"] = "Check for updates",
        ["Lecture ou pause"] = "Play or pause",
        ["Progression du titre"] = "Track progress",
        ["Application inconnue"] = "Unknown app",
        ["Lecteur multimédia"] = "Media Player",
    };
}
