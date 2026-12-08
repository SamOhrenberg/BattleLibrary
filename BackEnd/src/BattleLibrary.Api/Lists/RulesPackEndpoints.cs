using System.Security.Claims;
using BattleLibrary.Domain.Lists;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Lists;

// Rules packs: a player's army rules, stratagems and turn reminders for one game
// system, which their lists pick for the reference sheet.
public static partial class ListEndpoints
{
    private const string DefaultPackName = "Rules pack";
    private const int MaxPacks = 100;
    private const int MaxPackRules = 20;
    private const int MaxStratagems = 40;
    private const int MaxChecklist = 40;
    private const int MaxLookups = 8;
    private const int MaxSteps = 12;
    private const int MaxColumns = 8;
    private const int MaxRows = 24;

    public static RouteGroupBuilder MapRulesPackEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/rules-packs").RequireAuthorization();

        group.MapGet("", GetRulesPacks);
        group.MapPost("", CreateRulesPack);
        group.MapGet("/{id:guid}", GetRulesPack);
        group.MapPut("/{id:guid}", UpdateRulesPack);
        group.MapDelete("/{id:guid}", DeleteRulesPack);

        return group;
    }

    internal static async Task<IResult> GetRulesPacks(
        string? system, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }

        var query = db.RulesPacks.Where(p => p.UserId == userId);
        if (!string.IsNullOrWhiteSpace(system))
        {
            var key = await GameSystemEndpoints.NormalizeKey(db, system, ct);
            query = query.Where(p => p.GameSystemKey == key);
        }
        var packs = await query.OrderBy(p => p.Name).ToListAsync(ct);
        var uses = await PackUses(db, userId, ct);
        return Results.Ok(packs.Select(p => PackToDto(p, uses.GetValueOrDefault(p.Id))));
    }

    internal static async Task<IResult> GetRulesPack(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var pack = await db.RulesPacks.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId, ct);
        return pack is null ? Results.NotFound() : Results.Ok(PackToDto(pack, await PackUseCount(db, pack.Id, ct)));
    }

    internal static async Task<IResult> CreateRulesPack(
        RulesPackRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        if (await db.RulesPacks.CountAsync(p => p.UserId == userId, ct) >= MaxPacks)
        {
            return Problem("name", $"You already have {MaxPacks} rules packs.");
        }

        var pack = new RulesPack
        {
            UserId = userId,
            GameSystemKey = await GameSystemEndpoints.NormalizeKey(db, request.GameSystemKey, ct),
        };
        ApplyPackFields(pack, request);
        db.RulesPacks.Add(pack);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/rules-packs/{pack.Id}", PackToDto(pack, 0));
    }

    internal static async Task<IResult> UpdateRulesPack(
        Guid id, RulesPackRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var pack = await db.RulesPacks.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId, ct);
        if (pack is null)
        {
            return Results.NotFound();
        }
        ApplyPackFields(pack, request);
        pack.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(PackToDto(pack, await PackUseCount(db, pack.Id, ct)));
    }

    // Lists using the pack keep going without one.
    private static async Task<IResult> DeleteRulesPack(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (CurrentUserId(principal) is not { } userId)
        {
            return Results.Unauthorized();
        }
        var pack = await db.RulesPacks.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId, ct);
        if (pack is null)
        {
            return Results.NotFound();
        }
        db.RulesPacks.Remove(pack);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    internal static async Task<IResult> SetRulesPack(
        Guid id, SetRulesPackRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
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
        if (request.RulesPackId is { } packId)
        {
            var pack = await db.RulesPacks.FirstOrDefaultAsync(p => p.Id == packId && p.UserId == userId, ct);
            if (pack is null)
            {
                return Problem("rulesPackId", "That rules pack wasn't found.");
            }
            if (pack.GameSystemKey != list.GameSystemKey)
            {
                return Problem("rulesPackId", "That rules pack is for another game system.");
            }
        }
        list.RulesPackId = request.RulesPackId;
        return await Save(db, list, principal, ct);
    }

    private static void ApplyPackFields(RulesPack pack, RulesPackRequest request)
    {
        pack.Name = Clip(request.Name, 120) ?? DefaultPackName;
        pack.Legend = Clip(request.Legend, 400);
        pack.Rules = [.. (request.Rules ?? []).Select(PackRuleOf).OfType<PackRule>().Take(MaxPackRules)];
        pack.Stratagems = [.. (request.Stratagems ?? []).Select(StratagemOf).OfType<PackStratagem>().Take(MaxStratagems)];
        pack.Checklist = [.. (request.Checklist ?? [])
            .Select(c => Clip(c.Text, 200) is { } text ? new ChecklistLine { Phase = Clip(c.Phase, DatasheetMapper.MaxPhase) ?? "Any", Text = text } : null)
            .OfType<ChecklistLine>()
            .Take(MaxChecklist)];
        pack.LookupKeywords = [.. Texts(request.LookupKeywords, 60, int.MaxValue).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxLookups)];
    }

    // Null when nothing in it was filled in.
    private static PackRule? PackRuleOf(PackRuleDto dto)
    {
        var rule = new PackRule
        {
            Kind = Clip(dto.Kind, 40) ?? string.Empty,
            Name = Clip(dto.Name, 120) ?? string.Empty,
            Detachment = Clip(dto.Detachment, 200),
            Summary = Clip(dto.Summary, 300),
            Phase = Clip(dto.Phase, DatasheetMapper.MaxPhase),
            Text = Clip(dto.Text, 3000),
            Steps = Texts(dto.Steps, 600, MaxSteps),
            Columns = [.. (dto.Columns ?? []).Take(MaxColumns).Select(c => Clip(c, 40) ?? string.Empty)],
            Rows = [.. (dto.Rows ?? [])
                .Select(r => new PackRow { Cells = TrimEnd([.. r.Take(MaxColumns).Select(c => Clip(c, 600) ?? string.Empty)]) })
                .Where(r => r.Cells.Count > 0)
                .Take(MaxRows)],
            Note = Clip(dto.Note, 600),
        };
        rule.Columns = TrimEnd(rule.Columns);
        var filled = rule.Name.Length > 0 || rule.Text is not null || rule.Steps.Count > 0 || rule.Rows.Count > 0 || rule.Note is not null;
        return filled ? rule : null;
    }

    private static PackStratagem? StratagemOf(StratagemDto dto)
    {
        var stratagem = new PackStratagem
        {
            Name = Clip(dto.Name, 120) ?? string.Empty,
            Type = Clip(dto.Type, 60),
            Cp = Clip(dto.Cp, 8),
            Detachment = Clip(dto.Detachment, 200),
            Phase = Clip(dto.Phase, DatasheetMapper.MaxPhase),
            When = Clip(dto.When, 300),
            Target = Clip(dto.Target, 300),
            Effect = Clip(dto.Effect, 1500),
        };
        return stratagem.Name.Length > 0 || stratagem.Effect is not null ? stratagem : null;
    }

    private static List<string> Texts(IEnumerable<string>? items, int max, int count) =>
        [.. (items ?? []).Select(x => Clip(x, max)).OfType<string>().Take(count)];

    // Drops trailing blank cells.
    private static List<string> TrimEnd(List<string> cells)
    {
        var n = cells.Count;
        while (n > 0 && cells[n - 1].Length == 0)
        {
            n--;
        }
        return cells[..n];
    }

    private static async Task<Dictionary<Guid, int>> PackUses(BattleLibraryDbContext db, Guid userId, CancellationToken ct) =>
        await db.ArmyLists
            .Where(l => l.UserId == userId && l.RulesPackId != null)
            .GroupBy(l => l.RulesPackId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    private static Task<int> PackUseCount(BattleLibraryDbContext db, Guid packId, CancellationToken ct) =>
        db.ArmyLists.CountAsync(l => l.RulesPackId == packId, ct);

    internal static RulesPackDto PackToDto(RulesPack p, int listCount) => new(
        p.Id, p.GameSystemKey, p.Name, p.Legend,
        [.. p.Rules.Select(r => new PackRuleDto(
            r.Name, r.Kind, r.Detachment, r.Summary, r.Phase, r.Text, r.Steps, r.Columns,
            [.. r.Rows.Select(x => (IReadOnlyList<string>)x.Cells)], r.Note))],
        [.. p.Stratagems.Select(s => new StratagemDto(s.Name, s.Type, s.Cp, s.Detachment, s.Phase, s.When, s.Target, s.Effect))],
        [.. p.Checklist.Select(c => new ChecklistLineDto(c.Phase, c.Text))],
        p.LookupKeywords,
        listCount,
        p.UpdatedAt);
}
