using System;
using System.Collections.Generic;

namespace LumenUI.Core;

/// <summary>Tâche ajoutée par le joueur, cochée à la main.</summary>
[Serializable]
public sealed class ManualTask
{
    public string Id = "";
    public string Name = "";
    public bool Weekly;
}

[Serializable]
public sealed class RetainerInfo
{
    public string Name = "";
    public bool Busy;
    public uint End; // fin de la tâche, en secondes Unix
}

/// <summary>Contenu d'une sacoche ou d'un servant, tel que vu la dernière fois.</summary>
[Serializable]
public sealed class StoredBox
{
    public string Name = "";
    public PlaceKind Kind;
    public DateTime Seen; // UTC
    public Dictionary<uint, int> Items = new(); // objet (+ 1 000 000 en HQ), quantité
}

/// <summary>
/// Ce que LumenUI retient d'un personnage : le jeu n'envoie les servants, la commode et l'armoire
/// qu'au moment où le joueur les ouvre.
/// </summary>
[Serializable]
public sealed class CharacterStore
{
    public Dictionary<string, DateTime> Done = new(); // tâche cochée à la main et date (UTC)
    public List<RetainerInfo> Retainers = new();
    public HashSet<uint> Dresser = new();
    public HashSet<uint> Armoire = new();
    public Dictionary<string, StoredBox> Boxes = new();
    public List<Wish> Wishes = new();
}
