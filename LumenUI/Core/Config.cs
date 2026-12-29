using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace LumenUI.Core;

public enum GroupMode { Simple, Detailed, Bags, None }
public enum ActiveFrameMode { Theme, Custom, None }
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
public enum SortMode { Category, Name, ItemLevel, Rarity, Quantity }

[Serializable]
public sealed class Config : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Modules
    public bool InventoryEnabled = true;
    public bool CharacterEnabled = true;
    public bool MinimapEnabled = true;
    public bool InfoBarEnabled = true;
    public bool ChecklistEnabled = true;
    public bool CollectionsEnabled = true;
    public bool FinderEnabled = true;

    // Thème
    public Vector4 Accent = new(0.36f, 0.72f, 0.96f, 1f);
    public Vector4 Background = new(0.055f, 0.065f, 0.085f, 0.95f);
    public float Rounding = 8f;

    // Inventaire
    public float SlotSize = 44f;
    public GroupMode Grouping = GroupMode.Simple;
    public SortMode Sorting = SortMode.Category;
    public bool ShowItemLevel = true;
    public bool InventoryFollowsGame;

    // Fiche personnage
    public bool CharacterFollowsGame;

    // Mini-carte
    public float MinimapSize = 230f;
    public float MinimapZoom = 1.6f;
    public bool MinimapHideNative = true;
    public bool MinimapStaticIcons = true;
    public bool MinimapQuestIcons = true;
    public bool MinimapParty = true;
    public float MinimapOpacity = 1f;
    public bool MinimapButton = true;
    public Corner MinimapButtonCorner = Corner.TopRight;
    public bool MinimapCollapsed; // repliée en une fine barre par son bouton

    // Fenêtres du jeu
    public bool GameWindowsMove = true;
    public bool GameWindowsSkin = true;
    public float GameSkinStrength = 1f;

    // Contour de la fenêtre active ; la couleur reste transparente tant que le joueur n'en a pas choisi.
    public ActiveFrameMode ActiveFrame = ActiveFrameMode.Theme;
    public Vector4 ActiveFrameColor;

    // Coin haut gauche de chaque fenêtre du jeu déplacée, en fraction de l'écran.
    public Dictionary<string, Vector2> GamePositions = new();

    // Images du jeu redessinées, appliquées par Penumbra
    public bool JobIconsReplace = true;
    public bool ButtonsReplace = true;
    public bool ChatReplace = true;
    public Vector4 RoleTank = new(0.22f, 0.42f, 0.86f, 1f);
    public Vector4 RoleHealer = new(0.24f, 0.66f, 0.34f, 1f);
    public Vector4 RoleDamage = new(0.80f, 0.25f, 0.27f, 1f);
    public Vector4 RoleCrafter = new(0.58f, 0.40f, 0.80f, 1f);
    public Vector4 RoleGatherer = new(0.80f, 0.62f, 0.24f, 1f);

    // Barre d'infos
    public bool BarClock = true;
    public bool BarEorzea = true;
    public bool BarGil = true;
    public bool BarSlots = true;
    public bool BarDurability = true;
    public bool BarFps = true;
    public bool BarChecklist = true;

    // Pense-bête
    public bool ChecklistOpen;
    public bool ChecklistHideDone;
    public bool ChecklistNotify = true;
    public HashSet<string> ChecklistHidden = new();
    public List<ManualTask> ManualTasks = new();
    public bool ManualSeeded; // tâches de départ déjà ajoutées

    // Cabine d'essayage : agrandissement voulu, taille d'origine et dernière taille posée (0 : aucune).
    public float FittingRoomSize = 1.5f;
    public float FittingRoomBase;
    public float FittingRoomApplied;

    // Par personnage, d'après son numéro de contenu.
    public Dictionary<ulong, CharacterStore> Characters = new();

    // Position du centre de chaque élément du HUD, en fraction de l'écran.
    public Dictionary<string, Vector2> Positions = new();

    public CharacterStore Character(ulong id)
    {
        if (!Characters.TryGetValue(id, out var store)) Characters[id] = store = new CharacterStore();
        return store;
    }

    public void Save() => Services.Interface.SavePluginConfig(this);
}
