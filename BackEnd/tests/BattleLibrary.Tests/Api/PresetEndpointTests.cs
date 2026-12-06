using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Lists;
using Xunit;

namespace BattleLibrary.Tests.Api;

[Collection(ApiCollection.Name)]
public class PresetEndpointTests(ApiFactory api)
{
    [Fact]
    public async Task Save_stores_the_unit_fields_and_datasheet()
    {
        var client = await api.NewUserAsync();

        var preset = await Save(client, new PresetFieldsRequest(
            "wh40k", "Melee", "Captain", Points: 80, ModelCount: 1, Wargear: "Sword",
            Enhancements: [new("Relic", 20)], Notes: "Notes",
            Datasheet: new DatasheetDto(StatLines: [new("", [new("M", "6\""), new("T", "")])])));

        Assert.Equal("wh40k", preset.GameSystemKey);
        Assert.Equal("Melee", preset.Name);
        Assert.Equal("Captain", preset.UnitName);
        Assert.Equal(80, preset.Points);
        Assert.Equal("Sword", preset.Wargear);
        Assert.Equal("Relic", Assert.Single(preset.Enhancements).Name);
        Assert.Equal("M", Assert.Single(Assert.Single(preset.Datasheet!.StatLines!).Stats!).Label);
    }

    [Fact]
    public async Task Blank_names_fall_back_and_unknown_systems_become_other()
    {
        var client = await api.NewUserAsync();

        var preset = await Save(client, new PresetFieldsRequest("no-such-system", " ", "Squad"));

        Assert.Equal("other", preset.GameSystemKey);
        Assert.Equal("Squad", preset.Name);
    }

    [Fact]
    public async Task Saving_the_same_name_overwrites_the_preset()
    {
        var client = await api.NewUserAsync();
        var first = await Save(client, new PresetFieldsRequest("wh40k", "Default", "Squad", Points: 100));

        var second = await Save(client, new PresetFieldsRequest("wh40k", "Default", "Squad", Points: 120));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(120, Assert.Single(await GetPresets(client)).Points);
    }

    [Fact]
    public async Task The_same_name_on_another_unit_or_system_is_a_new_preset()
    {
        var client = await api.NewUserAsync();
        await Save(client, new PresetFieldsRequest("wh40k", "Default", "Squad"));
        await Save(client, new PresetFieldsRequest("wh40k", "Default", "Captain"));
        await Save(client, new PresetFieldsRequest("kill-team", "Default", "Squad"));

        Assert.Equal(3, (await GetPresets(client)).Count);
    }

    [Fact]
    public async Task Listing_filters_by_system_and_sorts_by_unit()
    {
        var client = await api.NewUserAsync();
        await Save(client, new PresetFieldsRequest("wh40k", "B", "Squad"));
        await Save(client, new PresetFieldsRequest("wh40k", "A", "Squad"));
        await Save(client, new PresetFieldsRequest("wh40k", "Z", "Captain"));
        await Save(client, new PresetFieldsRequest("kill-team", "A", "Operative"));

        var wh40k = await GetPresets(client, "wh40k");

        Assert.Equal([("Captain", "Z"), ("Squad", "A"), ("Squad", "B")], wh40k.Select(p => (p.UnitName, p.Name)));
        Assert.Equal("Operative", Assert.Single(await GetPresets(client, "kill-team")).UnitName);
    }

    [Fact]
    public async Task Presets_are_private_to_their_owner()
    {
        var owner = await api.NewUserAsync();
        var other = await api.NewUserAsync();
        var preset = await Save(owner, new PresetFieldsRequest("wh40k", "Default", "Squad", Points: 100));

        // The same name from another user is their own preset.
        await Save(other, new PresetFieldsRequest("wh40k", "Default", "Squad", Points: 999));
        await other.DeleteAsync($"/api/presets/{preset.Id}").AssertStatusAsync(HttpStatusCode.NotFound);

        Assert.Equal(100, Assert.Single(await GetPresets(owner)).Points);
        Assert.Equal(999, Assert.Single(await GetPresets(other)).Points);
    }

    [Fact]
    public async Task Delete_removes_the_preset()
    {
        var client = await api.NewUserAsync();
        var preset = await Save(client, new PresetFieldsRequest("wh40k", "Default", "Squad"));

        await client.DeleteAsync($"/api/presets/{preset.Id}").AssertStatusAsync(HttpStatusCode.NoContent);

        Assert.Empty(await GetPresets(client));
        await client.DeleteAsync($"/api/presets/{preset.Id}").AssertStatusAsync(HttpStatusCode.NotFound);
    }

    private static Task<LoadoutPresetDto> Save(HttpClient client, PresetFieldsRequest request) =>
        client.PostAsJsonAsync("/api/presets", request).ReadAsync<LoadoutPresetDto>();

    private static Task<List<LoadoutPresetDto>> GetPresets(HttpClient client, string? system = null) =>
        client.GetAsync(system is null ? "/api/presets" : $"/api/presets?system={system}").ReadAsync<List<LoadoutPresetDto>>();
}
