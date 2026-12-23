# Stockmate

*Your chess analysis companion.* Application Windows qui suit un échiquier affiché dans le navigateur, analyse la position avec
Stockfish en local et dessine **une seule flèche** : le meilleur coup. Elle ne joue jamais à votre place.

- [Installation](docs/INSTALLATION.md)
- [Utilisation](docs/UTILISATION.md)
- [Composants tiers et licences](docs/LICENCES.md)

## Organisation du code

| Projet | Rôle |
|---|---|
| `Stockmate.Core` | Règles, FEN/PGN, suivi de partie, géométrie de l'échiquier, indice de confiance, règle de fair-play |
| `Stockmate.Engine` | Processus Stockfish, protocole UCI et bilan de partie |
| `Stockmate.BoardDetection` | Capture d'une fenêtre de navigateur, localisation des 64 cases, lecture des pièces, surveillance des changements |
| `Stockmate.Overlay` | Fenêtre transparente et flèche |
| `Stockmate.Settings` | Réglages enregistrés |
| `Stockmate.UI` | Interface WPF ; `Session.cs` relie tous les modules |
| `tests/Stockmate.Tests` | Tests automatiques |

Parcours d'une position : `BoardWatcher` vérifie l'adresse des pages (`FairPlay`), capture la fenêtre, `BoardLocator` trouve la grille,
`BoardReader` lit les pièces, `GameTracker` cherche le coup légal qui explique l'image, `Analyzer` interroge Stockfish et rejette tout coup
illégal, `BoardOverlay` dessine la flèche.

## Construire

Avec Visual Studio 2026 (charge « Développement .NET Desktop ») : ouvrir `Stockmate.sln`, projet de démarrage `Stockmate.UI`.
En ligne de commande, avec le SDK .NET 10 :

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Le script lance les tests, puis produit `dist\Stockmate\Stockmate.exe` (version portable) et `dist\Stockmate-Setup.exe` (installateur).

`tools/openings` fabrique la liste des ouvertures à partir de celle de Lichess. `tools/recognition` contient les scripts Python qui ont servi à entraîner le réseau de lecture des pièces. Ils ne servent pas à construire
l'application, et il faut fournir soi-même les images de pièces.
