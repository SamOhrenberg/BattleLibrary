using System.Security.Claims;
using BattleLibrary.Api.Lists;
using BattleLibrary.Domain.Accounts;
using BattleLibrary.Domain.Games;
using BattleLibrary.Domain.Lists;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Games;

public static class GameSessionEndpoints
{
    // A sanity cap only; the host decides how many players a game has.
    private const int MaxParticipants = 50;
    private const int MaxGuestName = 60;
    private const int MaxUnits = 100;
    private const int MaxUnitName = 100;
    private const int MaxModels = 999;
    private const int MaxFaction = 200;
    private const int MaxMission = 120;
    private const int MaxScoreLines = 8;
    private const int MaxWounds = 999;
    private const int MaxLineScore = 999;
    private const int MaxStatuses = 6;
    private const int MaxStatusName = 30;

    public static RouteGroupBuilder MapGameSessionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/game-sessions").RequireAuthorization();

        group.MapGet("", MySessions);
        group.MapPost("", Create);
        group.MapGet("/{id:guid}", Get);
        group.MapPost("/{id:guid}/invite", Invite);
        group.MapPost("/{id:guid}/guests", AddGuest);
        group.MapPost("/{id:guid}/respond", Respond);
        group.MapPost("/{id:guid}/list", SetList);
        group.MapPost("/{id:guid}/leave", Leave);
        group.MapDelete("/{id:guid}/participants/{participantId:guid}", RemoveParticipant);
        group.MapPost("/{id:guid}/start", Start);
        group.MapPost("/{id:guid}/advance", Advance);
        group.MapPost("/{id:guid}/step", Step);
        group.MapPut("/{id:guid}/options", SetOptions);
        group.MapPut("/{id:guid}/rounds/{round:int}", SetRound);
        group.MapPut("/{id:guid}/units/{unitId:guid}", UpdateUnit);
        group.MapPut("/{id:guid}/units/{unitId:guid}/attach", AttachUnit);
        group.MapPost("/{id:guid}/actions", LogAction);
        group.MapPut("/{id:guid}/actions/{actionId:guid}", UpdateAction);
        group.MapDelete("/{id:guid}/actions/{actionId:guid}", DeleteAction);
        group.MapPut("/{id:guid}/bonuses", SetBonuses);
        group.MapPost("/{id:guid}/units", AddUnit);
        group.MapDelete("/{id:guid}/units/{unitId:guid}", RemoveUnit);
        group.MapPut("/{id:guid}/faction", SetFaction);
        group.MapPut("/{id:guid}/mission", SetMission);
        group.MapPost("/{id:guid}/finish", Finish);

        return group;
    }

    internal static async Task<IResult> MySessions(ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var sessions = await db.GameSessions
            .Include(s => s.Participants)
            .Where(s => (s.Status == GameSessionStatus.Setup || s.Status == GameSessionStatus.Active)
                && s.Participants.Any(p => p.UserId == me
                    && (p.Status == ParticipantStatus.Invited || p.Status == ParticipantStatus.Accepted)))
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        var summaries = sessions.Select(s =>
        {
            var mine = s.Participants.First(p => p.UserId == me);
            var active = s.Participants.Count(p => p.Status is ParticipantStatus.Invited or ParticipantStatus.Accepted);
            return new SessionSummaryDto(s.Id, s.Name, s.GameSystemKey, s.PointsLimit, s.Status.ToString(),
                s.CurrentRound, s.CreatedByUserId == me, mine.Status.ToString(), active, s.CreatedAt);
        });
        return Results.Ok(summaries);
    }

    private static async Task<IResult> Create(
        CreateSessionRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var name = request.Name?.Trim();
        if (name is { Length: > 120 })
        {
            return Problem("name", "Name must be 120 characters or fewer.");
        }
        if (request.PointsLimit is < 0)
        {
            return Problem("pointsLimit", "Points limit cannot be negative.");
        }

        var system = string.IsNullOrWhiteSpace(request.GameSystemKey)
            ? null
            : await GameSystemEndpoints.Resolve(db, request.GameSystemKey, ct);

        // One of the system's battle sizes sets the points cap; a custom game
        // keeps the raw limit, and a system without points has neither.
        var sizeName = string.IsNullOrWhiteSpace(request.BattleSize) ? null : request.BattleSize.Trim();
        var size = sizeName is null
            ? null
            : system?.BattleSizes.FirstOrDefault(b => string.Equals(b.Name, sizeName, StringComparison.OrdinalIgnoreCase));
        if (sizeName is not null && (size is null || system?.UsesPoints == false))
        {
            return Problem("battleSize", "Unknown battle size.");
        }
        var usesPoints = system?.UsesPoints ?? true;
        var pointsLimit = !usesPoints ? null : size?.Points ?? request.PointsLimit;

        var session = new GameSession
        {
            CreatedByUserId = me,
            Name = string.IsNullOrWhiteSpace(name) ? null : name,
            BattleSize = size?.Name,
            PointsLimit = pointsLimit,
            StartingCp = Math.Max(0, request.StartingCp ?? 0),
            TrackPhases = request.TrackPhases,
        };
        if (system is not null)
        {
            session.UseSystem(system);
        }
        session.Participants.Add(new GameParticipant
        {
            GameSessionId = session.Id,
            UserId = me,
            Status = ParticipantStatus.Accepted,
            Seat = 0,
        });
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        var full = await LoadTracked(db, session.Id, ct);
        return Results.Created($"/api/game-sessions/{session.Id}", ToDto(full!, me));
    }

    internal static async Task<IResult> Get(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.Participants.All(p => p.UserId != me))
        {
            return Results.NotFound();
        }
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> Invite(
        Guid id, InviteRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Setup)
        {
            return Problem("status", "Players can only be invited while the game is being set up.");
        }
        if (IsFull(session))
        {
            return Problem("participants", $"A game holds at most {MaxParticipants} players.");
        }

        var username = request.Username?.Trim() ?? string.Empty;
        var key = UserKeys.Username(username);
        var target = await db.Users
            .Where(u => u.Username.ToLower() == key)
            .OrderByDescending(u => u.Username == username)
            .FirstOrDefaultAsync(ct);
        if (target is null)
        {
            return Results.NotFound(new { error = "No user with that username." });
        }

        var existing = session.Participants.FirstOrDefault(p => p.UserId == target.Id);
        if (existing is { Status: ParticipantStatus.Invited or ParticipantStatus.Accepted })
        {
            return Results.Conflict(new { error = "That player is already in the game." });
        }
        if (existing is not null)
        {
            // Re-invite someone who had declined or left.
            existing.Status = ParticipantStatus.Invited;
        }
        else
        {
            session.Participants.Add(new GameParticipant
            {
                GameSessionId = session.Id,
                UserId = target.Id,
                Status = ParticipantStatus.Invited,
                Seat = NextSeat(session),
            });
        }
        await db.SaveChangesAsync(ct);
        var full = await LoadTracked(db, id, ct);
        await Broadcast(hub, full!, ct);
        return Results.Ok(ToDto(full!, me));
    }

    // Host-only, during setup: seats a named player with no account. Guests join
    // already accepted and the host fills in their list and play state.
    private static async Task<IResult> AddGuest(
        Guid id, AddGuestRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Setup)
        {
            return Problem("status", "Guests can only be added while the game is being set up.");
        }
        if (IsFull(session))
        {
            return Problem("participants", $"A game holds at most {MaxParticipants} players.");
        }
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is < 1 or > MaxGuestName)
        {
            return Problem("name", $"A guest name (1-{MaxGuestName} characters) is required.");
        }
        if (session.Participants.Any(p => IsSeated(p)
            && string.Equals(p.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Conflict(new { error = "A player with that name is already in the game." });
        }

        session.Participants.Add(new GameParticipant
        {
            GameSessionId = session.Id,
            GuestName = name,
            FactionName = Clip(request.FactionName, MaxFaction),
            Status = ParticipantStatus.Accepted,
            Seat = NextSeat(session),
        });
        await db.SaveChangesAsync(ct);
        var full = await LoadTracked(db, id, ct);
        await Broadcast(hub, full!, ct);
        return Results.Ok(ToDto(full!, me));
    }

    private static async Task<IResult> Respond(
        Guid id, RespondRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var mine = session?.Participants.FirstOrDefault(p => p.UserId == me);
        if (session is null || mine is null)
        {
            return Results.NotFound();
        }
        if (mine.Status != ParticipantStatus.Invited)
        {
            return Problem("status", "You have no pending invite for this game.");
        }
        mine.Status = request.Accept ? ParticipantStatus.Accepted : ParticipantStatus.Declined;
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> SetList(
        Guid id, SetListRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var mine = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || mine is null)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Setup)
        {
            return Problem("status", "Lists are locked once the game starts.");
        }
        if (mine.Status != ParticipantStatus.Accepted)
        {
            return Problem("status", "Accept the invite before choosing a list.");
        }

        if (request.ListId is not { } listId)
        {
            mine.ArmyListId = null;
            mine.FactionName = null;
            mine.Units = [];
            mine.Detachments = [];
        }
        else
        {
            // Always the caller's own list, including when filling in a guest's seat.
            var list = await db.ArmyLists
                .Include(l => l.Entries)
                .FirstOrDefaultAsync(l => l.Id == listId && l.UserId == me, ct);
            if (list is null)
            {
                return Results.NotFound(new { error = "That army list was not found." });
            }
            // One unit per entry; the entry's model count is what you may bring
            // (default full, capped so you can't field more than the list).
            var units = new List<GameUnit>();
            var unitOf = new Dictionary<Guid, GameUnit>();
            var entries = list.Entries.OrderBy(e => e.SortOrder).ThenBy(e => e.CreatedAt).Take(MaxUnits).ToList();
            // Text that lives in the list's rules packs is copied in, so later pack edits leave the game alone.
            var packs = await ListEndpoints.PacksOf(db, list, ct);
            foreach (var e in entries)
            {
                var models = Math.Max(1, e.ModelCount ?? 1);
                var unit = new GameUnit
                {
                    Name = e.Name,
                    MaxModels = models,
                    StartingModels = models,
                    CurrentModels = models,
                    IsWarlord = e.IsWarlord,
                    EnhancementName = e.Enhancements.Count == 0 ? null : string.Join(", ", e.Enhancements.Select(x => x.Name)),
                    Enhancements = [.. e.Enhancements.Select(x => PackCheck.WithPackText(x, packs))],
                    Points = e.Cost,
                    Wargear = [.. (e.Wargear ?? string.Empty)
                        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                    Datasheet = PackCheck.WithPackText(e.Datasheet, packs),
                    Wounds = models == 1 ? WoundsStat(e.Datasheet) : null,
                    WoundsLeft = models == 1 ? WoundsStat(e.Datasheet) : null,
                };
                units.Add(unit);
                unitOf[e.Id] = unit;
            }
            // Leaders stay attached to their bodyguard, one level deep as in the list.
            foreach (var e in entries)
            {
                if (e.AttachedToEntryId is { } to && unitOf.TryGetValue(to, out var bodyguard)
                    && entries.First(x => x.Id == to).AttachedToEntryId is null)
                {
                    unitOf[e.Id].AttachedToUnitId = bodyguard.Id;
                }
            }
            mine.ArmyListId = list.Id;
            mine.FactionName = list.FactionName;
            mine.Units = units;
            mine.Detachments = [.. list.Detachments.Select(d => d.Copy())];
            if (session.GameSystemKey.Length == 0 && list.GameSystemKey != GameSystems.Other)
            {
                session.UseSystem(await db.GameSystems.FirstOrDefaultAsync(s => s.Key == list.GameSystemKey, ct));
            }
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> Leave(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var mine = session?.Participants.FirstOrDefault(p => p.UserId == me);
        if (session is null || mine is null)
        {
            return Results.NotFound();
        }

        if (session.CreatedByUserId == me)
        {
            session.Status = GameSessionStatus.Abandoned;
        }
        else
        {
            mine.Status = ParticipantStatus.Left;
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.NoContent();
    }

    // Host-only, during setup: revokes a pending invite or removes a joined player.
    private static async Task<IResult> RemoveParticipant(
        Guid id, Guid participantId, ClaimsPrincipal principal, BattleLibraryDbContext db, IHubContext<GameHub> hub,
        CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Setup)
        {
            return Problem("status", "Players can only be removed while the game is being set up.");
        }
        var target = session.Participants.FirstOrDefault(p => p.Id == participantId);
        if (target is null || target.Status is not (ParticipantStatus.Invited or ParticipantStatus.Accepted))
        {
            return Results.NotFound();
        }
        if (target.UserId == me)
        {
            return Problem("participant", "The host can't remove themselves. Cancel the game instead.");
        }

        // A guest seat has no account to keep a record for, so it is dropped outright.
        if (target.IsGuest)
        {
            db.GameParticipants.Remove(target);
        }
        else
        {
            target.Status = ParticipantStatus.Left;
        }
        await db.SaveChangesAsync(ct);
        var full = await LoadTracked(db, id, ct);
        await Broadcast(hub, full!, ct);
        return Results.Ok(ToDto(full!, me));
    }

    private static async Task<IResult> Start(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, IHubContext<GameHub> hub,
        CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Setup)
        {
            return Problem("status", "This game has already started.");
        }
        var players = session.Participants.Where(p => p.Status == ParticipantStatus.Accepted).ToList();
        if (players.Count < 2)
        {
            return Problem("participants", "At least two players must accept before starting.");
        }
        if (!players.Any(p => p.Id == session.FirstParticipantId))
        {
            return Problem("firstParticipantId", "Choose who goes first.");
        }

        // Picks up any edits to the system made while the game was being set up.
        if (session.GameSystemKey.Length > 0)
        {
            session.UseSystem(await GameSystemEndpoints.Resolve(db, session.GameSystemKey, ct));
        }

        // Lists are optional: a player without one adds units as they play.
        session.Status = GameSessionStatus.Active;
        session.CurrentRound = 1;
        session.CurrentTurn = 0;
        session.CurrentPhase = 0;
        session.StartedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> Advance(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "The game is not in progress.");
        }
        // The round cap is the system's standard length; past it the host must
        // Finish rather than advance. (Ending early is always done via Finish.)
        var cap = session.MaxRounds;
        if (session.CurrentRound >= cap)
        {
            return Problem("round", $"This game runs to {cap} rounds. Finish the game to end it.");
        }
        session.CurrentRound += 1;
        session.CurrentTurn = 0;
        session.CurrentPhase = 0;
        ClearStatuses(session);
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Host-only: moves one phase (or one player turn, when phases aren't tracked)
    // forward or back within the current round. Moving past its end is done with Advance.
    private static async Task<IResult> Step(
        Guid id, StepRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "The game is not in progress.");
        }
        var structure = GamePhases.For(session);
        if (structure.Phases.Count == 0 && !structure.PerPlayerTurns)
        {
            return Problem("phase", "This game is tracked by round only.");
        }
        var at = new PhasePosition(session.CurrentTurn, session.CurrentPhase);
        if (GamePhases.Step(structure, session.TurnOrder().Count, at, request.Forward) is not { } next)
        {
            return Problem("phase", request.Forward
                ? "That was the end of the round. Start the next round instead."
                : "This is the start of the round.");
        }
        session.CurrentTurn = next.Turn;
        session.CurrentPhase = next.Phase;
        if (request.Forward && next.Turn != at.Turn)
        {
            ClearStatuses(session);
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Host-only, before or during play: who goes first and whether phases are tracked.
    // Only the fields given change.
    private static async Task<IResult> SetOptions(
        Guid id, SessionOptionsRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "This game is over.");
        }
        if (request.FirstParticipantId is { } first)
        {
            if (session.Status != GameSessionStatus.Setup)
            {
                return Problem("firstParticipantId", "Who goes first is set before the game starts.");
            }
            if (!session.Participants.Any(p => p.Id == first && p.Status == ParticipantStatus.Accepted))
            {
                return Problem("firstParticipantId", "Pick a player in this game.");
            }
            session.FirstParticipantId = first;
        }
        if (request.TrackPhases is { } track && track != session.TrackPhases)
        {
            session.TrackPhases = track;
            session.CurrentPhase = 0;
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> SetRound(
        Guid id, int round, RoundScoreRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var mine = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || mine is null)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "Scores can only be set while the game is in progress.");
        }
        if (round < 1 || round > session.CurrentRound)
        {
            return Problem("round", "That round has not been reached yet.");
        }
        // A round's primary goes below 0 only through lines that take points away.
        if ((request.PrimaryScore < 0 && request.Primaries is not { Count: > 0 })
            || (request.Turns ?? []).Any(t => t.Gained < 0 || t.Lost < 0))
        {
            return Problem("score", "Values cannot be negative.");
        }

        var record = mine.Round(round);
        if (request.Primaries is { } primaries)
        {
            record.Primaries = Lines(primaries, allowNegative: true);
        }
        record.Primaries ??= [];
        record.PrimaryScore = record.Primaries.Count > 0 ? record.Primaries.Sum(x => x.Score) : request.PrimaryScore;
        record.Secondaries = Lines(request.Secondaries ?? []);
        if (request.Turns is { } turns)
        {
            // One entry per turn, for a player in this game or the whole round.
            record.Turns = [.. turns
                .Where(t => t.TurnOf is null || session.Participants.Any(p => p.Id == t.TurnOf))
                .DistinctBy(t => t.TurnOf)
                .Where(t => t.Gained > 0 || t.Lost > 0)
                .Take(MaxParticipants + 1)
                .Select(t => new TurnCp { TurnOf = t.TurnOf, Gained = t.Gained, Lost = t.Lost })];
        }

        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> UpdateUnit(
        Guid id, Guid unitId, UpdateUnitRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var unit = session?.Participants
            .Where(p => session.CanControl(p, me))
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == unitId);
        if (session is null || unit is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        if (request.Wounds is { } wounds)
        {
            if (wounds is < 0 or > MaxWounds || (wounds > 0 && unit.StartingModels != 1))
            {
                return Problem("wounds", $"Wounds (1-{MaxWounds}) are counted for single-model units only.");
            }
            unit.Wounds = wounds == 0 ? null : wounds;
            unit.WoundsLeft = unit.Wounds is not { } max ? null
                : unit.CurrentModels == 0 ? 0
                : Math.Min(unit.WoundsLeft is > 0 and var left ? left : max, max);
        }
        if (request.Statuses is { } statuses)
        {
            unit.Statuses = [.. statuses
                .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                .Select(x => new UnitStatus { Name = Clip(x.Name, MaxStatusName)!, Clears = x.Clears })
                .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Take(MaxStatuses)];
        }

        if (session.Status == GameSessionStatus.Setup)
        {
            // During setup the player may bring fewer models than the list, never
            // more; the cap is the list count (fallback for legacy units).
            if (request.StartingModels is { } starting)
            {
                var cap = unit.MaxModels > 0 ? unit.MaxModels : 999;
                unit.StartingModels = Math.Clamp(starting, 1, cap);
                unit.CurrentModels = unit.StartingModels;
                unit.Destroyed = false;
                if (unit.StartingModels != 1)
                {
                    unit.Wounds = null;
                }
            }
            unit.WoundsLeft = unit.Wounds;
        }
        else if (session.Status == GameSessionStatus.Active)
        {
            if (request.CurrentModels is { } current)
            {
                unit.CurrentModels = Math.Clamp(current, 0, unit.StartingModels);
            }
            if (request.Destroyed is { } destroyed)
            {
                unit.Destroyed = destroyed;
                if (destroyed)
                {
                    unit.CurrentModels = 0;
                }
            }
            if (unit.Wounds is { } max)
            {
                // Wounds and the model count move together: no wounds left is no model left.
                if (request.WoundsLeft is { } left)
                {
                    unit.WoundsLeft = Math.Clamp(left, 0, max);
                    unit.CurrentModels = unit.WoundsLeft > 0 ? 1 : 0;
                }
                else if (unit.CurrentModels == 0)
                {
                    unit.WoundsLeft = 0;
                }
                else if (unit.WoundsLeft is null or 0)
                {
                    unit.WoundsLeft = max;
                }
            }
            unit.Destroyed = unit.CurrentModels == 0;
            if (unit.Destroyed)
            {
                unit.Statuses = [];
            }
        }
        else
        {
            return Problem("status", "The game is no longer editable.");
        }

        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> LogAction(
        Guid id, LogActionRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var mine = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || mine is null)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "The game is not in progress.");
        }
        if (!Enum.TryParse<GameActionKind>(request.Kind, ignoreCase: true, out var kind))
        {
            return Problem("kind", "Kind must be 'Ability' or 'Stratagem'.");
        }
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is < 1 or > 100)
        {
            return Problem("name", "A name (1-100 characters) is required.");
        }
        if (request.CpCost is < 0)
        {
            return Problem("cpCost", "CP cost cannot be negative.");
        }

        var roundNumber = request.RoundNumber is { } r && r >= 1 ? r : Math.Max(1, session.CurrentRound);
        var turnOf = roundNumber == session.CurrentRound ? session.TurnOf() : null;
        if (request.CpCost is > 0 and var cost)
        {
            mine.Round(roundNumber).Turn(turnOf).Lost += cost;
        }
        mine.Actions.Add(new GameAction
        {
            RoundNumber = roundNumber,
            Phase = roundNumber == session.CurrentRound ? CurrentPhaseName(session) : null,
            TurnOf = turnOf,
            Kind = kind,
            Name = name,
            CpCost = request.CpCost,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()[..Math.Min(request.Note.Trim().Length, 200)],
        });
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> DeleteAction(
        Guid id, Guid actionId, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var owner = session?.Participants
            .Where(p => session.CanControl(p, me))
            .FirstOrDefault(p => p.Actions.Any(a => a.Id == actionId));
        if (session is null || owner is null)
        {
            return Results.NotFound();
        }
        var action = owner.Actions.First(a => a.Id == actionId);
        if (action.CpCost is > 0 and var cost && !action.Refunded
            && owner.Rounds.FirstOrDefault(r => r.RoundNumber == action.RoundNumber)?.Turns
                .FirstOrDefault(t => t.TurnOf == action.TurnOf) is { } turn)
        {
            turn.Lost = Math.Max(0, turn.Lost - cost);
        }
        owner.Actions.Remove(action);
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Marks a logged cost refunded (or not), giving the CP back to the turn it was logged in.
    private static async Task<IResult> UpdateAction(
        Guid id, Guid actionId, UpdateActionRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var owner = session?.Participants
            .Where(p => session.CanControl(p, me))
            .FirstOrDefault(p => p.Actions.Any(a => a.Id == actionId));
        if (session is null || owner is null)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "The game is not in progress.");
        }
        var action = owner.Actions.First(a => a.Id == actionId);
        if (action.CpCost is not > 0)
        {
            return Problem("refunded", "Only a use that cost CP can be refunded.");
        }
        if (request.Refunded != action.Refunded)
        {
            var turn = owner.Round(action.RoundNumber).Turn(action.TurnOf);
            turn.Lost = Math.Max(0, turn.Lost + (request.Refunded ? -action.CpCost.Value : action.CpCost.Value));
            action.Refunded = request.Refunded;
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Points outside the rounds, such as end-of-game bonuses. Lines may go below 0 for penalties.
    private static async Task<IResult> SetBonuses(
        Guid id, SetBonusesRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var seat = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || seat is null)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "Scores can only be set while the game is in progress.");
        }
        seat.Bonuses = Lines(request.Lines ?? [], allowNegative: true);
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Adds a typed-in unit to a seat the caller controls, during setup or play.
    private static async Task<IResult> AddUnit(
        Guid id, AddUnitRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var seat = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || seat is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        if (seat.Status != ParticipantStatus.Accepted)
        {
            return Problem("status", "Accept the invite before adding units.");
        }
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is < 1 or > MaxUnitName)
        {
            return Problem("name", $"A unit name (1-{MaxUnitName} characters) is required.");
        }
        if (request.Models is < 1 or > MaxModels)
        {
            return Problem("models", $"Models must be between 1 and {MaxModels}.");
        }
        if (request.Points is < 0)
        {
            return Problem("points", "Points cannot be negative.");
        }
        if (seat.Units.Count >= MaxUnits)
        {
            return Problem("units", $"A player can field at most {MaxUnits} units.");
        }
        var models = request.Models ?? 1;
        if (request.Wounds is { } w && (w is < 1 or > MaxWounds || models != 1))
        {
            return Problem("wounds", $"Wounds (1-{MaxWounds}) are counted for single-model units only.");
        }
        if (request.AttachedToUnitId is { } to && AttachProblem(seat, null, to) is { } problem)
        {
            return problem;
        }

        seat.Units.Add(new GameUnit
        {
            AttachedToUnitId = request.AttachedToUnitId,
            Name = name,
            MaxModels = models,
            StartingModels = models,
            CurrentModels = models,
            Points = request.Points ?? 0,
            Wounds = request.Wounds,
            WoundsLeft = request.Wounds,
        });
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Attaches a leader to a bodyguard unit of the same seat, or detaches it.
    private static async Task<IResult> AttachUnit(
        Guid id, Guid unitId, AttachUnitRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var owner = session?.Participants
            .Where(p => session.CanControl(p, me))
            .FirstOrDefault(p => p.Units.Any(u => u.Id == unitId));
        if (session is null || owner is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        var unit = owner.Units.First(u => u.Id == unitId);
        if (request.TargetUnitId is { } to && AttachProblem(owner, unit, to) is { } problem)
        {
            return problem;
        }
        unit.AttachedToUnitId = request.TargetUnitId;
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Why a unit (null for a new one) can't lead the target, or null when it can.
    private static IResult? AttachProblem(GameParticipant seat, GameUnit? unit, Guid targetId)
    {
        var target = seat.Units.FirstOrDefault(u => u.Id == targetId);
        if (target is null || target.Id == unit?.Id)
        {
            return Problem("targetUnitId", "Choose another unit of the same player.");
        }
        if (target.AttachedToUnitId is not null || (unit is not null && seat.Units.Any(u => u.AttachedToUnitId == unit.Id)))
        {
            return Problem("targetUnitId", "Attached units can't be nested.");
        }
        return null;
    }

    // Removes a unit from a seat the caller controls, to correct a mistake.
    private static async Task<IResult> RemoveUnit(
        Guid id, Guid unitId, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var owner = session?.Participants
            .Where(p => session.CanControl(p, me))
            .FirstOrDefault(p => p.Units.Any(u => u.Id == unitId));
        if (session is null || owner is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        owner.Units.RemoveAll(u => u.Id == unitId);
        foreach (var leader in owner.Units.Where(u => u.AttachedToUnitId == unitId))
        {
            leader.AttachedToUnitId = null;
        }
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Free-text faction for a seat, mainly for players without a list.
    private static async Task<IResult> SetMission(
        Guid id, SetMissionRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var seat = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || seat is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        seat.Mission = Clip(request.Mission, MaxMission);
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // Lines that have a name, clipped. Primary lines may go below 0 to take points away.
    private static List<ScoreLine> Lines(IEnumerable<ScoreLineInput> lines, bool allowNegative = false) =>
        [.. lines
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .Take(MaxScoreLines)
            .Select(s => new ScoreLine
            {
                Name = Clip(s.Name, 80)!,
                Score = Math.Clamp(s.Score, allowNegative ? -MaxLineScore : 0, MaxLineScore),
            })];

    // A datasheet's "W" stat as a number, from its first stat line that has one.
    private static int? WoundsStat(Datasheet? sheet) =>
        sheet?.StatLines
            .SelectMany(l => l.Stats)
            .Where(s => string.Equals(s.Label.Trim(), "W", StringComparison.OrdinalIgnoreCase))
            .Select(s => int.TryParse(s.Value.Trim(), out var w) && w is > 0 and <= MaxWounds ? w : (int?)null)
            .FirstOrDefault(w => w is not null);

    private static async Task<IResult> SetFaction(
        Guid id, SetFactionRequest request, ClaimsPrincipal principal, BattleLibraryDbContext db,
        IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        var seat = session is null ? null : Seat(session, me, request.ParticipantId);
        if (session is null || seat is null)
        {
            return Results.NotFound();
        }
        if (session.Status is not (GameSessionStatus.Setup or GameSessionStatus.Active))
        {
            return Problem("status", "The game is no longer editable.");
        }
        seat.FactionName = Clip(request.FactionName, MaxFaction);
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    private static async Task<IResult> Finish(
        Guid id, ClaimsPrincipal principal, BattleLibraryDbContext db, IHubContext<GameHub> hub, CancellationToken ct)
    {
        if (Me(principal) is not { } me)
        {
            return Results.Unauthorized();
        }
        var session = await LoadTracked(db, id, ct);
        if (session is null || session.CreatedByUserId != me)
        {
            return Results.NotFound();
        }
        if (session.Status != GameSessionStatus.Active)
        {
            return Problem("status", "Only a game in progress can be finished.");
        }

        var players = session.Participants.Where(p => p.Status == ParticipantStatus.Accepted).ToList();
        var totals = players.ToDictionary(p => p.Id, Total);
        var best = totals.Count == 0 ? 0 : totals.Values.Max();
        var winners = totals.Count(kv => kv.Value == best);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Keep the history link only to lists that still exist (FK is SetNull).
        var listIds = players.Where(p => p.ArmyListId is not null).Select(p => p.ArmyListId!.Value).ToList();
        var liveListIds = listIds.Count == 0
            ? []
            : await db.ArmyLists.Where(l => listIds.Contains(l.Id)).Select(l => l.Id).ToListAsync(ct);

        // Guests have no account, so only real players get a history row; guests
        // appear in those rows as opponents.
        foreach (var p in players.Where(p => p.UserId is not null))
        {
            var mineTotal = totals[p.Id];
            var others = players.Where(o => o.Id != p.Id).ToList();
            var result = mineTotal == best
                ? (winners == 1 ? GameResult.Win : GameResult.Draw)
                : GameResult.Loss;

            Guid? opponentUserId = null;
            string opponentName;
            string? opponentFaction = null;
            int? opponentScore;
            if (others.Count == 1)
            {
                opponentUserId = others[0].UserId;
                opponentName = others[0].DisplayName;
                opponentFaction = others[0].FactionName;
                opponentScore = totals[others[0].Id];
            }
            else
            {
                opponentName = $"{players.Count}-player game";
                opponentScore = others.Count == 0 ? null : others.Max(o => totals[o.Id]);
            }

            db.Games.Add(new Game
            {
                UserId = p.UserId!.Value,
                PlayedOn = today,
                GameSystemKey = session.GameSystemKey,
                Result = result,
                OpponentUserId = opponentUserId,
                OpponentName = opponentName,
                PlayerFactionName = p.FactionName,
                OpponentFactionName = opponentFaction,
                PlayerListId = p.ArmyListId is { } lid && liveListIds.Contains(lid) ? lid : null,
                PlayerScore = mineTotal,
                OpponentScore = opponentScore,
                Notes = session.Name is { Length: > 0 } ? $"Live game: {session.Name}" : "Live game",
                GameSessionId = session.Id,
            });
        }

        session.Status = GameSessionStatus.Finished;
        session.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await Broadcast(hub, session, ct);
        return Results.Ok(ToDto(session, me));
    }

    // ---- helpers ----

    private static Task<GameSession?> LoadTracked(BattleLibraryDbContext db, Guid id, CancellationToken ct) =>
        db.GameSessions
            .Include(s => s.Participants).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    private static async Task Broadcast(IHubContext<GameHub> hub, GameSession s, CancellationToken ct)
    {
        await hub.Clients.Group(GameHub.SessionGroup(s.Id)).SendAsync("sessionUpdated", s.Id, ct);
        foreach (var uid in s.Participants.Where(p => p.UserId is not null).Select(p => p.UserId!.Value).Distinct())
        {
            await hub.Clients.Group(GameHub.UserGroup(uid)).SendAsync("sessionsChanged", s.Id, ct);
        }
    }

    private static string? CurrentPhaseName(GameSession s)
    {
        var phases = GamePhases.For(s).Phases;
        return phases.Count == 0 ? null : phases[Math.Clamp(s.CurrentPhase, 0, phases.Count - 1)];
    }

    // Trims, clips to a column length, and maps blank to null.
    private static string? Clip(string? value, int max)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v[..Math.Min(v.Length, max)];
    }

    private static bool IsSeated(GameParticipant p) =>
        p.Status is ParticipantStatus.Invited or ParticipantStatus.Accepted;

    private static bool IsFull(GameSession s) => s.Participants.Count(IsSeated) >= MaxParticipants;

    private static int NextSeat(GameSession s) =>
        s.Participants.Count == 0 ? 0 : s.Participants.Max(p => p.Seat) + 1;

    // The seat a request acts on: the caller's own, or a seat they control by id.
    private static GameParticipant? Seat(GameSession s, Guid me, Guid? participantId) =>
        participantId is { } pid
            ? s.Participants.FirstOrDefault(p => p.Id == pid && s.CanControl(p, me))
            : s.Participants.FirstOrDefault(p => p.UserId == me);

    // Bodyguards with their leaders, and units leading nothing: each counts as one
    // unit, lost when all of it is dead. A leader whose bodyguard is gone stands alone.
    private static (int Total, int Destroyed) UnitCounts(GameParticipant p)
    {
        var ids = p.Units.Select(u => u.Id).ToHashSet();
        var tops = p.Units.Where(u => u.AttachedToUnitId is not { } to || !ids.Contains(to)).ToList();
        var lost = tops.Count(t => t.Destroyed && p.Units.All(u => u.AttachedToUnitId != t.Id || u.Destroyed));
        return (tops.Count, lost);
    }

    private static int Total(GameParticipant p) =>
        p.Rounds.Sum(r => r.PrimaryScore + r.Secondaries.Sum(x => x.Score)) + (p.Bonuses ?? []).Sum(x => x.Score);

    // Drops clearing statuses from the units of the player whose turn starts (everyone's without player turns).
    private static void ClearStatuses(GameSession s)
    {
        var whose = s.TurnOf();
        foreach (var unit in s.Participants.Where(p => whose is null || p.Id == whose).SelectMany(p => p.Units))
        {
            (unit.Statuses ??= []).RemoveAll(x => x.Clears);
        }
    }

    private static SessionDto ToDto(GameSession s, Guid me)
    {
        var participants = s.Participants
            .OrderBy(p => p.Seat)
            .Select(p => ToParticipant(s, p, me))
            .ToList();
        var structure = GamePhases.For(s);
        var order = s.TurnOrder();
        Guid? turnParticipantId = s.Status == GameSessionStatus.Active ? s.TurnOf() : null;
        // Null until the host picks a player who is still in the game.
        Guid? firstId = order.Any(p => p.Id == s.FirstParticipantId) ? s.FirstParticipantId : null;
        return new SessionDto(
            s.Id, s.Name, s.GameSystemKey, s.PointsLimit, s.BattleSize, s.StartingCp, s.Status.ToString(), s.CurrentRound,
            s.MaxRounds, s.Phases, s.PerPlayerTurns, s.TrackPhases, s.CurrentPhase, turnParticipantId,
            firstId, [.. order.Select(p => p.Id)],
            s.CreatedByUserId, s.CreatedByUserId == me, MaxParticipants,
            s.StartedAt, s.FinishedAt, participants);
    }

    private static ParticipantDto ToParticipant(GameSession s, GameParticipant p, Guid me)
    {
        var startingCp = s.StartingCp;
        var units = p.Units
            .Select(u => new UnitDto(
                u.Id, u.Name, u.MaxModels, u.StartingModels, u.CurrentModels, u.Destroyed,
                u.IsWarlord, u.EnhancementName, u.Points, u.Wargear, DatasheetMapper.ToDto(u.Datasheet),
                DatasheetMapper.ToDto(u.Enhancements ?? []), u.Wounds, u.WoundsLeft,
                [.. (u.Statuses ?? []).Select(x => new UnitStatusDto(x.Name, x.Clears))],
                u.AttachedToUnitId))
            .ToList();
        // CP lost includes logged stratagem and ability costs, added when logged.
        var rounds = p.Rounds
            .OrderBy(r => r.RoundNumber)
            .Select(r =>
            {
                var primaries = (r.Primaries ?? []).Select(x => new ScoreLineDto(x.Name, x.Score)).ToList();
                var secs = r.Secondaries.Select(x => new ScoreLineDto(x.Name, x.Score)).ToList();
                var secTotal = secs.Sum(x => x.Score);
                var turns = (r.Turns ?? []).Select(t => new TurnCpDto(t.TurnOf, t.Gained, t.Lost)).ToList();
                return new RoundDto(
                    r.RoundNumber, r.PrimaryScore, primaries, turns.Sum(t => t.Gained), turns.Sum(t => t.Lost), turns,
                    secs, secTotal, r.PrimaryScore + secTotal);
            })
            .ToList();
        var actions = p.Actions
            .OrderBy(a => a.RoundNumber)
            .Select(a => new ActionDto(a.Id, a.RoundNumber, a.Phase, a.TurnOf, a.Kind.ToString(), a.Name, a.CpCost, a.Note, a.Refunded))
            .ToList();

        var currentCp = startingCp + rounds.Sum(r => r.CpGained - r.CpLost);
        var (unitsTotal, unitsLost) = UnitCounts(p);
        return new ParticipantDto(
            p.Id, p.UserId, p.DisplayName, p.Status.ToString(), p.Seat, p.ArmyListId, p.FactionName, p.Mission,
            p.UserId == me,
            p.IsGuest,
            s.CanControl(p, me),
            Total(p),
            currentCp,
            unitsTotal,
            unitsLost,
            units, rounds, actions,
            [.. (p.Detachments ?? []).Select(d => new DetachmentDto(d.Name, d.Points, d.Rules))],
            [.. (p.Bonuses ?? []).Select(x => new ScoreLineDto(x.Name, x.Score))]);
    }

    private static Guid? Me(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    private static IResult Problem(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
