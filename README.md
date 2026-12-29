# LumenUI-FF14

Interface modulaire pour Final Fantasy XIV, sous forme de plugin [Dalamud](https://github.com/goatcorp/Dalamud) : inventaire, fiche personnage, mini-carte carrée, barre d'infos, et fenêtres du jeu déplaçables et teintées aux couleurs du thème.

Les textes du plugin sont en anglais, comme le client du jeu visé. Version de développement. Les plugins tiers ne sont pas autorisés par Square Enix : à utiliser à tes risques.

## Accès

Le petit bouton en forme d'éclat, dans un coin de la mini-carte, ouvre le menu de toutes les fenêtres ; un clic droit ouvre les options. Le « - » du coin opposé replie la carte en une fine barre avec les coordonnées, le « + » la rouvre. Chaque fenêtre a le même menu à côté de sa croix. Les options sont rangées en pages : une par module.

## Commandes

| Commande | Effet |
| --- | --- |
| `/lumen` | Options |
| `/lumen inv` | Inventaire |
| `/lumen char` | Fiche personnage |
| `/lumen todo` | Pense-bête : roulettes, tribus, livraisons, servants et alertes |
| `/lumen col` | Collections : ce qui manque, où l'obtenir, essayage des tenues et des pièces, équipement et armes filtrés par job |
| `/lumen find` | Chercher un objet partout : sacs, arsenal, sacoche, commode, armoire et servants (`/lumen find potion` cherche tout de suite), et le grand ménage |
| `/lumen bind` | Raccourcis au survol : souris sur une case de la barre d'action, puis la touche ; Échap l'enlève |
| `/lumen edit` | Déplacer les éléments et les fenêtres du jeu (Maj coupe l'aimantation, clic droit rend sa place à une fenêtre du jeu) |

## Icônes et boutons

Les icônes de job deviennent des logos blancs au halo néon, à la couleur du rôle et sans fond. Les cadres, les fonds, les boutons des fenêtres, les cases d'objets et d'actions, le chat et le menu principal deviennent plats et carrés, aux couleurs du thème ; le contour de la fenêtre active a sa propre couleur, réglable. Il faut [Penumbra](https://github.com/xivdev/Penumbra) avec une collection « Interface ». Les images sont fabriquées sur ton PC à partir de celles du jeu : aucun fichier du jeu n'est modifié ni distribué. Relance le jeu après un changement pour tout voir.

Style inspiré de [Frost UI](https://github.com/Sevii77/frost_ui), de Sevii77 ; aucune de ses images n'est reprise.

## Développer sous Windows

1. Installer XIVLauncher (lancé une fois avec Dalamud), Git et le SDK .NET 10.
2. `dotnet build LumenUI/LumenUI.csproj -c Release`
3. En jeu, `/xlsettings` > Experimental > Dev Plugin Locations : ajouter le chemin complet de `LumenUI\bin\Release\LumenUI.dll`.
4. `/xlplugins` > Dev Tools : activer LumenUI, et son rechargement automatique si proposé.

Sous Linux : `source scripts/setup.sh` installe le nécessaire.

## Publier une version

```
git tag v0.1.1
git push origin v0.1.1
```

GitHub compile et crée la version. Si le dépôt est public, elle s'installe et se met à jour dans Dalamud en ajoutant cette adresse dans `/xlsettings` > Experimental > Custom Plugin Repositories :

`https://github.com/Daxtoupel85/LumenUI-FF14/releases/latest/download/repo.json`
