using System.Globalization;
using System.Windows;

namespace Stockmate.UI;

/// <summary>Every text of the interface, French then English. XAML uses them as dynamic resources, so the language changes on the spot.</summary>
internal static class Texts
{
    private static readonly (string Key, string French, string English)[] All =
    [
        ("Slogan", "Votre compagnon d'analyse d'échecs.", "Your chess analysis companion."),
        ("Ready", "Prêt", "Ready"),
        ("Active", "Analyse active", "Analysis running"),
        ("Stopped", "Analyse arrêtée", "Analysis stopped"),
        ("Training", "Entraînement", "Training"),
        ("Review", "Révision", "Review"),
        ("TrainingTip", "Échiquier d'analyse, exercice ou position libre", "Analysis board, practice or free position"),
        ("ReviewTip", "Revoir une partie terminée, coup par coup", "Go through a finished game, move by move"),

        ("BestMove", "MEILLEUR COUP", "BEST MOVE"),
        ("Confidence", "Confiance estimée", "Estimated confidence"),
        ("ConfidenceTip", "Stabilité de l'analyse de Stockfish (coup, évaluation, profondeur, durée). Ce n'est pas une probabilité de victoire.", "How settled Stockfish's analysis is (move, evaluation, depth, time). It is not a probability of winning."),
        ("Evaluation", "Évaluation", "Evaluation"),
        ("EvaluationTip", "Du point de vue des blancs, en pions", "From White's point of view, in pawns"),
        ("Depth", "Profondeur", "Depth"),
        ("Time", "Temps d'analyse", "Analysis time"),
        ("Engine", "Moteur", "Engine"),
        ("EngineOff", "Éteint", "Off"),
        ("EngineStarting", "Démarrage", "Starting"),
        ("EngineAnalyzing", "Calcul en cours", "Thinking"),
        ("EngineIdle", "Au repos", "Idle"),
        ("EngineFailed", "En erreur", "Failed"),

        ("Start", "Activer l'analyse", "Start analysis"),
        ("Stop", "Arrêter l'analyse", "Stop analysis"),
        ("HideOverlay", "Masquer l'overlay", "Hide overlay"),
        ("ShowOverlay", "Afficher l'overlay", "Show overlay"),
        ("Search", "Rechercher un échiquier", "Find a board"),
        ("Place", "Placer à la main", "Place by hand"),
        ("PlaceTip", "Indiquer soi-même où se trouve l'échiquier si la recherche échoue", "Show where the board is when the search fails"),
        ("ImportFen", "Importer une position FEN", "Import a FEN position"),
        ("ImportPgn", "Importer une partie PGN", "Import a PGN game"),
        ("Settings", "Ouvrir les paramètres", "Open settings"),
        ("Moves", "COUPS", "MOVES"),
        ("CopyPgn", "Copier le PGN", "Copy PGN"),
        ("CopyFen", "Copier la FEN", "Copy FEN"),

        ("First", "Début de la partie", "Start of the game"),
        ("Previous", "Coup précédent", "Previous move"),
        ("Next", "Coup suivant", "Next move"),
        ("Last", "Fin de la partie", "End of the game"),
        ("Flip", "Retourner l'échiquier", "Flip the board"),
        ("WhiteToMove", "Trait aux blancs", "White to move"),
        ("BlackToMove", "Trait aux noirs", "Black to move"),
        ("TurnTip", "Changer le camp qui doit jouer", "Change the side to move"),
        ("Correct", "Corriger", "Correct"),
        ("CorrectTip", "Corriger les pièces à la main", "Correct the pieces by hand"),
        ("Eraser", "Effacer", "Erase"),
        ("Validate", "Valider", "Apply"),
        ("Cancel", "Annuler", "Cancel"),
        ("Import", "Importer", "Import"),
        ("FenHint", "Collez une position FEN.", "Paste a FEN position."),
        ("PgnHint", "Collez une partie PGN terminée.", "Paste a finished PGN game."),
        ("Promotion", "Promouvoir en", "Promote to"),

        ("Hint", "Ouvrez un échiquier d'analyse dans votre navigateur, ou importez une position.", "Open an analysis board in your browser, or import a position."),
        ("Searching", "Recherche d'un échiquier dans le navigateur…", "Looking for a board in the browser…"),
        ("Unreadable", "Page du navigateur non identifiée : ouvrez votre échiquier d'analyse au premier plan.", "Browser page not identified: bring your analysis board to the front."),
        ("Live", "Une page de jeu en direct est ouverte : l'analyse est désactivée. Fermez-la ou ouvrez une page d'analyse.", "A live playing page is open: analysis is disabled. Close it or open an analysis page."),
        ("Followed", "Échiquier suivi dans {0}", "Following the board in {0}"),
        ("FollowedReview", "Partie terminée suivie dans {0}", "Following a finished game in {0}"),
        ("Covered", "Une autre fenêtre couvre l'échiquier : la flèche est masquée.", "Another window covers the board: the arrow is hidden."),
        ("Invalid", "Position mal reconnue. Cliquez sur « Corriger » pour la rectifier.", "Position not recognised properly. Click \"Correct\" to fix it."),
        ("Imported", "Position importée", "Imported position"),
        ("NoBrowser", "Aucune fenêtre de navigateur autorisée sous le cadre.", "No permitted browser window under the frame."),
        ("PlaceHelp", "Faites glisser le cadre sur l'échiquier, redimensionnez-le par le coin vert.\nEntrée : valider · Échap : annuler", "Drag the frame over the board and resize it with the green corner.\nEnter: accept · Esc: cancel"),
        ("Checkmate", "Échec et mat", "Checkmate"),
        ("Stalemate", "Pat : partie nulle", "Stalemate: draw"),
        ("FiftyMoves", "Règle des 50 coups : nulle possible", "Fifty-move rule: draw can be claimed"),
        ("Repetition", "Triple répétition : nulle possible", "Threefold repetition: draw can be claimed"),
        ("InsufficientMaterial", "Matériel insuffisant : partie nulle", "Insufficient material: draw"),
        ("EngineError", "Stockfish ne répond pas : {0}", "Stockfish is not responding: {0}"),
        ("ShortcutTaken", "Raccourci déjà utilisé par une autre application : {0}", "Shortcut already used by another application: {0}"),

        ("Format", "Ce texte n'est ni une position FEN ni une partie PGN valide.", "This is neither a valid FEN position nor a valid PGN game."),
        ("WhiteKing", "Il faut exactement un roi blanc.", "There must be exactly one white king."),
        ("BlackKing", "Il faut exactement un roi noir.", "There must be exactly one black king."),
        ("PawnRank", "Un pion ne peut pas se trouver sur la première ou la dernière rangée.", "A pawn cannot stand on the first or last rank."),
        ("TooManyPieces", "Il y a trop de pièces ou de pions d'une même couleur.", "One side has too many pieces or pawns."),
        ("OpponentInCheck", "Impossible : le camp qui vient de jouer serait en échec.", "Impossible: the side that has just moved would be in check."),

        ("SettingsTitle", "Paramètres", "Settings"),
        ("GoBack", "Retour", "Back"),
        ("Reset", "Rétablir les valeurs par défaut", "Restore defaults"),
        ("Display", "Affichage", "Display"),
        ("Interface", "Interface", "Interface"),
        ("MaxDepth", "Profondeur maximale", "Maximum depth"),
        ("Seconds", "Temps d'analyse", "Analysis time"),
        ("Threads", "Threads processeur", "Processor threads"),
        ("Hash", "Mémoire Hash", "Hash memory"),
        ("EnginePath", "Moteur Stockfish", "Stockfish engine"),
        ("Bundled", "Stockfish 19 (fourni)", "Stockfish 19 (included)"),
        ("Browse", "Choisir…", "Choose…"),
        ("UseBundled", "Utiliser celui fourni", "Use the included one"),
        ("ArrowColor", "Couleur de la flèche", "Arrow colour"),
        ("SquareColor", "Couleur de la case d'arrivée", "Destination square colour"),
        ("Thickness", "Épaisseur de la flèche", "Arrow thickness"),
        ("Opacity", "Opacité de la flèche", "Arrow opacity"),
        ("Head", "Taille de la tête", "Head size"),
        ("Refresh", "Intervalle d'actualisation", "Refresh interval"),
        ("DarkTheme", "Thème sombre", "Dark theme"),
        ("Startup", "Démarrer avec Windows", "Start with Windows"),
        ("Language", "Langue", "Language"),
        ("ShortcutAnalysis", "Activer ou arrêter l'analyse", "Start or stop analysis"),
        ("ShortcutOverlay", "Masquer ou afficher l'overlay", "Hide or show the overlay"),
        ("ShortcutSearch", "Rechercher un échiquier", "Find a board"),
        ("ShortcutTip", "Cliquez puis tapez une combinaison avec Ctrl, Alt ou Maj. Suppr pour la désactiver.", "Click, then press a combination with Ctrl, Alt or Shift. Delete to disable it."),
        ("None", "Aucun", "None"),
    ];

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("fr-FR");

    public static void Use(string language)
    {
        Culture = CultureInfo.GetCultureInfo(language == "fr" ? "fr-FR" : "en-GB");
        foreach (var (key, french, english) in All) Application.Current.Resources[key] = language == "fr" ? french : english;
    }

    public static string Get(string key, params object?[] values) => string.Format((string)Application.Current.Resources[key], values);
}
