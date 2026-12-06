using BattleLibrary.Domain.Games;
using BattleLibrary.Domain.Lists;
using Xunit;

namespace BattleLibrary.Tests;

public class GamePhasesTests
{
    private static readonly PhaseStructure Wh40k = new(["Command", "Movement", "Shooting", "Charge", "Fight"], PerPlayerTurns: true);
    private static readonly PhaseStructure KillTeam = new(["Strategy", "Firefight"], PerPlayerTurns: false);

    [Fact]
    public void A_session_without_phases_is_round_only()
    {
        var other = GamePhases.For(new GameSession());
        Assert.Empty(other.Phases);
        Assert.Null(GamePhases.Step(other, 2, new PhasePosition(0, 0), forward: true));
    }

    [Fact]
    public void Steps_through_phases_within_a_turn() =>
        Assert.Equal(new PhasePosition(0, 1), GamePhases.Step(Wh40k, 2, new PhasePosition(0, 0), forward: true));

    [Fact]
    public void Last_phase_of_a_turn_passes_to_the_next_player() =>
        Assert.Equal(new PhasePosition(1, 0), GamePhases.Step(Wh40k, 2, new PhasePosition(0, 4), forward: true));

    [Fact]
    public void Stepping_back_returns_to_the_previous_players_last_phase() =>
        Assert.Equal(new PhasePosition(0, 4), GamePhases.Step(Wh40k, 2, new PhasePosition(1, 0), forward: false));

    [Fact]
    public void Round_ends_after_the_last_players_last_phase() =>
        Assert.Null(GamePhases.Step(Wh40k, 3, new PhasePosition(2, 4), forward: true));

    [Fact]
    public void Cannot_step_back_before_the_round_starts() =>
        Assert.Null(GamePhases.Step(Wh40k, 2, new PhasePosition(0, 0), forward: false));

    [Fact]
    public void Round_wide_phases_ignore_player_count()
    {
        Assert.Equal(new PhasePosition(0, 1), GamePhases.Step(KillTeam, 4, new PhasePosition(0, 0), forward: true));
        Assert.Null(GamePhases.Step(KillTeam, 4, new PhasePosition(0, 1), forward: true));
    }
}

public class GameSystemTests
{
    [Theory]
    [InlineData("Warhammer 40,000", "warhammer-40-000")]
    [InlineData("  Age of Sigmar!  ", "age-of-sigmar")]
    [InlineData("***", "system")]
    public void Slug_makes_a_lowercase_dashed_key(string name, string key) => Assert.Equal(key, GameSystems.Slug(name));

    [Fact]
    public void A_session_copies_the_systems_round_structure()
    {
        var system = new GameSystem { Key = "kill-team", Phases = ["Strategy", "Firefight"], Rounds = 4 };
        var session = new GameSession();
        session.UseSystem(system);
        system.Phases.Add("Extra");

        Assert.Equal("kill-team", session.GameSystemKey);
        Assert.Equal(4, session.MaxRounds);
        Assert.Equal(["Strategy", "Firefight"], session.Phases);
    }

    [Fact]
    public void Clearing_the_system_leaves_a_round_only_game()
    {
        var session = new GameSession();
        session.UseSystem(new GameSystem { Key = "wh40k", Phases = ["Command"], PerPlayerTurns = true, Rounds = 5 });
        session.UseSystem(null);
        Assert.Equal(string.Empty, session.GameSystemKey);
        Assert.Empty(session.Phases);
        Assert.False(session.PerPlayerTurns);
    }

    [Fact]
    public void Untracked_phases_leave_only_player_turns()
    {
        var session = new GameSession { Phases = ["Command", "Movement"], PerPlayerTurns = true };
        var turnsOnly = GamePhases.For(session);
        Assert.Empty(turnsOnly.Phases);
        Assert.Equal(new PhasePosition(1, 0), GamePhases.Step(turnsOnly, 2, new PhasePosition(0, 0), forward: true));
        Assert.Null(GamePhases.Step(turnsOnly, 2, new PhasePosition(1, 0), forward: true));

        session.TrackPhases = true;
        Assert.Equal(["Command", "Movement"], GamePhases.For(session).Phases);
    }

    [Fact]
    public void Turn_order_keeps_seat_order_starting_from_the_first_player()
    {
        var session = new GameSession();
        var players = Enumerable.Range(0, 3)
            .Select(seat => new GameParticipant { Seat = seat, Status = ParticipantStatus.Accepted })
            .ToList();
        var gone = new GameParticipant { Seat = 3, Status = ParticipantStatus.Left };
        session.Participants.AddRange([players[2], gone, players[0], players[1]]);

        Assert.Equal([players[0], players[1], players[2]], session.TurnOrder());

        session.FirstParticipantId = players[1].Id;
        Assert.Equal([players[1], players[2], players[0]], session.TurnOrder());

        session.FirstParticipantId = gone.Id;
        Assert.Equal([players[0], players[1], players[2]], session.TurnOrder());
    }
}
