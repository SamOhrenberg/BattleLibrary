namespace BattleLibrary.Domain.Games;

// The phase structure of a battle round, copied from the game system onto each
// session. A structure with no phases is tracked by round only.
public sealed record PhaseStructure(IReadOnlyList<string> Phases, bool PerPlayerTurns)
{
    public static readonly PhaseStructure None = new([], false);
}

// A point within the current round: whose turn (index into turn order) and which phase.
public readonly record struct PhasePosition(int Turn, int Phase);

public static class GamePhases
{
    public static PhaseStructure For(GameSession session) =>
        session.TrackPhases ? new(session.Phases, session.PerPlayerTurns) : PhaseStructure.None;

    // The next or previous position within a round, or null at the round's edge.
    // Player turns only advance when the system gives each player a turn.
    public static PhasePosition? Step(PhaseStructure structure, int players, PhasePosition at, bool forward)
    {
        var phases = structure.Phases.Count;
        if (phases == 0)
        {
            return null;
        }
        var turns = structure.PerPlayerTurns ? Math.Max(1, players) : 1;
        var index = Math.Clamp(at.Turn, 0, turns - 1) * phases + Math.Clamp(at.Phase, 0, phases - 1);
        var next = index + (forward ? 1 : -1);
        if (next < 0 || next >= turns * phases)
        {
            return null;
        }
        return new PhasePosition(next / phases, next % phases);
    }
}
