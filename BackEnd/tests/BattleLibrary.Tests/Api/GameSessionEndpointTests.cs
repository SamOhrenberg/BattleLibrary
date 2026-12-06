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

    private static Task<HttpResponseMessage> Step(HttpClient client, Guid id) =>
        client.PostAsJsonAsync($"/api/game-sessions/{id}/step", new StepRequest(true));

    [Fact]
    public async Task The_host_picks_who_goes_first_and_turns_follow_that_order()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client, trackPhases: true);
        var host = session.Participants.Single(p => p.IsMe).Id;
        var guest = session.Participants.Single(p => p.IsGuest).Id;
        Assert.Equal([host, guest], session.TurnOrder);

        await SetOptions(client, session.Id, new SessionOptionsRequest(FirstParticipantId: guest))
            .AssertStatusAsync(HttpStatusCode.OK);
        var started = await client.PostAsync($"/api/game-sessions/{session.Id}/start", null).ReadAsync<SessionDto>();

        Assert.Equal([guest, host], started.TurnOrder);
        Assert.Equal(guest, started.TurnParticipantId);
        SessionDto after = started;
        foreach (var _ in started.Phases)
        {
            after = await Step(client, session.Id).ReadAsync<SessionDto>();
        }
        Assert.Equal(host, after.TurnParticipantId);

        var swapped = await SetOptions(client, session.Id, new SessionOptionsRequest(FirstParticipantId: host))
            .ReadAsync<SessionDto>();
        Assert.Equal([host, guest], swapped.TurnOrder);
        Assert.True(swapped.TrackPhases);
    }

    [Fact]
    public async Task Phases_are_off_unless_asked_for_and_the_host_can_switch_them_mid_game()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var started = await client.PostAsync($"/api/game-sessions/{session.Id}/start", null).ReadAsync<SessionDto>();

        Assert.False(started.TrackPhases);
        Assert.NotEmpty(started.Phases);
        Assert.Null(started.TurnParticipantId);
        await Step(client, session.Id).AssertStatusAsync(HttpStatusCode.BadRequest);

        var on = await SetOptions(client, session.Id, new SessionOptionsRequest(TrackPhases: true)).ReadAsync<SessionDto>();
        Assert.True(on.TrackPhases);
        Assert.Equal(on.TurnOrder[0], on.TurnParticipantId);
        Assert.Equal(1, (await Step(client, session.Id).ReadAsync<SessionDto>()).CurrentPhase);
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
