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

- **Entraînement** : échiquier d'analyse, partie contre l'ordinateur, problème non classé ou position libre. **Importer une position FEN** permet de travailler sans
  navigateur : cliquez sur une pièce, puis sur sa case d'arrivée.
- **Révision** : partie terminée. Importez son PGN et parcourez-la avec les flèches du clavier, ou ouvrez sa page de révision sur Chess.com.

## Bilan complet d'une partie

1. Cliquez sur **Bilan complet**, puis choisissez la partie :
   - **vos parties Chess.com, y compris contre de vrais joueurs** : tapez votre nom de joueur, cliquez sur **Voir les parties**, puis sur la partie ;
   - **la partie affichée dans Stockmate**, par exemple celle qu'il vient de suivre contre l'ordinateur ;
   - **Coller un PGN**, pour une partie venue d'ailleurs (sur Chess.com : **Partager**, puis **PGN**).
2. Un pourcentage indique l'avancement. L'analyse prend jusqu'à 0,7 seconde par coup, soit environ une minute pour une longue partie.

La liste ne contient que des parties terminées : une partie peut mettre un moment à y apparaître. Son bilan fonctionne même si la page de la partie
est restée ouverte. Pour un PGN collé, fermez d'abord cette page : Stockmate ne peut pas savoir si la partie est finie.

Le bilan donne la précision des deux joueurs, au total et par phase, l'ouverture, la courbe des chances et une note pour chaque coup. Parcourez la partie
avec les flèches du clavier, la courbe ou **Moment clé suivant** : Stockmate explique chaque erreur et montre par une flèche le coup qu'il fallait jouer.

| Note | Sens |
|---|---|
| Brillant | Un sacrifice de pièce qui fonctionne, sans être déjà gagnant autrement |
| Critique | Le seul coup qui ne gâchait pas la position |
| Meilleur, Excellent, Bon | Le choix de Stockfish, ou une perte de 2 % puis 5 % de chances au plus |
| Théorie, Forcé | Coup d'ouverture connu, seul coup légal |
| Imprécision, Erreur, Gaffe | Perte de 5 à 10 %, de 10 à 20 %, de plus de 20 % de chances |
| Occasion manquée | L'adversaire venait de se tromper et le coup n'en profite pas |

Les limites en pourcentage sont celles que Chess.com publie. La précision suit la formule publique de Lichess, car celle de Chess.com est secrète : **les
chiffres seront proches de ceux de Chess.com, pas identiques**. Stockmate ne tient pas compte du classement des joueurs et n'estime pas de niveau Elo.
Les noms d'ouvertures sont en anglais.

## Problèmes de Chess.com

Stockmate fonctionne sur les problèmes **non classés** : problèmes personnalisés, problème du jour et problème ouvert par son numéro
(`chess.com/puzzles/problem/…`). Il se coupe sur les problèmes classés, Puzzle Rush et Puzzle Battle, où
[Chess.com interdit les moteurs](https://support.chess.com/en/articles/8583921).

## Parties en direct

L'analyse se coupe d'elle-même dès qu'une fenêtre de navigateur affiche une page de Chess.com ou de Lichess qui est, ou pourrait être, une partie
en cours : jeu en ligne, parties par correspondance, accueil, problèmes classés. Cela vaut aussi pour une position importée. Aucun réglage ne permet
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

Les jeux de pièces courants en deux dimensions sont reconnus d'emblée. Pour un jeu inhabituel (Club, Metal, Tournament sur Chess.com…), ouvrez une fois
un échiquier en **position de départ**, par exemple sur la page d'analyse, et attendez une seconde : Stockmate apprend ses pièces et s'en souvient ensuite,
y compris en milieu de partie et dans les problèmes. Il retient les 12 derniers jeux. Les échiquiers en 3D ne sont pas pris en charge.

Quand Stockmate découvre une position en cours de partie, une image ne dit pas tout : il déduit le trait du dernier coup surligné et suppose le roque possible si le
roi et la tour sont sur leur case de départ. Vérifiez le trait dans ce cas.

## Paramètres

Tout est appliqué et enregistré immédiatement. Pour une analyse plus poussée, augmentez le temps et la profondeur ; pour ménager le
processeur, baissez le nombre de threads. Pour changer un raccourci, cliquez dans son champ et tapez la combinaison ; Suppr le désactive.

## Vie privée

L'analyse et la lecture de l'écran se font sur votre ordinateur. Stockmate n'utilise Internet que si vous cliquez sur **Voir les parties** : il envoie alors à
Chess.com le nom de joueur tapé, et rien d'autre, pour recevoir la liste publique de ses parties terminées. Il n'enregistre aucune capture, ne clique jamais et ne lit pas les
données de votre compte. Il consulte l'adresse des pages ouvertes uniquement pour reconnaître une partie en direct.
