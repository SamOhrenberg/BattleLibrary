using BattleLibrary.Domain.Common;

namespace BattleLibrary.Domain.Lists;

// A freeform army list, like one written on paper. Every field beyond the name
// is optional and nothing is validated against game rules.
public class ArmyList : Entity
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;

    // A GameSystem key.
    public string GameSystemKey { get; set; } = GameSystems.Other;

    public string FactionName { get; set; } = string.Empty;

    // In the order the player lists them.
    public List<ListDetachment> Detachments { get; set; } = [];

    public int? PointsLimit { get; set; }
    public string? Notes { get; set; }

    // The owner's rules packs for the reference sheet, in priority order.
    public List<Guid> RulesPackIds { get; set; } = [];

    // Free text, e.g. "Boarding Actions"; blank is standard play. Pack items
    // tagged with game modes print only for lists in one of them.
    public string? GameMode { get; set; }

    // Highlighted on the owner's public profile.
    public bool Featured { get; set; }

    // Set once a connected AI assistant changes the list; never cleared.
    public bool AiEdited { get; set; }

    // Set once a connected AI assistant is shown the list; never cleared.
    public bool AiRead { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    // Named sections of the list (e.g. main force, allies); the first is primary.
    public List<ListForce> Forces { get; set; } = [];

    public List<ListEntry> Entries { get; set; } = [];
}
