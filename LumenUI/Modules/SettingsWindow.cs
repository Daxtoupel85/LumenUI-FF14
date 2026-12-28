using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LumenUI.Core;

namespace LumenUI.Modules;

public sealed class SettingsWindow(Plugin plugin)
{
    private static readonly (string Name, Vector4 Accent, Vector4 Background)[] Presets =
    [
        ("Givre", new(0.36f, 0.72f, 0.96f, 1), new(0.055f, 0.065f, 0.085f, 0.95f)),
        ("Braise", new(0.97f, 0.52f, 0.30f, 1), new(0.080f, 0.062f, 0.060f, 0.95f)),
        ("Forêt", new(0.42f, 0.82f, 0.56f, 1), new(0.050f, 0.072f, 0.062f, 0.95f)),
        ("Améthyste", new(0.72f, 0.55f, 0.97f, 1), new(0.068f, 0.058f, 0.090f, 0.95f)),
        ("Or", new(0.93f, 0.77f, 0.42f, 1), new(0.070f, 0.068f, 0.064f, 0.95f)),
    ];

    public bool Open;
    private bool dirty;

    private void Check(string label, ref bool value) => dirty |= ImGui.Checkbox(label, ref value);

    private void Slider(string label, ref float value, float min, float max, string format)
    {
        ImGui.SetNextItemWidth(220 * Theme.Scale);
        ImGui.SliderFloat(label, ref value, min, max, format);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
    }

    private void RoleColor(string label, ref Vector4 color)
    {
        ImGui.ColorEdit4(label, ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
        dirty |= ImGui.IsItemDeactivatedAfterEdit();
    }

    /// <summary>Contour de la fenêtre active, avec un aperçu : le jeu ne recharge ses cadres qu'à son lancement.</summary>
    private void ActiveFrame(Config cfg)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Contour de la fenêtre active :");
        Mode("Thème", ActiveFrameMode.Theme);
        Mode("Autre couleur", ActiveFrameMode.Custom);
        Mode("Aucun", ActiveFrameMode.None);
        if (cfg.ActiveFrame == ActiveFrameMode.Custom)
        {
            ImGui.ColorEdit4("Couleur du contour", ref cfg.ActiveFrameColor, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
        }

        var s = Theme.Scale;
        var size = new Vector2(120, 46) * s;
        var min = ImGui.GetCursorScreenPos();
        Sample(min, size, Theme.ActiveFrame, "Active");
        Sample(min + new Vector2(size.X + 10 * s, 0), size, Theme.Frame, "Au repos");
        ImGui.Dummy(new Vector2(size.X * 2 + 10 * s, size.Y));
        ImGui.TextColored(Theme.Muted, "Le nouveau contour apparaît dans le jeu après une relance complète.");

        void Mode(string label, ActiveFrameMode mode)
        {
            ImGui.SameLine();
            if (!ImGui.RadioButton(label, cfg.ActiveFrame == mode)) return;
            cfg.ActiveFrame = mode;
            // Premier choix : on part de la couleur du thème.
            if (cfg.ActiveFrameColor.W == 0) cfg.ActiveFrameColor = Theme.Alpha(cfg.Accent, 1);
            dirty = true;
        }
    }

    private static void Sample(Vector2 min, Vector2 size, Vector4 frame, string label)
    {
        var dl = ImGui.GetWindowDrawList();
        var line = MathF.Max(1, MathF.Round(Theme.Scale));
        var step = new Vector2(line, line);
        dl.AddRectFilled(min, min + size, 0xFF000000);
        dl.AddRectFilled(min + step, min + size - step, Theme.U32(Theme.Alpha(frame, 1)));
        dl.AddRectFilled(min + step * 2, min + size - step * 2, Theme.U32(Theme.Alpha(Theme.Cfg.Background, 1)));
        dl.AddText(min + (size - ImGui.CalcTextSize(label)) / 2, Theme.U32(Theme.Text), label);
    }

    public void Draw()
    {
        if (!Open) return;
        var cfg = Theme.Cfg;
        var s = Theme.Scale;
        ImGui.SetNextWindowSize(new Vector2(520, 600) * s, ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Options##lumen_settings", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse))
        {
            Theme.Header("LumenUI", "options", ref Open);
            if (ImGui.Button(plugin.Editing ? "Terminer le déplacement" : "Déplacer les éléments")) plugin.Editing = !plugin.Editing;
            ImGui.SameLine();
            if (ImGui.Button("Replacer par défaut")) plugin.ResetPositions();
            if (plugin.Editing) ImGui.TextColored(Theme.Muted, "Glisse un élément ou une fenêtre du jeu. Maj coupe l'aimantation, clic droit rend sa place à une fenêtre du jeu.");
            ImGui.Spacing();

            Theme.Section("Modules");
            Check("Inventaire", ref cfg.InventoryEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Ouvrir##inv")) plugin.Inventory.Open = true;
            Check("Fiche personnage", ref cfg.CharacterEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Ouvrir##chara")) plugin.Character.Open = true;
            Check("Pense-bête", ref cfg.ChecklistEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Ouvrir##todo")) plugin.Checklist.Toggle();
            Check("Collections", ref cfg.CollectionsEnabled);
            ImGui.SameLine(220 * s);
            if (ImGui.Button("Ouvrir##collec")) plugin.Collections.Open = true;
            Check("Mini-carte", ref cfg.MinimapEnabled);
            Check("Barre d'infos", ref cfg.InfoBarEnabled);
            ImGui.Spacing();

            Theme.Section("Thème");
            foreach (var (name, accent, background) in Presets)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, accent);
                if (ImGui.Button(name))
                {
                    (cfg.Accent, cfg.Background) = (accent, background);
                    dirty = true;
                }

                ImGui.PopStyleColor();
                ImGui.SameLine();
            }

            ImGui.NewLine();
            ImGui.ColorEdit4("Couleur d'accent", ref cfg.Accent, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
            ImGui.ColorEdit4("Fond", ref cfg.Background, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar);
            dirty |= ImGui.IsItemDeactivatedAfterEdit();
            Slider("Arrondi", ref cfg.Rounding, 0, 16, "%.0f");
            ImGui.Spacing();

            Theme.Section("Inventaire et fiche");
            Slider("Taille des cases", ref cfg.SlotSize, 30, 72, "%.0f");
            Check("Afficher le niveau d'objet", ref cfg.ShowItemLevel);
            Check("Ouvrir en même temps que l'inventaire du jeu", ref cfg.InventoryFollowsGame);
            Check("Ouvrir en même temps que la fiche du jeu", ref cfg.CharacterFollowsGame);
            ImGui.Spacing();

            Theme.Section("Pense-bête");
            Check("Prévenir quand un servant a fini ou qu'une alerte apparaît", ref cfg.ChecklistNotify);
            Check("Cacher ce qui est fait", ref cfg.ChecklistHideDone);
            ImGui.Spacing();

            Theme.Section("Fenêtres du jeu");
            Check("Pouvoir les déplacer", ref cfg.GameWindowsMove);
            Check("Refaire leurs cadres et leurs fonds", ref cfg.GameWindowsSkin);
            if (cfg.GameWindowsSkin) ActiveFrame(cfg);
            if (cfg.GameWindowsSkin && !plugin.Art.FramesLive)
            {
                Slider("Force de la teinte", ref cfg.GameSkinStrength, 0, 1, "%.2f");
                ImGui.TextColored(Theme.Muted, "Simple teinte pour l'instant : les vrais fonds arrivent au prochain lancement du jeu, avec Penumbra.");
            }

            ImGui.TextColored(Theme.Muted, "Prévu pour le thème sombre du jeu : sur un thème clair, le texte peut devenir illisible.");
            ImGui.Spacing();

            Theme.Section("Icônes et boutons du jeu");
            Check("Remplacer les icônes de job", ref cfg.JobIconsReplace);
            Check("Remplacer les boutons et le menu principal", ref cfg.ButtonsReplace);
            RoleColor("Tank", ref cfg.RoleTank);
            ImGui.SameLine();
            RoleColor("Soigneur", ref cfg.RoleHealer);
            ImGui.SameLine();
            RoleColor("DPS", ref cfg.RoleDamage);
            ImGui.SameLine();
            RoleColor("Artisan", ref cfg.RoleCrafter);
            ImGui.SameLine();
            RoleColor("Récolteur", ref cfg.RoleGatherer);
            ImGui.TextColored(Theme.Muted, $"État : {plugin.Art.Status}");
            ImGui.TextColored(Theme.Muted, "Passe par Penumbra. Après un changement, relance le jeu pour tout voir.");
            ImGui.Spacing();

            Theme.Section("Mini-carte");
            Slider("Taille", ref cfg.MinimapSize, 140, 450, "%.0f");
            Slider("Zoom", ref cfg.MinimapZoom, 0.4f, 6, "%.1f");
            Slider("Opacité", ref cfg.MinimapOpacity, 0.2f, 1, "%.2f");
            Check("Cacher la mini-carte du jeu", ref cfg.MinimapHideNative);
            Check("Icônes de lieux", ref cfg.MinimapStaticIcons);
            Check("Quêtes et événements", ref cfg.MinimapQuestIcons);
            Check("Équipe", ref cfg.MinimapParty);
            ImGui.Spacing();

            Theme.Section("Barre d'infos");
            Check("Heure locale", ref cfg.BarClock);
            Check("Heure d'Éorzéa", ref cfg.BarEorzea);
            Check("Gils", ref cfg.BarGil);
            Check("Place dans les sacs", ref cfg.BarSlots);
            Check("État de l'équipement", ref cfg.BarDurability);
            Check("Pense-bête (clic pour l'ouvrir)", ref cfg.BarChecklist);
            Check("FPS", ref cfg.BarFps);
        }

        ImGui.End();
        if (!dirty) return;
        dirty = false;
        cfg.Save();
        plugin.Bar.Invalidate();
        plugin.Art.Refresh();
    }

    /// <summary>Rappel en haut de l'écran pendant le mode déplacement, pour pouvoir en sortir options fermées.</summary>
    public void DrawEditBar()
    {
        if (!plugin.Editing) return;
        var vp = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowPos(vp.Pos + new Vector2(vp.Size.X / 2, 40 * Theme.Scale), ImGuiCond.Appearing, new Vector2(0.5f, 0));
        if (ImGui.Begin("Déplacement##lumen_edit", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Mode déplacement");
            ImGui.SameLine();
            if (ImGui.Button("Terminer")) plugin.Editing = false;
            ImGui.TextColored(Theme.Muted, "Maj : sans aimantation  -  Clic droit : place d'origine (fenêtres du jeu)");
        }

        ImGui.End();
    }
}
