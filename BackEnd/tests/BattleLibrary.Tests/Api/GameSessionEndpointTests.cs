using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Games;
using BattleLibrary.Api.Lists;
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
    public async Task Primary_lines_can_take_points_away_but_secondaries_cannot()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        await StartAsync(client, session);

        var set = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1",
                new RoundScoreRequest(-3, null, [new("Assassination", -2)], Primaries: [new("Hold one", 4), new("Lost: Rampagers shot", -7)]))
            .ReadAsync<SessionDto>();
        var me = set.Participants.Single(p => p.IsMe);
        Assert.Equal((-3, 0, -3), (me.Rounds[0].PrimaryScore, me.Rounds[0].SecondaryTotal, me.TotalScore));

        await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1", new RoundScoreRequest(-1, null, null))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Single_model_units_can_count_wounds_and_no_wounds_left_destroys_them()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("Squad", 5, null, Wounds: 2))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        var added = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("Redemptor", 1, 210, Wounds: 12))
            .ReadAsync<SessionDto>();
        var dread = added.Participants.Single(p => p.IsMe).Units.Single();
        Assert.Equal((12, 12), (dread.Wounds, dread.WoundsLeft));
        await StartAsync(client, session);

        async Task<UnitDto> Update(UpdateUnitRequest request) =>
            (await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/units/{dread.Id}", request).ReadAsync<SessionDto>())
                .Participants.Single(p => p.IsMe).Units.Single();

        var hurt = await Update(new UpdateUnitRequest(null, null, null, WoundsLeft: 5));
        Assert.Equal((5, false), (hurt.WoundsLeft, hurt.Destroyed));
        var dead = await Update(new UpdateUnitRequest(null, null, null, WoundsLeft: 0));
        Assert.Equal((0, 0, true), (dead.WoundsLeft, dead.CurrentModels, dead.Destroyed));
        var back = await Update(new UpdateUnitRequest(null, null, false, WoundsLeft: 1));
        Assert.Equal((1, 1, false), (back.WoundsLeft, back.CurrentModels, back.Destroyed));
        var killed = await Update(new UpdateUnitRequest(null, null, true));
        Assert.Equal((0, true), (killed.WoundsLeft, killed.Destroyed));
        var off = await Update(new UpdateUnitRequest(null, 1, null, Wounds: 0));
        Assert.Equal<int?>(null, off.Wounds);
        Assert.False(off.Destroyed);
    }

    [Fact]
    public async Task Choosing_a_list_copies_pack_text_into_its_units()
    {
        var client = await api.NewUserAsync();
        var pack = await client.PostAsJsonAsync("/api/rules-packs", new RulesPackRequest("wh40k", "Pack",
                Rules: [new("Cabal of Sorcerers", Text: "Re-roll one Psychic test.", Steps: ["Pick a unit"])],
                Enhancements: [new("Lord of Forbidden Lore", 20, Effect: "Knows two rituals.")]))
            .ReadAsync<RulesPackDto>(HttpStatusCode.Created);
        var list = await client.CreateListAsync(system: "wh40k");
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Exalted Sorcerer",
            Enhancements: [new("Lord of Forbidden Lore", 20)],
            Datasheet: new DatasheetDto(Abilities: [new("Cabal of Sorcerers", FromPack: true)])));
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-packs", new SetRulesPacksRequest([pack.Id])).AssertStatusAsync(HttpStatusCode.OK);
        var session = await NewGameAsync(client);

        var chosen = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(list.Id)).ReadAsync<SessionDto>();

        var unit = chosen.Participants.Single(p => p.IsMe).Units.Single();
        Assert.Equal("Re-roll one Psychic test.\n1. Pick a unit", Assert.Single(unit.Datasheet!.Abilities!).Text);
        Assert.Equal("Knows two rituals.", Assert.Single(unit.Enhancements).Text);
    }

    [Fact]
    public async Task A_leader_and_its_bodyguard_count_as_one_unit_lost_when_both_are_dead()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var units = (await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("Krieg Command Squad", 5, null))
            .ReadAsync<SessionDto>()).Participants.Single(p => p.IsMe).Units;
        var squad = units.Single().Id;
        var added = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units",
                new AddUnitRequest("Commissar Graves", 1, null, Wounds: 4, AttachedToUnitId: squad))
            .ReadAsync<SessionDto>();
        var me = added.Participants.Single(p => p.IsMe);
        var graves = me.Units.Single(u => u.Name == "Commissar Graves");
        Assert.Equal(squad, graves.AttachedToUnitId);
        Assert.Equal((1, 0), (me.UnitsTotal, me.UnitsDestroyed));

        Task<HttpResponseMessage> Attach(Guid unit, Guid? target) =>
            client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/units/{unit}/attach", new AttachUnitRequest(target));
        var third = (await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("Medic", 1, null))
            .ReadAsync<SessionDto>()).Participants.Single(p => p.IsMe).Units.Single(u => u.Name == "Medic").Id;
        await Attach(third, graves.Id).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Attach(squad, third).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Attach(third, third).AssertStatusAsync(HttpStatusCode.BadRequest);
        await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("X", 1, null, AttachedToUnitId: graves.Id))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        // A bodyguard can take two leaders: still one unit.
        var two = await Attach(third, squad).ReadAsync<SessionDto>();
        Assert.Equal(1, two.Participants.Single(p => p.IsMe).UnitsTotal);

        await StartAsync(client, session);
        async Task<ParticipantDto> Kill(Guid unit) =>
            (await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/units/{unit}", new UpdateUnitRequest(null, null, true))
                .ReadAsync<SessionDto>()).Participants.Single(p => p.IsMe);
        Assert.Equal(0, (await Kill(squad)).UnitsDestroyed);
        Assert.Equal(0, (await Kill(graves.Id)).UnitsDestroyed);
        Assert.Equal(1, (await Kill(third)).UnitsDestroyed);

        var detached = await Attach(graves.Id, null).ReadAsync<SessionDto>();
        Assert.Equal((2, 2), (detached.Participants.Single(p => p.IsMe).UnitsTotal, detached.Participants.Single(p => p.IsMe).UnitsDestroyed));
        await Attach(graves.Id, squad).AssertStatusAsync(HttpStatusCode.OK);
        var removed = await client.DeleteAsync($"/api/game-sessions/{session.Id}/units/{squad}").ReadAsync<SessionDto>();
        Assert.All(removed.Participants.Single(p => p.IsMe).Units, u => Assert.Null(u.AttachedToUnitId));
    }

    [Fact]
    public async Task A_refunded_cost_gives_the_cp_back_to_its_turn()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        await StartAsync(client, session);
        var logged = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/actions",
                new LogActionRequest(null, "Stratagem", "Flare Burst", 1, null))
            .ReadAsync<SessionDto>();
        var action = logged.Participants.Single(p => p.IsMe).Actions.Single();
        Assert.Equal(-1, logged.Participants.Single(p => p.IsMe).CurrentCp);

        async Task<ParticipantDto> Refund(Guid actionId, bool refunded) =>
            (await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/actions/{actionId}", new UpdateActionRequest(refunded))
                .ReadAsync<SessionDto>()).Participants.Single(p => p.IsMe);

        var refunded = await Refund(action.Id, true);
        Assert.True(refunded.Actions.Single().Refunded);
        Assert.Equal(0, refunded.CurrentCp);
        Assert.Equal(0, (await Refund(action.Id, true)).CurrentCp);
        Assert.Equal(-1, (await Refund(action.Id, false)).CurrentCp);
        await Refund(action.Id, true);
        var deleted = await client.DeleteAsync($"/api/game-sessions/{session.Id}/actions/{action.Id}").ReadAsync<SessionDto>();
        Assert.Equal(0, deleted.Participants.Single(p => p.IsMe).CurrentCp);

        var free = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/actions",
                new LogActionRequest(null, "Ability", "Waaagh!", 0, null))
            .ReadAsync<SessionDto>();
        await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/actions/{free.Participants.Single(p => p.IsMe).Actions.Single().Id}",
                new UpdateActionRequest(true))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Bonus_lines_count_toward_the_total_outside_the_rounds()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var guest = session.Participants.Single(p => p.IsGuest).Id;
        await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/bonuses", new SetBonusesRequest([new("Battle Ready", 10)]))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        await StartAsync(client, session);
        await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/rounds/1", new RoundScoreRequest(5, null, [new("Cleanse", 4)]))
            .AssertStatusAsync(HttpStatusCode.OK);

        var set = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/bonuses",
                new SetBonusesRequest([new("Battle Ready", 10), new("Late penalty", -3), new(" ", 5)]))
            .ReadAsync<SessionDto>();
        var me = set.Participants.Single(p => p.IsMe);
        Assert.Equal([new ScoreLineDto("Battle Ready", 10), new ScoreLineDto("Late penalty", -3)], me.Bonuses);
        Assert.Equal(16, me.TotalScore);

        var theirs = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/bonuses",
                new SetBonusesRequest([new("Battle Ready", 10)], guest))
            .ReadAsync<SessionDto>();
        Assert.Equal(10, theirs.Participants.Single(p => p.IsGuest).TotalScore);
    }

    [Fact]
    public async Task Unit_statuses_clear_at_their_players_next_turn_or_when_the_unit_dies()
    {
        var client = await api.NewUserAsync();
        var session = await NewGameAsync(client);
        var guest = session.Participants.Single(p => p.IsGuest).Id;
        var added = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/units", new AddUnitRequest("Gaunt's Ghosts", 8, null))
            .ReadAsync<SessionDto>();
        var unit = added.Participants.Single(p => p.IsMe).Units.Single();

        async Task<UnitDto> Statuses(IReadOnlyList<UnitStatusInput> statuses) =>
            (await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/units/{unit.Id}",
                    new UpdateUnitRequest(null, null, null, Statuses: statuses))
                .ReadAsync<SessionDto>()).Participants.Single(p => p.IsMe).Units.Single();

        var reserves = await Statuses([new("In reserves", false), new("in reserves", true), new("", true)]);
        Assert.Equal([new UnitStatusDto("In reserves", false)], reserves.Statuses);

        // The guest goes first, so the host's turn starts with the step.
        await StartAsync(client, session, guest);
        await Statuses([new("Battle-shocked", true), new("Condemned", false)]);
        var stepped = await Step(client, session.Id).ReadAsync<SessionDto>();
        Assert.Equal([new UnitStatusDto("Condemned", false)], stepped.Participants.Single(p => p.IsMe).Units.Single().Statuses);

        await Statuses([new("Battle-shocked", true)]);
        var advanced = await client.PostAsync($"/api/game-sessions/{session.Id}/advance", null).ReadAsync<SessionDto>();
        Assert.Single(advanced.Participants.Single(p => p.IsMe).Units.Single().Statuses);
        var mine = await Step(client, session.Id).ReadAsync<SessionDto>();
        Assert.Empty(mine.Participants.Single(p => p.IsMe).Units.Single().Statuses);

        await Statuses([new("In reserves", false)]);
        var dead = await client.PutAsJsonAsync($"/api/game-sessions/{session.Id}/units/{unit.Id}", new UpdateUnitRequest(null, null, true))
            .ReadAsync<SessionDto>();
        Assert.Empty(dead.Participants.Single(p => p.IsMe).Units.Single().Statuses);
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
