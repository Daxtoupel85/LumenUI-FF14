using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Inventory;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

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

    /// <summary>Jobs, artisans et récolteurs, sans les classes de départ, dans l'ordre des menus du jeu.</summary>
    public static (uint Id, string Name)[] Jobs() => Services.Data.GetExcelSheet<ClassJob>()
        .Where(j => (j.JobIndex > 0 || j.DohDolJobIndex >= 0) && !j.NameEnglish.IsEmpty)
        .OrderBy(j => j.UIPriority)
        .Select(j => (j.RowId, j.NameEnglish.ExtractText()))
        .ToArray();

    /// <summary>
    /// Catégories d'équipement qu'un job peut porter. Les colonnes de cette table suivent les numéros des jobs
    /// à partir de l'octet 4 : un nouveau job marche sans attendre que Lumina lui donne un nom.
    /// </summary>
    public static HashSet<uint> CategoriesOf(uint job) => Services.Data.GetExcelSheet<ClassJobCategory>()
        .Where(c => c.ExcelPage.ReadBool(c.RowOffset + 4 + job))
        .Select(c => c.RowId)
        .ToHashSet();

    public static string EorzeaTime()
    {
        // Une heure d'Éorzéa dure 175 secondes réelles.
        var minutes = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 144 / 7 / 60000 % 1440;
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }
}
