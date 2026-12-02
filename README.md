# Halloween Monster

Adaptation jouable sous Unity du jeu « Halloween Monster » de *The Devil's Plan* (saison 2, Netflix).
Plusieurs joueurs sur le même appareil (on se le passe pour les choix secrets), avec des bots pour compléter la table.

> ⚠️ **Spoiler** — le jeu contient la règle cachée de l'épisode. Elle n'est pas décrite dans ce README ;
> sa logique est isolée dans `Assets/HalloweenMonster/Scripts/Core/HiddenRule.cs`. N'ouvre pas ce fichier si tu n'as pas vu l'épisode.

## Lancer le jeu

1. Unity Hub → *Add* → *Add project from disk* → ce dossier.
2. Version : **Unity 6** (projet créé avec 6000.6, modèle 2D URP).
3. Ouvre `Assets/Scenes/SampleScene` (ou n'importe quelle scène) et appuie sur **Play**.
   Le jeu démarre tout seul : aucune scène ni prefab à configurer.

Pensé pour un écran en paysage (PC, Mac, tablette).

## Règles en bref

- Chaque joueur commence avec **5 PV** et une **Dague** (3 dégâts, réutilisable).
- Le **cœur** d'un monstre = ses points de vie = les PV qu'il rapporte à celui qui porte le coup final, avec tout son butin.
- Chaque round : transferts de PV entre alliés → choix secret d'une cible et d'une arme → résolution dans l'ordre du tour (PV décroissants).
- Une attaque ne rate jamais ; les dégâts en trop sont perdus ; seuls les vainqueurs sont annoncés.
- Armes spéciales à usage unique : Poison, Glace, Doubles épées, Grenade, Dynamite. Objets à 1 Piece : Scouter, changement d'ordre.
- Alliances de 3 joueurs max, définitives ; score final = moyenne de l'alliance. Le meilleur score gagne 6 Pieces.

## Écran de configuration

| Colonne | Rôle |
|---|---|
| Nom | Nom affiché du joueur |
| Contrôle | Humain (on lui passe l'appareil) ou Bot |
| Alliance | `—` sans alliance · `A` à `E` : même lettre = alliés (3 max) |

Options : Pieces de départ, nombre de rounds, niveau des bots, activation de la règle cachée (et si les bots la connaissent / si elle est indiquée à l'écran).

## Monstres

| Ordre | Monstre | ♥ | Butin |
|---|---|---|---|
| Champ 1 | Monstre-arbre | 9 | Grenade + Doubles épées |
| Champ 2 | Citrouille | 5 | Poison |
| Champ 3 | Dokkaebi | 18 | Grenade + 1 Piece |
| File | Méduse | 15 | 1 Piece |
| File | Sorcière | 15 | Dynamite + 1 Piece |
| File | Momie | 7 | Grenade + Poison |
| File | Clown | 12 | 2 Grenades |
| File | Fantôme* | 10 | Glace + 1 Piece |
| File | Faucheuse* | 20 | 2 Pieces |

\* valeurs estimées (non visibles dans l'épisode).

Les silhouettes, icônes et textures sont des créations originales, dessinées pour ce projet (pas les visuels de l'émission).

## Structure

```
Assets/HalloweenMonster/
  Scripts/Core/      Moteur en C# pur, sans dépendance Unity (règles, bots)
  Scripts/Unity/     Interface UI Toolkit, construite en code, démarrage automatique
  Resources/HalloweenMonster/
    HalloweenMonster.uss   Feuille de style
    Art/                   Silhouettes, icônes, textures
Tools/Simulation/    Console .NET qui simule des parties de bots pour tester le moteur
```

Simulation (SDK .NET 8 requis) :

```
dotnet run --project Tools/Simulation -- 500
```

## Projet non officiel

Projet de fan, sans lien avec Netflix ni la production de *The Devil's Plan*.
