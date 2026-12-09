using System.Security.Claims;
using BattleLibrary.Api.Mcp;
using BattleLibrary.Domain.Lists;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Lists;

// Freeform army lists: every field is typed by the owner and none is checked
// against game rules. Text is trimmed and clipped to the column lengths.
public static partial class ListEndpoints
{
    private const string DefaultListName = "Untitled list";
    private const string DefaultEntryName = "Unnamed unit";
    private const string DefaultForceName = "Main";
    private const int MaxEntries = 300;
    private const int MaxForces = 20;

    public static RouteGroupBuilder MapListEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/lists").RequireAuthorization();

        group.MapGet("", GetLists);
        group.MapPost("", CreateList);
        group.MapGet("/{id:guid}", GetList);
        group.MapPut("/{id:guid}", UpdateList);
        group.MapPost("/{id:guid}/duplicate", DuplicateList);
        group.MapDelete("/{id:guid}", DeleteList);
        group.MapPost("/{id:guid}/featured", SetFeatured);
        group.MapPut("/{id:guid}/rules-pack", SetRulesPack);
        group.MapPut("/{id:guid}/rules-packs", SetRulesPacks);
        group.MapGet("/{id:guid}/rules-pack/check", CheckRulesPack);
        group.MapPost("/{id:guid}/forces", AddForce);
        group.MapPut("/{id:guid}/forces/{forceId:guid}", RenameForce);
        group.MapDelete("/{id:guid}/forces/{forceId:guid}", RemoveForce);
        group.MapPost("/{id:guid}/entries", AddEntry);
        group.MapPost("/{id:guid}/entries/order", ReorderEntries);
        group.MapPut("/{id:guid}/entries/{entryId:guid}", UpdateEntry);
        group.MapPost("/{id:guid}/entries/{entryId:guid}/warlord", SetWarlord);
        group.MapPost("/{id:guid}/entries/{entryId:guid}/attach", AttachEntry);
        group.MapPost("/{id:guid}/entries/{entryId:guid}/embark", EmbarkEntry);
        group.MapDelete("/{id:guid}/entries/{entryId:guid}", DeleteEntry);

        return group;
    }

    internal static async Task<IResult> GetLists(ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }

        var lists = await db.ArmyLists
            .Where(l => l.UserId == userId)
            .Include(l => l.Entries)
            .OrderByDescending(l => l.UpdatedAt)
            .ToListAsync(ct);

        return Results.Ok(lists.Select(l => new ArmyListSummaryDto(
            l.Id, l.Name, l.GameSystemKey, l.FactionName, l.PointsLimit,
            Total(l), l.Entries.Count, l.Featured, l.AiEdited, l.AiRead, l.UpdatedAt)));
    }

    internal static async Task<IResult> CreateList(
        ListFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }

        var list = new ArmyList { UserId = userId };
        ApplyListFields(list, request, await GameSystemEndpoints.NormalizeKey(db, request.GameSystemKey, ct));
        list.Forces.Add(new ListForce { Name = DefaultForceName, SortOrder = 0 });
        list.AiEdited = list.AiRead = McpSetup.IsAssistant(principal);
        db.ArmyLists.Add(list);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/lists/{list.Id}", ToDto(list));
    }

    internal static async Task<IResult> GetList(Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        return list is null ? Results.NotFound() : Results.Ok(ToDto(list));
    }

    internal static async Task<IResult> UpdateList(
        Guid id, ListFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }
        var system = list.GameSystemKey;
        ApplyListFields(list, request, await GameSystemEndpoints.NormalizeKey(db, request.GameSystemKey, ct));
        // A pack belongs to one game system.
        if (list.GameSystemKey != system)
        {
            list.RulesPackIds = [];
        }
        return await Save(db, list, principal, ct);
    }

    private static async Task<IResult> DuplicateList(Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var source = await LoadOwned(db, id, userId, ct);
        if (source is null)
        {
            return Results.NotFound();
        }

        // Source-id -> copy maps, so entries and attachments point at the copies.
        var forceBySource = source.Forces.ToDictionary(
            f => f.Id,
            f => new ListForce { Name = f.Name, SortOrder = f.SortOrder });
        var entryBySource = source.Entries.ToDictionary(
            e => e.Id,
            e => new ListEntry
            {
                ListForceId = forceBySource.TryGetValue(e.ListForceId, out var f) ? f.Id : e.ListForceId,
                Name = e.Name,
                Points = e.Points,
                ModelCount = e.ModelCount,
                Wargear = e.Wargear,
                Enhancements = [.. e.Enhancements.Select(x => x.Copy())],
                Notes = e.Notes,
                Datasheet = e.Datasheet?.Copy(),
                SortOrder = e.SortOrder,
                IsWarlord = e.IsWarlord,
            });
        foreach (var e in source.Entries)
        {
            if (e.AttachedToEntryId is { } target && entryBySource.TryGetValue(target, out var copyTarget))
            {
                entryBySource[e.Id].AttachedToEntryId = copyTarget.Id;
            }
            if (e.EmbarkedInEntryId is { } transport && entryBySource.TryGetValue(transport, out var copyTransport))
            {
                entryBySource[e.Id].EmbarkedInEntryId = copyTransport.Id;
            }
        }

        var copy = new ArmyList
        {
            UserId = userId,
            Name = Clip($"{source.Name} (copy)", 120)!,
            GameSystemKey = source.GameSystemKey,
            FactionName = source.FactionName,
            Detachments = [.. source.Detachments.Select(d => d.Copy())],
            PointsLimit = source.PointsLimit,
            Notes = source.Notes,
            RulesPackIds = [.. source.RulesPackIds],
            GameMode = source.GameMode,
            AiEdited = source.AiEdited || McpSetup.IsAssistant(principal),
            AiRead = source.AiRead || McpSetup.IsAssistant(principal),
            Forces = [.. forceBySource.Values],
            Entries = [.. entryBySource.Values],
        };
        db.ArmyLists.Add(copy);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/lists/{copy.Id}", ToDto(copy));
    }

    private static async Task<IResult> DeleteList(Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await db.ArmyLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }
        db.ArmyLists.Remove(list);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SetFeatured(
        Guid id, SetFeaturedRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }
        list.Featured = request.Featured;
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(list));
    }

    private static async Task<IResult> AddForce(
        Guid id, ForceFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }
        if (list.Forces.Count >= MaxForces)
        {
            return Problem("force", $"A list can have at most {MaxForces} sections.");
        }
        list.Forces.Add(new ListForce
        {
            ArmyListId = list.Id,
            Name = Clip(request.Name, 200) ?? $"Section {list.Forces.Count + 1}",
            SortOrder = list.Forces.Count == 0 ? 0 : list.Forces.Max(f => f.SortOrder) + 1,
        });
        return await Save(db, list, principal, ct);
    }

    private static async Task<IResult> RenameForce(
        Guid id, Guid forceId, ForceFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var force = list?.Forces.FirstOrDefault(f => f.Id == forceId);
        if (list is null || force is null)
        {
            return Results.NotFound();
        }
        force.Name = Clip(request.Name, 200) ?? force.Name;
        return await Save(db, list, principal, ct);
    }

    private static async Task<IResult> RemoveForce(
        Guid id, Guid forceId, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var force = list?.Forces.FirstOrDefault(f => f.Id == forceId);
        if (list is null || force is null)
        {
            return Results.NotFound();
        }
        if (list.Forces.Count <= 1)
        {
            return Problem("force", "A list must keep at least one section.");
        }

        foreach (var e in list.Entries.Where(e => e.ListForceId == forceId).ToList())
        {
            RemoveEntry(list, e);
        }
        list.Forces.Remove(force);
        return await Save(db, list, principal, ct);
    }

    internal static async Task<IResult> AddEntry(
        Guid id, EntryFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }
        if (list.Entries.Count >= MaxEntries)
        {
            return Problem("entries", $"A list can have at most {MaxEntries} units.");
        }

        var entry = new ListEntry
        {
            ArmyListId = list.Id,
            ListForceId = PrimaryForce(list).Id,
            SortOrder = list.Entries.Count == 0 ? 0 : list.Entries.Max(e => e.SortOrder) + 1,
        };
        if (ApplyEntryFields(list, entry, request) is { } problem)
        {
            return problem;
        }
        list.Entries.Add(entry);
        return await Save(db, list, principal, ct);
    }

    internal static async Task<IResult> UpdateEntry(
        Guid id, Guid entryId, EntryFieldsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var entry = list?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (list is null || entry is null)
        {
            return Results.NotFound();
        }
        if (ApplyEntryFields(list, entry, request) is { } problem)
        {
            return problem;
        }
        return await Save(db, list, principal, ct);
    }

    // Applies the owner's custom entry ordering: SortOrder follows the given id
    // sequence; entries not listed keep a stable order after those listed.
    private static async Task<IResult> ReorderEntries(
        Guid id, SetEntryOrderRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        if (list is null)
        {
            return Results.NotFound();
        }

        var position = (request.EntryIds ?? [])
            .Distinct()
            .Select((entryId, index) => (entryId, index))
            .ToDictionary(x => x.entryId, x => x.index);
        var next = position.Count;
        foreach (var e in Ordered(list.Entries))
        {
            e.SortOrder = position.TryGetValue(e.Id, out var p) ? p : next++;
        }
        return await Save(db, list, principal, ct);
    }

    // One warlord per list: marking an entry clears the others.
    internal static async Task<IResult> SetWarlord(
        Guid id, Guid entryId, SetWarlordRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var entry = list?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (list is null || entry is null)
        {
            return Results.NotFound();
        }
        foreach (var e in list.Entries)
        {
            e.IsWarlord = request.IsWarlord && e.Id == entryId;
        }
        return await Save(db, list, principal, ct);
    }

    // Attaches one entry to another (one level deep, so groups stay simple). A
    // null target detaches.
    internal static async Task<IResult> AttachEntry(
        Guid id, Guid entryId, AttachEntryRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var entry = list?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (list is null || entry is null)
        {
            return Results.NotFound();
        }

        if (request.AttachToEntryId is { } targetId)
        {
            var target = list.Entries.FirstOrDefault(e => e.Id == targetId);
            if (target is null || target.Id == entry.Id)
            {
                return Problem("attach", "Choose another unit in this list.");
            }
            if (target.AttachedToEntryId is not null || list.Entries.Any(e => e.AttachedToEntryId == entry.Id))
            {
                return Problem("attach", "Attached units can't be nested.");
            }
            if (list.Entries.Any(e => e.EmbarkedInEntryId == entry.Id))
            {
                return Problem("attach", "A unit carrying others can't be attached.");
            }
            // It rides wherever the unit it joins rides.
            entry.AttachedToEntryId = target.Id;
            entry.EmbarkedInEntryId = null;
            entry.ListForceId = target.ListForceId;
        }
        else
        {
            // A detached unit stays in the transport its group was in.
            entry.EmbarkedInEntryId = list.Entries.FirstOrDefault(e => e.Id == entry.AttachedToEntryId)?.EmbarkedInEntryId
                ?? entry.EmbarkedInEntryId;
            entry.AttachedToEntryId = null;
        }
        return await Save(db, list, principal, ct);
    }

    // Embarks an entry in a transport. A unit attached to another embarks the
    // whole group, so leaders and their unit always ride together. One level
    // deep: transports don't embark, and passengers don't carry. A null
    // transport disembarks.
    internal static async Task<IResult> EmbarkEntry(
        Guid id, Guid entryId, EmbarkEntryRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var entry = list?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (list is null || entry is null)
        {
            return Results.NotFound();
        }

        var head = list.Entries.FirstOrDefault(e => e.Id == entry.AttachedToEntryId) ?? entry;
        if (request.TransportEntryId is { } transportId)
        {
            var transport = list.Entries.FirstOrDefault(e => e.Id == transportId);
            if (transport is null || transport.Id == head.Id || transport.AttachedToEntryId == head.Id)
            {
                return Problem("embark", "Choose another unit in this list.");
            }
            if (transport.AttachedToEntryId is not null)
            {
                return Problem("embark", "A unit attached to another can't carry units.");
            }
            if (transport.EmbarkedInEntryId is not null || list.Entries.Any(e => e.EmbarkedInEntryId == head.Id))
            {
                return Problem("embark", "Transports can't be nested.");
            }
            head.EmbarkedInEntryId = transport.Id;
            foreach (var e in Group(list, head))
            {
                e.ListForceId = transport.ListForceId;
            }
        }
        else
        {
            head.EmbarkedInEntryId = null;
        }
        return await Save(db, list, principal, ct);
    }

    private static async Task<IResult> DeleteEntry(
        Guid id, Guid entryId, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var list = await LoadOwned(db, id, userId, ct);
        var entry = list?.Entries.FirstOrDefault(e => e.Id == entryId);
        if (list is null || entry is null)
        {
            return Results.NotFound();
        }
        RemoveEntry(list, entry);
        return await Save(db, list, principal, ct);
    }

    // ---- helpers ----

    private static void ApplyListFields(ArmyList list, ListFieldsRequest request, string gameSystemKey)
    {
        list.Name = Clip(request.Name, 120) ?? DefaultListName;
        list.GameSystemKey = gameSystemKey;
        list.FactionName = Clip(request.FactionName, 200) ?? string.Empty;
        list.Detachments = Detachments(request.Detachments);
        list.PointsLimit = request.PointsLimit;
        list.Notes = Clip(request.Notes, 4000);
        list.GameMode = Clip(request.GameMode, 40);
    }

    private static IResult? ApplyEntryFields(ArmyList list, ListEntry entry, EntryFieldsRequest request)
    {
        if (request.ForceId is { } forceId)
        {
            if (list.Forces.All(f => f.Id != forceId))
            {
                return Problem("force", "That section isn't part of this list.");
            }
            entry.ListForceId = forceId;
            // Units attached to it, and units it carries, follow it to the new
            // section; leaving its transport's section disembarks it.
            foreach (var passenger in list.Entries.Where(e => e.EmbarkedInEntryId == entry.Id).ToList())
            {
                foreach (var e in Group(list, passenger))
                {
                    e.ListForceId = forceId;
                }
            }
            foreach (var child in list.Entries.Where(e => e.AttachedToEntryId == entry.Id))
            {
                child.ListForceId = forceId;
            }
            if (list.Entries.FirstOrDefault(e => e.Id == entry.EmbarkedInEntryId) is { } transport && transport.ListForceId != forceId)
            {
                entry.EmbarkedInEntryId = null;
            }
        }
        entry.Name = Clip(request.Name, 200) ?? DefaultEntryName;
        entry.Points = request.Points;
        entry.ModelCount = request.ModelCount;
        entry.Wargear = Clip(request.Wargear, 2000);
        entry.Enhancements = DatasheetMapper.ToDomain(request.Enhancements);
        entry.Notes = Clip(request.Notes, 2000);
        entry.Datasheet = DatasheetMapper.ToDomain(request.Datasheet);
        return null;
    }

    // Units attached to the removed entry stay in its transport; units it
    // carried disembark.
    private static void RemoveEntry(ArmyList list, ListEntry entry)
    {
        foreach (var child in list.Entries.Where(e => e.AttachedToEntryId == entry.Id))
        {
            child.AttachedToEntryId = null;
            child.EmbarkedInEntryId = entry.EmbarkedInEntryId;
        }
        foreach (var passenger in list.Entries.Where(e => e.EmbarkedInEntryId == entry.Id))
        {
            passenger.EmbarkedInEntryId = null;
        }
        list.Entries.Remove(entry);
    }

    // A standalone entry and the units attached to it.
    private static IEnumerable<ListEntry> Group(ArmyList list, ListEntry head) =>
        list.Entries.Where(e => e.Id == head.Id || e.AttachedToEntryId == head.Id).ToList();

    // The primary section, created if (defensively) none exists.
    private static ListForce PrimaryForce(ArmyList list)
    {
        var existing = list.Forces.OrderBy(f => f.SortOrder).FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }
        var force = new ListForce { ArmyListId = list.Id, Name = DefaultForceName, SortOrder = 0 };
        list.Forces.Add(force);
        return force;
    }

    // A change made through an MCP token marks the list as AI edited (and read,
    // since the result shows it) for good.
    private static async Task<IResult> Save(BattleLibraryDbContext db, ArmyList list, ClaimsPrincipal principal, CancellationToken ct)
    {
        list.UpdatedAt = DateTimeOffset.UtcNow;
        var assistant = McpSetup.IsAssistant(principal);
        list.AiEdited |= assistant;
        list.AiRead |= assistant;
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(list));
    }

    // Trimmed text clipped to max; null when blank.
    private static string? Clip(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static IOrderedEnumerable<ListEntry> Ordered(IEnumerable<ListEntry> entries) =>
        entries.OrderBy(e => e.SortOrder).ThenBy(e => e.CreatedAt);

    internal static int Total(ArmyList list) =>
        list.Entries.Sum(e => e.Cost) + (list.Detachments ?? []).Sum(d => d.Points ?? 0);

    // Clipped to column sizes; a detachment with nothing in it is dropped.
    private static List<ListDetachment> Detachments(IReadOnlyList<DetachmentDto>? detachments) =>
        [.. (detachments ?? [])
            .Select(d => new ListDetachment { Name = Clip(d.Name, 200) ?? string.Empty, Points = d.Points, Rules = Clip(d.Rules, MaxRules) })
            .Where(d => d.Name.Length > 0 || d.Points is not null || d.Rules is not null)
            .Take(MaxDetachments)];

    private const int MaxDetachments = 10;
    private const int MaxRules = 4000;

    private static Task<ArmyList?> LoadOwned(BattleLibraryDbContext db, Guid id, Guid userId, CancellationToken ct) =>
        db.ArmyLists.Include(l => l.Entries).Include(l => l.Forces)
            .FirstOrDefaultAsync(l => l.Id == id && l.UserId == userId, ct);

    private static Guid? CurrentUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    internal static ArmyListDto ToDto(ArmyList list)
    {
        var entries = Ordered(list.Entries)
            .Select(e => new ListEntryDto(
                e.Id, e.ListForceId, e.Name, e.Points, e.ModelCount, e.Wargear,
                DatasheetMapper.ToDto(e.Enhancements), e.Notes, DatasheetMapper.ToDto(e.Datasheet), e.Cost,
                e.SortOrder, e.IsWarlord, e.AttachedToEntryId, e.EmbarkedInEntryId))
            .ToList();
        var forces = list.Forces
            .OrderBy(f => f.SortOrder)
            .Select(f => new ListForceDto(f.Id, f.Name, f.SortOrder))
            .ToList();
        return new ArmyListDto(
            list.Id, list.Name, list.GameSystemKey, list.FactionName,
            [.. (list.Detachments ?? []).Select(d => new DetachmentDto(d.Name, d.Points, d.Rules))], list.PointsLimit, list.Notes,
            Total(list), list.Featured, list.AiEdited, list.AiRead, forces, list.UpdatedAt, entries,
            list.RulesPackIds.Count > 0 ? list.RulesPackIds[0] : null, list.RulesPackIds, list.GameMode);
    }

    private static IResult Problem(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
