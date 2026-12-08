using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Games;
using BattleLibrary.Api.Lists;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class EntryEndpointTests(ApiFactory api)
{
    [Fact]
    public async Task Add_stores_the_typed_fields_and_cost()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var after = await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "  Captain  ", Points: 80, ModelCount: 1, Wargear: "Sword\nPistol",
            Enhancements: [new("Relic", 20), new("Free"), new("  ")], Notes: "Lead from the front"));

        var entry = Assert.Single(after.Entries);
        Assert.Equal("Captain", entry.Name);
        Assert.Equal(80, entry.Points);
        Assert.Equal(1, entry.ModelCount);
        Assert.Equal("Sword\nPistol", entry.Wargear);
        Assert.Equal(["Relic", "Free"], entry.Enhancements.Select(e => e.Name));
        Assert.Equal("Lead from the front", entry.Notes);
        Assert.Equal(list.Forces[0].Id, entry.ForceId);
        Assert.Equal(100, entry.Cost);
        Assert.Equal(100, after.Total);
        Assert.Null(entry.Datasheet);
    }

    [Fact]
    public async Task A_blank_name_gets_a_default()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var after = await client.AddEntryAsync(list.Id, new EntryFieldsRequest(null));

        Assert.Equal("Unnamed unit", Assert.Single(after.Entries).Name);
    }

    [Fact]
    public async Task Datasheets_are_trimmed_clipped_and_stripped_of_blanks()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var sheet = new DatasheetDto(
            StatLines: [new("", [new("M", "6\""), new("T", " "), new("A very long label", "4"), new("", "3+")])],
            Weapons:
            [
                new("Bolt rifle", "Ranged", [new("A", "2"), new("S", "")], ["Assault", "assault", " "], "  4 Intercessors "),
                new(" ", "Melee", [new("A", "3")]),
            ],
            Abilities: [new("Oath", "Re-roll"), new("", "Text only"), new(" ", " ")],
            Keywords: ["Infantry", "INFANTRY", "Battleline"],
            FactionKeywords: ["Faction"]);

        var stored = Assert.Single((await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Datasheet: sheet))).Entries).Datasheet!;

        Assert.Equal([("M", "6\""), ("A very long ", "4"), ("", "3+")], Assert.Single(stored.StatLines!).Stats!.Select(s => (s.Label, s.Value)));
        var weapon = Assert.Single(stored.Weapons!);
        Assert.Equal("Bolt rifle", weapon.Name);
        Assert.Equal("Ranged", weapon.Type);
        Assert.Equal("A", Assert.Single(weapon.Stats!).Label);
        Assert.Equal(["Assault"], weapon.Keywords);
        Assert.Equal("4 Intercessors", weapon.CarriedBy);
        Assert.Equal(["Oath", ""], stored.Abilities!.Select(a => a.Name));
        Assert.Equal(["Infantry", "Battleline"], stored.Keywords);
        Assert.Equal(["Faction"], stored.FactionKeywords);
    }

    [Fact]
    public async Task A_sheet_with_nothing_left_is_stored_as_none()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var blank = new DatasheetDto(StatLines: [new("", [new("M", " ")])], Weapons: [new(" ")], Keywords: [" "]);

        var after = await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Datasheet: blank));

        Assert.Null(Assert.Single(after.Entries).Datasheet);
    }

    [Fact]
    public async Task Update_replaces_every_field()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var entryId = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Squad", Points: 100, Wargear: "Rifles", Enhancements: [new("Relic", 10)],
            Datasheet: new DatasheetDto(Keywords: ["Infantry"])))).Entries[0].Id;

        var after = await client.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{entryId}",
                new EntryFieldsRequest("Bigger squad", Points: 200, ModelCount: 10))
            .ReadAsync<ArmyListDto>();

        var entry = Assert.Single(after.Entries);
        Assert.Equal(entryId, entry.Id);
        Assert.Equal("Bigger squad", entry.Name);
        Assert.Equal(10, entry.ModelCount);
        Assert.Null(entry.Wargear);
        Assert.Empty(entry.Enhancements);
        Assert.Null(entry.Datasheet);
        Assert.Equal(200, after.Total);
    }

    [Fact]
    public async Task An_unknown_section_is_rejected()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var otherList = await client.CreateListAsync("Other");

        await client.PostAsJsonAsync($"/api/lists/{list.Id}/entries",
                new EntryFieldsRequest("Squad", ForceId: otherList.Forces[0].Id))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        Assert.Empty((await client.GetListAsync(list.Id)).Entries);
    }

    [Fact]
    public async Task An_entry_of_another_list_is_not_found()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var otherList = await client.CreateListAsync("Other");
        var entryId = (await client.AddEntryAsync(otherList.Id, new EntryFieldsRequest("Squad"))).Entries[0].Id;

        await client.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{entryId}", new EntryFieldsRequest("X"))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await client.DeleteAsync($"/api/lists/{list.Id}/entries/{entryId}").AssertStatusAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_list_has_one_warlord_at_most()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var first = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("First"))).Entries[0].Id;
        var second = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Second"))).Entries[1].Id;

        await SetWarlord(client, list.Id, first, true);
        var after = await SetWarlord(client, list.Id, second, true);

        Assert.Equal([second], after.Entries.Where(e => e.IsWarlord).Select(e => e.Id));

        var cleared = await SetWarlord(client, list.Id, second, false);
        Assert.DoesNotContain(cleared.Entries, e => e.IsWarlord);
    }

    [Fact]
    public async Task Attaching_moves_the_unit_to_the_target_section_and_null_detaches()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var allies = (await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>()).Forces[1].Id;
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Leader"))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", ForceId: allies))).Entries[1].Id;

        var attached = await Attach(client, list.Id, leader, squad).ReadAsync<ArmyListDto>();
        var entry = attached.Entries.Single(e => e.Id == leader);
        Assert.Equal(squad, entry.AttachedToEntryId);
        Assert.Equal(allies, entry.ForceId);

        var detached = await Attach(client, list.Id, leader, null).ReadAsync<ArmyListDto>();
        Assert.Null(detached.Entries.Single(e => e.Id == leader).AttachedToEntryId);
    }

    [Fact]
    public async Task Attachments_are_one_level_deep()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("A"));
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("B"));
        var ids = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("C"))).Entries.Select(e => e.Id).ToList();
        var (a, b, c) = (ids[0], ids[1], ids[2]);
        await Attach(client, list.Id, a, b).AssertStatusAsync(HttpStatusCode.OK);

        // Onto an attached unit, or attaching a unit that has its own attachment.
        await Attach(client, list.Id, c, a).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Attach(client, list.Id, b, c).AssertStatusAsync(HttpStatusCode.BadRequest);
        // Onto itself, or a unit not in the list.
        await Attach(client, list.Id, c, c).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Attach(client, list.Id, c, Guid.NewGuid()).AssertStatusAsync(HttpStatusCode.BadRequest);

        var after = await client.GetListAsync(list.Id);
        Assert.Equal(b, after.Entries.Single(e => e.Id == a).AttachedToEntryId);
        Assert.Null(after.Entries.Single(e => e.Id == b).AttachedToEntryId);
        Assert.Null(after.Entries.Single(e => e.Id == c).AttachedToEntryId);
    }

    [Fact]
    public async Task Moving_a_unit_takes_its_attached_units_along()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var allies = (await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>()).Forces[1].Id;
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Leader"))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad"))).Entries[1].Id;
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);

        var after = await client.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{squad}",
                new EntryFieldsRequest("Squad", ForceId: allies))
            .ReadAsync<ArmyListDto>();

        Assert.All(after.Entries, e => Assert.Equal(allies, e.ForceId));
    }

    [Fact]
    public async Task Deleting_a_unit_frees_the_units_attached_to_it()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Leader", Points: 50))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Points: 100))).Entries[1].Id;
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);

        var after = await client.DeleteAsync($"/api/lists/{list.Id}/entries/{squad}").ReadAsync<ArmyListDto>();

        var left = Assert.Single(after.Entries);
        Assert.Equal(leader, left.Id);
        Assert.Null(left.AttachedToEntryId);
        Assert.Equal(50, after.Total);
    }

    [Fact]
    public async Task Reorder_follows_the_given_ids_and_keeps_the_rest_after()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        foreach (var name in new[] { "A", "B", "C", "D" })
        {
            await client.AddEntryAsync(list.Id, new EntryFieldsRequest(name));
        }
        var byName = (await client.GetListAsync(list.Id)).Entries.ToDictionary(e => e.Name, e => e.Id);

        var after = await client.PostAsJsonAsync($"/api/lists/{list.Id}/entries/order",
                new SetEntryOrderRequest([byName["C"], byName["A"], byName["C"]]))
            .ReadAsync<ArmyListDto>();

        Assert.Equal(["C", "A", "B", "D"], after.Entries.Select(e => e.Name));
        Assert.Equal(["C", "A", "B", "D"], (await client.GetListAsync(list.Id)).Entries.Select(e => e.Name));
    }

    [Fact]
    public async Task Enhancement_text_is_trimmed_clipped_and_optional()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var after = await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Sorcerer", Enhancements: [new("Relic", 15, "  Once per battle.  "), new("Long", null, new string('x', 3500)), new("Plain", null, "   ")]));

        var enhancements = Assert.Single(after.Entries).Enhancements;
        Assert.Equal("Once per battle.", enhancements[0].Text);
        Assert.Equal(3000, enhancements[1].Text!.Length);
        Assert.Null(enhancements[2].Text);
    }

    [Fact]
    public async Task Live_games_copy_enhancement_text_and_stat_lines_with_the_unit()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Sorcerer", Enhancements: [new("Relic", 15, "Once per battle.")],
            Datasheet: new DatasheetDto(StatLines: [new("Familiar", [new("M", "8\"")])])));
        var session = await client.PostAsJsonAsync("/api/game-sessions", new CreateSessionRequest(null, "wh40k", null, null, null))
            .ReadAsync<SessionDto>(HttpStatusCode.Created);

        var after = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(list.Id))
            .ReadAsync<SessionDto>();

        var unit = Assert.Single(after.Participants[0].Units);
        Assert.Equal("Relic", unit.EnhancementName);
        Assert.Equal(new EnhancementDto("Relic", 15, "Once per battle."), Assert.Single(unit.Enhancements));
        Assert.Equal("Familiar", Assert.Single(unit.Datasheet!.StatLines!).Name);
    }

    [Fact]
    public async Task Live_games_keep_leaders_attached_to_their_bodyguard()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Lord Commissar"))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Command Squad", ModelCount: 5))).Entries[1].Id;
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Sentinels", ModelCount: 2));
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);
        var session = await client.PostAsJsonAsync("/api/game-sessions", new CreateSessionRequest(null, "wh40k", null, null, null))
            .ReadAsync<SessionDto>(HttpStatusCode.Created);

        var picked = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(list.Id))
            .ReadAsync<SessionDto>();

        var seat = picked.Participants[0];
        var units = seat.Units.ToDictionary(u => u.Name);
        Assert.Equal(units["Command Squad"].Id, units["Lord Commissar"].AttachedToUnitId);
        Assert.Null(units["Sentinels"].AttachedToUnitId);
        Assert.Equal(2, seat.UnitsTotal);
    }

    [Fact]
    public async Task Live_games_copy_the_lists_detachments_until_the_list_is_cleared()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.PutAsJsonAsync($"/api/lists/{list.Id}",
                new ListFieldsRequest("List", "wh40k", null, [new("Grand Coven", 15, "Once per battle."), new("Warpmeld Pact")], null, null))
            .AssertStatusAsync(HttpStatusCode.OK);
        var session = await client.PostAsJsonAsync("/api/game-sessions", new CreateSessionRequest(null, "wh40k", null, null, null))
            .ReadAsync<SessionDto>(HttpStatusCode.Created);

        var picked = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(list.Id))
            .ReadAsync<SessionDto>();
        await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest("List", "wh40k", null, [new("Changed")], null, null))
            .AssertStatusAsync(HttpStatusCode.OK);

        DetachmentDto[] expected = [new("Grand Coven", 15, "Once per battle."), new("Warpmeld Pact")];
        Assert.Equal(expected, picked.Participants[0].Detachments);
        var reloaded = await client.GetAsync($"/api/game-sessions/{session.Id}").ReadAsync<SessionDto>();
        Assert.Equal(expected, reloaded.Participants[0].Detachments);

        var cleared = await client.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(null))
            .ReadAsync<SessionDto>();
        Assert.Empty(cleared.Participants[0].Detachments);
    }

    [Fact]
    public async Task Named_stat_lines_are_trimmed_need_a_stat_and_are_copied_with_the_list()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var after = await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Rubric Marines", Datasheet: new DatasheetDto(
            StatLines: [
                new("  Aspiring Sorcerer  ", [new("M", "6\""), new("W", "3")]),
                new("No values", [new("M", "  ")]),
                new("", [new("T", "4")]),
            ])));

        var lines = Assert.Single(after.Entries).Datasheet!.StatLines!;
        Assert.Equal(["Aspiring Sorcerer", ""], lines.Select(l => l.Name));
        Assert.Equal([("M", "6\""), ("W", "3")], lines[0].Stats!.Select(s => (s.Label, s.Value)));

        var copy = await client.PostAsync($"/api/lists/{list.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.Equal(2, Assert.Single(copy.Entries).Datasheet!.StatLines!.Count);
    }

    [Fact]
    public async Task Embarking_a_leader_embarks_its_unit_and_moves_them_to_the_transport_section()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var allies = (await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>()).Forces[1].Id;
        var rhino = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Rhino", ForceId: allies))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad"))).Entries[1].Id;
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Leader"))).Entries[2].Id;
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);

        var after = await Embark(client, list.Id, leader, rhino).ReadAsync<ArmyListDto>();

        Assert.Equal(rhino, after.Entries.Single(e => e.Id == squad).EmbarkedInEntryId);
        Assert.Null(after.Entries.Single(e => e.Id == leader).EmbarkedInEntryId);
        Assert.All(after.Entries, e => Assert.Equal(allies, e.ForceId));

        var landed = await Embark(client, list.Id, squad, null).ReadAsync<ArmyListDto>();
        Assert.All(landed.Entries, e => Assert.Null(e.EmbarkedInEntryId));
    }

    [Fact]
    public async Task Transports_are_one_level_deep()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        foreach (var name in new[] { "Rhino", "Squad", "Other", "Leader" })
        {
            await client.AddEntryAsync(list.Id, new EntryFieldsRequest(name));
        }
        var id = (await client.GetListAsync(list.Id)).Entries.ToDictionary(e => e.Name, e => e.Id);
        await Attach(client, list.Id, id["Leader"], id["Squad"]).AssertStatusAsync(HttpStatusCode.OK);
        await Embark(client, list.Id, id["Squad"], id["Rhino"]).AssertStatusAsync(HttpStatusCode.OK);

        // A carrier can't embark, nothing rides in a passenger or an attached unit,
        // a unit can't ride in itself or its own group, and a carrier can't attach.
        await Embark(client, list.Id, id["Rhino"], id["Other"]).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Embark(client, list.Id, id["Other"], id["Squad"]).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Embark(client, list.Id, id["Other"], id["Leader"]).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Embark(client, list.Id, id["Squad"], id["Leader"]).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Embark(client, list.Id, id["Other"], id["Other"]).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Embark(client, list.Id, id["Other"], Guid.NewGuid()).AssertStatusAsync(HttpStatusCode.BadRequest);
        await Attach(client, list.Id, id["Rhino"], id["Other"]).AssertStatusAsync(HttpStatusCode.BadRequest);

        var after = await client.GetListAsync(list.Id);
        Assert.Equal(["Squad"], after.Entries.Where(e => e.EmbarkedInEntryId is not null).Select(e => e.Name));
        Assert.Null(after.Entries.Single(e => e.Name == "Rhino").AttachedToEntryId);
    }

    [Fact]
    public async Task Passengers_follow_moves_copies_and_removals_of_their_transport()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var main = list.Forces[0].Id;
        var allies = (await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>()).Forces[1].Id;
        var rhino = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Rhino"))).Entries[0].Id;
        var squad = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad"))).Entries[1].Id;
        var leader = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Leader"))).Entries[2].Id;
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);
        await Embark(client, list.Id, squad, rhino).AssertStatusAsync(HttpStatusCode.OK);

        // The transport changes section: everyone aboard goes with it.
        var moved = await client.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{rhino}", new EntryFieldsRequest("Rhino", ForceId: allies))
            .ReadAsync<ArmyListDto>();
        Assert.All(moved.Entries, e => Assert.Equal(allies, e.ForceId));

        // A copy rides in the copied transport.
        var copy = await client.PostAsync($"/api/lists/{list.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.Equal(copy.Entries.Single(e => e.Name == "Rhino").Id, copy.Entries.Single(e => e.Name == "Squad").EmbarkedInEntryId);

        // Detaching the leader keeps it aboard; removing the squad keeps it aboard too.
        var detached = await Attach(client, list.Id, leader, null).ReadAsync<ArmyListDto>();
        Assert.Equal(rhino, detached.Entries.Single(e => e.Id == leader).EmbarkedInEntryId);
        await Attach(client, list.Id, leader, squad).AssertStatusAsync(HttpStatusCode.OK);
        var noSquad = await client.DeleteAsync($"/api/lists/{list.Id}/entries/{squad}").ReadAsync<ArmyListDto>();
        Assert.Equal(rhino, noSquad.Entries.Single(e => e.Id == leader).EmbarkedInEntryId);

        // Leaving the transport's section disembarks; removing the transport empties it.
        var leftSection = await client.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{leader}", new EntryFieldsRequest("Leader", ForceId: main))
            .ReadAsync<ArmyListDto>();
        Assert.Null(leftSection.Entries.Single(e => e.Id == leader).EmbarkedInEntryId);
        await Embark(client, list.Id, leader, rhino).AssertStatusAsync(HttpStatusCode.OK);
        var noRhino = await client.DeleteAsync($"/api/lists/{list.Id}/entries/{rhino}").ReadAsync<ArmyListDto>();
        Assert.Null(Assert.Single(noRhino.Entries).EmbarkedInEntryId);
    }

    private static Task<HttpResponseMessage> Embark(HttpClient client, Guid listId, Guid entryId, Guid? transportId) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries/{entryId}/embark", new EmbarkEntryRequest(transportId));

    private static Task<ArmyListDto> SetWarlord(HttpClient client, Guid listId, Guid entryId, bool isWarlord) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries/{entryId}/warlord", new SetWarlordRequest(isWarlord))
            .ReadAsync<ArmyListDto>();

    private static Task<HttpResponseMessage> Attach(HttpClient client, Guid listId, Guid entryId, Guid? targetId) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries/{entryId}/attach", new AttachEntryRequest(targetId));
}
