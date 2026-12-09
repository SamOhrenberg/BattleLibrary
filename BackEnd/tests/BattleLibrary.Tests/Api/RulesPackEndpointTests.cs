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

        var deleted = await client.DeleteAsync($"/api/rules-packs/{pack.Id}").ReadAsync<DeletedPackDto>();

        Assert.Equal(list.Id, Assert.Single(deleted.ClearedLists).Id);
        Assert.Null((await client.GetListAsync(list.Id)).RulesPackId);
        await client.GetAsync($"/api/rules-packs/{pack.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_a_pack_in_use_can_be_refused_instead()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack"));
        var list = await client.CreateListAsync("Coven list", system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).AssertStatusAsync(HttpStatusCode.OK);

        var refused = await client.DeleteAsync($"/api/rules-packs/{pack.Id}?clearLists=false");

        await refused.AssertStatusAsync(HttpStatusCode.Conflict);
        Assert.Contains("Coven list", await refused.Content.ReadAsStringAsync());
        Assert.Equal(pack.Id, (await client.GetListAsync(list.Id)).RulesPackId);
        await client.GetAsync($"/api/rules-packs/{pack.Id}").AssertStatusAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_pack_holds_far_more_than_the_old_limits()
    {
        var client = await api.NewUserAsync();

        var pack = await Create(client, new RulesPackRequest("wh40k", "Thousand Sons",
            Rules: [.. Enumerable.Range(1, ListEndpoints.MaxPackRules).Select(i => new PackRuleDto($"Rule {i}", Text: new string('r', 6000)))],
            Stratagems: [.. Enumerable.Range(1, ListEndpoints.MaxStratagems).Select(i => new StratagemDto($"Stratagem {i}", Effect: new string('e', 3000)))]));

        Assert.Equal(ListEndpoints.MaxPackRules, pack.Rules.Count);
        Assert.Equal(ListEndpoints.MaxStratagems, pack.Stratagems.Count);
        Assert.True(ListEndpoints.MaxStratagems > 40);
    }

    [Fact]
    public async Task Going_over_a_limit_is_an_error_that_names_it_and_saves_nothing()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack", Stratagems: [new("Kept")]));
        var tooMany = Enumerable.Range(0, ListEndpoints.MaxStratagems + 1).Select(i => new StratagemDto($"S{i}")).ToList();

        var full = await client.PutAsJsonAsync($"/api/rules-packs/{pack.Id}", new RulesPackRequest("wh40k", "Pack", Stratagems: tooMany));
        await full.AssertStatusAsync(HttpStatusCode.BadRequest);
        Assert.Contains($"A rules pack holds at most {ListEndpoints.MaxStratagems} stratagems; this one would have {ListEndpoints.MaxStratagems + 1}.",
            await Messages(full));

        var longText = await client.PutAsJsonAsync($"/api/rules-packs/{pack.Id}", new RulesPackRequest("wh40k", "Pack",
            Rules: [new("Kindred Sorcery", Steps: [.. Enumerable.Repeat("step", ListEndpoints.MaxSteps + 1)])],
            Stratagems: [new("Long", Effect: new string('x', 3001))]));
        await longText.AssertStatusAsync(HttpStatusCode.BadRequest);
        var body = await Messages(longText);
        Assert.Contains("Stratagem \"Long\": effect is 3,001 characters; the limit is 3,000.", body);
        Assert.Contains($"has {ListEndpoints.MaxSteps + 1} steps; the limit is {ListEndpoints.MaxSteps}", body);

        var keywords = await client.PutAsJsonAsync($"/api/rules-packs/{pack.Id}", new RulesPackRequest("wh40k", "Pack",
            LookupKeywords: ["A", "B", "C", "D", "E", "F", "G", "H", "I"]));
        await keywords.AssertStatusAsync(HttpStatusCode.BadRequest);

        var stored = await client.GetAsync($"/api/rules-packs/{pack.Id}").ReadAsync<RulesPackDto>();
        Assert.Equal("Kept", Assert.Single(stored.Stratagems).Name);
    }

    [Fact]
    public async Task Detachments_match_ignoring_case_spacing_and_curly_quotes()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack",
            Rules: [new("Kindred Sorcery", Detachment: "Grand Coven"), new("Sorcerer\u2019s Gift", Detachment: "  grand   COVEN ")],
            Stratagems: [new("Arcane Focus", Detachment: "Grand Coven"), new("Ensorcelled Infusion", Detachment: "Rubricae Phalanx")]));

        Assert.Equal([new DetachmentUseDto("Grand Coven", 2, 1, 0, false), new DetachmentUseDto("Rubricae Phalanx", 0, 1, 0, false)], pack.DetachmentsUsed);
        Assert.True(PackNames.Same("Sorcerer\u2019s Gift", "sorcerer's  gift"));
        Assert.True(PackNames.Same("Warp\u2013Forged", "warp-forged"));
        Assert.False(PackNames.Same("Grand Coven", "Grand Covens"));
    }

    [Fact]
    public async Task The_check_warns_when_list_and_pack_detachments_dont_line_up()
    {
        var client = await api.NewUserAsync();
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack",
            Rules: [new("Kindred Sorcery", Detachment: "Grand Coven"), new("Phalanx rule", Detachment: "Rubricae Phalanx"), new("Typo rule", Detachment: "Grand Covin")]));
        var list = await client.CreateListAsync(system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(list.Name, "wh40k",
            Detachments: [new(" GRAND COVEN"), new("Rubricae Phalax"), new("Hexwarp Thrallband")])).AssertStatusAsync(HttpStatusCode.OK);

        var none = await client.GetAsync($"/api/lists/{list.Id}/rules-pack/check").ReadAsync<RulesPackCheckDto>();
        Assert.Empty(none.Packs);
        Assert.Empty(none.Warnings);

        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(pack.Id)).AssertStatusAsync(HttpStatusCode.OK);
        var check = await client.GetAsync($"/api/lists/{list.Id}/rules-pack/check").ReadAsync<RulesPackCheckDto>();

        Assert.Equal(pack.Id, Assert.Single(check.Packs).Id);
        Assert.Equal(["GRAND COVEN", "Rubricae Phalax", "Hexwarp Thrallband"], check.ListDetachments);
        var warnings = check.Warnings.Select(w => (w.Kind, w.Subject, w.Suggestion)).ToList();
        Assert.Equal(
            [
                ("list-only", "Rubricae Phalax", "Rubricae Phalanx"),
                ("list-only", "Hexwarp Thrallband", null),
                ("pack-only", "Rubricae Phalanx", "Rubricae Phalax"),
                ("pack-only", "Grand Covin", "GRAND COVEN"),
                ("spelling", "Grand Covin", "Grand Coven"),
            ],
            warnings);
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

    [Fact]
    public async Task A_list_uses_several_packs_in_order_and_rulesPackId_is_the_first()
    {
        var client = await api.NewUserAsync();
        var faction = await Create(client, new RulesPackRequest("wh40k", "Faction", Rules: [new("Cabal of Sorcerers")]));
        var coven = await Create(client, new RulesPackRequest("wh40k", "Coven", Rules: [new("Kindred Sorcery", Detachment: "Grand Coven")]));
        var other = await Create(client, new RulesPackRequest("kill-team", "Kill team"));
        var list = await client.CreateListAsync(system: "wh40k");
        string Url() => $"/api/lists/{list.Id}/rules-packs";

        var set = await client.PutAsJsonAsync(Url(), new SetRulesPacksRequest([coven.Id, faction.Id])).ReadAsync<ArmyListDto>();
        Assert.Equal([coven.Id, faction.Id], set.RulesPackIds);
        Assert.Equal(coven.Id, set.RulesPackId);

        var twice = await client.PutAsJsonAsync(Url(), new SetRulesPacksRequest([coven.Id, coven.Id]));
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        Assert.Contains("twice", await Messages(twice));
        var wrong = await client.PutAsJsonAsync(Url(), new SetRulesPacksRequest([faction.Id, other.Id]));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("another game system", await Messages(wrong));
        var extra = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => Create(client, new RulesPackRequest("wh40k", $"Extra {i}"))));
        var tooMany = await client.PutAsJsonAsync(Url(), new SetRulesPacksRequest([faction.Id, .. extra.Select(p => p.Id)]));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("at most 5", await Messages(tooMany));
        Assert.Equal([coven.Id, faction.Id], (await client.GetListAsync(list.Id)).RulesPackIds);

        // The single-pack call still works and replaces the set.
        var one = await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-pack", new SetRulesPackRequest(faction.Id)).ReadAsync<ArmyListDto>();
        Assert.Equal([faction.Id], one.RulesPackIds);

        await client.PutAsJsonAsync(Url(), new SetRulesPacksRequest([coven.Id, faction.Id])).AssertStatusAsync(HttpStatusCode.OK);
        await client.DeleteAsync($"/api/rules-packs/{coven.Id}?clearLists=true").AssertStatusAsync(HttpStatusCode.OK);
        Assert.Equal([faction.Id], (await client.GetListAsync(list.Id)).RulesPackIds);
    }

    [Fact]
    public async Task The_check_merges_packs_and_warns_about_items_in_both()
    {
        var client = await api.NewUserAsync();
        var faction = await Create(client, new RulesPackRequest("wh40k", "Faction",
            Rules: [new("Cabal of Sorcerers"), new("Kindred Sorcery", Detachment: "Grand Coven")]));
        var coven = await Create(client, new RulesPackRequest("wh40k", "Coven",
            Rules: [new("kindred sorcery", Detachment: "GRAND COVEN")],
            Stratagems: [new("Arcane Focus", Detachment: "Grand Coven")]));
        var list = await client.CreateListAsync(system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(list.Name, "wh40k", Detachments: [new("Grand Coven")])).AssertStatusAsync(HttpStatusCode.OK);
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-packs", new SetRulesPacksRequest([faction.Id, coven.Id])).AssertStatusAsync(HttpStatusCode.OK);

        var check = await client.GetAsync($"/api/lists/{list.Id}/rules-pack/check").ReadAsync<RulesPackCheckDto>();

        Assert.Equal([faction.Id, coven.Id], check.Packs.Select(p => p.Id));
        Assert.Equal(new DetachmentUseDto("Grand Coven", 2, 1, 0, false), Assert.Single(check.PackDetachments));
        var duplicate = Assert.Single(check.Warnings);
        Assert.Equal(("duplicate", "kindred sorcery"), (duplicate.Kind, duplicate.Subject));
        Assert.Contains("the copy in \"Faction\" prints", duplicate.Message);
    }

    [Fact]
    public async Task New_fields_are_stored_and_spellings_are_normalized()
    {
        var client = await api.NewUserAsync();
        var source = new SourceDto("Codex", "https://example.com/codex", new DateOnly(2026, 12, 1), "Dataslate 1.2");

        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack",
            Rules: [new("Points cap", Use: "Army building", Usage: "Each battle", GameModes: ["Boarding Actions"])],
            Stratagems: [new("Arcane Focus", Phases: ["Shooting", "Fight"], Turn: "Your turn", Limit: "Once per battle", Restrictions: "Not on Titanic units")],
            Checklist: [new("Command", "Pick a ritual", Detachment: "Grand Coven")],
            Source: source,
            Detachments: [new("Grand Coven", 30, Tags: ["Sorcerous"], CantCombineWith: ["Rubricae Phalanx"])],
            Enhancements: [new("Lord of Forbidden Lore", 20, "Grand Coven", "Psyker model only", ["Psyker"], "Knows two rituals.")]));

        var rule = Assert.Single(pack.Rules);
        Assert.Equal(("building", "Each battle"), (rule.Use, rule.Usage));
        Assert.Equal(["Boarding Actions"], rule.GameModes);
        var stratagem = Assert.Single(pack.Stratagems);
        Assert.Equal(["Shooting", "Fight"], stratagem.Phases);
        Assert.Equal("Shooting", stratagem.Phase);
        Assert.Equal(("yours", "battle", "Not on Titanic units"), (stratagem.Turn, stratagem.Limit, stratagem.Restrictions));
        Assert.Equal("Grand Coven", Assert.Single(pack.Checklist).Detachment);
        Assert.Equal(source, pack.Source);
        Assert.Equal(30, Assert.Single(pack.Detachments!).Points);
        Assert.Equal("Psyker model only", Assert.Single(pack.Enhancements!).Bearer);
        Assert.Equal(new DetachmentUseDto("Grand Coven", 0, 0, 1, true), Assert.Single(pack.DetachmentsUsed!));

        // Null source, detachments and enhancements keep the current ones.
        var renamed = await client.PutAsJsonAsync($"/api/rules-packs/{pack.Id}", new RulesPackRequest(null, "Renamed")).ReadAsync<RulesPackDto>();
        Assert.Equal(source, renamed.Source);
        Assert.Single(renamed.Detachments!);
        Assert.Single(renamed.Enhancements!);

        var bad = await client.PostAsJsonAsync("/api/rules-packs", new RulesPackRequest("wh40k", "Bad",
            Stratagems: [new("Odd", Turn: "sometimes", Limit: "twice")],
            Source: new SourceDto(Url: "ftp://example.com")));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var messages = await Messages(bad);
        Assert.Contains("\"sometimes\" isn't one of yours, opponents or either", messages);
        Assert.Contains("\"twice\" isn't one of phase, turn, round or battle", messages);
        Assert.Contains("http", messages);
    }

    [Fact]
    public async Task The_check_warns_about_enhancements_detachment_combinations_and_abilities()
    {
        var client = await api.NewUserAsync();
        const string sorcery = "Once per turn, a Psyker unit can re-roll a Psychic test.";
        var pack = await Create(client, new RulesPackRequest("wh40k", "Pack",
            Rules: [new("Cabal of Sorcerers", Text: sorcery)],
            Detachments:
            [
                new("Grand Coven", 30, CantCombineWith: ["Mutant"]),
                new("Warpforged Host", Tags: ["Mutant"]),
            ],
            Enhancements:
            [
                new("Lord of Forbidden Lore", 20, "Grand Coven", "Psyker model only", ["Psyker"]),
                new("Arcane Vortex", 15, "Rubricae Phalanx"),
            ]));
        var list = await client.CreateListAsync(system: "wh40k");
        await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(list.Name, "wh40k",
            Detachments: [new("Grand Coven", 25), new("Warpforged Host")])).AssertStatusAsync(HttpStatusCode.OK);
        await client.AddEntryAsync(list.Id, new EntryFieldsRequest("Exalted Sorcerer",
            Enhancements: [new("Lord of Forbidden Lore", 15), new("Arcane Vortex", 15)],
            Datasheet: new DatasheetDto(
                Abilities: [new("Cabal of Sorcerers", sorcery), new("Daemonic Pact", FromPack: true)],
                Keywords: ["Infantry", "Character"])));
        await client.PutAsJsonAsync($"/api/lists/{list.Id}/rules-packs", new SetRulesPacksRequest([pack.Id])).AssertStatusAsync(HttpStatusCode.OK);

        var check = await client.GetAsync($"/api/lists/{list.Id}/rules-pack/check").ReadAsync<RulesPackCheckDto>();

        var kinds = check.Warnings.Select(w => (w.Kind, w.Subject)).ToList();
        Assert.Contains(("cant-combine", "Grand Coven"), kinds);
        Assert.Contains(("detachment-points", "Grand Coven"), kinds);
        Assert.Contains(("enhancement-points", "Lord of Forbidden Lore"), kinds);
        Assert.Contains(("enhancement-bearer", "Lord of Forbidden Lore"), kinds);
        Assert.Contains(("enhancement-detachment", "Arcane Vortex"), kinds);
        Assert.Contains(("ability-missing", "Daemonic Pact"), kinds);
        Assert.Contains(("could-reference", "Cabal of Sorcerers"), kinds);
        Assert.Contains("lacks Psyker", check.Warnings.Single(w => w.Kind == "enhancement-bearer").Message);
    }

    [Fact]
    public async Task Pack_linked_abilities_keep_no_text_and_a_list_keeps_its_game_mode()
    {
        var client = await api.NewUserAsync();
        var list = await client.CreateListAsync(system: "wh40k");

        var saved = await client.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Exalted Sorcerer", Datasheet: new DatasheetDto(Abilities: [new("Cabal of Sorcerers", "Copied text", FromPack: true)])));
        var ability = Assert.Single(Assert.Single(saved.Entries).Datasheet!.Abilities!);
        Assert.True(ability.FromPack);
        Assert.Null(ability.Text);

        var moded = await client.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest(list.Name, "wh40k", GameMode: " Boarding Actions "))
            .ReadAsync<ArmyListDto>();
        Assert.Equal("Boarding Actions", moded.GameMode);
        var copy = await client.PostAsync($"/api/lists/{list.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.Equal("Boarding Actions", copy.GameMode);
    }

    // A validation problem's messages, joined.
    private static async Task<string> Messages(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Http.HttpValidationProblemDetails>();
        return string.Join(" ", problem!.Errors.SelectMany(e => e.Value));
    }

    private static Task<RulesPackDto> Create(HttpClient client, RulesPackRequest request) =>
        client.PostAsJsonAsync("/api/rules-packs", request).ReadAsync<RulesPackDto>(HttpStatusCode.Created);
}
