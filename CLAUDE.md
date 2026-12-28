# LumenUI

Plugin Dalamud (API 15, .NET 10, C#) pour FF14 : suite d'interface modulaire à la manière d'EllesmereUI. Textes affichés et journaux en anglais, avec les termes officiels du jeu (les nombres aussi : `InvariantCulture`) ; commentaires et documentation en français.

## Commandes

- Compiler : `dotnet build LumenUI/LumenUI.csproj -c Release` (zéro avertissement attendu)
- Préparer Linux : `source scripts/setup.sh` ; `bash scripts/setup.sh --update` après une mise à jour de Dalamud
- Aucun test automatique. Le jeu ne tourne pas ici : dire ce qui reste à vérifier en jeu, ne jamais annoncer un rendu comme testé.

## Organisation

- `LumenUI/Plugin.cs` : cycle de vie, commandes, masquage de la mini-carte du jeu
- `LumenUI/Core/Theme.cs` : couleurs et briques de dessin. Aucune couleur en dur dans les modules, sauf ombres.
- `LumenUI/Core/HudElement.cs` : base des éléments fixes, déplacement et aimantation
- `LumenUI/Core/Snapping.cs` : aimantation, partagée avec les fenêtres du jeu
- `LumenUI/Core/ItemView.cs` : copie d'un objet en lecture seule, case et infobulle
- `LumenUI/Core/LateServices.cs` : services demandés après la connexion. Ne jamais les mettre dans `Services` : ils attendent l'affichage du jeu et bloqueraient son lancement.
- `LumenUI/Core/Collectibles.cs`, `LumenUI/Core/ItemSources.cs` : collections et provenance des objets, lues dans les tables du jeu par petits morceaux
- `LumenUI/Core/Storage.cs` : où est chaque objet ; sacoche et servants retenus à l'ouverture. `LumenUI/Core/Wishes.cs` : liste d'envies
- `LumenUI/Modules/MainMenu.cs` : liste unique des fenêtres et des modes, reprise par le menu et par les options. Une nouvelle fenêtre s'y ajoute, avec sa page dans `SettingsWindow`
- `LumenUI/Modules/KeybindMode.cs` : raccourcis au survol. Seul endroit qui change un réglage du jeu pour de bon, à la demande du joueur
- `LumenUI/Modules/` : un fichier par module, chacun désactivable dans `Config`
- `LumenUI/Core/Canvas.cs`, `LumenUI/Core/Artwork.cs` : dessin des icônes et boutons, sans dépendance à Dalamud. Augmenter `ArtVersion` dans `GameArt` à chaque changement de dessin.
- `LumenUI/Modules/GameArt.cs` : fabrique ces images et les propose au jeu par Penumbra (mod temporaire). Le jeu garde les images d'interface déjà chargées : elles sont proposées dans le constructeur, au démarrage (`LoadSync`, `LoadRequiredState` 2). Ne rien dessiner ni lire dans l'interface du jeu avant la connexion.
- `LumenUI/Modules/GameWindows.cs` : déplacement et teinte des fenêtres du jeu, à la manière d'ElvUI

## Règles

- Vérifier une API dans `$DALAMUD_HOME` (`Dalamud.xml`, `FFXIVClientStructs.xml`, ou ilspycmd) avant de l'utiliser : elle change à chaque grosse mise à jour.
- Tout pointeur du jeu est testé contre null et n'est jamais gardé d'une image à l'autre.
- Un pointeur non null peut être périmé : `try`/`catch` ne rattrape pas une lecture invalide, le jeu se ferme. Ne pas suivre les textes des marqueurs de carte (`TooltipString`).
- Lire les données du jeu dans `Draw` ou `Framework.Update`, jamais dans une tâche de fond.
- Toute modification de l'interface du jeu est annulée dans `Dispose`.
- Chaque `Push` ImGui a son `Pop`, chaque `Begin` son `End`. Tailles multipliées par `Theme.Scale`.
- Suivre les règles des plugins Dalamud : pas d'automatisation, pas d'action envoyée au serveur sans clic du joueur, pas d'avantage injuste (ex. ennemis cachés sur la carte).
- Les actions sur les objets s'ajoutent une par une, après test en jeu de la précédente.

## Feuille de route

1. Valider en jeu la version 0.1 (inventaire, fiche, mini-carte, barre)
2. Interactions : utiliser, équiper, déplacer
3. Remplacement complet des fenêtres du jeu
4. Mini-carte : rotation avec la caméra, brouillard des zones non explorées
