# Utilisation

## Suivre un échiquier du navigateur

1. Ouvrez un échiquier d'analyse, par exemple <https://www.chess.com/analysis> ou <https://lichess.org/analysis>.
2. Dans Stockmate, cliquez sur **Activer l'analyse** (Ctrl+Alt+A).
3. Une flèche verte va de la pièce à jouer vers sa case d'arrivée. Jouez ce que vous voulez : elle se met à jour après chaque coup.

La flèche suit la fenêtre quand vous la déplacez, la redimensionnez ou changez le zoom. Elle laisse passer tous les clics et disparaît quand
une autre fenêtre recouvre l'échiquier. **Masquer l'overlay** (Ctrl+Alt+O) la retire aussitôt sans arrêter l'analyse.

## Les informations affichées

- **Meilleur coup** : en notation internationale (K roi, Q dame, R tour, B fou, N cavalier).
- **Évaluation** : en pions, du point de vue des blancs. `+0,8` : léger avantage blanc. `+M3` : les blancs matent en 3 coups.
- **Confiance estimée** : dit si l'analyse s'est stabilisée (même coup, évaluation stable, profondeur, durée). **Ce n'est pas une probabilité de
  victoire** : une position perdue peut très bien afficher 97 %.
- **Profondeur** et **temps d'analyse** de Stockfish.

## Entraînement et révision

- **Entraînement** : échiquier d'analyse, partie contre l'ordinateur ou position libre. **Importer une position FEN** permet de travailler sans
  navigateur : cliquez sur une pièce, puis sur sa case d'arrivée.
- **Révision** : partie terminée. Importez son PGN et parcourez-la avec les flèches du clavier, ou ouvrez sa page de révision sur Chess.com.

## Parties en direct

L'analyse se coupe d'elle-même dès qu'une fenêtre de navigateur affiche une page de Chess.com ou de Lichess qui est, ou pourrait être, une partie
en cours : jeu en ligne, parties par correspondance, accueil, problèmes. Cela vaut aussi pour une position importée. Aucun réglage ne permet
de désactiver cette protection. Si le message apparaît alors que vous ne jouez pas, fermez l'onglet concerné ou ouvrez une page d'analyse.

Stockmate voit l'onglet actif de chaque fenêtre, pas les autres appareils ni, en général, les onglets en arrière-plan (Firefox les montre
aussi : une page de jeu oubliée dans un onglet peut alors bloquer l'analyse). Sur les autres sites, la protection
ne sait pas reconnaître une partie en direct : c'est à vous de ne pas l'utiliser contre un adversaire.

## Si l'échiquier est mal lu

| Problème | Solution |
|---|---|
| Une pièce est fausse | **Corriger** : choisissez une pièce sous l'échiquier, cliquez sur la case, puis **Valider** |
| Mauvais camp au trait | Cliquez sur **Trait aux blancs / noirs** |
| Échiquier à l'envers | Bouton **Retourner l'échiquier** |
| Échiquier introuvable | Ramenez le navigateur au premier plan et attendez 2 secondes. Sinon : |
| Toujours introuvable | **Rechercher un échiquier** (Ctrl+Alt+D), puis **Placer à la main** |

Les jeux de pièces en deux dimensions sont bien reconnus. Ceux qui imitent de vraies pièces (Club, Metal, Tournament sur Chess.com) le sont
moins bien : partez de la position initiale, toujours reconnue, ou corrigez à la main. Les échiquiers en 3D ne sont pas pris en charge.

Quand Stockmate découvre une position en cours de partie, une image ne dit pas tout : il déduit le trait du dernier coup surligné et suppose le roque possible si le
roi et la tour sont sur leur case de départ. Vérifiez le trait dans ce cas.

## Paramètres

Tout est appliqué et enregistré immédiatement. Pour une analyse plus poussée, augmentez le temps et la profondeur ; pour ménager le
processeur, baissez le nombre de threads. Pour changer un raccourci, cliquez dans son champ et tapez la combinaison ; Suppr le désactive.

## Vie privée

Tout se passe sur votre ordinateur. Stockmate n'envoie rien sur Internet, n'enregistre aucune capture, ne clique jamais et ne lit pas les
données de votre compte. Il consulte l'adresse des pages ouvertes uniquement pour reconnaître une partie en direct.
