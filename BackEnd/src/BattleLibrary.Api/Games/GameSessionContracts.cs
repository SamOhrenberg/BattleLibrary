using BattleLibrary.Api.Lists;

namespace BattleLibrary.Api.Games;

// ---- Requests ----

public sealed record CreateSessionRequest(
    string? Name, string? GameSystemKey, int? PointsLimit, string? BattleSize, int? StartingCp, bool TrackPhases = false);

// Null fields stay as they are.
public sealed record SessionOptionsRequest(Guid? FirstParticipantId = null, bool? TrackPhases = null);

public sealed record InviteRequest(string Username);

public sealed record RespondRequest(bool Accept);

public sealed record AddGuestRequest(string Name, string? FactionName = null);

// A unit typed in during setup or play, for players without a list or reinforcements.
public sealed record AddUnitRequest(
    string Name, int? Models, int? Points, Guid? ParticipantId = null, int? Wounds = null, Guid? AttachedToUnitId = null);

// Null target detaches the unit.
public sealed record AttachUnitRequest(Guid? TargetUnitId);

public sealed record SetFactionRequest(string? FactionName, Guid? ParticipantId = null);

public sealed record SetMissionRequest(string? Mission, Guid? ParticipantId = null);

// ParticipantId targets a guest seat the host drives; omitted means the caller's own seat.
public sealed record SetListRequest(Guid? ListId, Guid? ParticipantId = null);

public sealed record UnitStatusInput(string Name, bool Clears);

// Wounds 0 stops counting wounds; WoundsLeft 0 destroys the unit. Statuses replace the unit's when given.
public sealed record UpdateUnitRequest(
    int? StartingModels, int? CurrentModels, bool? Destroyed, int? Wounds = null, int? WoundsLeft = null,
    IReadOnlyList<UnitStatusInput>? Statuses = null);

public sealed record ScoreLineInput(string Name, int Score);

// CP for one turn of the round; TurnOf is whose turn, null for the whole round.
public sealed record TurnCpInput(Guid? TurnOf, int Gained, int Lost);

// Turns and Primaries replace the round's when given; null leaves them as they
// are. With any primary lines, their sum is the primary score.
public sealed record RoundScoreRequest(
    int PrimaryScore,
    IReadOnlyList<TurnCpInput>? Turns,
    IReadOnlyList<ScoreLineInput>? Secondaries,
    Guid? ParticipantId = null,
    IReadOnlyList<ScoreLineInput>? Primaries = null);

public sealed record LogActionRequest(
    int? RoundNumber, string Kind, string Name, int? CpCost, string? Note, Guid? ParticipantId = null);

public sealed record UpdateActionRequest(bool Refunded);

// Replaces a seat's points outside the rounds.
public sealed record SetBonusesRequest(IReadOnlyList<ScoreLineInput> Lines, Guid? ParticipantId = null);

// ---- DTOs ----

public sealed record SessionSummaryDto(
    Guid Id,
    string? Name,
    string GameSystemKey,
    int? PointsLimit,
    string Status,
    int CurrentRound,
    bool IsHost,
    string MyStatus,
    int ParticipantCount,
    DateTimeOffset CreatedAt);

public sealed record UnitDto(
    Guid Id,
    string Name,
    int MaxModels,
    int StartingModels,
    int CurrentModels,
    bool Destroyed,
    bool IsWarlord,
    string? EnhancementName,
    int Points,
    IReadOnlyList<string> Wargear,
    DatasheetDto? Datasheet,
    IReadOnlyList<EnhancementDto> Enhancements,
    int? Wounds,
    int? WoundsLeft,
    IReadOnlyList<UnitStatusDto> Statuses,
    Guid? AttachedToUnitId);

public sealed record UnitStatusDto(string Name, bool Clears);

public sealed record ScoreLineDto(string Name, int Score);

public sealed record TurnCpDto(Guid? TurnOf, int Gained, int Lost);

public sealed record RoundDto(
    int RoundNumber,
    int PrimaryScore,
    IReadOnlyList<ScoreLineDto> Primaries,
    int CpGained,
    int CpLost,
    IReadOnlyList<TurnCpDto> Turns,
    IReadOnlyList<ScoreLineDto> Secondaries,
    int SecondaryTotal,
    int RoundTotal);

public sealed record StepRequest(bool Forward);

public sealed record ActionDto(
    Guid Id, int RoundNumber, string? Phase, Guid? TurnOf, string Kind, string Name, int? CpCost, string? Note,
    bool Refunded);

public sealed record ParticipantDto(
    Guid Id,
    Guid? UserId,
    string Username,
    string Status,
    int Seat,
    Guid? ArmyListId,
    string? FactionName,
    string? Mission,
    bool IsMe,
    bool IsGuest,
    bool CanEdit,
    int TotalScore,
    int CurrentCp,
    int UnitsTotal,
    int UnitsDestroyed,
    IReadOnlyList<UnitDto> Units,
    IReadOnlyList<RoundDto> Rounds,
    IReadOnlyList<ActionDto> Actions,
    IReadOnlyList<DetachmentDto> Detachments,
    IReadOnlyList<ScoreLineDto> Bonuses);

public sealed record SessionDto(
    Guid Id,
    string? Name,
    string GameSystemKey,
    int? PointsLimit,
    string? BattleSize,
    int StartingCp,
    string Status,
    int CurrentRound,
    // The standard battle-round count this game runs to. The host advances up to
    // this cap and can finish earlier to end the game short.
    int MaxRounds,
    // Phases of a round for this system (empty = round-only), whether the host
    // tracks them, and the current position: whose turn (null when the round is
    // not split into player turns) and phase.
    IReadOnlyList<string> Phases,
    bool PerPlayerTurns,
    bool TrackPhases,
    int CurrentPhase,
    Guid? TurnParticipantId,
    // Who the host picked to go first; the game can't start without one, and it
    // stays fixed once started. Null for older games, which run in seat order.
    Guid? FirstParticipantId,
    // Accepted players in turn order; the first goes first.
    IReadOnlyList<Guid> TurnOrder,
    Guid CreatedByUserId,
    bool IsHost,
    int MaxParticipants,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<ParticipantDto> Participants);
