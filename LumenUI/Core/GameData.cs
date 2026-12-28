using System;
using Dalamud.Game.Inventory;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace LumenUI.Core;

public static class GameData
{
    public static unsafe uint Gil
    {
        get
        {
            var m = InventoryManager.Instance();
            return m == null ? 0 : m->GetGil();
        }
    }

    public static (int Used, int Total) BagSlots()
    {
        int used = 0, total = 0;
        for (var t = GameInventoryType.Inventory1; t <= GameInventoryType.Inventory4; t++)
        {
            foreach (ref readonly var i in Services.Inventory.GetInventoryItems(t))
            {
                total++;
                if (!i.IsEmpty) used++;
            }
        }

        return (used, total);
    }

    /// <summary>État de la pièce la plus abîmée, en %.</summary>
    public static float? LowestCondition()
    {
        float? low = null;
        foreach (ref readonly var i in Services.Inventory.GetInventoryItems(GameInventoryType.EquippedItems))
        {
            if (i.IsEmpty || i.InventorySlot == 13) continue; // 13 : cristal de job, sans usure
            low = Math.Min(low ?? 100f, i.Condition / 300f);
        }

        return low;
    }

    /// <summary>Nombre de pièces portées dont la symbiose est complète.</summary>
    public static int FullSpiritbond()
    {
        var count = 0;
        foreach (ref readonly var i in Services.Inventory.GetInventoryItems(GameInventoryType.EquippedItems))
            if (!i.IsEmpty && i.InventorySlot != 13 && !i.IsCollectable && i.SpiritbondOrCollectability >= 10000)
                count++;
        return count;
    }

    public static string EorzeaTime()
    {
        // Une heure d'Éorzéa dure 175 secondes réelles.
        var minutes = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 144 / 7 / 60000 % 1440;
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }
}
