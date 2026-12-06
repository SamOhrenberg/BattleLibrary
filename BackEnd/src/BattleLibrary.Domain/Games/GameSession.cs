using BattleLibrary.Domain.Common;
using BattleLibrary.Domain.Lists;

namespace BattleLibrary.Domain.Games;

// A live, multiplayer game session. Distinct from the simple
// Game history log: this is the shared, round-by-round board players drive in
// real time, and it writes Game history rows for each player when it finishes.
public class GameSession : Entity
{
    public Guid CreatedByUserId { get; set; }
    public string? Name { get; set; }
    public string GameSystemKey { get; set; } = string.Empty;
    public int? PointsLimit { get; set; }

    // One of the game system's battle sizes, which set the points cap; null for
    // a custom or point-less game.
    public string? BattleSize { get; set; }

    // CP each player begins the game with. CP gained is tracked per round; CP
    // spent is the sum of each player's logged stratagem/ability costs.
    public int StartingCp { get; set; }

    public GameSessionStatus Status { get; set; } = GameSessionStatus.Setup;
    public int CurrentRound { get; set; }

    // Round structure copied from the game system, so later edits to the system
    // don't change a game already under way.
    public List<string> Phases { get; set; } = [];
    public bool PerPlayerTurns { get; set; }
    public int MaxRounds { get; set; } = GameSystems.DefaultRounds;

    // Off tracks the game by round only, even when the system has phases.
    public bool TrackPhases { get; set; }

    // Who takes the first turn; null, or a player no longer in the game, means seat order.
    public Guid? FirstParticipantId { get; set; }

    // Position within the current round (see GamePhases); both reset each round.
    public int CurrentTurn { get; set; }
    public int CurrentPhase { get; set; }

    // Copies a system's key and round structure; null clears to a round-only game.
    public void UseSystem(GameSystem? system)
    {
        GameSystemKey = system?.Key ?? string.Empty;
        Phases = [.. system?.Phases ?? []];
        PerPlayerTurns = system?.PerPlayerTurns ?? false;
        MaxRounds = system?.Rounds ?? GameSystems.DefaultRounds;
    }

    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    public List<GameParticipant> Participants { get; set; } = [];

    // Players in turn order: seat order, starting from whoever goes first.
    public List<GameParticipant> TurnOrder()
    {
        var seated = Participants.Where(p => p.Status == ParticipantStatus.Accepted).OrderBy(p => p.Seat).ToList();
        var first = seated.FindIndex(p => p.Id == FirstParticipantId);
        return first <= 0 ? seated : [.. seated.Skip(first), .. seated.Take(first)];
    }

    // Whose turn it is in the current round; null when players don't take turns.
    public Guid? TurnOf() =>
        PerPlayerTurns && TurnOrder() is { Count: > 0 } order ? order[Math.Clamp(CurrentTurn, 0, order.Count - 1)].Id : null;

    // Players drive their own seat; the host also drives every guest seat.
    public bool CanControl(GameParticipant participant, Guid userId) =>
        participant.UserId == userId || (participant.IsGuest && CreatedByUserId == userId);
}
