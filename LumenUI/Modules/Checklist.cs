using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using LumenUI.Core;
using InstanceContent = FFXIVClientStructs.FFXIV.Client.Game.UI.InstanceContent;
using InventoryManager = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager;
using PlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;
using QuestManager = FFXIVClientStructs.FFXIV.Client.Game.QuestManager;
using RetainerManager = FFXIVClientStructs.FFXIV.Client.Game.RetainerManager;
using SatisfactionSupplyManager = FFXIVClientStructs.FFXIV.Client.Game.SatisfactionSupplyManager;

namespace LumenUI.Modules;

/// <summary>Pense-bête : ce qui reste à faire aujourd'hui et cette semaine, les servants et les alertes. Lecture seule.</summary>
public sealed class Checklist
{
    private sealed record Line(string Id, string Label, string Value, bool Done, bool Warn = false, ManualTask? Task = null, Wish? Wish = null, string Tip = "");

    private const int TribeLevel = 41;
    private const int DeliveryLevel = 60;
    private const int TomestoneLevel = 100;
    private const int LowCondition = 30;
    private const int FewSlots = 5;

    private readonly List<Line> alerts = [];
    private readonly List<Line> roulettes = [];
    private readonly List<Line> daily = [];
    private readonly List<Line> weekly = [];
    private readonly List<Line> retainers = [];
    private readonly List<Line> wishes = [];
    private readonly HashSet<string> announced = [];
    private ContentRoulette[]? rouletteRows;
    private ClassJob[]? jobs;
    private string newTask = "";
    private bool newWeekly;
    private long nextRefresh;

    private static Config Cfg => Theme.Cfg;

    /// <summary>Appelé quand le joueur clique sur une envie.</summary>
    public Action<Wish>? OpenWish { get; init; }

    /// <summary>Nombre de lignes encore à faire, pour la barre d'infos.</summary>
    public int Remaining { get; private set; }

    public void Toggle()
    {
        Cfg.ChecklistOpen = !Cfg.ChecklistOpen;
        Cfg.Save();
    }

    /// <summary>Dernière remise à zéro du jour : 15 h UTC.</summary>
    public static DateTime LastDaily(DateTime utc)
    {
        var reset = utc.Date.AddHours(15);
        return reset > utc ? reset.AddDays(-1) : reset;
    }

    /// <summary>Dernière remise à zéro de la semaine : mardi, 8 h UTC.</summary>
    public static DateTime LastWeekly(DateTime utc)
    {
        var days = ((int)utc.DayOfWeek - (int)DayOfWeek.Tuesday + 7) % 7;
        var reset = utc.Date.AddDays(-days).AddHours(8);
        return reset > utc ? reset.AddDays(-7) : reset;
    }

    public void Update()
    {
        var now = Environment.TickCount64;
        if (!Cfg.ChecklistEnabled || now < nextRefresh || !Services.Player.IsLoaded) return;
        nextRefresh = now + 1000;
        var store = Cfg.Character(Services.Player.ContentId);
        ReadRetainers(store);
        foreach (var list in new[] { alerts, roulettes, daily, weekly, retainers, wishes }) list.Clear();
        ReadGame();
        AddManual(store);
        AddRetainers(store);
        AddWishes(store);
        AddAlerts();
        Remaining = roulettes.Concat(daily).Concat(weekly).Count(l => !l.Done && !Cfg.ChecklistHidden.Contains(l.Id));
    }

    private int BestLevel()
    {
        jobs ??= Services.Data.GetExcelSheet<ClassJob>().Where(j => j.RowId > 0).ToArray();
        var best = 0;
        foreach (var job in jobs) best = Math.Max(best, Services.Player.GetClassJobLevel(job));
        return best;
    }

    private unsafe void ReadGame()
    {
        var level = BestLevel();
        rouletteRows ??= Services.Data.GetExcelSheet<ContentRoulette>()
            .Where(r => r is { IsInDutyFinder: true, IsGoldSaucer: false, CompletionArrayIndex: >= 0 } && !r.Name.IsEmpty)
            .OrderBy(r => r.SortKey).ToArray();

        var content = InstanceContent.Instance();
        if (content != null)
        {
            foreach (var row in rouletteRows)
            {
                if (row.RequiredLevel > level) continue;
                var name = row.Name.ExtractText();
                var colon = name.IndexOf(": ", StringComparison.Ordinal);
                roulettes.Add(new Line($"roulette{row.RowId}", colon < 0 ? name : name[(colon + 2)..], "", content->IsRouletteComplete((byte)row.RowId)));
            }
        }

        var quests = QuestManager.Instance();
        if (quests != null && level >= TribeLevel)
        {
            var left = quests->GetBeastTribeAllowance();
            daily.Add(new Line("tribes", "Allied Society Quests", left == 0 ? "" : $"{left} left", left == 0));
        }

        var deliveries = SatisfactionSupplyManager.Instance();
        if (deliveries != null && level >= DeliveryLevel)
        {
            var left = deliveries->GetRemainingAllowances();
            weekly.Add(new Line("deliveries", "Custom Deliveries", left <= 0 ? "" : $"{left} left", left <= 0));
        }

        var player = PlayerState.Instance();
        if (player != null && level >= DeliveryLevel)
        {
            if (!player->HasWeeklyBingoJournal || player->IsWeeklyBingoExpired())
            {
                weekly.Add(new Line("bingo", "Wondrous Tails", "pick up journal", false));
            }
            else
            {
                var stickers = player->WeeklyBingoNumPlacedStickers;
                weekly.Add(new Line("bingo", "Wondrous Tails", $"{stickers} / 9", stickers >= 9));
            }
        }

        var inventory = InventoryManager.Instance();
        var limit = InventoryManager.GetLimitedTomestoneWeeklyLimit();
        if (inventory != null && limit > 0 && level >= TomestoneLevel)
        {
            var count = inventory->GetWeeklyAcquiredTomestoneCount();
            weekly.Add(new Line("tomestones", "Weekly Tomestones", $"{count} / {limit}", count >= limit));
        }
    }

    private void AddManual(CharacterStore store)
    {
        if (!Cfg.ManualSeeded)
        {
            Cfg.ManualSeeded = true;
            Cfg.ManualTasks.Add(new ManualTask { Id = "mini", Name = "Mini Cactpot" });
            Cfg.ManualTasks.Add(new ManualTask { Id = "challenge", Name = "Challenge Log", Weekly = true });
            Cfg.Save();
        }

        var utc = DateTime.UtcNow;
        foreach (var task in Cfg.ManualTasks)
        {
            var done = store.Done.TryGetValue(task.Id, out var when) && when >= (task.Weekly ? LastWeekly(utc) : LastDaily(utc));
            (task.Weekly ? weekly : daily).Add(new Line($"manual_{task.Id}", task.Name, "", done, false, task));
        }
    }

    private static unsafe void ReadRetainers(CharacterStore store)
    {
        var manager = RetainerManager.Instance();
        if (manager == null || !manager->IsReady) return;
        var list = new List<RetainerInfo>();
        foreach (ref var r in manager->Retainers)
        {
            if (r.RetainerId == 0 || !r.Available) continue;
            list.Add(new RetainerInfo { Name = r.NameString, Busy = r.VentureId != 0, End = r.VentureComplete });
        }

        if (list.Count == 0) return;
        var same = list.Count == store.Retainers.Count
            && list.Zip(store.Retainers).All(p => p.First.Name == p.Second.Name && p.First.Busy == p.Second.Busy && p.First.End == p.Second.End);
        if (same) return;
        store.Retainers = list;
        Cfg.Save();
    }

    private void AddRetainers(CharacterStore store)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var finished = new List<string>();
        foreach (var r in store.Retainers)
        {
            var over = r.Busy && r.End <= now;
            var value = !r.Busy ? "no venture" : over ? "complete" : Duration(TimeSpan.FromSeconds(r.End - now));
            retainers.Add(new Line($"retainer_{r.Name}", r.Name, value, r.Busy && !over, over));
            if (over && announced.Add($"{Services.Player.ContentId}_{r.Name}_{r.End}")) finished.Add(r.Name);
        }

        if (finished.Count > 0) Notify(finished.Count == 1 ? "A retainer has returned" : $"{finished.Count} retainers have returned", string.Join(", ", finished));
    }

    private void AddWishes(CharacterStore store)
    {
        foreach (var wish in store.Wishes)
        {
            var id = $"wish_{wish.Kind}_{wish.Id}";
            var state = Wishes.Read(wish, store);
            wishes.Add(new Line(id, wish.Name, state.Value, state.Owned, state.Affordable, null, wish, string.Join("\n", state.Lines)));
            if (!state.Affordable) announced.Remove(id);
            else if (!Cfg.ChecklistHidden.Contains(id) && announced.Add(id)) Notify("You can afford a wish", wish.Name);
        }
    }

    private void AddAlerts()
    {
        var low = GameData.LowestCondition();
        Alert("condition", low < LowCondition, "Gear needs repair", $"{low:0}%");
        var (used, total) = GameData.BagSlots();
        Alert("bags", total > 0 && total - used <= FewSlots, "Bags almost full", $"{total - used} free");
        var ready = GameData.FullSpiritbond();
        Alert("spiritbond", ready > 0, "Materia ready to extract", ready == 1 ? "1 item" : $"{ready} items");
    }

    /// <summary>Une alerte n'est annoncée qu'à son apparition, pas à chaque rafraîchissement.</summary>
    private void Alert(string id, bool active, string label, string value)
    {
        if (!active)
        {
            announced.Remove(id);
            return;
        }

        if (Cfg.ChecklistHidden.Contains(id)) return;
        alerts.Add(new Line(id, label, value, false, true));
        if (announced.Add(id)) Notify(label, value);
    }

    private static void Notify(string title, string text)
    {
        if (!Cfg.ChecklistNotify || !LateServices.Ready) return;
        LateServices.Notifications.AddNotification(new Notification { Title = title, Content = text, Type = NotificationType.Info });
    }

    private static string Duration(TimeSpan t) =>
        t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{Math.Max(1, (int)Math.Ceiling(t.TotalMinutes))}m";

    public void Draw()
    {
        if (!Cfg.ChecklistEnabled || !Cfg.ChecklistOpen) return;
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(310, 520) * s, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(240, 160) * s, new Vector2(700, 2000) * s);
        if (ImGui.Begin("Checklist##lumen_checklist", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse))
        {
            var open = true;
            Theme.Header("Checklist", Remaining == 0 ? "all done" : $"{Remaining} left", ref open);
            if (!open) Toggle();
            var utc = DateTime.UtcNow;
            Group("Alerts", alerts, null);
            Group("Retainers", retainers, null);
            if (retainers.Count == 0) ImGui.TextColored(Theme.Muted, "Retainers: use a summoning bell once to list them here.");
            Group("Wish list", wishes, null);
            Group("Roulettes", roulettes, Duration(LastDaily(utc).AddDays(1) - utc));
            Group("Daily", daily, Duration(LastDaily(utc).AddDays(1) - utc));
            Group("Weekly", weekly, Duration(LastWeekly(utc).AddDays(7) - utc));
            DrawFooter();
        }

        ImGui.End();
    }

    private void Group(string title, List<Line> lines, string? reset)
    {
        var shown = lines.Where(l => !Cfg.ChecklistHidden.Contains(l.Id)).ToList();
        if (shown.Count == 0) return;
        Theme.Section(title, reset == null ? null : $"{shown.Count(l => l.Done)} / {shown.Count}  -  resets in {reset}");
        // Un servant en route n'est pas une tâche faite : il reste toujours affiché.
        var hideDone = Cfg.ChecklistHideDone && reset != null;
        foreach (var line in shown)
            if (!hideDone || !line.Done)
                Row(line, reset != null);
        ImGui.Dummy(new Vector2(0, 4 * Theme.Scale));
    }

    private void Row(Line line, bool box)
    {
        var s = Theme.Scale;
        var height = ImGui.GetTextLineHeight() + 6 * s;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), height);
        var clicked = ImGui.InvisibleButton($"##{line.Id}", size);
        var hovered = ImGui.IsItemHovered();
        Menu(line);

        var dl = ImGui.GetWindowDrawList();
        var max = min + size;
        if (hovered) dl.AddRectFilled(min, max, Theme.U32(Theme.Alpha(Cfg.Accent, 0.12f)));
        var x = min.X + 4 * s;
        var top = min.Y + 3 * s;
        if (box)
        {
            var side = MathF.Round(ImGui.GetTextLineHeight() * 0.72f);
            var a = new Vector2(x, MathF.Round(min.Y + (height - side) / 2));
            var b = a + new Vector2(side);
            if (line.Done) dl.AddRectFilled(a + new Vector2(2 * s), b - new Vector2(2 * s), Theme.U32(Cfg.Accent));
            dl.AddRect(a, b, Theme.U32(line.Done ? Cfg.Accent : Theme.Frame));
            x = b.X + 7 * s;
        }

        var width = ImGui.CalcTextSize(line.Value).X;
        dl.PushClipRect(min, new Vector2(max.X - width - 10 * s, max.Y), true);
        dl.AddText(new Vector2(x, top), Theme.U32(box && line.Done ? Theme.Muted : Theme.Text), line.Label);
        dl.PopClipRect();
        dl.AddText(new Vector2(max.X - width - 4 * s, top), Theme.U32(line.Warn ? Theme.Warning : Theme.Muted), line.Value);

        if (line.Wish is { } wish)
        {
            if (hovered) ImGui.SetTooltip(line.Tip.Length == 0 ? "Click to open it in Collections" : line.Tip);
            if (clicked) OpenWish?.Invoke(wish);
            return;
        }

        if (line.Task is not { } task) return;
        if (hovered) ImGui.SetTooltip("Click to check or uncheck");
        if (!clicked) return;
        var store = Cfg.Character(Services.Player.ContentId);
        if (line.Done) store.Done.Remove(task.Id);
        else store.Done[task.Id] = DateTime.UtcNow;
        Changed();
    }

    private void Menu(Line line)
    {
        if (!ImGui.BeginPopupContextItem($"##menu_{line.Id}")) return;
        if (ImGui.MenuItem("Hide this line"))
        {
            Cfg.ChecklistHidden.Add(line.Id);
            Changed();
        }

        if (line.Task is { } task && ImGui.MenuItem("Delete this task"))
        {
            Cfg.ManualTasks.RemoveAll(t => t.Id == task.Id);
            Changed();
        }

        if (line.Wish is { } wish && ImGui.MenuItem("Remove from wish list"))
        {
            Cfg.Character(Services.Player.ContentId).Wishes.RemoveAll(w => w.Kind == wish.Kind && w.Id == wish.Id);
            Changed();
        }

        ImGui.EndPopup();
    }

    private void DrawFooter()
    {
        if (ImGui.Button("Add a task")) ImGui.OpenPopup("##newtask");
        if (Cfg.ChecklistHidden.Count > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button("Show all again"))
            {
                Cfg.ChecklistHidden.Clear();
                Changed();
            }
        }

        if (ImGui.Checkbox("Hide completed", ref Cfg.ChecklistHideDone)) Cfg.Save();
        if (!ImGui.BeginPopup("##newtask")) return;
        ImGui.SetNextItemWidth(220 * Theme.Scale);
        ImGui.InputTextWithHint("##name", "Task name", ref newTask, 60);
        ImGui.Checkbox("Weekly (daily otherwise)", ref newWeekly);
        if (ImGui.Button("Add") && newTask.Trim().Length > 0)
        {
            Cfg.ManualTasks.Add(new ManualTask { Id = Guid.NewGuid().ToString("N"), Name = newTask.Trim(), Weekly = newWeekly });
            newTask = "";
            Changed();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void Changed()
    {
        Cfg.Save();
        nextRefresh = 0;
    }
}
