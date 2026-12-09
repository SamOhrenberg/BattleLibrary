using System.Security.Claims;
using BattleLibrary.Api.Mcp;
using BattleLibrary.Domain.Lists;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Lists;

// Rules packs: a player's army rules, stratagems and turn reminders for one game
// system, which their lists pick for the reference sheet.
public static partial class ListEndpoints
{
    private const string DefaultPackName = "Rules pack";

    // Each edit rewrites the whole pack and the editor shows every item, so packs
    // have ceilings. Going over one is an error, never a silent drop or cut.
    public const int MaxPacks = 100;
    public const int MaxPackRules = 100;
    public const int MaxStratagems = 200;
    public const int MaxEnhancements = 100;
    public const int MaxPackDetachments = 40;
    public const int MaxChecklist = 100;
    public const int MaxSteps = 20;
    public const int MaxRows = 60;
    public const int MaxGameModes = 6;
    public const int MaxTags = 8;

    // The merged reference sheet gets long past this.
    public const int MaxPacksPerList = 5;

    // Space on the printed sheet: lookup rows and table columns.
    public const int MaxLookups = 8;
    public const int MaxColumns = 8;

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
        return pack is null ? Results.NotFound() : Results.Ok(PackToDto(pack, await PackUseCount(db, userId, pack.Id, ct)));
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
            return Problem("name", $"You already have {MaxPacks} rules packs, the most one player can have.");
        }

        var pack = new RulesPack
        {
            UserId = userId,
            GameSystemKey = await GameSystemEndpoints.NormalizeKey(db, request.GameSystemKey, ct),
        };
        if (ApplyPackFields(pack, request) is { } problems)
        {
            return problems.ToResult();
        }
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
        if (ApplyPackFields(pack, request) is { } problems)
        {
            return problems.ToResult();
        }
        pack.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(PackToDto(pack, await PackUseCount(db, userId, pack.Id, ct)));
    }

    // clearLists: true takes the pack out of lists that use it, false refuses while
    // any do, and null (the app, which has already asked) takes it out.
    internal static async Task<IResult> DeleteRulesPack(
        Guid id, bool? clearLists, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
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
        var lists = await db.ArmyLists.Where(l => l.UserId == userId && l.RulesPackIds.Contains(id)).OrderBy(l => l.Name).ToListAsync(ct);
        if (lists.Count > 0 && clearLists == false)
        {
            var names = string.Join(", ", lists.Select(l => $"\"{l.Name}\""));
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "The rules pack is in use.",
                detail: $"Not deleted: {Count(lists.Count, "list uses", "lists use")} this pack ({names}). " +
                    "Delete it with clearLists to take it out of them, or pick another pack for them first.");
        }

        var assistant = McpSetup.IsAssistant(principal);
        foreach (var list in lists)
        {
            list.RulesPackIds = [.. list.RulesPackIds.Where(p => p != id)];
            list.UpdatedAt = DateTimeOffset.UtcNow;
            list.AiEdited |= assistant;
            list.AiRead |= assistant;
        }
        db.RulesPacks.Remove(pack);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new DeletedPackDto(pack.Id, pack.Name, [.. lists.Select(l => new NamedRefDto(l.Id, l.Name))]));
    }

    internal static Task<IResult> SetRulesPack(
        Guid id, SetRulesPackRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct) =>
        SetRulesPacks(id, new SetRulesPacksRequest(request.RulesPackId is { } packId ? [packId] : []), principal, db, ct);

    internal static async Task<IResult> SetRulesPacks(
        Guid id, SetRulesPacksRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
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
        var ids = request.RulesPackIds ?? [];
        if (ids.Count > MaxPacksPerList)
        {
            return Problem("rulesPackIds", $"A list can use at most {MaxPacksPerList} rules packs; this would be {ids.Count}.");
        }
        if (ids.Distinct().Count() != ids.Count)
        {
            return Problem("rulesPackIds", "A rules pack is listed twice.");
        }
        var packs = await db.RulesPacks.Where(p => ids.Contains(p.Id) && p.UserId == userId).ToListAsync(ct);
        if (packs.Count != ids.Count)
        {
            return Problem("rulesPackId", "That rules pack wasn't found.");
        }
        if (packs.FirstOrDefault(p => p.GameSystemKey != list.GameSystemKey) is { } other)
        {
            return Problem("rulesPackId", $"\"{other.Name}\" is a rules pack for another game system.");
        }
        list.RulesPackIds = [.. ids];
        return await Save(db, list, principal, ct);
    }

    // How the list lines up with its packs: detachments, enhancements and abilities.
    internal static async Task<IResult> CheckRulesPack(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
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
        return Results.Ok(PackCheck.Run(list, await PacksOf(db, list, ct)));
    }

    // The list's packs in its order; ids of deleted packs are skipped.
    internal static async Task<List<RulesPack>> PacksOf(BattleLibraryDbContext db, ArmyList list, CancellationToken ct)
    {
        var ids = list.RulesPackIds;
        var packs = await db.RulesPacks.Where(p => ids.Contains(p.Id) && p.UserId == list.UserId).ToListAsync(ct);
        return [.. ids.Select(i => packs.FirstOrDefault(p => p.Id == i)).OfType<RulesPack>()];
    }

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    // Problems with one item on its own, ignoring the pack's limits.
    internal static IReadOnlyList<string> RuleProblems(PackRuleDto dto) => Check(p => PackRuleOf(dto, p));

    internal static IReadOnlyList<string> StratagemProblems(StratagemDto dto) => Check(p => StratagemOf(dto, p));

    internal static IReadOnlyList<string> EnhancementProblems(PackEnhancementDto dto) => Check(p => EnhancementOf(dto, p));

    internal static IReadOnlyList<string> DetachmentProblems(PackDetachmentDto dto) => Check(p => DetachmentOf(dto, p));

    private static IReadOnlyList<string> Check(Action<PackProblems> map)
    {
        var problems = new PackProblems();
        map(problems);
        return problems.Messages;
    }

    // Leaves the pack untouched and returns the problems when anything doesn't fit.
    private static PackProblems? ApplyPackFields(RulesPack pack, RulesPackRequest request)
    {
        var problems = new PackProblems();
        var name = problems.Text(request.Name, 120, "name", "The pack's name") ?? DefaultPackName;
        var legend = problems.Text(request.Legend, 400, "legend", "The legend");
        var source = request.Source is null ? pack.Source : SourceOf(request.Source, problems, "source", "The pack");
        var rules = (request.Rules ?? []).Select(r => PackRuleOf(r, problems)).OfType<PackRule>().ToList();
        var stratagems = (request.Stratagems ?? []).Select(s => StratagemOf(s, problems)).OfType<PackStratagem>().ToList();
        var checklist = (request.Checklist ?? []).Select(c => ChecklistLineOf(c, problems)).OfType<ChecklistLine>().ToList();
        var detachments = request.Detachments is null
            ? pack.Detachments
            : [.. request.Detachments.Select(d => DetachmentOf(d, problems)).OfType<PackDetachment>()];
        var enhancements = request.Enhancements is null
            ? pack.Enhancements
            : [.. request.Enhancements.Select(e => EnhancementOf(e, problems)).OfType<PackEnhancement>()];
        var lookups = (request.LookupKeywords ?? [])
            .Select(k => problems.Text(k, 60, "lookupKeywords", $"Lookup keyword \"{Short(k)}\""))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        problems.Most("rules", rules.Count, MaxPackRules, "rules");
        problems.Most("stratagems", stratagems.Count, MaxStratagems, "stratagems");
        problems.Most("enhancements", enhancements.Count, MaxEnhancements, "enhancements");
        problems.Most("detachments", detachments.Count, MaxPackDetachments, "detachments");
        problems.Most("checklist", checklist.Count, MaxChecklist, "checklist lines");
        problems.Most("lookupKeywords", lookups.Count, MaxLookups, "lookup keywords");
        foreach (var twice in detachments.GroupBy(d => PackNames.Key(d.Name)).Where(g => g.Count() > 1))
        {
            problems.Add("detachments", $"Detachment \"{twice.First().Name}\" is declared {twice.Count()} times.");
        }
        if (problems.Any)
        {
            return problems;
        }

        pack.Name = name;
        pack.Legend = legend;
        pack.Source = source;
        pack.Rules = rules;
        pack.Stratagems = stratagems;
        pack.Enhancements = enhancements;
        pack.Detachments = detachments;
        pack.Checklist = checklist;
        pack.LookupKeywords = lookups;
        return null;
    }

    // Null when nothing in it was filled in.
    private static PackRule? PackRuleOf(PackRuleDto dto, PackProblems problems)
    {
        const string field = "rules";
        var what = $"Rule \"{Short(dto.Name)}\"";
        var steps = (dto.Steps ?? []).Select(s => problems.Text(s, 1000, field, $"{what}: a step")).OfType<string>().ToList();
        var columns = (dto.Columns ?? []).Select(c => problems.Text(c, 60, field, $"{what}: a column name") ?? string.Empty).ToList();
        var rows = (dto.Rows ?? [])
            .Select(r => new PackRow { Cells = TrimEnd([.. (r ?? []).Select(c => problems.Text(c, 1000, field, $"{what}: a table cell") ?? string.Empty)]) })
            .Where(r => r.Cells.Count > 0)
            .ToList();
        var rule = new PackRule
        {
            Kind = problems.Text(dto.Kind, 40, field, $"{what}: kind") ?? string.Empty,
            Name = problems.Text(dto.Name, 120, field, $"{what}: name") ?? string.Empty,
            Detachment = problems.Text(dto.Detachment, 200, field, $"{what}: detachment"),
            Summary = problems.Text(dto.Summary, 300, field, $"{what}: summary"),
            Usage = problems.Text(dto.Usage, 200, field, $"{what}: usage"),
            Use = Choice(dto.Use, UseNames, problems, field, $"{what}: use", "sheet or building") ?? PackRuleUse.Sheet,
            Phase = problems.Text(dto.Phase, DatasheetMapper.MaxPhase, field, $"{what}: phase"),
            Text = problems.Text(dto.Text, 6000, field, $"{what}: text"),
            Steps = steps,
            Columns = TrimEnd(columns),
            Rows = rows,
            Note = problems.Text(dto.Note, 1000, field, $"{what}: note"),
            GameModes = Modes(dto.GameModes, problems, field, what),
            Source = SourceOf(dto.Source, problems, field, what),
        };
        problems.Most(field, steps.Count, MaxSteps, "steps", what);
        problems.Most(field, rule.Columns.Count, MaxColumns, "table columns", what);
        problems.Most(field, rows.Count, MaxRows, "table rows", what);
        var widest = rows.Count == 0 ? 0 : rows.Max(r => r.Cells.Count);
        problems.Most(field, widest, MaxColumns, "cells in a table row", what);

        var filled = rule.Name.Length > 0 || rule.Text is not null || rule.Steps.Count > 0 || rule.Rows.Count > 0 || rule.Note is not null;
        return filled ? rule : null;
    }

    private static PackStratagem? StratagemOf(StratagemDto dto, PackProblems problems)
    {
        const string field = "stratagems";
        var what = $"Stratagem \"{Short(dto.Name)}\"";
        var phases = dto.Phases is { Count: > 0 } ? dto.Phases : [dto.Phase ?? string.Empty];
        var stratagem = new PackStratagem
        {
            Name = problems.Text(dto.Name, 120, field, $"{what}: name") ?? string.Empty,
            Type = problems.Text(dto.Type, 60, field, $"{what}: type"),
            Cp = problems.Text(dto.Cp, 16, field, $"{what}: CP"),
            Detachment = problems.Text(dto.Detachment, 200, field, $"{what}: detachment"),
            Phases = problems.Words(phases, DatasheetMapper.MaxPhase, MaxTags, field, $"{what}: phase", "phases"),
            Turn = Choice(dto.Turn, TurnNames, problems, field, $"{what}: turn", "yours, opponents or either"),
            Limit = Choice(dto.Limit, LimitNames, problems, field, $"{what}: limit", "phase, turn, round or battle"),
            When = problems.Text(dto.When, 600, field, $"{what}: when"),
            Target = problems.Text(dto.Target, 600, field, $"{what}: target"),
            Effect = problems.Text(dto.Effect, 3000, field, $"{what}: effect"),
            Restrictions = problems.Text(dto.Restrictions, 600, field, $"{what}: restrictions"),
            GameModes = Modes(dto.GameModes, problems, field, what),
            Source = SourceOf(dto.Source, problems, field, what),
        };
        return stratagem.Name.Length > 0 || stratagem.Effect is not null ? stratagem : null;
    }

    private static PackEnhancement? EnhancementOf(PackEnhancementDto dto, PackProblems problems)
    {
        const string field = "enhancements";
        var what = $"Enhancement \"{Short(dto.Name)}\"";
        var enhancement = new PackEnhancement
        {
            Name = problems.Text(dto.Name, 120, field, $"{what}: name") ?? string.Empty,
            Points = dto.Points,
            Detachment = problems.Text(dto.Detachment, 200, field, $"{what}: detachment"),
            Bearer = problems.Text(dto.Bearer, 300, field, $"{what}: bearer"),
            BearerKeywords = problems.Words(dto.BearerKeywords, 60, MaxTags, field, $"{what}: bearer keyword", "bearer keywords"),
            Effect = problems.Text(dto.Effect, 3000, field, $"{what}: effect"),
            Upgrade = dto.Upgrade,
            GameModes = Modes(dto.GameModes, problems, field, what),
            Source = SourceOf(dto.Source, problems, field, what),
        };
        return enhancement.Name.Length > 0 || enhancement.Effect is not null ? enhancement : null;
    }

    private static PackDetachment? DetachmentOf(PackDetachmentDto dto, PackProblems problems)
    {
        const string field = "detachments";
        var what = $"Detachment \"{Short(dto.Name)}\"";
        var name = problems.Text(dto.Name, 200, field, $"{what}: name");
        var detachment = new PackDetachment
        {
            Name = name ?? string.Empty,
            Points = dto.Points,
            Tags = problems.Words(dto.Tags, 60, MaxTags, field, $"{what}: tag", "tags"),
            CantCombineWith = problems.Words(dto.CantCombineWith, 200, MaxTags, field, $"{what}: can't combine with", "names it can't combine with"),
            GameModes = Modes(dto.GameModes, problems, field, what),
            Note = problems.Text(dto.Note, 1000, field, $"{what}: note"),
            Source = SourceOf(dto.Source, problems, field, what),
        };
        return name is null ? null : detachment;
    }

    private static ChecklistLine? ChecklistLineOf(ChecklistLineDto dto, PackProblems problems)
    {
        const string field = "checklist";
        var what = $"Checklist line \"{Short(dto.Text)}\"";
        var text = problems.Text(dto.Text, 300, field, what);
        var line = new ChecklistLine
        {
            Phase = problems.Text(dto.Phase, DatasheetMapper.MaxPhase, field, $"{what}: phase") ?? "Any",
            Text = text ?? string.Empty,
            Detachment = problems.Text(dto.Detachment, 200, field, $"{what}: detachment"),
            GameModes = Modes(dto.GameModes, problems, field, what),
        };
        return text is null ? null : line;
    }

    private static List<string> Modes(IEnumerable<string>? modes, PackProblems problems, string field, string what) =>
        problems.Words(modes, 40, MaxGameModes, field, $"{what}: game mode", "game modes");

    private static PackSource? SourceOf(SourceDto? dto, PackProblems problems, string field, string what)
    {
        if (dto is null)
        {
            return null;
        }
        var url = problems.Text(dto.Url, 500, field, $"{what}: source URL");
        if (url is not null && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
        {
            problems.Add(field, $"{what}: the source URL must start with http:// or https://.");
        }
        var source = new PackSource
        {
            Name = problems.Text(dto.Name, 120, field, $"{what}: source name"),
            Url = url,
            Retrieved = dto.Retrieved,
            Version = problems.Text(dto.Version, 120, field, $"{what}: source version"),
        };
        return source.Name is null && source.Url is null && source.Retrieved is null && source.Version is null ? null : source;
    }

    // Accepted spellings, by key, of each stored value.
    private static readonly Dictionary<string, string> TurnNames = Names(
        (StratagemTurn.Yours, ["yours", "your", "your turn", "own turn"]),
        (StratagemTurn.Opponents, ["opponents", "opponent", "opponent's", "opponent's turn", "opponents turn", "their turn"]),
        (StratagemTurn.Either, ["either", "either player's turn", "either turn", "any", "both", "any turn"]));

    private static readonly Dictionary<string, string> LimitNames = Names(
        (StratagemLimit.Phase, ["phase", "once per phase"]),
        (StratagemLimit.Turn, ["turn", "once per turn"]),
        (StratagemLimit.Round, ["round", "battle round", "once per round", "once per battle round"]),
        (StratagemLimit.Battle, ["battle", "once per battle", "game", "once per game"]));

    private static readonly Dictionary<string, string> UseNames = Names(
        (PackRuleUse.Sheet, ["sheet", "play", "reference sheet"]),
        (PackRuleUse.Building, ["building", "army building", "list building", "army construction"]));

    private static Dictionary<string, string> Names(params (string Value, string[] Spellings)[] values) =>
        values.SelectMany(v => v.Spellings.Select(s => (Key: PackNames.Key(s), v.Value))).ToDictionary(x => x.Key, x => x.Value);

    private static string? Choice(string? value, Dictionary<string, string> names, PackProblems problems, string field, string what, string allowed)
    {
        var key = PackNames.Key(value);
        if (key.Length == 0)
        {
            return null;
        }
        if (names.TryGetValue(key, out var stored))
        {
            return stored;
        }
        problems.Add(field, $"{what} \"{value!.Trim()}\" isn't one of {allowed}.");
        return null;
    }

    // A name short enough to quote in an error.
    private static string Short(string? text)
    {
        var t = text?.Trim() ?? string.Empty;
        return t.Length <= 40 ? t : $"{t[..40]}...";
    }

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

    private static async Task<Dictionary<Guid, int>> PackUses(BattleLibraryDbContext db, Guid userId, CancellationToken ct)
    {
        var sets = await db.ArmyLists.Where(l => l.UserId == userId).Select(l => l.RulesPackIds).ToListAsync(ct);
        return sets.SelectMany(s => s.Distinct()).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
    }

    private static Task<int> PackUseCount(BattleLibraryDbContext db, Guid userId, Guid packId, CancellationToken ct) =>
        db.ArmyLists.CountAsync(l => l.UserId == userId && l.RulesPackIds.Contains(packId), ct);

    internal static RulesPackDto PackToDto(RulesPack p, int listCount) => new(
        p.Id, p.GameSystemKey, p.Name, p.Legend,
        [.. p.Rules.Select(RuleToDto)],
        [.. p.Stratagems.Select(StratagemToDto)],
        [.. p.Checklist.Select(c => new ChecklistLineDto(c.Phase, c.Text, c.Detachment, c.GameModes))],
        p.LookupKeywords,
        listCount,
        p.UpdatedAt,
        PackCheck.DetachmentUses([p]),
        SourceToDto(p.Source),
        [.. p.Detachments.Select(d => new PackDetachmentDto(d.Name, d.Points, d.Tags, d.CantCombineWith, d.GameModes, d.Note, SourceToDto(d.Source)))],
        [.. p.Enhancements.Select(e => new PackEnhancementDto(
            e.Name, e.Points, e.Detachment, e.Bearer, e.BearerKeywords, e.Effect, e.Upgrade, e.GameModes, SourceToDto(e.Source)))]);

    internal static PackRuleDto RuleToDto(PackRule r) => new(
        r.Name, r.Kind, r.Detachment, r.Summary, r.Phase, r.Text, r.Steps, r.Columns,
        [.. r.Rows.Select(x => (IReadOnlyList<string>)x.Cells)], r.Note, r.Usage, r.Use, r.GameModes, SourceToDto(r.Source));

    internal static StratagemDto StratagemToDto(PackStratagem s) => new(
        s.Name, s.Type, s.Cp, s.Detachment, s.Phases.FirstOrDefault(), s.When, s.Target, s.Effect,
        s.Phases, s.Turn, s.Limit, s.Restrictions, s.GameModes, SourceToDto(s.Source));

    private static SourceDto? SourceToDto(PackSource? s) => s is null ? null : new(s.Name, s.Url, s.Retrieved, s.Version);
}
