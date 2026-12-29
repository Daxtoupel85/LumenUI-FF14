using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace LumenUI.Core;

/// <summary>
/// Essaie des pièces dans la cabine d'essayage du jeu, sur un clic du joueur. Tout se passe sur son PC :
/// rien n'est envoyé au serveur.
/// </summary>
public static class FittingRoom
{
    private static uint[] pending = [];
    private static float current; // agrandissement posé sur la cabine ouverte (0 : fermée)

    /// <summary>Taille de l'écran, notée pendant le dessin.</summary>
    public static Vector2 Screen { get; set; }

    /// <summary>Montre ces pièces, et seulement elles, par-dessus la tenue portée.</summary>
    public static void Try(params uint[] items) => pending = items;

    public static void Update()
    {
        Resize();
        TryPending();
    }

    private static unsafe AtkUnitBase* Window()
    {
        var agent = AgentTryon.Instance();
        var manager = RaptureAtkUnitManager.Instance();
        if (agent == null || manager == null || !agent->IsAddonReady()) return null;
        var addon = manager->GetAddonById((ushort)agent->GetAddonId());
        return addon == null || !addon->IsReady || addon->RootNode == null ? null : addon;
    }

    /// <summary>
    /// Agrandit la cabine à son ouverture ou quand le réglage change, jamais à chaque image :
    /// le joueur garde la main sur sa taille avec les commandes du jeu.
    /// </summary>
    private static unsafe void Resize()
    {
        var cfg = Theme.Cfg;
        var addon = Window();
        if (addon == null)
        {
            current = 0;
            return;
        }

        if (current == cfg.FittingRoomSize || Screen.X <= 0 || Screen.Y <= 0) return;
        var scale = addon->GetScale();
        if (scale <= 0) return;
        // Le jeu peut rouvrir la cabine à la taille qu'on lui a donnée : ne pas l'agrandir une deuxième fois.
        if (cfg.FittingRoomBase <= 0 || MathF.Abs(scale - cfg.FittingRoomApplied) > 0.01f) cfg.FittingRoomBase = scale;
        var natural = new Vector2(addon->GetScaledWidth(true), addon->GetScaledHeight(true)) * (cfg.FittingRoomBase / scale);
        if (natural.X < 1 || natural.Y < 1) return;
        var factor = MathF.Min(cfg.FittingRoomSize, MathF.Min(Screen.X, Screen.Y * natural.X / natural.Y) * 0.95f / natural.X);
        var target = cfg.FittingRoomBase * MathF.Max(1, factor);
        current = cfg.FittingRoomSize;
        if (MathF.Abs(target - scale) > 0.01f) addon->SetScale(target, true);
        if (MathF.Abs(target - cfg.FittingRoomApplied) > 0.001f)
        {
            cfg.FittingRoomApplied = target;
            cfg.Save();
        }

        // Agrandie, elle pourrait dépasser de l'écran.
        var limit = Vector2.Max(Vector2.Zero, Screen - natural * (target / cfg.FittingRoomBase));
        var place = Vector2.Clamp(new Vector2(addon->X, addon->Y), Vector2.Zero, limit);
        if (place != new Vector2(addon->X, addon->Y)) addon->SetPosition((short)place.X, (short)place.Y);
    }

    /// <summary>Rend à la cabine ouverte sa taille d'origine. À appeler dans le fil du jeu.</summary>
    public static unsafe void Restore()
    {
        pending = [];
        var cfg = Theme.Cfg;
        var addon = Window();
        if (addon != null && cfg.FittingRoomBase > 0 && MathF.Abs(addon->GetScale() - cfg.FittingRoomApplied) <= 0.01f)
            addon->SetScale(cfg.FittingRoomBase, true);
        current = 0;
    }

    /// <summary>
    /// Le jeu vide la cabine à chaque nouvelle pièce, sauf si son option « Save/Delete Outfit » est active. Elle est
    /// donc coupée pour la première pièce, qui efface l'essai précédent, puis activée pour que les autres s'ajoutent.
    /// </summary>
    private static unsafe void TryPending()
    {
        if (pending.Length == 0) return;
        var items = pending;
        pending = [];
        var agent = AgentTryon.Instance();
        if (agent == null) return;
        agent->SaveDeleteOutfit = false;
        foreach (var item in items)
        {
            // Ouvre aussi la cabine si elle est fermée.
            AgentTryon.TryOn(0, item, 0, 0, 0, false);
            if (items.Length > 1) agent->SaveDeleteOutfit = true;
        }
    }
}
