using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumenUI.Core;

[Serializable]
public sealed class WishCost
{
    public uint Item;
    public int Count;
}

/// <summary>Un objet à obtenir pour réaliser une envie. Piece : 0 quand l'envie n'est pas un équipement.</summary>
[Serializable]
public sealed class WishPart
{
    public uint Piece;
    public string Text = "";
    public string Where = "";
    public List<WishCost> Costs = new();
}

/// <summary>Un élément de collection épinglé, avec sa provenance : la liste reste lisible sans relire les tables du jeu.</summary>
[Serializable]
public sealed class Wish
{
    public CollectionKind Kind;
    public uint Id;
    public string Name = "";
    public List<WishPart> Parts = new();
}

/// <summary>Avancée d'une envie. Affordable : le joueur a de quoi acheter tout ce qui manque.</summary>
public sealed record WishState(bool Owned, bool Affordable, string Value, List<string> Lines);

/// <summary>Liste d'envies du personnage. Lecture seule : LumenUI n'achète rien.</summary>
public static class Wishes
{
    public static Wish? Find(CharacterStore store, CollectionKind kind, uint id) => store.Wishes.Find(w => w.Kind == kind && w.Id == id);

    public static void Toggle(CharacterStore store, Collectible c, Collectibles data)
    {
        if (store.Wishes.RemoveAll(w => w.Kind == c.Kind && w.Id == c.Id) == 0) store.Wishes.Add(Make(c, data));
        Theme.Cfg.Save();
    }

    /// <summary>Relit les provenances des envies, une fois les tables du jeu parcourues.</summary>
    public static void Refresh(CharacterStore store, Collectibles data)
    {
        if (store.Wishes.Count == 0) return;
        foreach (var wish in store.Wishes)
            if (data.Of(wish.Kind).Find(c => c.Id == wish.Id) is { } c)
                wish.Parts = Make(c, data).Parts;
        Theme.Cfg.Save();
    }

    private static Wish Make(Collectible c, Collectibles data)
    {
        var parts = c.Pieces.Length > 0
            ? c.Pieces.Select(p => Part(p, data.Sources.For(p), data.Sources)).ToList()
            : [Part(0, c.Direct.Concat(c.Items.SelectMany(i => data.Sources.For(i))).ToList(), data.Sources)];
        return new Wish { Kind = c.Kind, Id = c.Id, Name = c.Name, Parts = parts };
    }

    private static WishPart Part(uint piece, IReadOnlyList<Source> sources, ItemSources all)
    {
        // De préférence une boutique ouverte dont on connaît le prix, sinon la première provenance connue.
        var source = sources.FirstOrDefault(s => all.CostsOf(s).Count > 0 && (s.Shop == 0 || all.Vendors(s.Shop).Count > 0)) ?? sources.FirstOrDefault();
        var part = new WishPart { Piece = piece };
        if (source == null) return part;
        part.Text = source.Text;
        part.Costs = all.CostsOf(source).Select(c => new WishCost { Item = c.Item, Count = c.Count }).ToList();
        var npc = all.Vendors(source.Shop).FirstOrDefault(v => all.PlaceOf(v) != null);
        if ((npc == 0 ? source.Place : all.PlaceOf(npc)) is { } place)
            part.Where = string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.0}, {2:0.0})", place.Zone, place.Coordinates.X, place.Coordinates.Y);
        return part;
    }

    public static WishState Read(Wish wish, CharacterStore store)
    {
        var gear = wish.Parts.Any(p => p.Piece != 0);
        var missing = gear ? wish.Parts.Where(p => !Storage.Has(store, p.Piece)).ToList() : Collectibles.IsUnlocked(wish.Kind, wish.Id) ? [] : wish.Parts;
        if (missing.Count == 0) return new WishState(true, false, "obtained", []);

        var lines = new List<string>();
        foreach (var part in missing)
        {
            if (part.Piece != 0 && Storage.Info(part.Piece) is { } item) lines.Add(item.Name);
            lines.Add(part.Text.Length == 0 ? "Source unknown: open Collections for details" : part.Where.Length == 0 ? part.Text : $"{part.Text}  -  {part.Where}");
        }

        var pieces = wish.Parts.Count > 1 ? $"{wish.Parts.Count - missing.Count} / {wish.Parts.Count} pieces" : "";
        // Une seule pièce au prix inconnu suffit : on ne peut plus dire que tout est à portée.
        if (missing.Any(p => p.Costs.Count == 0)) return new WishState(false, false, pieces, lines);

        lines.Add("");
        var least = 2.0;
        var value = "";
        foreach (var cost in missing.SelectMany(p => p.Costs).GroupBy(c => c.Item))
        {
            var need = cost.Sum(c => (long)c.Count);
            var have = Storage.CountOf(cost.Key);
            var text = FormattableString.Invariant($"{Math.Min(have, need):N0} / {need:N0}");
            lines.Add($"{Storage.Info(cost.Key)?.Name}: {text}");
            var ratio = (double)have / Math.Max(1, need);
            if (ratio >= least) continue;
            (least, value) = (ratio, text);
        }

        return least >= 1 ? new WishState(false, true, "can buy", lines) : new WishState(false, false, value, lines);
    }
}
