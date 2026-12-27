using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Ipc;
using LumenUI.Core;
using Lumina.Data.Files;
using Lumina.Excel.Sheets;

namespace LumenUI.Modules;

/// <summary>
/// Icônes de job et boutons redessinés dans le style de LumenUI, puis proposés au jeu par Penumbra.
/// Les images sont fabriquées sur le PC du joueur à partir des siennes ; aucun fichier du jeu n'est modifié ni distribué.
/// </summary>
public sealed class GameArt : IDisposable
{
    // À augmenter quand les dessins changent, pour refaire les images déjà enregistrées.
    private const int ArtVersion = 1;
    private const int JobCount = 43;
    private const string Tag = "LumenUI";
    private const int Priority = 1000;
    private const double BudgetMs = 5;

    // Jobs des séries d'icônes lumineuses, dans l'ordre du jeu.
    private static readonly uint[] ClassGlow = [1, 2, 3, 4, 5, 6, 7, 26, 29, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18];
    private static readonly uint[] JobGlow = [19, 20, 21, 22, 23, 24, 25, 27, 28, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43];
    private static readonly uint[] CraftGlow = [8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18];

    private readonly string root;
    private readonly ICallGateSubscriber<string, Dictionary<string, string>, string, int, int> addMod;
    private readonly ICallGateSubscriber<string, int, int> removeMod;
    private readonly ICallGateSubscriber<string, string> resolvePath;
    private readonly ICallGateSubscriber<object?> penumbraReady;
    private readonly ICallGateSubscriber<object?> penumbraGone;
    private readonly Dictionary<uint, IDalamudTextureWrap?> wraps = [];

    private IEnumerator<bool>? work;
    private string folder = "";
    private bool ready, registered, dirty = true;

    public string Status { get; private set; } = "En préparation";

    private static Config Cfg => Theme.Cfg;

    public GameArt()
    {
        var pi = Services.Interface;
        root = Path.Combine(pi.GetPluginConfigDirectory(), "textures");
        addMod = pi.GetIpcSubscriber<string, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryModAll.V5");
        removeMod = pi.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5");
        resolvePath = pi.GetIpcSubscriber<string, string>("Penumbra.ResolveInterfacePath");
        penumbraReady = pi.GetIpcSubscriber<object?>("Penumbra.Initialized");
        penumbraGone = pi.GetIpcSubscriber<object?>("Penumbra.Disposed");
        penumbraReady.Subscribe(Refresh);
        penumbraGone.Subscribe(OnPenumbraGone);
    }

    public void Dispose()
    {
        penumbraReady.Unsubscribe(Refresh);
        penumbraGone.Unsubscribe(OnPenumbraGone);
        Unregister();
        ClearWraps();
    }

    /// <summary>À appeler quand un réglage change : les images sont refaites seulement si leurs couleurs ont changé.</summary>
    public void Refresh() => dirty = true;

    private void OnPenumbraGone()
    {
        registered = false;
        Status = "Penumbra est arrêté";
    }

    public void Update()
    {
        if (dirty)
        {
            dirty = false;
            Start();
        }

        if (work == null) return;
        // Un peu de travail par image, pour ne pas figer le jeu la première fois.
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalMilliseconds < BudgetMs)
        {
            if (work.MoveNext()) continue;
            work = null;
            ready = true;
            Register();
            return;
        }
    }

    private void Start()
    {
        var next = Path.Combine(root, Fingerprint());
        if (next == folder && ready)
        {
            Register();
            return;
        }

        folder = next;
        ready = false;
        ClearWraps();
        Status = "En préparation";
        work = Build(next).GetEnumerator();
    }

    private static string Fingerprint()
    {
        var text = FormattableString.Invariant($"{ArtVersion}|{Cfg.JobIconsDark}|{Cfg.Accent}|{Cfg.Background}|{Cfg.RoleTank}|{Cfg.RoleHealer}|{Cfg.RoleDamage}|{Cfg.RoleCrafter}|{Cfg.RoleGatherer}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
    }

    private static string IconPath(uint icon, bool high) => $"ui/icon/{icon / 1000 * 1000:000000}/{icon:000000}{(high ? "_hr1" : "")}.tex";
    private static string UldPath(string name, bool high) => $"ui/uld/{name}{(high ? "_hr1" : "")}.tex";
    private static string FileFor(string folder, string gamePath) => Path.Combine(folder, gamePath.Replace('/', '_'));

    private IEnumerable<bool> Build(string target)
    {
        var done = Path.Combine(target, "ok");
        if (File.Exists(done)) yield break;
        Directory.CreateDirectory(target);

        for (uint job = 1; job <= JobCount; job++)
        {
            if (Load(IconPath(62800 + job, true)) is not { } source) continue;
            var glyph = new Glyph(source);
            var role = ToInk(RoleColor(job));
            Save(target, IconPath(62000 + job, true), Artwork.JobTile(56, 4, 52, glyph, role, Cfg.JobIconsDark));
            yield return true;
            Save(target, IconPath(62100 + job, true), Artwork.JobTile(64, 2, 62, glyph, role, Cfg.JobIconsDark));
            yield return true;
            Save(target, IconPath(62225 + job, true), Artwork.JobTile(64, 9, 55, glyph, role, Cfg.JobIconsDark));
            yield return true;
            Save(target, IconPath(62800 + job, true), Artwork.JobTile(80, 0, 80, glyph, role, Cfg.JobIconsDark));
            yield return true;

            var glows = new[] { (First: 62301u, Jobs: ClassGlow), (First: 62401u, Jobs: JobGlow), (First: 62502u, Jobs: CraftGlow) };
            foreach (var (first, jobs) in glows)
            {
                var index = Array.IndexOf(jobs, job);
                if (index < 0) continue;
                Save(target, IconPath(first + (uint)index, true), Artwork.JobSymbol(64, 6, 58, glyph, role));
                yield return true;
            }
        }

        var palette = MakePalette();
        foreach (var name in Artwork.Buttons)
        {
            if (Load(UldPath(name, true)) is { } source && Artwork.Button(name, source, palette) is { } button)
                Save(target, UldPath(name, true), button);
            yield return true;
        }

        if (Load(UldPath("maincommandcategory_icon", true)) is { } categories)
        {
            if (Load(UldPath("maincommand_icon", true)) is { } menu && Artwork.MainMenu(menu, categories, palette) is { } buttons)
                Save(target, UldPath("maincommand_icon", true), buttons);
            yield return true;
            if (Artwork.MenuCategories(categories, palette) is { } rows)
                Save(target, UldPath("maincommandcategory_icon", true), rows);
        }

        File.WriteAllText(done, "");
        // Les jeux d'images précédents ne servent plus.
        foreach (var old in Directory.GetDirectories(root))
        {
            if (string.Equals(old, target, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                Directory.Delete(old, true);
            }
            catch (IOException)
            {
                // Encore lu par le jeu : il sera supprimé une autre fois.
            }
        }
    }

    private static Canvas? Load(string gamePath)
    {
        var file = Services.Data.GetFile<TexFile>(gamePath);
        return file == null ? null : new Canvas(file.Header.Width, file.Header.Height, file.ImageData);
    }

    private static void Save(string target, string highPath, Canvas image)
    {
        File.WriteAllBytes(FileFor(target, highPath), image.ToTex());
        File.WriteAllBytes(FileFor(target, highPath.Replace("_hr1", "")), image.Half().ToTex());
    }

    private static Ink ToInk(Vector4 c) => new(c.X, c.Y, c.Z);

    private static Palette MakePalette() => new()
    {
        Panel = ToInk(Theme.Lighten(Cfg.Background, 0.09f)),
        Field = ToInk(Cfg.Background * 0.8f),
        Line = ToInk(Theme.Lighten(Cfg.Background, 0.175f)),
        Accent = ToInk(Cfg.Accent),
        Text = ToInk(Theme.Text),
    };

    /// <summary>Couleur du rôle d'un job, réglable dans les options.</summary>
    public static Vector4 RoleColor(uint job)
    {
        if (job is >= 8 and <= 15) return Cfg.RoleCrafter;
        if (job is >= 16 and <= 18) return Cfg.RoleGatherer;
        return Services.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(job)?.Role switch
        {
            1 => Cfg.RoleTank,
            4 => Cfg.RoleHealer,
            _ => Cfg.RoleDamage,
        };
    }

    private Dictionary<string, string> Replacements()
    {
        var result = new Dictionary<string, string>();
        foreach (var file in Directory.GetFiles(folder, "*.tex"))
        {
            var name = Path.GetFileName(file);
            var icon = name.StartsWith("ui_icon_", StringComparison.Ordinal);
            if (icon ? !Cfg.JobIconsReplace : !Cfg.ButtonsReplace) continue;
            // ui_icon_062000_062001_hr1.tex : seuls les séparateurs de dossier redeviennent des « / ».
            var path = icon ? $"ui/icon/{name[8..14]}/{name[15..]}" : $"ui/uld/{name[7..]}";
            result[path] = file;
        }

        return result;
    }

    private void Register()
    {
        Unregister();
        if (!Cfg.JobIconsReplace && !Cfg.ButtonsReplace)
        {
            Status = "Désactivé";
            return;
        }

        if (!addMod.HasFunction)
        {
            Status = "Penumbra n'est pas actif : le jeu garde ses images";
            return;
        }

        try
        {
            var paths = Replacements();
            var code = addMod.InvokeFunc(Tag, paths, "", Priority);
            registered = code is 0 or 1;
            var check = paths.Keys.FirstOrDefault();
            if (!registered) Status = $"Refusé par Penumbra (code {code})";
            else if (check != null && resolvePath.HasFunction && string.Equals(resolvePath.InvokeFunc(check), check, StringComparison.OrdinalIgnoreCase))
                Status = "Ignoré par Penumbra : choisis une collection « Interface » dans ses réglages";
            else Status = $"Actif ({paths.Count} images)";
            Services.Log.Information("Images du jeu : {Status}", Status);
        }
        catch (Exception ex)
        {
            Status = "Erreur avec Penumbra, voir /xllog";
            Services.Log.Error(ex, "Penumbra n'a pas accepté les images de LumenUI");
        }
    }

    private void Unregister()
    {
        if (!registered) return;
        registered = false;
        try
        {
            if (removeMod.HasFunction) removeMod.InvokeFunc(Tag, Priority);
        }
        catch (Exception ex)
        {
            Services.Log.Warning(ex, "Penumbra n'a pas retiré les images de LumenUI");
        }
    }

    /// <summary>Dessine l'icône d'un job dans LumenUI ; renvoie faux si elle n'est pas encore prête.</summary>
    public bool DrawJob(ImDrawListPtr dl, uint job, Vector2 min, Vector2 max)
    {
        if (!ready || job is 0 or > JobCount) return false;
        if (!wraps.TryGetValue(job, out var wrap)) wraps[job] = wrap = LoadWrap(FileFor(folder, IconPath(62100 + job, true)));
        if (wrap == null) return false;
        const float edge = 2f / 64f; // marge transparente autour du carré
        dl.AddImage(wrap.Handle, min, max, new Vector2(edge), new Vector2(1 - edge));
        return true;
    }

    private static IDalamudTextureWrap? LoadWrap(string file)
    {
        if (!File.Exists(file)) return null;
        var bytes = File.ReadAllBytes(file);
        return Services.Textures.CreateFromRaw(RawImageSpecification.Bgra32(64, 64), bytes.AsSpan(80), "LumenUI job");
    }

    private void ClearWraps()
    {
        foreach (var wrap in wraps.Values) wrap?.Dispose();
        wraps.Clear();
    }
}
