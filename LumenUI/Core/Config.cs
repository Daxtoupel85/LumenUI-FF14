using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace LumenUI.Core;

public enum GroupMode { Simple, Detailed, Bags, None }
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

    // Fenêtres du jeu
    public bool GameWindowsMove = true;
    public bool GameWindowsSkin = true;
    public float GameSkinStrength = 1f;

    // Coin haut gauche de chaque fenêtre du jeu déplacée, en fraction de l'écran.
    public Dictionary<string, Vector2> GamePositions = new();

    // Barre d'infos
    public bool BarClock = true;
    public bool BarEorzea = true;
    public bool BarGil = true;
    public bool BarSlots = true;
    public bool BarDurability = true;
    public bool BarFps = true;

    // Position du centre de chaque élément du HUD, en fraction de l'écran.
    public Dictionary<string, Vector2> Positions = new();

    public void Save() => Services.Interface.SavePluginConfig(this);
}
