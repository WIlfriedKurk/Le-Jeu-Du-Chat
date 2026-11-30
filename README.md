# Jeu du Chat

Jeu de chat (tag) en première personne avec du parkour rapide, fait avec Unity 6 (6000.6).
On se touche en se mettant une claque.

## Modes de jeu

- **Chat classique** : le chat transmet son rôle d'une claque. À la fin, celui qui a été chat le plus longtemps perd.
- **Contamination** : chaque claque d'un chat contamine un survivant. Le dernier survivant gagne.
- **Bombe** : le porteur a 30 secondes pour refiler la bombe, sinon il explose et devient spectateur. Le dernier debout gagne.

## Multijoueur

- Écran partagé de 1 à 4 joueurs (clavier + souris, et manettes).
- En ligne : un joueur héberge (port UDP 7777), les autres rejoignent avec son adresse IP. Les bots complètent.

## Cartes

Arène, Toits de la ville, Labyrinthe et Chantier, construites en code (`Assets/Scripts/Maps/MapLibrary.cs`).

## Commandes

| Action | Clavier / souris | Manette |
|---|---|---|
| Bouger | ZQSD ou WASD | Stick gauche |
| Regarder | Souris | Stick droit |
| Sauter / escalader un mur | Espace | A |
| Sprint | Maj | LB |
| Glisser | C | B |
| Claque | Clic gauche | X ou RB |

## Ouvrir le projet

1. Unity Hub → Projets → Ajouter → choisir ce dossier (Unity 6000.6.11f1).
2. Menu **Jeu du Chat → Reconstruire l'arène**, puis Play.
3. Menu **Jeu du Chat → Créer l'exécutable Windows** pour produire `Build/JeuDuChat.exe`.

Le logo se régénère avec `Outils/Logo.ps1`.
