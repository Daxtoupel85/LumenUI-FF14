using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace LumenUI.Core;

/// <summary>
/// Essaie des pièces dans la cabine d'essayage du jeu, sur un clic du joueur. Tout se passe sur son PC :
/// rien n'est envoyé au serveur.
/// </summary>
public static class FittingRoom
{
    private const int Step = 120; // entre deux pièces, en ms
    private const int OpeningLimit = 4000;

    private static readonly Queue<uint> Pending = new();
    private static long next, giveUp;
    private static bool opening;

    public static void Try(IEnumerable<uint> items)
    {
        Pending.Clear();
        foreach (var item in items) Pending.Enqueue(item);
        opening = false;
        next = 0;
    }

    public static unsafe void Update()
    {
        if (Pending.Count == 0) return;
        var now = Environment.TickCount64;
        if (now < next) return;
        var agent = AgentTryon.Instance();
        if (agent == null || (opening && now > giveUp))
        {
            Pending.Clear();
            return;
        }

        // La première pièce ouvre la cabine ; les autres attendent qu'elle soit prête.
        if (opening && !agent->IsAddonReady()) return;
        if (!agent->IsAddonReady())
        {
            opening = true;
            giveUp = now + OpeningLimit;
        }
        else
        {
            opening = false;
        }

        AgentTryon.TryOn(0, Pending.Dequeue(), 0, 0, 0, false);
        next = now + Step;
    }
}
