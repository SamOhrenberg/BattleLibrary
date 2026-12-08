using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BattleLibrary.Api.Lists;
using BattleLibrary.Api.Auth;
using BattleLibrary.Api.Games;
using BattleLibrary.Api.OAuth;
using BattleLibrary.Api.Social;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class McpEditToolTests(ApiFactory api)
{
    private static readonly string[] EditTools = ["create_army_list", "update_army_list", "set_detachment", "add_unit", "update_unit", "set_stat_line", "set_warlord", "attach_unit", "embark_unit", "save_preset", "create_rules_pack", "update_rules_pack", "set_pack_rule", "set_stratagem", "use_rules_pack"];

    [Fact]
    public async Task A_read_only_connection_sees_no_edit_tools_and_cannot_call_them()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: false);

        var tools = await mcp.ToolNamesAsync();
        Assert.Contains("get_army_list", tools);
        Assert.DoesNotContain(tools, EditTools.Contains);

        var call = await mcp.CallAsync("create_army_list", new { name = "Sneaky", gameSystemKey = "wh40k" });
        Assert.True(call.IsError);
        Assert.Contains("can only read", call.Text);
        Assert.Empty(await user.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>());
    }

    [Fact]
    public async Task An_edit_connection_adds_tools_but_none_that_delete()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);

        var tools = await mcp.ToolNamesAsync();

        Assert.All(EditTools, t => Assert.Contains(t, tools));
        Assert.Equal(29, tools.Count);
        Assert.DoesNotContain(tools, t => t.Contains("delete") || t.Contains("remove"));
    }

    [Fact]
    public async Task Connected_apps_and_the_token_show_whether_editing_was_allowed()
    {
        var user = await api.NewUserAsync();
        await ConnectAsync(user, allowWrite: false, clientName: "Reader");
        var editor = await ConnectAsync(user, allowWrite: true, clientName: "Editor");

        var apps = await user.GetAsync("/api/oauth/apps").ReadAsync<List<ConnectedAppDto>>();

        Assert.False(apps.Single(a => a.ClientName == "Reader").CanEdit);
        Assert.True(apps.Single(a => a.ClientName == "Editor").CanEdit);
        Assert.Equal("mcp:read mcp:write", editor.Scope);
    }

    [Fact]
    public async Task Units_added_through_mcp_match_units_added_in_the_app()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);

        var created = await mcp.CallOkAsync("create_army_list", new { name = "From photos", gameSystemKey = "wh40k", pointsLimit = 2000 });
        var listId = created.GetProperty("id").GetGuid();
        var added = await mcp.CallOkAsync("add_unit", new
        {
            listId,
            name = "  Captain  ",
            points = 80,
            enhancements = new[] { new { name = "Relic", points = 20 } },
            datasheet = new
            {
                statLines = new[] { new { name = "", stats = new[] { new { label = "M", value = "6\"" }, new { label = "T", value = " " }, new { label = "A very long label", value = "4" } } } },
                weapons = new[] { new { name = "Master-crafted bolter", type = "Ranged", stats = new[] { new { label = "A", value = "2" } }, keywords = new[] { "Rapid Fire 1" } } },
                abilities = new[] { new { name = "Rites of Battle", text = "Once per battle round." } },
                keywords = new[] { "Infantry", "INFANTRY", "Character" },
            },
        });

        Assert.Equal(100, added.GetProperty("list").GetProperty("total").GetInt32());
        var unitId = added.GetProperty("unit").GetProperty("id").GetGuid();

        var stored = Assert.Single((await user.GetListAsync(listId)).Entries);
        Assert.Equal(unitId, stored.Id);
        Assert.Equal("Captain", stored.Name);
        Assert.Equal(100, stored.Cost);
        var sheet = stored.Datasheet!;
        Assert.Equal([("M", "6\""), ("A very long ", "4")], Assert.Single(sheet.StatLines!).Stats!.Select(s => (s.Label, s.Value)));
        Assert.Equal("Ranged", Assert.Single(sheet.Weapons!).Type);
        Assert.Equal("Once per battle round.", Assert.Single(sheet.Abilities!).Text);
        Assert.Equal(["Infantry", "Character"], sheet.Keywords);
    }

    [Fact]
    public async Task Update_unit_changes_only_the_fields_given()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        var unitId = (await user.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Squad", Points: 100, ModelCount: 5, Wargear: "Rifles", Notes: "Hold the line",
            Datasheet: new DatasheetDto(Keywords: ["Infantry"])))).Entries[0].Id;

        await mcp.CallOkAsync("update_unit", new { listId = list.Id, unitId, points = 180, modelCount = 10, notes = "" });

        var unit = Assert.Single((await user.GetListAsync(list.Id)).Entries);
        Assert.Equal("Squad", unit.Name);
        Assert.Equal(180, unit.Points);
        Assert.Equal(10, unit.ModelCount);
        Assert.Equal("Rifles", unit.Wargear);
        Assert.Null(unit.Notes);
        Assert.Equal(["Infantry"], unit.Datasheet!.Keywords);
    }

    [Fact]
    public async Task Edit_tools_cannot_touch_another_players_list()
    {
        var owner = await api.NewUserAsync();
        var other = await api.NewUserAsync();
        var list = await owner.CreateListAsync();
        var unitId = (await owner.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad", Points: 100))).Entries[0].Id;
        var mcp = await ConnectAsync(other, allowWrite: true);

        var add = await mcp.CallAsync("add_unit", new { listId = list.Id, name = "Intruder" });
        var update = await mcp.CallAsync("update_unit", new { listId = list.Id, unitId, points = 1 });
        var warlord = await mcp.CallAsync("set_warlord", new { listId = list.Id, unitId });

        Assert.True(add.IsError);
        Assert.True(update.IsError);
        Assert.True(warlord.IsError);
        var after = await owner.GetListAsync(list.Id);
        Assert.Equal(100, Assert.Single(after.Entries).Points);
        Assert.False(after.AiEdited);
    }

    [Fact]
    public async Task A_list_changed_through_mcp_stays_marked_as_ai_edited()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Typed by hand"));
        Assert.False((await user.GetListAsync(list.Id)).AiEdited);

        await mcp.CallOkAsync("add_unit", new { listId = list.Id, name = "Typed by AI" });

        // Later edits in the app don't clear it, and a copy keeps it.
        await user.PutAsJsonAsync($"/api/lists/{list.Id}", new ListFieldsRequest("Renamed", "wh40k"))
            .AssertStatusAsync(HttpStatusCode.OK);
        Assert.True((await user.GetListAsync(list.Id)).AiEdited);
        var copy = await user.PostAsync($"/api/lists/{list.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.True(copy.AiEdited);

        Assert.All(await user.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>(), l => Assert.True(l.AiEdited));
        var me = await user.GetAsync("/api/auth/me").ReadAsync<UserDto>();
        var profile = await user.GetAsync($"/api/users/{me.Username}").ReadAsync<PublicProfileDto>();
        Assert.All(profile.Lists, l => Assert.True(l.AiEdited));
    }

    [Fact]
    public async Task Lists_created_or_updated_through_mcp_are_marked()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var handMade = await user.CreateListAsync();
        var unitId = (await user.AddEntryAsync(handMade.Id, new EntryFieldsRequest("Squad"))).Entries[0].Id;

        var created = await mcp.CallOkAsync("create_army_list", new { name = "By AI", gameSystemKey = "wh40k" });
        await mcp.CallOkAsync("update_unit", new { listId = handMade.Id, unitId, points = 90 });

        Assert.True(created.GetProperty("aiEdited").GetBoolean());
        Assert.True(created.GetProperty("aiRead").GetBoolean());
        var createdList = await user.GetListAsync(created.GetProperty("id").GetGuid());
        Assert.True(createdList.AiEdited && createdList.AiRead);
        var updated = await user.GetListAsync(handMade.Id);
        Assert.True(updated.AiEdited && updated.AiRead);
    }

    [Fact]
    public async Task Reading_a_list_through_mcp_marks_it_ai_read_for_good()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: false);
        var shown = await user.CreateListAsync("Shown");
        var other = await user.CreateListAsync("Not shown");
        var before = await user.GetListAsync(shown.Id);
        Assert.False(before.AiRead);

        var read = await mcp.CallOkAsync("get_army_list", new { listId = shown.Id });

        Assert.True(read.GetProperty("aiRead").GetBoolean());
        var after = await user.GetListAsync(shown.Id);
        Assert.True(after.AiRead);
        Assert.False(after.AiEdited);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
        Assert.False((await user.GetListAsync(other.Id)).AiRead);

        // Later edits in the app don't clear it, and a copy keeps it.
        await user.PutAsJsonAsync($"/api/lists/{shown.Id}", new ListFieldsRequest("Renamed", "wh40k"))
            .AssertStatusAsync(HttpStatusCode.OK);
        Assert.True((await user.GetListAsync(shown.Id)).AiRead);
        var copy = await user.PostAsync($"/api/lists/{shown.Id}/duplicate", null).ReadAsync<ArmyListDto>(HttpStatusCode.Created);
        Assert.True(copy.AiRead);
        Assert.False(copy.AiEdited);
    }

    [Fact]
    public async Task Listing_lists_through_mcp_marks_every_list_shown()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: false);
        await user.CreateListAsync("One");
        await user.CreateListAsync("Two");

        var summaries = await mcp.CallOkAsync("list_army_lists", new { });

        Assert.All(summaries.EnumerateArray(), l => Assert.True(l.GetProperty("aiRead").GetBoolean()));
        Assert.All(await user.GetAsync("/api/lists").ReadAsync<List<ArmyListSummaryDto>>(), l => Assert.True(l.AiRead));
    }

    [Fact]
    public async Task Lists_hidden_from_the_assistant_stay_unmarked()
    {
        var owner = await api.NewUserAsync();
        var list = await owner.CreateListAsync();
        var me = await owner.GetAsync("/api/auth/me").ReadAsync<UserDto>();
        var mcp = await ConnectAsync(await api.NewUserAsync(), allowWrite: false);

        var direct = await mcp.CallAsync("get_army_list", new { listId = list.Id });
        var profile = await mcp.CallOkAsync("get_player_profile", new { username = me.Username });

        Assert.True(direct.IsError);
        Assert.Equal(0, profile.GetProperty("lists").GetArrayLength());
        Assert.False((await owner.GetListAsync(list.Id)).AiRead);
    }

    [Fact]
    public async Task A_public_profile_read_through_mcp_marks_the_lists_it_shows()
    {
        var owner = await api.NewUserAsync();
        await owner.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Public", null)).AssertStatusAsync(HttpStatusCode.OK);
        var list = await owner.CreateListAsync();
        var me = await owner.GetAsync("/api/auth/me").ReadAsync<UserDto>();
        var mcp = await ConnectAsync(await api.NewUserAsync(), allowWrite: false);

        var profile = await mcp.CallOkAsync("get_player_profile", new { username = me.Username });

        Assert.True(profile.GetProperty("lists")[0].GetProperty("aiRead").GetBoolean());
        Assert.True((await owner.GetListAsync(list.Id)).AiRead);
        var shown = await owner.GetAsync($"/api/users/{me.Username}").ReadAsync<PublicProfileDto>();
        Assert.True(Assert.Single(shown.Lists).AiRead);
    }

    [Fact]
    public async Task A_live_game_read_through_mcp_marks_the_lists_its_units_came_from()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: false);
        var list = await user.CreateListAsync();
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Squad"));
        var session = await user.PostAsJsonAsync("/api/game-sessions", new CreateSessionRequest(null, "wh40k", null, null, null))
            .ReadAsync<SessionDto>(HttpStatusCode.Created);
        await user.PostAsJsonAsync($"/api/game-sessions/{session.Id}/list", new SetListRequest(list.Id))
            .AssertStatusAsync(HttpStatusCode.OK);
        Assert.False((await user.GetListAsync(list.Id)).AiRead);

        await mcp.CallOkAsync("get_live_game", new { sessionId = session.Id });

        Assert.True((await user.GetListAsync(list.Id)).AiRead);
    }

    [Fact]
    public async Task Set_stat_line_adds_or_replaces_one_named_line_and_keeps_the_rest()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        var unitId = (await user.AddEntryAsync(list.Id, new EntryFieldsRequest(
            "Rubric Marines", Points: 100, Wargear: "Inferno boltguns",
            Datasheet: new DatasheetDto(StatLines: [new("", [new("M", "6\"")])], Keywords: ["Infantry"])))).Entries[0].Id;

        await mcp.CallOkAsync("set_stat_line", new { listId = list.Id, unitId, name = "Aspiring Sorcerer", stats = new[] { new { label = "W", value = "2" } } });
        await mcp.CallOkAsync("set_stat_line", new { listId = list.Id, unitId, name = "Familiar", stats = new[] { new { label = "M", value = "8\"" } } });
        await mcp.CallOkAsync("set_stat_line", new { listId = list.Id, unitId, name = "aspiring sorcerer", stats = new[] { new { label = "W", value = "3" } } });

        var unit = Assert.Single((await user.GetListAsync(list.Id)).Entries);
        var sheet = unit.Datasheet!;
        Assert.Equal(["", "aspiring sorcerer", "Familiar"], sheet.StatLines!.Select(l => l.Name));
        Assert.Equal("3", Assert.Single(sheet.StatLines![1].Stats!).Value);
        Assert.Equal("6\"", Assert.Single(sheet.StatLines![0].Stats!).Value);
        Assert.Equal(["Infantry"], sheet.Keywords);
        Assert.Equal((100, "Inferno boltguns"), (unit.Points, unit.Wargear));

        var blank = await mcp.CallAsync("set_stat_line", new { listId = list.Id, unitId, name = " ", stats = new[] { new { label = "W", value = "2" } } });
        Assert.True(blank.IsError);
    }

    [Fact]
    public async Task Update_army_list_changes_only_the_fields_given()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var created = await mcp.CallOkAsync("create_army_list", new
        {
            name = "Coven",
            gameSystemKey = "wh40k",
            factionName = "Thousand Sons",
            pointsLimit = 2000,
            notes = "Keep",
            detachments = new[] { new { name = "Grand Coven", points = 10 } },
        });
        var listId = created.GetProperty("id").GetGuid();
        await user.AddEntryAsync(listId, new EntryFieldsRequest("Rubrics", Points: 100));

        var result = await mcp.CallOkAsync("update_army_list", new { listId, name = "Renamed", notes = "" });

        Assert.Equal(110, result.GetProperty("total").GetInt32());
        var list = await user.GetListAsync(listId);
        Assert.Equal(("Renamed", "Thousand Sons", 2000, (string?)null), (list.Name, list.FactionName, list.PointsLimit, list.Notes));
        Assert.Equal(new DetachmentDto("Grand Coven", 10), Assert.Single(list.Detachments));
        Assert.True(list.AiEdited);

        await mcp.CallOkAsync("update_army_list", new { listId, detachments = new[] { new { name = "Changehost" }, new { name = "Warpmeld" } } });
        Assert.Equal(["Changehost", "Warpmeld"], (await user.GetListAsync(listId)).Detachments.Select(d => d.Name));
    }

    [Fact]
    public async Task Set_detachment_adds_or_replaces_one_by_name()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        await user.PutAsJsonAsync($"/api/lists/{list.Id}",
                new ListFieldsRequest("Two", "wh40k", "Thousand Sons", [new("Grand Coven", 10)], 1000, "Notes"))
            .AssertStatusAsync(HttpStatusCode.OK);

        await mcp.CallOkAsync("set_detachment", new { listId = list.Id, name = "Warpmeld Pact", points = 20, rules = "Daemons count as Battleline." });
        var result = await mcp.CallOkAsync("set_detachment", new { listId = list.Id, name = "grand coven", rules = "Once per battle." });

        Assert.Equal(20, result.GetProperty("total").GetInt32());
        var stored = await user.GetListAsync(list.Id);
        Assert.Equal(
            [new DetachmentDto("grand coven", null, "Once per battle."), new DetachmentDto("Warpmeld Pact", 20, "Daemons count as Battleline.")],
            stored.Detachments);
        Assert.Equal(("Two", "Thousand Sons", 1000, "Notes"), (stored.Name, stored.FactionName, stored.PointsLimit, stored.Notes));

        var blank = await mcp.CallAsync("set_detachment", new { listId = list.Id, name = " " });
        Assert.True(blank.IsError);
        var stranger = await ConnectAsync(await api.NewUserAsync(), allowWrite: true);
        Assert.True((await stranger.CallAsync("set_detachment", new { listId = list.Id, name = "Mine now" })).IsError);
        Assert.True((await stranger.CallAsync("update_army_list", new { listId = list.Id, name = "Mine now" })).IsError);
        Assert.Equal(2, (await user.GetListAsync(list.Id)).Detachments.Count);
    }

    [Fact]
    public async Task Set_warlord_keeps_one_warlord_per_list()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Sorcerer"));
        var ids = (await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Shaman"))).Entries.Select(e => e.Id).ToList();

        await mcp.CallOkAsync("set_warlord", new { listId = list.Id, unitId = ids[0] });
        var result = await mcp.CallOkAsync("set_warlord", new { listId = list.Id, unitId = ids[1] });

        Assert.True(result.GetProperty("unit").GetProperty("isWarlord").GetBoolean());
        var after = await user.GetListAsync(list.Id);
        Assert.Equal(ids[1], Assert.Single(after.Entries, e => e.IsWarlord).Id);
        Assert.True(after.AiEdited);

        await mcp.CallOkAsync("set_warlord", new { listId = list.Id, unitId = ids[1], isWarlord = false });
        Assert.DoesNotContain((await user.GetListAsync(list.Id)).Entries, e => e.IsWarlord);
    }

    [Fact]
    public async Task Attach_unit_joins_a_squad_one_level_deep_and_detaches()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Rubric Marines"));
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Exalted Sorcerer"));
        var ids = (await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Infernal Master"))).Entries.Select(e => e.Id).ToList();
        var (squad, leader, other) = (ids[0], ids[1], ids[2]);

        var result = await mcp.CallOkAsync("attach_unit", new { listId = list.Id, unitId = leader, attachToUnitId = squad });

        Assert.Equal(squad, result.GetProperty("unit").GetProperty("attachedToEntryId").GetGuid());
        Assert.Equal(squad, (await user.GetListAsync(list.Id)).Entries.Single(e => e.Id == leader).AttachedToEntryId);

        // Nothing nests: not onto the leader, and the squad can't join anything.
        var ontoLeader = await mcp.CallAsync("attach_unit", new { listId = list.Id, unitId = other, attachToUnitId = leader });
        var squadAway = await mcp.CallAsync("attach_unit", new { listId = list.Id, unitId = squad, attachToUnitId = other });
        var self = await mcp.CallAsync("attach_unit", new { listId = list.Id, unitId = other, attachToUnitId = other });
        Assert.True(ontoLeader.IsError);
        Assert.Contains("nested", ontoLeader.Text);
        Assert.True(squadAway.IsError);
        Assert.True(self.IsError);

        await mcp.CallOkAsync("attach_unit", new { listId = list.Id, unitId = leader });
        Assert.All((await user.GetListAsync(list.Id)).Entries, e => Assert.Null(e.AttachedToEntryId));
    }

    [Fact]
    public async Task Embark_unit_puts_a_led_unit_in_a_transport_and_takes_it_out()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync();
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Rhino"));
        await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Rubric Marines"));
        var ids = (await user.AddEntryAsync(list.Id, new EntryFieldsRequest("Exalted Sorcerer"))).Entries.Select(e => e.Id).ToList();
        var (rhino, squad, leader) = (ids[0], ids[1], ids[2]);
        await mcp.CallOkAsync("attach_unit", new { listId = list.Id, unitId = leader, attachToUnitId = squad });

        await mcp.CallOkAsync("embark_unit", new { listId = list.Id, unitId = leader, transportUnitId = rhino });
        Assert.Equal(rhino, (await user.GetListAsync(list.Id)).Entries.Single(e => e.Id == squad).EmbarkedInEntryId);

        var nested = await mcp.CallAsync("embark_unit", new { listId = list.Id, unitId = rhino, transportUnitId = squad });
        Assert.True(nested.IsError);
        Assert.Contains("nested", nested.Text);

        await mcp.CallOkAsync("embark_unit", new { listId = list.Id, unitId = squad });
        Assert.All((await user.GetListAsync(list.Id)).Entries, e => Assert.Null(e.EmbarkedInEntryId));
    }

    [Fact]
    public async Task Save_preset_shows_up_in_the_app()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);

        await mcp.CallOkAsync("save_preset", new
        {
            gameSystemKey = "kill-team",
            unitName = "Sergeant",
            presetName = "Melee",
            enhancements = new[] { new { name = "Relic", points = 10, text = "Re-roll one hit roll." } },
            datasheet = new { statLines = new[] { new { name = "", stats = new[] { new { label = "APL", value = "3" } } } } },
        });

        var preset = Assert.Single(await user.GetAsync("/api/presets?system=kill-team").ReadAsync<List<LoadoutPresetDto>>());
        Assert.Equal("Melee", preset.Name);
        Assert.Equal("Sergeant", preset.UnitName);
        Assert.Equal("3", Assert.Single(Assert.Single(preset.Datasheet!.StatLines!).Stats!).Value);
        Assert.Equal("Re-roll one hit roll.", Assert.Single(preset.Enhancements).Text);
    }

    [Fact]
    public async Task Rules_pack_tools_build_a_pack_and_pick_it_for_a_list()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        var list = await user.CreateListAsync(system: "wh40k");

        var pack = await mcp.CallOkAsync("create_rules_pack", new { gameSystemKey = "wh40k", name = "Thousand Sons", lookupKeywords = new[] { "Psyker" } });
        var packId = pack.GetProperty("id").GetGuid();
        await mcp.CallOkAsync("set_pack_rule", new
        {
            packId,
            name = "Kindred Sorcery",
            kind = "Detachment rule",
            detachment = "Grand Coven",
            rows = new[] { new[] { "Psychic Maelstrom", "+1 to wound" } },
        });
        await mcp.CallOkAsync("set_pack_rule", new { packId, name = "kindred sorcery", detachment = "grand coven", text = "Replaced." });
        await mcp.CallOkAsync("set_stratagem", new { packId, name = "Arcane Focus", cp = "1", phase = "Shooting" });
        await mcp.CallOkAsync("update_rules_pack", new { packId, legend = "MW = mortal wounds" });
        await mcp.CallOkAsync("use_rules_pack", new { listId = list.Id, packId });

        var saved = await user.GetAsync($"/api/rules-packs/{packId}").ReadAsync<RulesPackDto>();
        var rule = Assert.Single(saved.Rules);
        Assert.Equal("Replaced.", rule.Text);
        Assert.Empty(rule.Rows!);
        Assert.Equal("1", Assert.Single(saved.Stratagems).Cp);
        Assert.Equal("MW = mortal wounds", saved.Legend);
        Assert.Equal(["Psyker"], saved.LookupKeywords);
        Assert.Equal(packId, (await user.GetListAsync(list.Id)).RulesPackId);

        var read = await mcp.CallOkAsync("get_rules_pack", new { packId });
        Assert.Equal("Thousand Sons", read.GetProperty("name").GetString());
    }

    [Fact]
    public async Task The_admin_switch_turns_every_mcp_route_off_and_back_on()
    {
        var user = await api.NewUserAsync();
        var mcp = await ConnectAsync(user, allowWrite: true);
        using var anonymous = api.CreateClient();

        await SetMcpAsync(false);
        try
        {
            Assert.False((await anonymous.GetAsync("/api/features").ReadAsync<SiteFeaturesDto>()).Mcp);
            foreach (var path in new[] { "/.well-known/oauth-authorization-server", "/.well-known/oauth-protected-resource/mcp", "/oauth/authorize" })
            {
                await anonymous.GetAsync(path).AssertStatusAsync(HttpStatusCode.NotFound);
            }
            await anonymous.PostAsJsonAsync("/oauth/register", new { client_name = "X", redirect_uris = new[] { "https://x.example/cb" } })
                .AssertStatusAsync(HttpStatusCode.NotFound);
            await user.GetAsync("/api/oauth/apps").AssertStatusAsync(HttpStatusCode.NotFound);
            await mcp.PostRawAsync().AssertStatusAsync(HttpStatusCode.NotFound);
        }
        finally
        {
            await SetMcpAsync(true);
        }

        // Turning it back on restores existing connections.
        Assert.True((await anonymous.GetAsync("/api/features").ReadAsync<SiteFeaturesDto>()).Mcp);
        Assert.Contains("add_unit", await mcp.ToolNamesAsync());
    }

    [Fact]
    public async Task The_server_setting_overrides_the_admin_switch()
    {
        await using var locked = api.WithWebHostBuilder(b => b.UseSetting("Mcp:Enabled", "false"));
        using var anonymous = locked.CreateClient();

        Assert.False((await anonymous.GetAsync("/api/features").ReadAsync<SiteFeaturesDto>()).Mcp);
        await anonymous.GetAsync("/.well-known/oauth-authorization-server").AssertStatusAsync(HttpStatusCode.NotFound);

        // The admin still sees their own switch on, and that the server overrides it.
        using var admin = locked.CreateClient();
        admin.DefaultRequestHeaders.Authorization = api.Admin.DefaultRequestHeaders.Authorization;
        var settings = await admin.GetAsync("/api/admin/settings").ReadAsync<AdminSettingsDto>();
        Assert.True(settings.McpEnabled);
        Assert.False(settings.McpAllowedByServer);
    }

    [Fact]
    public async Task Only_the_admin_can_turn_mcp_off()
    {
        var user = await api.NewUserAsync();

        await user.PutAsJsonAsync("/api/admin/settings", new UpdateSettingsRequest(true, McpEnabled: false))
            .AssertStatusAsync(HttpStatusCode.Forbidden);
        Assert.True((await user.GetAsync("/api/features").ReadAsync<SiteFeaturesDto>()).Mcp);
    }

    private async Task SetMcpAsync(bool enabled)
    {
        var settings = await api.Admin.PutAsJsonAsync("/api/admin/settings", new UpdateSettingsRequest(true, enabled))
            .ReadAsync<AdminSettingsDto>();
        Assert.Equal(enabled, settings.McpEnabled);
    }

    // Registers a client and runs consent plus the PKCE code exchange, as an MCP client would.
    private async Task<McpConnection> ConnectAsync(HttpClient user, bool allowWrite, string clientName = "Test client")
    {
        const string redirect = "https://client.example/callback";
        var registered = await user.PostAsJsonAsync("/oauth/register", new { client_name = clientName, redirect_uris = new[] { redirect } })
            .ReadAsync<JsonElement>(HttpStatusCode.Created);
        var clientId = registered.GetProperty("client_id").GetString()!;

        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var consent = await user.PostAsJsonAsync("/api/oauth/consent",
                new ConsentRequest(clientId, redirect, challenge, "state", Approve: true, AllowWrite: allowWrite))
            .ReadAsync<ConsentResultDto>();
        var code = new Uri(consent.RedirectUrl).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2)).Single(p => p[0] == "code")[1];

        var token = await user.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = Uri.UnescapeDataString(code),
            ["client_id"] = clientId,
            ["redirect_uri"] = redirect,
            ["code_verifier"] = verifier,
        })).ReadAsync<JsonElement>();

        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.GetProperty("access_token").GetString());
        return new McpConnection(client, token.GetProperty("scope").GetString()!);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record ToolCall(bool IsError, string Text);

    private sealed class McpConnection(HttpClient client, string scope)
    {
        private int _id;

        public string Scope { get; } = scope;

        public async Task<List<string>> ToolNamesAsync()
        {
            var result = await RpcAsync("tools/list", new { });
            return [.. result.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()!)];
        }

        public async Task<ToolCall> CallAsync(string name, object arguments)
        {
            var result = await RpcAsync("tools/call", new { name, arguments });
            var isError = result.TryGetProperty("isError", out var e) && e.GetBoolean();
            return new ToolCall(isError, result.GetProperty("content")[0].GetProperty("text").GetString()!);
        }

        public async Task<JsonElement> CallOkAsync(string name, object arguments)
        {
            var call = await CallAsync(name, arguments);
            Assert.False(call.IsError, call.Text);
            return JsonDocument.Parse(call.Text).RootElement;
        }

        // A tools/list call, returning the raw response.
        public Task<HttpResponseMessage> PostRawAsync() => SendAsync("tools/list", new { });

        // Stateless Streamable HTTP: one POST per request, answered as JSON or one SSE event.
        private async Task<JsonElement> RpcAsync(string method, object parameters)
        {
            var response = await SendAsync(method, parameters);
            await response.AssertStatusAsync(HttpStatusCode.OK);

            var body = (await response.Content.ReadAsStringAsync()).Trim();
            var json = body.StartsWith('{')
                ? body
                : body.Split('\n').Where(l => l.StartsWith("data:")).Select(l => l[5..]).Last();
            var message = JsonDocument.Parse(json).RootElement;
            if (message.TryGetProperty("error", out var error))
            {
                Assert.Fail($"{method} failed: {error}");
            }
            return message.GetProperty("result");
        }

        private Task<HttpResponseMessage> SendAsync(string method, object parameters)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = JsonContent.Create(new { jsonrpc = "2.0", id = ++_id, method, @params = parameters }),
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            return client.SendAsync(request);
        }
    }
}
