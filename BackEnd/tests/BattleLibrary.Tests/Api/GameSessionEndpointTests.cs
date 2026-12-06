using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Games;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class GameSessionEndpointTests(ApiFactory api)
{
    private static async Task<SessionDto> NewGameAsync(HttpClient client, bool trackPhases = false)
    {
        var session = await client.PostAsJsonAsync("/api/game-sessions",
                new CreateSessionRequest(null, "wh40k", null, null, null, trackPhases))
            .ReadAsync<SessionDto>(HttpStatusCode.Created);
        return await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/guests", new AddGuestRequest("Alex"))
            .ReadAsync<SessionDto>();
    }

    private static Task<HttpResponseMessage> SetOptions(HttpClient client, Guid id, SessionOptionsRequest request) =>
        client.PutAsJsonAsync($"/api/game-sessions/{id}/options", request);

    // Starts with the host going first unless told otherwise.
    private static async Task<SessionDto> StartAsync(HttpClient client, SessionDto session, Guid? first = null)
    {
        await SetOptions(client, session.Id, new SessionOptionsRequest(first ?? session.Participants.Single(p => p.IsMe).Id))
            .AssertStatusAsync(HttpStatusCode.OK);
        return await client.PostAsync($"/api/game-sessions/{session.Id}/start", null).ReadAsync<SessionDto>();
    }

    private static Task<HttpResponseMessage> Step(HttpClient client, Guid id) =>
        client.PostAsJsonAsync($"/api/game-sessions/{id}/step", new StepRequest(true));

    [Fact]
    public async Task The_host_must_pick_who_goes_first_before_starting_and_it_stays_fixed()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client, trackPhases: true);
        var host = session.Participants.Single(p => p.IsMe).Id;
        var guest = session.Participants.Single(p => p.IsGuest).Id;
        Assert.Null(session.FirstParticipantId);

        await client.PostAsync($"/api/game-sessions/{session.Id}/start", null).AssertStatusAsync(HttpStatusCode.BadRequest);
        var started = await StartAsync(client, session, guest);

        Assert.Equal([guest, host], started.TurnOrder);
        Assert.Equal(guest, started.TurnParticipantId);
        SessionDto after = started;
        foreach (var _ in started.Phases)
        {
            after = await Step(client, session.Id).ReadAsync<SessionDto>();
        }
        Assert.Equal(host, after.TurnParticipantId);

        Assert.Equal(guest, started.FirstParticipantId);
        await SetOptions(client, session.Id, new SessionOptionsRequest(FirstParticipantId: host))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        var phasesOff = await SetOptions(client, session.Id, new SessionOptionsRequest(TrackPhases: false))
            .ReadAsync<SessionDto>();
        Assert.Equal([guest, host], phasesOff.TurnOrder);
    }

    [Fact]
    public async Task Untracked_phases_step_whole_turns_and_the_host_can_switch_phases_on_mid_game()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var started = await StartAsync(client, session);

        Assert.False(started.TrackPhases);
        Assert.NotEmpty(started.Phases);
        Assert.Equal(started.TurnOrder[0], started.TurnParticipantId);
        var second = await Step(client, session.Id).ReadAsync<SessionDto>();
        Assert.Equal(started.TurnOrder[1], second.TurnParticipantId);
        await Step(client, session.Id).AssertStatusAsync(HttpStatusCode.BadRequest);

        var on = await SetOptions(client, session.Id, new SessionOptionsRequest(TrackPhases: true)).ReadAsync<SessionDto>();
        Assert.True(on.TrackPhases);
        Assert.Equal(started.TurnOrder[1], on.TurnParticipantId);
        Assert.Equal(1, (await Step(client, session.Id).ReadAsync<SessionDto>()).CurrentPhase);
    }

    [Fact]
    public async Task Cp_is_kept_per_turn_and_logged_costs_count_as_cp_lost_in_their_turn()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var started = await StartAsync(client, session);
        var (first, second) = (started.TurnOrder[0], started.TurnOrder[1]);

        var set = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(5, [new(first, 1, 0), new(second, 1, 1), new(Guid.NewGuid(), 3, 0)], null))
            .ReadAsync<SessionDto>();
        var round = Assert.Single(set.Participants.Single(p => p.IsMe).Rounds);
        Assert.Equal([new TurnCpDto(first, 1, 0), new TurnCpDto(second, 1, 1)], round.Turns);
        Assert.Equal((2, 1), (round.CpGained, round.CpLost));

        await Step(client, session.Id).AssertStatusAsync(HttpStatusCode.OK);
        var logged = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/actions",
                new LogActionRequest(1, "Stratagem", "Insane Bravery", 2, null))
            .ReadAsync<SessionDto>();
        var me = logged.Participants.Single(p => p.IsMe);
        Assert.Equal(second, Assert.Single(me.Actions).TurnOf);
        Assert.Equal(new TurnCpDto(second, 1, 3), me.Rounds[0].Turns[1]);
        Assert.Equal(-1, me.CurrentCp);

        var deleted = await client.DeleteAsync($"/api/game-sessions/{session.Id}/actions/{me.Actions[0].Id}")
            .ReadAsync<SessionDto>();
        me = deleted.Participants.Single(p => p.IsMe);
        Assert.Equal(new TurnCpDto(second, 1, 1), me.Rounds[0].Turns[1]);
        Assert.Equal(1, me.CurrentCp);

        var scoreOnly = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(7, null, null))
            .ReadAsync<SessionDto>();
        Assert.Equal(2, scoreOnly.Participants.Single(p => p.IsMe).Rounds[0].Turns.Count);
    }

    [Fact]
    public async Task Each_player_keeps_a_mission_and_primary_lines_that_add_up_to_the_primary_score()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var started = await StartAsync(client, session);
        var guest = started.Participants.Single(p => p.IsGuest).Id;

        await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/mission", new SetMissionRequest("  Take and Hold "))
            .AssertStatusAsync(HttpStatusCode.OK);
        var missions = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/mission",
                new SetMissionRequest("Supply Drop", guest))
            .ReadAsync<SessionDto>();
        Assert.Equal("Take and Hold", missions.Participants.Single(p => p.IsMe).Mission);
        Assert.Equal("Supply Drop", missions.Participants.Single(p => p.IsGuest).Mission);

        var split = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(99, null, null, Primaries: [new("Hold one", 5), new("Hold two", 5), new(" ", 4)]))
            .ReadAsync<SessionDto>();
        var round = split.Participants.Single(p => p.IsMe).Rounds[0];
        Assert.Equal([new ScoreLineDto("Hold one", 5), new ScoreLineDto("Hold two", 5)], round.Primaries);
        Assert.Equal((10, 10), (round.PrimaryScore, round.RoundTotal));
        Assert.Empty(split.Participants.Single(p => p.IsGuest).Rounds);

        var kept = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(3, null, [new("Assassination", 4)]))
            .ReadAsync<SessionDto>();
        round = kept.Participants.Single(p => p.IsMe).Rounds[0];
        Assert.Equal((2, 10, 14), (round.Primaries.Count, round.PrimaryScore, round.RoundTotal));

        var cleared = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(6, null, null, Primaries: []))
            .ReadAsync<SessionDto>();
        round = cleared.Participants.Single(p => p.IsMe).Rounds[0];
        Assert.Equal((0, 6), (round.Primaries.Count, round.PrimaryScore));
    }

    [Fact]
    public async Task Only_the_host_sets_options_and_only_to_a_player_in_the_game()
    {
        var host = await api.NewUserAsync();
        var session = await NewGameAsync(host);

        await SetOptions(host, session.Id, new SessionOptionsRequest(FirstParticipantId: Guid.NewGuid()))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        var stranger = await api.NewUserAsync();
        await SetOptions(stranger, session.Id, new SessionOptionsRequest(TrackPhases: true))
            .AssertStatusAsync(HttpStatusCode.NotFound);
    }
}
