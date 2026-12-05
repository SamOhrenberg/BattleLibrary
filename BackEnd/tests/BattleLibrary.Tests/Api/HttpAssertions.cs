using System.Net;
using System.Net.Http.Json;
using BattleLibrary.Api.Lists;
using Xunit;

namespace BattleLibrary.Tests.Api;

internal static class HttpAssertions
{
    // Asserts the status, then reads the body.
    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> request, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await request;
        await response.AssertStatusAsync(expected);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    public static async Task AssertStatusAsync(this Task<HttpResponseMessage> request, HttpStatusCode expected) =>
        await (await request).AssertStatusAsync(expected);

    public static async Task AssertStatusAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.Fail($"Expected {(int)expected} but got {(int)response.StatusCode}: {body}");
        }
    }

    public static Task<ArmyListDto> CreateListAsync(this HttpClient client, string? name = "Test list", string? system = "wh40k") =>
        client.PostAsJsonAsync("/api/lists", new ListFieldsRequest(name, system)).ReadAsync<ArmyListDto>(HttpStatusCode.Created);

    public static Task<ArmyListDto> AddEntryAsync(this HttpClient client, Guid listId, EntryFieldsRequest entry) =>
        client.PostAsJsonAsync($"/api/lists/{listId}/entries", entry).ReadAsync<ArmyListDto>();

    public static Task<ArmyListDto> GetListAsync(this HttpClient client, Guid listId) =>
        client.GetAsync($"/api/lists/{listId}").ReadAsync<ArmyListDto>();
}
