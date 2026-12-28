using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Inventory;
using Dalamud.Utility;
using Lumina.Excel.Sheets;

namespace LumenUI.Core;

/// <summary>Copie en lecture seule d'un objet, prête à afficher.</summary>
public sealed record ItemView
{
    public required uint Id { get; init; }
    public required string Name { get; init; }
    public required uint Icon { get; init; }
    public required byte Rarity { get; init; }
    public required uint ItemLevel { get; init; }
    public required byte EquipLevel { get; init; }
    public required string Jobs { get; init; }
    public required uint CategoryId { get; init; }
    public required string Category { get; init; }
    public required int CategoryOrder { get; init; }
    public required bool IsGear { get; init; }
    public required bool TwoHanded { get; init; }
    public required string Description { get; init; }
    public required uint SellPrice { get; init; }
    public required int Quantity { get; init; }
    public required bool Hq { get; init; }
    public required float Condition { get; init; }
    public required float Spiritbond { get; init; }
    public required IReadOnlyList<string> Materia { get; init; }
    public required GameInventoryType Container { get; init; }
    public required uint Slot { get; init; }

    public static ItemView? From(in GameInventoryItem item)
    {
        if (item.IsEmpty) return null;
        if (!Services.Data.GetExcelSheet<Item>().TryGetRow(item.BaseItemId, out var row)) return null;
        var category = row.ItemUICategory.ValueNullable;
        var gear = row.EquipSlotCategory.RowId != 0;
        var materia = new List<string>();
        if (gear)
        {
            foreach (var m in item.MateriaEntries)
            {
                if (m.Type.ValueNullable is not { } type) continue;
                var grade = (int)m.Grade.RowId;
                if (grade >= type.Item.Count) continue;
                var name = type.Item[grade].ValueNullable?.Name.ExtractText();
                var stat = type.BaseParam.ValueNullable?.Name.ExtractText();
                if (!string.IsNullOrEmpty(name)) materia.Add($"{name}  ({stat} +{type.Value[grade]})");
            }
        }

        return new ItemView
        {
            Id = item.BaseItemId,
            Name = row.Name.ExtractText(),
            Icon = row.Icon,
            Rarity = row.Rarity,
            ItemLevel = row.LevelItem.RowId,
            EquipLevel = row.LevelEquip,
            Jobs = row.ClassJobCategory.ValueNullable?.Name.ExtractText() ?? "",
            CategoryId = row.ItemUICategory.RowId,
            Category = category?.Name.ExtractText() ?? "",
            CategoryOrder = category is { } c ? c.OrderMajor * 256 + c.OrderMinor : int.MaxValue,
            IsGear = gear,
            TwoHanded = row.EquipSlotCategory.RowId == 13,
            Description = row.Description.ExtractText(),
            SellPrice = row.PriceLow,
            Quantity = item.Quantity,
            Hq = item.IsHq,
            Condition = item.Condition / 300f /* 30000 = 100 % */,
            Spiritbond = item.IsCollectable ? 0 : item.SpiritbondOrCollectability / 100f,
            Materia = materia,
            Container = item.ContainerType,
            Slot = item.InventorySlot,
        };
    }

    /// <summary>Dessine une case ; renvoie vrai si elle est survolée.</summary>
    public static bool DrawSlot(string id, ItemView? item, float size, bool showLevel, float alpha = 1f)
    {
        var dl = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(size);
        var rounding = Theme.Cfg.Rounding * Theme.Scale * 0.6f;
        ImGui.InvisibleButton(id, new Vector2(size));
        var hovered = ImGui.IsItemHovered();
        dl.AddRectFilled(min, max, Theme.U32(Theme.Panel), rounding);
        if (item == null)
        {
            dl.AddRect(min, max, Theme.U32(Theme.Border), rounding);
            return hovered;
        }

        Theme.Icon(dl, item.Icon, item.Hq, min + Vector2.One, max - Vector2.One, rounding, alpha);
        var color = Theme.Rarity(item.Rarity);
        dl.AddRect(min, max, Theme.U32(hovered ? Theme.Text : Theme.Alpha(color, alpha)), rounding, ImDrawFlags.None, hovered ? 2f : 1.4f);

        if (item.Quantity > 1)
        {
            var text = item.Quantity.ToString();
            var ts = ImGui.CalcTextSize(text);
            Theme.ShadowText(dl, max - ts - new Vector2(4, 1) * Theme.Scale, Theme.Alpha(Theme.Text, alpha), text);
        }
        else if (showLevel && item.IsGear && item.ItemLevel > 1)
        {
            var text = item.ItemLevel.ToString();
            var ts = ImGui.CalcTextSize(text);
            Theme.ShadowText(dl, new Vector2(max.X - ts.X - 4 * Theme.Scale, max.Y - ts.Y - Theme.Scale), Theme.Alpha(color, alpha), text);
        }

        return hovered;
    }

    public void DrawTooltip()
    {
        var s = Theme.Scale;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(330 * s);
        ImGui.TextColored(Theme.Rarity(Rarity), Hq ? $"{Name} (HQ)" : Name);
        ImGui.TextColored(Theme.Muted, Category);
        if (IsGear)
        {
            ImGui.TextUnformatted($"Item Level {ItemLevel}");
            ImGui.TextUnformatted($"Lv. {EquipLevel}  -  {Jobs}");
            ImGui.TextColored(Condition < 30f ? Theme.Warning : Theme.Text, $"Condition {Condition:0}%");
            if (Spiritbond > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(Theme.Muted, $"  Spiritbond {Spiritbond:0}%");
            }

            foreach (var m in Materia) ImGui.TextColored(Theme.Cfg.Accent, m);
        }

        if (!string.IsNullOrWhiteSpace(Description))
        {
            ImGui.Spacing();
            ImGui.TextUnformatted(Description);
        }

        if (SellPrice > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Theme.Muted, FormattableString.Invariant($"Sells for {SellPrice * (long)Math.Max(1, Quantity):N0} gil"));
        }

        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }
}
