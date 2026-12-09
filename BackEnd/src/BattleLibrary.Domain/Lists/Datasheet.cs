namespace BattleLibrary.Domain.Lists;

// A unit's datasheet as the player typed it: stat lines, weapons, abilities and
// keywords. Every part is optional and nothing is checked against game rules.
public class Datasheet
{
    // One per profile; models with their own profile get a named line.
    public List<DatasheetStatLine> StatLines { get; set; } = [];
    public List<DatasheetWeapon> Weapons { get; set; } = [];
    public List<DatasheetAbility> Abilities { get; set; } = [];
    public List<string> Keywords { get; set; } = [];
    public List<string> FactionKeywords { get; set; } = [];

    public bool IsEmpty =>
        StatLines.Count == 0 && Weapons.Count == 0 && Abilities.Count == 0 && Keywords.Count == 0 && FactionKeywords.Count == 0;

    public Datasheet Copy() => new()
    {
        StatLines = [.. StatLines.Select(l => l.Copy())],
        Weapons = [.. Weapons.Select(w => w.Copy())],
        Abilities = [.. Abilities.Select(a => a.Copy())],
        Keywords = [.. Keywords],
        FactionKeywords = [.. FactionKeywords],
    };
}

// One labelled value, e.g. "M" = "14\"" or "INSV" = "4+".
public class DatasheetStat
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;

    public DatasheetStat Copy() => new() { Label = Label, Value = Value };
}

// A stat line; the name, e.g. "Aspiring Sorcerer", may be blank.
public class DatasheetStatLine
{
    public string Name { get; set; } = string.Empty;
    public List<DatasheetStat> Stats { get; set; } = [];

    public DatasheetStatLine Copy() => new() { Name = Name, Stats = [.. Stats.Select(s => s.Copy())] };
}

public class DatasheetWeapon
{
    public string Name { get; set; } = string.Empty;

    // The game system's weapon type name, e.g. "Melee".
    public string Type { get; set; } = string.Empty;
    public List<DatasheetStat> Stats { get; set; } = [];

    // Weapon abilities, e.g. "Devastating Wounds".
    public List<string> Keywords { get; set; } = [];

    // Which models carry it, e.g. "9 Rubric Marines"; blank for the whole unit.
    public string? CarriedBy { get; set; }

    public DatasheetWeapon Copy() => new()
    {
        Name = Name,
        Type = Type,
        Stats = [.. Stats.Select(s => s.Copy())],
        Keywords = [.. Keywords],
        CarriedBy = CarriedBy,
    };
}

public class DatasheetAbility
{
    public string Name { get; set; } = string.Empty;
    public string? Text { get; set; }

    // A phase name or "Any", for the turn checklist; blank leaves it off.
    public string? Phase { get; set; }

    // The text is the rules pack rule with this name, not a copy.
    public bool FromPack { get; set; }

    public DatasheetAbility Copy() => new() { Name = Name, Text = Text, Phase = Phase, FromPack = FromPack };
}

// An upgrade taken by a unit; its points add to the unit's cost. Text is the
// player's own copy of what it does, for reference.
public class EntryEnhancement
{
    public string Name { get; set; } = string.Empty;
    public int? Points { get; set; }
    public string? Text { get; set; }

    public EntryEnhancement Copy() => new() { Name = Name, Points = Points, Text = Text };
}
