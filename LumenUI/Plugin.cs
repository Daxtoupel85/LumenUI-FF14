using System;
using System.Collections.Generic;
using Dalamud.Game.Command;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using LumenUI.Core;
using LumenUI.Modules;

namespace LumenUI;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/lumen";
    private static readonly string[] GameBags = ["Inventory", "InventoryLarge", "InventoryExpansion"];
    private static readonly string[] GameSheet = ["Character"];

    private readonly Config config;
    private readonly List<HudElement> hud;
    private readonly HashSet<string> reported = [];
    private readonly SettingsWindow settings;
    private readonly GameWindows gameWindows;
    private bool bagsWereOpen, sheetWasOpen, nativeMapHidden;

    public bool Editing;
    public InventoryWindow Inventory { get; } = new();
    public CharacterWindow Character { get; }
    public GameArt Art { get; }
    public Checklist Checklist { get; }
    public CollectionWindow Collections { get; } = new();
    public FinderWindow Finder { get; } = new();
    public KeybindMode Keybinds { get; } = new();
    public InfoBar Bar { get; }
    public MainMenu Menu { get; }

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        config = pluginInterface.GetPluginConfig() as Config ?? new Config();
        Theme.Cfg = config;
        settings = new SettingsWindow(this);
        Art = new GameArt();
        Character = new CharacterWindow(Art);
        gameWindows = new GameWindows(Art);
        Checklist = new Checklist { OpenWish = Collections.Show };
        Bar = new InfoBar(Checklist);
        Menu = new MainMenu(this, ToggleSettings, () => settings.Open);
        Theme.OpenMenu = Menu.Toggle;
        hud = [new Minimap(Art, Menu, ToggleSettings), Bar];
        gameWindows.Enable();

        Services.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Options. /lumen inv: inventory, /lumen char: character sheet, /lumen todo: checklist, /lumen col: collections, /lumen find: find an item anywhere, /lumen bind: set hotbar keybinds by hovering, /lumen edit: move elements and game windows.",
        });
        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenConfigUi += ToggleSettings;
        pluginInterface.UiBuilder.OpenMainUi += ToggleInventory;
        Services.Framework.Update += OnUpdate;
        Services.Inventory.InventoryChanged += OnInventoryChanged;
    }

    public void Dispose()
    {
        Services.Inventory.InventoryChanged -= OnInventoryChanged;
        Services.Framework.Update -= OnUpdate;
        Services.Interface.UiBuilder.Draw -= Draw;
        Services.Interface.UiBuilder.OpenConfigUi -= ToggleSettings;
        Services.Interface.UiBuilder.OpenMainUi -= ToggleInventory;
        Services.Commands.RemoveHandler(Command);
        Theme.OpenMenu = null;
        gameWindows.Disable();
        Art.Dispose();
        Services.Framework.RunOnFrameworkThread(() =>
        {
            if (nativeMapHidden) SetNativeMapVisible(true);
            gameWindows.Restore();
            FittingRoom.Restore();
        }).Wait(1000);
    }

    public void ResetPositions()
    {
        foreach (var e in hud) e.ResetPosition();
        gameWindows.ResetPositions();
        config.Save();
    }

    private void ToggleSettings() => settings.Open = !settings.Open;
    private void ToggleInventory() => Inventory.Open = !Inventory.Open;

    public void ToggleEditing()
    {
        if (Keybinds.Active) Keybinds.Toggle();
        Editing = !Editing;
    }

    public void ToggleKeybinds()
    {
        Editing = false;
        Keybinds.Toggle();
    }


    private void OnCommand(string command, string args)
    {
        // « /lumen find potion » cherche tout de suite.
        var words = args.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        if (words[0].Equals("find", StringComparison.OrdinalIgnoreCase))
        {
            if (words.Length > 1) Finder.Find(words[1]);
            else Finder.Open = !Finder.Open;
            return;
        }

        switch (args.Trim().ToLowerInvariant())
        {
            case "inv" or "inventory" or "inventaire": ToggleInventory(); break;
            case "char" or "character" or "perso" or "fiche": Character.Open = !Character.Open; break;
            case "todo" or "checklist": Checklist.Toggle(); break;
            case "col" or "collec" or "collection" or "collections": Collections.Open = !Collections.Open; break;
            case "bind" or "kb" or "keybind" or "keybinds": ToggleKeybinds(); break;
            case "edit": ToggleEditing(); break;
            default: ToggleSettings(); break;
        }
    }

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events)
    {
        Inventory.Invalidate();
        Finder.Invalidate();
        Character.Invalidate();
        Bar.Invalidate();
    }

    private void OnUpdate(IFramework framework)
    {
        Guard("Game images", Art.Update);
        // LumenUI démarre avant l'interface du jeu : ne rien y chercher avant la connexion.
        var loggedIn = Services.Client.IsLoggedIn;
        if (!loggedIn && !nativeMapHidden) return;
        var hide = config.MinimapEnabled && config.MinimapHideNative && loggedIn;
        if (hide || nativeMapHidden) SetNativeMapVisible(!hide);
        if (!loggedIn) return;

        Guard("Services", LateServices.Load);
        if (config.FinderEnabled) Guard("Storage", Storage.Update);
        Guard("Keybinds", Keybinds.Update);
        Guard("Checklist", Checklist.Update);
        Guard("Collections", Collections.Update);
        Guard("Game windows", () => gameWindows.Update(Editing));

        var bags = AnyVisible(GameBags);
        if (config.InventoryFollowsGame && bags != bagsWereOpen) Inventory.Open = bags;
        bagsWereOpen = bags;
        var sheet = AnyVisible(GameSheet);
        if (config.CharacterFollowsGame && sheet != sheetWasOpen) Character.Open = sheet;
        sheetWasOpen = sheet;
    }

    private static bool AnyVisible(string[] names)
    {
        foreach (var name in names)
        {
            var addon = Services.Gui.GetAddonByName(name);
            if (!addon.IsNull && addon.IsVisible) return true;
        }

        return false;
    }

    private unsafe void SetNativeMapVisible(bool visible)
    {
        var addon = Services.Gui.GetAddonByName<AtkUnitBase>("_NaviMap");
        if (addon == null || addon->RootNode == null) return;
        addon->RootNode->ToggleVisibility(visible);
        nativeMapHidden = !visible;
    }

    private void Draw()
    {
        Theme.Push();
        try
        {
            if (Services.Client.IsLoggedIn)
            {
                foreach (var e in hud) Guard(e.Label, () => e.Draw(Editing, hud));
                Guard("Moving game windows", () => gameWindows.Draw(Editing, hud));
                Guard("Inventory", Inventory.Draw);
                Guard("Character", Character.Draw);
                Guard("Checklist window", Checklist.Draw);
                Guard("Collections window", Collections.Draw);
                Guard("Item finder", Finder.Draw);
                Guard("Keybind mode", Keybinds.Draw);
            }

            Guard("Options", settings.Draw);
            Guard("Menu", Menu.Draw);
            Guard("Move mode", settings.DrawEditBar);
        }
        finally
        {
            Theme.Pop();
        }
    }

    /// <summary>Un module en erreur ne doit pas bloquer les autres ; l'erreur est notée une fois dans /xllog.</summary>
    private void Guard(string name, Action draw)
    {
        try
        {
            draw();
        }
        catch (Exception ex)
        {
            if (reported.Add(name)) Services.Log.Error(ex, "Error in module {Module}", name);
        }
    }
}
