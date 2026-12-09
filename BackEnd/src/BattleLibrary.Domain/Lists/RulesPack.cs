using BattleLibrary.Domain.Common;

namespace BattleLibrary.Domain.Lists;

// A player's own notes on an army's rules for one game system, printed on the
// reference sheet of any list that picks it. Nothing is checked against the game.
public class RulesPack : Entity
{
    public Guid UserId { get; set; }

    // Fixed when the pack is made.
    public string GameSystemKey { get; set; } = GameSystems.Other;

    public string Name { get; set; } = string.Empty;

    // Abbreviations and other header notes, e.g. "MW = mortal wounds".
    public string? Legend { get; set; }

    // Where the pack's rules were copied from; items may have their own.
    public PackSource? Source { get; set; }

    // Declaring detachments is optional; items name theirs as text either way.
    public List<PackDetachment> Detachments { get; set; } = [];

    public List<PackRule> Rules { get; set; } = [];
    public List<PackStratagem> Stratagems { get; set; } = [];
    public List<PackEnhancement> Enhancements { get; set; } = [];

    // Extra turn checklist lines, beside the ones built from phase tags.
    public List<ChecklistLine> Checklist { get; set; } = [];

    // Keywords the sheet's quick lookup lists units and weapons for, e.g. "Psyker".
    public List<string> LookupKeywords { get; set; } = [];

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class PackSource
{
    public string? Name { get; set; }
    public string? Url { get; set; }
    public DateOnly? Retrieved { get; set; }

    // An errata or dataslate version, e.g. "Balance Dataslate 1.2".
    public string? Version { get; set; }
}

public class PackDetachment
{
    public string Name { get; set; } = string.Empty;
    public int? Points { get; set; }

    // e.g. "Mutant".
    public List<string> Tags { get; set; } = [];

    // Detachment names or tags a list can't take alongside this one.
    public List<string> CantCombineWith { get; set; } = [];

    // Blank for every game mode.
    public List<string> GameModes { get; set; } = [];

    public string? Note { get; set; }
    public PackSource? Source { get; set; }
}

// One rule written out: any mix of text, numbered steps, a table and a note.
public class PackRule
{
    // What it is, e.g. "Army rule" or "Detachment rule".
    public string Kind { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    // Blank for every list; otherwise only lists with this detachment.
    public string? Detachment { get; set; }

    // Shown beside the name, e.g. who has it or when it's used.
    public string? Summary { get; set; }

    // How often it can be used, e.g. "Each ability once per battle".
    public string? Usage { get; set; }

    // PackRuleUse.Sheet or PackRuleUse.Building.
    public string Use { get; set; } = PackRuleUse.Sheet;

    // A phase name or "Any", for the turn checklist; blank leaves it off.
    public string? Phase { get; set; }

    public string? Text { get; set; }
    public List<string> Steps { get; set; } = [];

    // Table header; empty prints the rows without one.
    public List<string> Columns { get; set; } = [];
    public List<PackRow> Rows { get; set; } = [];

    public string? Note { get; set; }

    // Blank for every game mode.
    public List<string> GameModes { get; set; } = [];
    public PackSource? Source { get; set; }
}

public static class PackRuleUse
{
    // Printed on the reference sheet.
    public const string Sheet = "sheet";

    // An army-building constraint: shown while building a list, never printed.
    public const string Building = "building";
}

public class PackRow
{
    public List<string> Cells { get; set; } = [];
}

public class PackStratagem
{
    public string Name { get; set; } = string.Empty;

    // e.g. "Battle Tactic".
    public string? Type { get; set; }

    // Text, so costs like "1/2" fit.
    public string? Cp { get; set; }

    // Blank for every list; otherwise only lists with this detachment.
    public string? Detachment { get; set; }

    // Phase names or "Any", for the turn checklist; empty leaves it off.
    public List<string> Phases { get; set; } = [];

    // StratagemTurn values; null when not noted.
    public string? Turn { get; set; }

    // StratagemLimit values; null when not noted.
    public string? Limit { get; set; }

    public string? When { get; set; }
    public string? Target { get; set; }
    public string? Effect { get; set; }

    // e.g. "Not on Titanic units".
    public string? Restrictions { get; set; }

    public List<string> GameModes { get; set; } = [];
    public PackSource? Source { get; set; }
}

public static class StratagemTurn
{
    public const string Yours = "yours";
    public const string Opponents = "opponents";
    public const string Either = "either";
    public static readonly string[] All = [Yours, Opponents, Either];
}

public static class StratagemLimit
{
    public const string Phase = "phase";
    public const string Turn = "turn";
    public const string Round = "round";
    public const string Battle = "battle";
    public static readonly string[] All = [Phase, Turn, Round, Battle];
}

public class PackEnhancement
{
    public string Name { get; set; } = string.Empty;
    public int? Points { get; set; }

    // Blank for every list; otherwise only lists with this detachment.
    public string? Detachment { get; set; }

    // Who can take it, as printed, e.g. "Thousand Sons Psyker model only".
    public string? Bearer { get; set; }

    // Keywords a bearer's datasheet needs, for the builder's warnings.
    public List<string> BearerKeywords { get; set; } = [];

    public string? Effect { get; set; }

    // Bought as an upgrade rather than given to a character.
    public bool Upgrade { get; set; }

    public List<string> GameModes { get; set; } = [];
    public PackSource? Source { get; set; }
}

public class ChecklistLine
{
    // A phase name or "Any".
    public string Phase { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    // Blank for every list; otherwise only lists with this detachment.
    public string? Detachment { get; set; }

    public List<string> GameModes { get; set; } = [];
}
