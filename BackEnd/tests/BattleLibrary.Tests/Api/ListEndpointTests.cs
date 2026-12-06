using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Lists;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class ListEndpointTests(ApiFactory api)
{
    [Fact]
    public async Task Lists_need_a_signed_in_user()
    {
        using var anonymous = api.CreateClient();
        await anonymous.GetAsync("/api/lists").AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_fills_defaults_and_falls_back_to_other()
    {
        var client = await api.NewUserAsync();

        var list = await client.CreateListAsync(name: "  ", system: "no-such-system");

        Assert.Equal("Untitled list", list.Name);
        Assert.Equal("other", list.GameSystemKey);
        Assert.Equal(0, list.Total);
        Assert.Empty(list.Entries);
        var force = Assert.Single(list.Forces);
        Assert.Equal("Main", force.Name);
    }

    [Fact]
    public async Task Create_keeps_the_system_and_clips_text()
    {
        var client = await api.NewUserAsync();

        var list = await client.PostAsJsonAsync("/api/lists", new ListFieldsRequest(
                new string('x', 300), "kill-team", "  Faction  ", [new("Detachment")], 500, "Notes"))
            .ReadAsync<ArmyListDto>(HttpStatusCode.Created);

        Assert.Equal(120, list.Name.Length);
        Assert.Equal("kill-team", list.GameSystemKey);
        Assert.Equal("Faction", list.FactionName);
        Assert.Equal("Detachment", Assert.Single(list.Detachments).Name);
        Assert.Equal(500, list.PointsLimit);
        Assert.Equal("Notes", list.Notes);
    }

    [Fact]
    public async Task Update_replaces_the_list_fields()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var updated = await client.PutAsJsonAsync($"/api/lists/{list.Id}",
                new ListFieldsRequest("Renamed", "kill-team", "Faction", null, null, null))
            .ReadAsync<ArmyListDto>();

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal("kill-team", updated.GameSystemKey);
        Assert.Empty(updated.Detachments);
        Assert.Null(updated.PointsLimit);
        Assert.Equal("Renamed", (await client.GetListAsync(list.Id)).Name);
    }

    [Fact]
    public async Task Detachments_are_trimmed_clipped_and_add_to_the_total()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Points: 100));

        var updated = await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(
                "List", "wh40k", null,
                [new("  Grand Coven  ", 15, "  Rules text  "), new(" ", null, " "), new(new string('d', 300), Rules: new string('r', 5000)), new("Free")],
                null, null))
            .ReadAsync<ArmyListDto>();

        Assert.Equal(["Grand Coven", new string('d', 200), "Free"], updated.Detachments.Select(d => d.Name));
        Assert.Equal((15, "Rules text"), (updated.Detachments[0].Points, updated.Detachments[0].Rules));
        Assert.Equal(4000, updated.Detachments[1].Rules!.Length);
        Assert.Null(updated.Detachments[2].Points);
        Assert.Equal(115, updated.Total);
        var summary = Assert.Single(await client.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>());
        Assert.Equal(115, summary.Total);
    }

    [Fact]
    public async Task Summaries_carry_the_total_and_entry_count()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("A", Points: 100));
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("B", Points: 50, Enhancements: [new("Relic", 15)]));

        var summaries = await client.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>();

        var summary = Assert.Single(summaries);
        Assert.Equal(list.Id, summary.Id);
        Assert.Equal(165, summary.Total);
        Assert.Equal(2, summary.EntryCount);
    }

    [Fact]
    public async Task Another_user_cannot_see_or_change_a_list()
    {
        var owner = await api.NewUserAsync();
        var other = await api.NewUserAsync();
        var list = await owner.CreateListAsync();
        var entryId = (await owner.AddEntryAsync(list.Id, new EntryFieldsRequest("Unit"))).Entries[0].Id;
        var forceId = list.Forces[0].Id;

        Assert.Empty(await other.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>());
        await other.GetAsync($"/api/lists/{list.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest("Mine now", null))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PostAsync($"/api/lists/{list.Id}/duplicate", null).AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PostAsJsonAsync($"/api/lists/{list.Id}/featured", new SetFeaturedRequest(true))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("X"))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PutAsJsonAsync($"/api/lists/{list.Id}/forces/{forceId}", new ForceFieldsRequest("X"))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PostAsJsonAsync($"/api/lists/{list.Id}/entries", new EntryFieldsRequest("X"))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PutAsJsonAsync($"/api/lists/{list.Id}/entries/{entryId}", new EntryFieldsRequest("X"))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PostAsJsonAsync($"/api/lists/{list.Id}/entries/{entryId}/warlord", new SetWarlordRequest(true))
            .AssertStatusAsync(HttpStatusCode.NotFound);
        await other.DeleteAsync($"/api/lists/{list.Id}/entries/{entryId}").AssertStatusAsync(HttpStatusCode.NotFound);
        await other.DeleteAsync($"/api/lists/{list.Id}").AssertStatusAsync(HttpStatusCode.NotFound);

        var unchanged = await owner.GetListAsync(list.Id);
        Assert.Equal("Test list", unchanged.Name);
        Assert.Equal("Unit", Assert.Single(unchanged.Entries).Name);
        Assert.False(unchanged.Featured);
    }

    [Fact]
    public async Task Delete_removes_the_list()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Unit"));

        await client.DeleteAsync($"/api/lists/{list.Id}").AssertStatusAsync(HttpStatusCode.NoContent);

        await client.GetAsync($"/api/lists/{list.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Featured_can_be_set_and_cleared()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var on = await client.PostAsJsonAsync($"/api/lists/{list.Id}/featured", new SetFeaturedRequest(true))
            .ReadAsync<ArmyListDto>();
        var off = await client.PostAsJsonAsync($"/api/lists/{list.Id}/featured", new SetFeaturedRequest(false))
            .ReadAsync<ArmyListDto>();

        Assert.True(on.Featured);
        Assert.False(off.Featured);
    }

    [Fact]
    public async Task Duplicate_copies_entries_and_points_attachments_at_the_copies()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync("Original");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}",
                new ListFieldsRequest("Original", "wh40k", null, [new("Coven", 10, "Rules")], null, null))
            .AssertStatusAsync(HttpStatusCode.OK);
        var second = await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>();
        var alliesId = second.Forces[1].Id;
        var sheet = new DatasheetDto(StatLines: [new("", [new("M", "6\"")])], Keywords: ["Infantry"]);
        var leaderId = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Leader", Points: 80, Enhancements: [new("Relic", 20)], ForceId: alliesId, Datasheet: sheet))).Entries[0].Id;
        var squadId = (await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Points: 100)))
            .Entries.Single(e => e.Name == "Squad").Id;
        await client.PostAsJsonAsync($"/api/lists/{list.Id}/entries/{leaderId}/warlord", new SetWarlordRequest(true))
            .AssertStatusAsync(HttpStatusCode.OK);
        await client.PostAsJsonAsync($"/api/lists/{list.Id}/entries/{squadId}/attach", new AttachEntryRequest(leaderId))
            .AssertStatusAsync(HttpStatusCode.OK);

        var copy = await client.PostAsync($"/api/lists/{list.Id}/duplicate", null)
            .ReadAsync<ArmyListDto>(HttpStatusCode.Created);

        Assert.NotEqual(list.Id, copy.Id);
        Assert.Equal("Original (copy)", copy.Name);
        Assert.Equal(210, copy.Total);
        Assert.Equal(new DetachmentDto("Coven", 10, "Rules"), Assert.Single(copy.Detachments));
        Assert.Equal(["Main", "Allies"], copy.Forces.Select(f => f.Name));
        Assert.DoesNotContain(copy.Forces, f => second.Forces.Any(o => o.Id == f.Id));

        var leader = copy.Entries.Single(e => e.Name == "Leader");
        var squad = copy.Entries.Single(e => e.Name == "Squad");
        Assert.NotEqual(leaderId, leader.Id);
        Assert.True(leader.IsWarlord);
        Assert.Equal(copy.Forces[1].Id, leader.ForceId);
        Assert.Equal("Relic", Assert.Single(leader.Enhancements).Name);
        Assert.Equal("6\"", Assert.Single(Assert.Single(leader.Datasheet!.StatLines!).Stats!).Value);
        Assert.Equal(leader.Id, squad.AttachedToEntryId);
        Assert.Equal(leader.ForceId, squad.ForceId);

        // The source list is untouched.
        Assert.Equal(2, (await client.GetListAsync(list.Id)).Entries.Count);
        Assert.Equal(2, (await client.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>()).Count);
    }

    [Fact]
    public async Task Sections_can_be_added_renamed_and_removed()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var added = await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest(" "))
            .ReadAsync<ArmyListDto>();
        Assert.Equal(["Main", "Section 2"], added.Forces.Select(f => f.Name));
        var sectionId = added.Forces[1].Id;

        var renamed = await client.PutAsJsonAsync($"/api/lists/{list.Id}/forces/{sectionId}", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>();
        Assert.Equal("Allies", renamed.Forces[1].Name);

        var removed = await client.DeleteAsync($"/api/lists/{list.Id}/forces/{sectionId}").ReadAsync<ArmyListDto>();
        Assert.Equal("Main", Assert.Single(removed.Forces).Name);
    }

    [Fact]
    public async Task The_last_section_cannot_be_removed()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        await client.DeleteAsync($"/api/lists/{list.Id}/forces/{list.Forces[0].Id}")
            .AssertStatusAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_list_holds_at_most_twenty_sections()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        for (var i = 1; i < 20; i++)
        {
            await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest($"S{i}"))
                .AssertStatusAsync(HttpStatusCode.OK);
        }

        await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("One too many"))
            .AssertStatusAsync(HttpStatusCode.BadRequest);
        Assert.Equal(20, (await client.GetListAsync(list.Id)).Forces.Count);
    }

    [Fact]
    public async Task Removing_a_section_removes_its_units()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();
        var allies = (await client.PostAsJsonAsync($"/api/lists/{list.Id}/forces", new ForceFieldsRequest("Allies"))
            .ReadAsync<ArmyListDto>()).Forces[1].Id;
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Kept", Points: 10));
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Gone", Points: 20, ForceId: allies));

        var after = await client.DeleteAsync($"/api/lists/{list.Id}/forces/{allies}").ReadAsync<ArmyListDto>();

        Assert.Equal("Kept", Assert.Single(after.Entries).Name);
        Assert.Equal(10, after.Total);
        Assert.Single(after.Forces);
    }
}
