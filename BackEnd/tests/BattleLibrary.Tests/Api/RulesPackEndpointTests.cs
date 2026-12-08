using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Lists;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class RulesPackEndpointTests(ApiFactory api)
{
    [Fact]
    public async Task Create_stores_the_pack_and_drops_blanks()
    {
        var client = await api.NewUserAsync();

        var pack = await Create(client, new RulesPackRequest(
            "wh40k", "  Thousand Sons ", "MW = mortal wounds",
            Rules:
            [
                new("Cabal of Sorcerers", "Army rule", Phase: "Shooting",
                    Steps: ["Pick a model", " ", "Roll 2D6"],
                    Columns: ["Ritual", "WC", ""],
                    Rows: [["Doombolt", "7", ""], [" ", ""]],
                    Note: "FAQ: only when Channelled."),
                new(" "),
            ],
            Stratagems: [new("Arcane Focus", "Epic Deed", "1", "Grand Coven", "Shooting", Effect: "Re-roll the test."), new("")],
            Checklist: [new("Command", "Pick a Kindred Sorcery option"), new("", "Anywhere"), new("Fight", " ")],
            LookupKeywords: ["Psyker", "psyker", " ", "Psychic"]));

        Assert.Equal("wh40k", pack.GameSystemKey);
        Assert.Equal("Thousand Sons", pack.Name);
        Assert.Equal("MW = mortal wounds", pack.Legend);
        var rule = Assert.Single(pack.Rules);
        Assert.Equal(["Pick a model", "Roll 2D6"], rule.Steps);
        Assert.Equal(["Ritual", "WC"], rule.Columns);
        Assert.Equal(["Doombolt", "7"], Assert.Single(rule.Rows!));
        Assert.Equal("Shooting", rule.Phase);
        var stratagem = Assert.Single(pack.Stratagems);
        Assert.Equal("Grand Coven", stratagem.Detachment);
        Assert.Equal(["Command", "Any"], pack.Checklist.Select(c => c.Phase));
        Assert.Equal(["Psyker", "Psychic"], pack.LookupKeywords);
        Assert.Equal(0, pack.ListCount);
    }

    [Fact]
    public async Task Update_replaces_the_fields_but_keeps_the_game_system()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack", Rules: [new("Old rule")]));

        var updated = await client.PutAsJsonAsync($"/api/rules-packs/{pack.Id}",
            new RulesPackRequest("kill-team", "Renamed", Stratagems: [new("New stratagem")])).ReadAsync<RulesPackDto>();

        Assert.Equal("wh40k", updated.GameSystemKey);
        Assert.Equal("Renamed", updated.Name);
        Assert.Empty(updated.Rules);
        Assert.Equal("New stratagem", Assert.Single(updated.Stratagems).Name);
    }

    [Fact]
    public async Task Packs_are_private_to_their_owner()
    {
        var owner = await api.NewUserAsync();
        var other = await api.NewUserAsync();
        var pack = await Create(owner, new RulesPackRequest("wh40k", "Mine"));
        var list = await other.CreateListAsync();

        await other.GetAsync($"/api/rules-packs/{pack.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PutAsJsonAsync($"/api/rules-packs/{pack.Id}", new RulesPackRequest("wh40k", "Theirs")).AssertStatusAsync(HttpStatusCode.NotFound);
        await other.DeleteAsync($"/api/rules-packs/{pack.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
        await other.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).AssertStatusAsync(HttpStatusCode.BadRequest);
        Assert.Empty(await other.GetAsync("/api/rules-packs").ReadAsync<List<RulesPackDto>>());
    }

    [Fact]
    public async Task A_list_picks_a_pack_for_its_own_game_system()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "40k pack"));
        var killTeam = await Create(client, new RulesPackRequest("kill-team", "KT pack"));
        var list = await client.CreateListAsync(system: "wh40k");

        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(killTeam.Id)).AssertStatusAsync(HttpStatusCode.BadRequest);
        var picked = await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).ReadAsync<ArmyListDto>();

        Assert.Equal(pack.Id, picked.RulesPackId);
        Assert.Equal(pack.Id, (await client.GetListAsync(list.Id)).RulesPackId);
        var packs = await client.GetAsync("/api/rules-packs?system=wh40k").ReadAsync<List<RulesPackDto>>();
        Assert.Equal(1, Assert.Single(packs).ListCount);

        var cleared = await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(null)).ReadAsync<ArmyListDto>();
        Assert.Null(cleared.RulesPackId);
    }

    [Fact]
    public async Task Duplicates_keep_the_pack_and_a_new_game_system_clears_it()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack"));
        var list = await client.CreateListAsync(system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).AssertStatusAsync(HttpStatusCode.OK);

        var copy = await client.PostAsync($"/api/lists/{list.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.Equal(pack.Id, copy.RulesPackId);

        var moved = await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(list.Name, "kill-team")).ReadAsync<ArmyListDto>();
        Assert.Null(moved.RulesPackId);
    }

    [Fact]
    public async Task Deleting_a_pack_leaves_its_lists_without_one()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack"));
        var list = await client.CreateListAsync(system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).AssertStatusAsync(HttpStatusCode.OK);

        await client.DeleteAsync($"/api/rules-packs/{pack.Id}").AssertStatusAsync(HttpStatusCode.NoContent);

        Assert.Null((await client.GetListAsync(list.Id)).RulesPackId);
    }

    [Fact]
    public async Task Ability_phases_are_kept_on_the_datasheet()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync();

        var saved = await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Exalted Sorcerer", Datasheet: new DatasheetDto(Abilities: [new("Rebind Rubricae", "Heal a model.", " Command ")])));

        Assert.Equal("Command", Assert.Single(Assert.Single(saved.Entries).Datasheet!.Abilities!).Phase);
    }

    private static Task<RulesPackDto> Create(HttpClient client, RulesPackRequest request) =>
        client.PostAsJsonAsync("/api/rules-packs", request).ReadAsync<RulesPackDto>(HttpStatusCode.Created);
}
