using BattleLibrary.Domain.Accounts;
using BattleLibrary.Domain.Common;
using BattleLibrary.Domain.Lists;

namespace BattleLibrary.Domain.Games;

// One player's seat in a GameSession. Units, per-round records and the action
// log hang off the participant as JSON (small, per-player, rewritten in place).
public class GameParticipant : Entity
{
    public Guid GameSessionId { get; set; }
    public GameSession GameSession { get; set; } = null!;

    // Null for a guest: a named player with no account, driven by the host.
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string? GuestName { get; set; }

    public bool IsGuest => UserId is null;
    public string DisplayName => User?.Username ?? GuestName ?? "Guest";

    public ParticipantStatus Status { get; set; } = ParticipantStatus.Invited;
    public int Seat { get; set; }

    // The player's chosen army list (their own). Soft reference: the units below
    // are snapshotted from it, so a later list edit/delete does not change play.
    public Guid? ArmyListId { get; set; }
    public string? FactionName { get; set; }
    // The player's own mission; players can have different ones.
    public string? Mission { get; set; }

    public List<GameUnit> Units { get; set; } = [];

    // Copied from the list with the units, so later list edits don't change play.
    public List<ListDetachment> Detachments { get; set; } = [];

    public List<GameRoundRecord> Rounds { get; set; } = [];
    public List<GameAction> Actions { get; set; } = [];
    // Points outside the rounds, such as end-of-game bonuses.
    public List<ScoreLine> Bonuses { get; set; } = [];

    // The record for a round, added when missing.
    public GameRoundRecord Round(int number)
    {
        var record = Rounds.FirstOrDefault(r => r.RoundNumber == number);
        if (record is null)
        {
            record = new GameRoundRecord { RoundNumber = number };
            Rounds.Add(record);
        }
        return record;
    }
}

// A unit on the board with a model counter. Destroyed is set when models hit 0.
// MaxModels is the count the army list allows: you can bring fewer, never more.
// Warlord/enhancement/wargear/points are snapshotted from the list entry
// so the in-game tracker mirrors the list builder without re-fetching the list.
public class GameUnit
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = string.Empty;
    public int MaxModels { get; set; } = 1;
    public int StartingModels { get; set; } = 1;
    public int CurrentModels { get; set; } = 1;
    public bool Destroyed { get; set; }
    // The bodyguard unit this one leads; the two count as one unit.
    public Guid? AttachedToUnitId { get; set; }
    // A single-model unit's wounds and how many are left; null when only models are counted.
    public int? Wounds { get; set; }
    public int? WoundsLeft { get; set; }
    // Free-text states such as battle-shocked or in reserves.
    public List<UnitStatus> Statuses { get; set; } = [];

    public bool IsWarlord { get; set; }
    public string? EnhancementName { get; set; }
    public List<EntryEnhancement> Enhancements { get; set; } = [];
    public int Points { get; set; }
    public List<string> Wargear { get; set; } = [];
    public Datasheet? Datasheet { get; set; }
}

// A state on a unit. Clears ones are removed when the unit's player starts their next turn.
public class UnitStatus
{
    public string Name { get; set; } = string.Empty;
    public bool Clears { get; set; }
}

// One player's scoring and CP for a single battle round.
public class GameRoundRecord
{
    public int RoundNumber { get; set; }
    // The round's primary total: the sum of Primaries when the player splits it up.
    public int PrimaryScore { get; set; }
    public List<ScoreLine> Primaries { get; set; } = [];
    public List<TurnCp> Turns { get; set; } = [];
    public List<ScoreLine> Secondaries { get; set; } = [];

    // The CP entry for a turn, added when missing.
    public TurnCp Turn(Guid? turnOf)
    {
        var turn = Turns.FirstOrDefault(t => t.TurnOf == turnOf);
        if (turn is null)
        {
            turn = new TurnCp { TurnOf = turnOf };
            Turns.Add(turn);
        }
        return turn;
    }
}

// CP gained and lost in one turn of a round. TurnOf is the player whose turn it
// was; null for a round not split into player turns.
public class TurnCp
{
    public Guid? TurnOf { get; set; }
    public int Gained { get; set; }
    public int Lost { get; set; }
}

// A named source of points in a round: a primary scoring line or a secondary.
public class ScoreLine
{
    public string Name { get; set; } = string.Empty;
    public int Score { get; set; }
}

// A logged ability or stratagem use. Stratagem text is user-entered (no GW
// rules data is ingested); CpCost is added to CP lost in the turn it was logged.
public class GameAction
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public int RoundNumber { get; set; }
    // The phase the game was in when logged; null for round-only games.
    public string? Phase { get; set; }
    // Whose turn it was when logged; null when players don't take turns.
    public Guid? TurnOf { get; set; }
    public GameActionKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? CpCost { get; set; }
    // A refunded cost no longer counts as CP lost.
    public bool Refunded { get; set; }
    public string? Note { get; set; }
}
