using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using BattleLibrary.Api.Games;
using BattleLibrary.Api.Lists;
using BattleLibrary.Api.Social;
using BattleLibrary.Domain.Games;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace BattleLibrary.Api.Mcp;

// Read-only MCP tools. Each wraps an existing endpoint handler, so ownership and
// profile-visibility rules match the app exactly. Every list a tool shows is
// marked AI read.
[McpServerToolType]
public sealed class BattleLibraryTools
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [McpServerTool(Name = "get_my_account", Title = "My account", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The signed-in player's username, profile visibility, bio, and how many lists, logged games, and friends they have.")]
    public static async Task<string> GetMyAccount(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct)
    {
        var userId = UserId(context);
        var account = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Username,
                Visibility = u.Profile.Visibility.ToString(),
                u.Profile.Bio,
                MemberSince = u.CreatedAt,
                ArmyLists = db.ArmyLists.Count(l => l.UserId == userId),
                GamesLogged = db.Games.Count(g => g.UserId == userId),
                Friends = db.Friendships.Count(f =>
                    f.Status == Domain.Social.FriendshipStatus.Accepted
                    && (f.RequesterId == userId || f.AddresseeId == userId)),
            })
            .FirstOrDefaultAsync(ct);
        return account is null ? throw new McpException("Account not found.") : Serialize(account);
    }

    [McpServerTool(Name = "list_army_lists", Title = "List my army lists", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Summaries of the player's army lists, most recently edited first: id, name, game system, faction, points total vs limit, unit count. Use get_army_list for the full contents.")]
    public static async Task<string> ListArmyLists(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct)
    {
        var lists = ((IEnumerable<ArmyListSummaryDto>)Value(await ListEndpoints.GetLists(Principal(context), db, ct))!).ToList();
        await MarkReadAsync(db, lists.Select(l => l.Id), ct);
        return Serialize(lists.Select(l => l with { AiRead = true }));
    }

    [McpServerTool(Name = "get_army_list", Title = "Get an army list", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Full contents of one of the player's army lists: faction, detachments (name, points and rules), notes, sections, and every unit as the player wrote it (points, model count, wargear, enhancements, notes, warlord flag, attachment, cost, and an optional datasheet with stats, weapons, abilities and keywords). All fields are free text typed by the player; list_game_systems explains the game system key.")]
    public static async Task<string> GetArmyList(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id, from list_army_lists.")] Guid listId,
        CancellationToken ct)
    {
        var list = (ArmyListDto)Value(await ListEndpoints.GetList(listId, Principal(context), db, ct))!;
        await MarkReadAsync(db, [list.Id], ct);
        return Serialize(list with { AiRead = true });
    }

    [McpServerTool(Name = "list_rules_packs", Title = "List my rules packs", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The player's rules packs: their own notes on an army's rules for one game system (army and detachment rules, stratagems, enhancements, detachments, turn checklist lines and quick lookup keywords), which their lists pick for the printed reference sheet. Each comes with its full contents and how many lists use it. An army list's rulesPackIds name the packs it uses, in priority order; rulesPackId is the first.")]
    public static async Task<string> ListRulesPacks(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("Only packs for this game system key, from list_game_systems.")] string? gameSystemKey = null,
        CancellationToken ct = default) =>
        Unwrap(await ListEndpoints.GetRulesPacks(gameSystemKey, Principal(context), db, ct));

    [McpServerTool(Name = "get_rules_pack", Title = "Get a rules pack", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("One of the player's rules packs in full: source, declared detachments, rules (kind, name, detachment, summary, usage, use, phase, text, steps, " +
        "table columns and rows, note, game modes, source), stratagems (name, type, CP, detachment, phases, turn, limit, when, target, effect, restrictions, game modes, " +
        "source), enhancements (name, points, detachment, bearer, bearer keywords, effect, upgrade, game modes, source), checklist lines, lookup keywords and legend. " +
        "detachmentsUsed lists every detachment name it declares or its items use, with how many of each. Give a detachment to see only its items and those for every list.")]
    public static async Task<string> GetRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id, from list_rules_packs or an army list's rulesPackId.")] Guid packId,
        [Description("Only rules and stratagems for this detachment, plus those for every list. Matched ignoring case, spacing and curly quotes.")] string? detachment = null,
        CancellationToken ct = default)
    {
        var pack = (RulesPackDto)Value(await ListEndpoints.GetRulesPack(packId, Principal(context), db, ct))!;
        if (string.IsNullOrWhiteSpace(detachment))
        {
            return Serialize(pack);
        }
        bool Shown(string? d) => PackNames.Key(d).Length == 0 || PackNames.Same(d, detachment);
        return Serialize(pack with
        {
            Rules = [.. pack.Rules.Where(r => Shown(r.Detachment))],
            Stratagems = [.. pack.Stratagems.Where(s => Shown(s.Detachment))],
            Enhancements = [.. (pack.Enhancements ?? []).Where(e => Shown(e.Detachment))],
            Checklist = [.. pack.Checklist.Where(c => Shown(c.Detachment))],
        });
    }

    [McpServerTool(Name = "check_rules_pack", Title = "Check a list's detachments against its rules pack", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Compares an army list with its rules packs, matching names ignoring case, spacing and curly quotes. Nothing here blocks anything; each warning " +
        "has a kind, a subject, an optional suggestion and a message. Kinds: list-only (the list takes a detachment its packs have nothing for), pack-only (pack " +
        "items for a detachment this list doesn't take; normal when a pack serves several lists), spelling (two names a typo apart), duplicate (the same item in " +
        "two packs; the first pack's prints), undeclared (an item names a detachment the packs don't declare), cant-combine, detachment-points, " +
        "enhancement-detachment, enhancement-points, enhancement-bearer (a unit's enhancement against the pack's), ability-missing (an ability taking its text " +
        "from the pack names no pack rule) and could-reference (an ability repeats a pack rule word for word).")]
    public static async Task<string> CheckRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id, from list_army_lists.")] Guid listId,
        CancellationToken ct = default)
    {
        var check = (RulesPackCheckDto)Value(await ListEndpoints.CheckRulesPack(listId, Principal(context), db, ct))!;
        await MarkReadAsync(db, [check.ListId], ct);
        return Serialize(check);
    }

    [McpServerTool(Name = "list_game_systems", Title = "List game systems", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The game systems defined on this instance, which every list and game names by key: display name, unit stat columns, weapon types and their columns, battle sizes and their points caps, whether games use points, round phases and count, and the labels the system uses (e.g. Operative for Unit).")]
    public static async Task<string> ListGameSystems(BattleLibraryDbContext db, CancellationToken ct) =>
        Unwrap(await GameSystemEndpoints.GetAll(db, ct));

    [McpServerTool(Name = "list_games", Title = "List my logged games", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The player's logged game history, newest first: date, game system, result (Win/Loss/Draw), opponent, factions, scores, linked list, and notes.")]
    public static async Task<string> ListGames(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct) =>
        Unwrap(await GameEndpoints.GetGames(Principal(context), db, ct));

    [McpServerTool(Name = "get_game", Title = "Get a logged game", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("One logged game by id.")]
    public static async Task<string> GetGame(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The game id, from list_games.")] Guid gameId,
        CancellationToken ct) =>
        Unwrap(await GameEndpoints.GetGame(gameId, Principal(context), db, ct));

    [McpServerTool(Name = "get_game_stats", Title = "My win/loss stats", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Win/loss/draw record across logged games: overall, and broken down by opponent, by the faction the player used, by opposing faction, and by game system.")]
    public static async Task<string> GetGameStats(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct)
    {
        var userId = UserId(context);
        var games = await db.Games
            .Where(g => g.UserId == userId)
            .Select(g => new { g.Result, g.OpponentName, g.PlayerFactionName, g.OpponentFactionName, g.GameSystemKey })
            .ToListAsync(ct);

        static List<ResultRecord> Breakdown(IEnumerable<(string? Key, GameResult Result)> rows) =>
            rows.GroupBy(r => string.IsNullOrWhiteSpace(r.Key) ? "(unknown)" : r.Key!)
                .Select(g => Record(g.Key, g.Select(r => r.Result).ToList()))
                .OrderByDescending(r => r.Games)
                .ToList();

        return Serialize(new
        {
            Overall = Record("all", games.Select(g => g.Result).ToList()),
            ByOpponent = Breakdown(games.Select(g => ((string?)g.OpponentName, g.Result))),
            ByMyFaction = Breakdown(games.Select(g => (g.PlayerFactionName, g.Result))),
            ByOpponentFaction = Breakdown(games.Select(g => (g.OpponentFactionName, g.Result))),
            ByGameSystem = Breakdown(games.Select(g => ((string?)g.GameSystemKey, g.Result))),
        });
    }

    [McpServerTool(Name = "list_live_games", Title = "List my live games", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Live multiplayer game sessions the player is invited to or playing in (setup or in progress).")]
    public static async Task<string> ListLiveGames(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct) =>
        Unwrap(await GameSessionEndpoints.MySessions(Principal(context), db, ct));

    [McpServerTool(Name = "get_live_game", Title = "Get a live game", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Full state of a live game session the player is part of: current round, each player's score by round (primary and secondaries), command points, logged stratagems, and every unit's remaining models.")]
    public static async Task<string> GetLiveGame(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The session id, from list_live_games or a logged game's gameSessionId.")] Guid sessionId,
        CancellationToken ct)
    {
        // Units in a live game are copied from each player's list.
        var session = (SessionDto)Value(await GameSessionEndpoints.Get(sessionId, Principal(context), db, ct))!;
        await MarkReadAsync(db, session.Participants.Select(p => p.ArmyListId).OfType<Guid>(), ct);
        return Serialize(session);
    }

    [McpServerTool(Name = "list_friends", Title = "List my friends", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("The player's friends, plus pending incoming and outgoing friend requests.")]
    public static async Task<string> ListFriends(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db, CancellationToken ct)
    {
        var principal = Principal(context);
        var friends = Value(await SocialEndpoints.GetFriends(principal, db, ct));
        var requests = Value(await SocialEndpoints.GetRequests(principal, db, ct));
        return Serialize(new { friends, requests });
    }

    [McpServerTool(Name = "get_player_profile", Title = "Get a player's profile", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("A player's profile by username. Lists are included only when the profile is public, the player is a friend, or it is the signed-in player.")]
    public static async Task<string> GetPlayerProfile(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("Exact username (case-insensitive).")] string username,
        CancellationToken ct)
    {
        var profile = (PublicProfileDto)Value(await SocialEndpoints.GetPublicProfile(username, Principal(context), db, ct))!;
        await MarkReadAsync(db, profile.Lists.Select(l => l.Id), ct);
        return Serialize(profile with { Lists = [.. profile.Lists.Select(l => l with { AiRead = true })] });
    }

    [McpServerTool(Name = "search_players", Title = "Search players", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Find other players whose username contains the text (up to 20), with the friendship status for each.")]
    public static async Task<string> SearchPlayers(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("Part of a username.")] string query,
        CancellationToken ct) =>
        Unwrap(await SocialEndpoints.SearchUsers(query, Principal(context), db, ct));

    // Marks lists as AI read for good, without touching UpdatedAt.
    private static async Task MarkReadAsync(BattleLibraryDbContext db, IEnumerable<Guid> listIds, CancellationToken ct)
    {
        var ids = listIds.Distinct().ToList();
        if (ids.Count > 0)
        {
            await db.ArmyLists
                .Where(l => ids.Contains(l.Id) && !l.AiRead)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.AiRead, true), ct);
        }
    }

    private sealed record ResultRecord(string Key, int Games, int Wins, int Losses, int Draws, double WinRate);

    private static ResultRecord Record(string key, IReadOnlyList<GameResult> results)
    {
        var wins = results.Count(r => r == GameResult.Win);
        var total = results.Count;
        return new ResultRecord(
            key, total, wins,
            results.Count(r => r == GameResult.Loss),
            results.Count(r => r == GameResult.Draw),
            total == 0 ? 0 : Math.Round(wins * 100.0 / total, 1));
    }

    internal static ClaimsPrincipal Principal(RequestContext<CallToolRequestParams> context) =>
        context.User ?? throw new McpException("Not signed in.");

    private static Guid UserId(RequestContext<CallToolRequestParams> context) =>
        Guid.TryParse(Principal(context).FindFirstValue("sub"), out var id) ? id : throw new McpException("Not signed in.");

    internal static string Unwrap(IResult result) => Serialize(Value(result));

    // Turns an endpoint result into its payload, or a tool error for 4xx/5xx.
    internal static object? Value(IResult result)
    {
        var status = (result as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK;
        var value = (result as IValueHttpResult)?.Value;
        if (status < 400)
        {
            return value;
        }
        throw new McpException(status switch
        {
            StatusCodes.Status404NotFound => "Not found, or not visible to you.",
            StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden => "Not allowed.",
            _ when value is HttpValidationProblemDetails v => string.Join(" ", v.Errors.SelectMany(e => e.Value)),
            _ when value is ProblemDetails p => p.Detail ?? p.Title ?? "Request failed.",
            _ => $"Request failed ({status}).",
        });
    }

    internal static string Serialize(object? value) => JsonSerializer.Serialize(value, Json);
}
