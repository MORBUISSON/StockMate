# Composants tiers

| Composant | Usage | Licence |
|---|---|---|
| [Stockfish 19](https://stockfishchess.org) | Moteur d'analyse, programme séparé lancé par Stockmate, non modifié | GPL v3, texte dans `stockfish\Copying.txt`, auteurs dans `stockfish\AUTHORS`. Code source : <https://github.com/official-stockfish/Stockfish/tree/sf_19> |
| [Gera.Chess 1.2.0](https://github.com/Geras1mleo/Chess) | Règles du jeu | MIT |
| [.NET 10](https://github.com/dotnet) | Plateforme, incluse dans l'exécutable | MIT |
| Pièces « cburnett » de Colin M. L. Burnett | Échiquier affiché dans Stockmate | GPL v2 ou ultérieure |
| [Ouvertures de Lichess](https://github.com/lichess-org/chess-openings) | Noms des ouvertures dans le bilan | CC0 (domaine public) |
| [Inno Setup](https://jrsoftware.org/isinfo.php) | Installateur | Licence Inno Setup |

**À savoir avant de redistribuer Stockmate** : les pièces « cburnett » sont sous GPL. Pour diffuser l'application sous une
licence non compatible, remplacez les images de `src/Stockmate.UI/Assets/Pieces`.

## Réseau de reconnaissance des pièces

`src/Stockmate.BoardDetection/Model/pieces.bin` a été entraîné pour ce projet sur des cases dessinées par programme, avec
des jeux de pièces sous licence libre ou gratuits : cburnett, merida, chessnut, pirouetti, pixel, fantasy, spatial, celtic, mpchess, firi,
totoy, papercut, kiwen-suwi, rhosgfx, chess7 et companion (collection de [Lichess](https://github.com/lichess-org/lila)), polices d'échecs
gratuites de [enpassant.dk](https://www.enpassant.dk/chess/fonteng.htm), GNOME Chess, PyChess et chess-art. Aucune de ces images n'est
contenue dans le fichier. Les jeux de pièces de Chess.com n'ont servi qu'à mesurer le résultat, jamais à l'entraînement.
