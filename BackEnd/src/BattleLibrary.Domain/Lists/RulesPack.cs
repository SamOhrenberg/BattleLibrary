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

    public List<PackRule> Rules { get; set; } = [];
    public List<PackStratagem> Stratagems { get; set; } = [];

    // Extra turn checklist lines, beside the ones built from phase tags.
    public List<ChecklistLine> Checklist { get; set; } = [];

    // Keywords the sheet's quick lookup lists units and weapons for, e.g. "Psyker".
    public List<string> LookupKeywords { get; set; } = [];

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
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

    // A phase name or "Any", for the turn checklist; blank leaves it off.
    public string? Phase { get; set; }

    public string? Text { get; set; }
    public List<string> Steps { get; set; } = [];

    // Table header; empty prints the rows without one.
    public List<string> Columns { get; set; } = [];
    public List<PackRow> Rows { get; set; } = [];

    public string? Note { get; set; }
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

    // A phase name or "Any", for the turn checklist; blank leaves it off.
    public string? Phase { get; set; }

    public string? When { get; set; }
    public string? Target { get; set; }
    public string? Effect { get; set; }
}

public class ChecklistLine
{
    // A phase name or "Any".
    public string Phase { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}
