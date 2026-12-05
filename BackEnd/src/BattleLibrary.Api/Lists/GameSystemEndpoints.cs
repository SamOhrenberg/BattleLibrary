using BattleLibrary.Api.Admin;
using BattleLibrary.Domain.Lists;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Lists;

public sealed record WeaponTypeDto(string Name, IReadOnlyList<string>? Columns = null);

public sealed record BattleSizeDto(string Name, int Points);

// The same shape is read and written; Key is ignored on write.
public sealed record GameSystemDto(
    string Key,
    string Name,
    int SortOrder,
    IReadOnlyList<string>? UnitStats,
    IReadOnlyList<WeaponTypeDto>? WeaponTypes,
    IReadOnlyList<string>? Phases,
    bool PerPlayerTurns,
    int Rounds,
    string? UnitLabel,
    string? UnitsLabel,
    string? EnhancementLabel,
    string? EnhancementsLabel,
    string? DetachmentLabel,
    bool UsesPoints = true,
    IReadOnlyList<BattleSizeDto>? BattleSizes = null);

// Game systems: everyone reads them, the instance admin defines them.
public static class GameSystemEndpoints
{
    private const int MaxSystems = 100;
    private const int MaxName = 60;
    private const int MaxStats = 20;
    private const int MaxLabel = 12;
    private const int MaxWeaponTypes = 6;
    private const int MaxTypeName = 30;
    private const int MaxPhases = 12;
    private const int MaxPhaseName = 30;
    private const int MaxRounds = 20;
    private const int MaxFieldName = 30;
    private const int MaxBattleSizes = 8;
    private const int MaxSizeName = 40;
    private const int MaxPoints = 100_000;

    public static void MapGameSystemEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/game-systems", GetAll);

        var admin = routes.MapGroup("/api/admin/game-systems").RequireAuthorization().AddEndpointFilter<AdminUserFilter>();
        admin.MapPost("", Create);
        admin.MapPut("/{key}", Update);
        admin.MapDelete("/{key}", Delete);
    }

    // The system with this key, or Other when the key is unknown or blank.
    internal static async Task<GameSystem?> Resolve(BattleLibraryDbContext db, string? key, CancellationToken ct)
    {
        var k = key?.Trim().ToLowerInvariant() ?? string.Empty;
        return await db.GameSystems.FirstOrDefaultAsync(s => s.Key == k, ct)
            ?? await db.GameSystems.FirstOrDefaultAsync(s => s.Key == GameSystems.Other, ct);
    }

    // A known key, or Other.
    internal static async Task<string> NormalizeKey(BattleLibraryDbContext db, string? key, CancellationToken ct) =>
        (await Resolve(db, key, ct))?.Key ?? GameSystems.Other;

    internal static async Task<IResult> GetAll(BattleLibraryDbContext db, CancellationToken ct)
    {
        var systems = await db.GameSystems.OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(ct);
        return Results.Ok(systems.Select(ToDto));
    }

    private static async Task<IResult> Create(GameSystemDto request, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (await db.GameSystems.CountAsync(ct) >= MaxSystems)
        {
            return Problem("name", $"An instance can have at most {MaxSystems} game systems.");
        }
        var system = new GameSystem();
        if (await Apply(db, system, request, ct) is { } problem)
        {
            return problem;
        }

        // The key comes from the first name and never changes, so references stay valid.
        var baseKey = GameSystems.Slug(system.Name);
        var key = baseKey;
        for (var n = 2; await db.GameSystems.AnyAsync(s => s.Key == key, ct); n++)
        {
            key = $"{baseKey}-{n}";
        }
        system.Key = key;
        db.GameSystems.Add(system);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/game-systems/{system.Key}", ToDto(system));
    }

    private static async Task<IResult> Update(string key, GameSystemDto request, BattleLibraryDbContext db, CancellationToken ct)
    {
        var system = await db.GameSystems.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (system is null)
        {
            return Results.NotFound();
        }
        if (await Apply(db, system, request, ct) is { } problem)
        {
            return problem;
        }
        system.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(system));
    }

    // Only an unused system can go; Other is the fallback and always stays.
    private static async Task<IResult> Delete(string key, BattleLibraryDbContext db, CancellationToken ct)
    {
        var system = await db.GameSystems.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (system is null)
        {
            return Results.NotFound();
        }
        if (system.Key == GameSystems.Other)
        {
            return Results.Conflict(new { error = "Other is the fallback system and can't be deleted." });
        }
        var used = await db.ArmyLists.CountAsync(l => l.GameSystemKey == key, ct)
            + await db.LoadoutPresets.CountAsync(p => p.GameSystemKey == key, ct)
            + await db.Games.CountAsync(g => g.GameSystemKey == key, ct)
            + await db.GameSessions.CountAsync(s => s.GameSystemKey == key, ct);
        if (used > 0)
        {
            return Results.Conflict(new { error = $"{system.Name} is used by {used} lists, presets or games, so it can't be deleted." });
        }
        db.GameSystems.Remove(system);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult?> Apply(BattleLibraryDbContext db, GameSystem system, GameSystemDto request, CancellationToken ct)
    {
        var name = Clip(request.Name, MaxName);
        if (name is null)
        {
            return Problem("name", "Give the game system a name.");
        }
        if (await db.GameSystems.AnyAsync(s => s.Id != system.Id && s.Name.ToLower() == name.ToLower(), ct))
        {
            return Problem("name", $"There is already a game system called {name}.");
        }
        if (request.Rounds is < 1 or > MaxRounds)
        {
            return Problem("rounds", $"Rounds must be between 1 and {MaxRounds}.");
        }
        if (request.BattleSizes?.Any(b => b.Points is < 1 or > MaxPoints) == true)
        {
            return Problem("battleSizes", $"Battle size points must be between 1 and {MaxPoints}.");
        }

        system.Name = name;
        system.SortOrder = request.SortOrder;
        system.UnitStats = Labels(request.UnitStats, MaxStats, MaxLabel);
        system.WeaponTypes = [.. (request.WeaponTypes ?? [])
            .Select(w => new WeaponType { Name = Clip(w.Name, MaxTypeName) ?? string.Empty, Columns = Labels(w.Columns, MaxStats, MaxLabel) })
            .Where(w => w.Name.Length > 0)
            .DistinctBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxWeaponTypes)];
        system.Phases = Labels(request.Phases, MaxPhases, MaxPhaseName);
        system.PerPlayerTurns = request.PerPlayerTurns && system.Phases.Count > 0;
        system.Rounds = request.Rounds;
        system.UsesPoints = request.UsesPoints;
        system.BattleSizes = !request.UsesPoints ? [] : [.. (request.BattleSizes ?? [])
            .Select(b => new BattleSize { Name = Clip(b.Name, MaxSizeName) ?? string.Empty, Points = b.Points })
            .Where(b => b.Name.Length > 0)
            .DistinctBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxBattleSizes)];
        system.UnitLabel = Clip(request.UnitLabel, MaxFieldName) ?? "Unit";
        system.UnitsLabel = Clip(request.UnitsLabel, MaxFieldName) ?? "Units";
        system.EnhancementLabel = Clip(request.EnhancementLabel, MaxFieldName) ?? "Enhancement";
        system.EnhancementsLabel = Clip(request.EnhancementsLabel, MaxFieldName) ?? "Enhancements";
        system.DetachmentLabel = Clip(request.DetachmentLabel, MaxFieldName) ?? "Detachment";
        return null;
    }

    private static List<string> Labels(IReadOnlyList<string>? values, int max, int length) =>
        [.. (values ?? [])
            .Select(v => Clip(v, length))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(max)];

    internal static GameSystemDto ToDto(GameSystem s) => new(
        s.Key, s.Name, s.SortOrder, s.UnitStats,
        [.. s.WeaponTypes.Select(w => new WeaponTypeDto(w.Name, w.Columns))],
        s.Phases, s.PerPlayerTurns, s.Rounds,
        s.UnitLabel, s.UnitsLabel, s.EnhancementLabel, s.EnhancementsLabel, s.DetachmentLabel,
        s.UsesPoints, [.. s.BattleSizes.Select(b => new BattleSizeDto(b.Name, b.Points))]);

    private static string? Clip(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static IResult Problem(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
