using System.Net;
using System.Net.Http.Json;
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
            Stats: [new("M", "6\""), new("T", " "), new("A very long label", "4"), new("", "3+")],
            Weapons:
            [
                new("Bolt rifle", "Ranged", [new("A", "2"), new("S", "")], ["Assault", "assault", " "]),
                new(" ", "Melee", [new("A", "3")]),
            ],
            Abilities: [new("Oath", "Re-roll"), new("", "Text only"), new(" ", " ")],
            Keywords: ["Infantry", "INFANTRY", "Battleline"],
            FactionKeywords: ["Faction"]);

        var stored = Assert.Single((await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Datasheet: sheet))).Entries).Datasheet!;

        Assert.Equal([("M", "6\""), ("A very long ", "4"), ("", "3+")], stored.Stats!.Select(s => (s.Label, s.Value)));
        var weapon = Assert.Single(stored.Weapons!);
        Assert.Equal("Bolt rifle", weapon.Name);
        Assert.Equal("Ranged", weapon.Type);
        Assert.Equal("A", Assert.Single(weapon.Stats!).Label);
        Assert.Equal(["Assault"], weapon.Keywords);
        Assert.Equal(["Oath", ""], stored.Abilities!.Select(a => a.Name));
        Assert.Equal(["Infantry", "Battleline"], stored.Keywords);
        Assert.Equal(["Faction"], stored.FactionKeywords);
    }

    [Fact]
    public async Task A_sheet_with_nothing_left_is_stored_as_none()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var blank = new DatasheetDto(Stats: [new("M", " ")], Weapons: [new(" ")], Keywords: [" "]);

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

    private static Task<ArmyListDto> SetWarlord(HttpClient client, Guid listId, Guid entryId, bool isWarlord) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries/{entryId}/warlord", new SetWarlordRequest(isWarlord))
            .ReadAsync<ArmyListDto>();

    private static Task<HttpResponseMessage> Attach(HttpClient client, Guid listId, Guid entryId, Guid? targetId) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries/{entryId}/attach", new AttachEntryRequest(targetId));
}
