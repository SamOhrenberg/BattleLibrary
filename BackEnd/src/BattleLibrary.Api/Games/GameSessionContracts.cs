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
public sealed record AddUnitRequest(string Name, int? Models, int? Points, Guid? ParticipantId = null);

public sealed record SetFactionRequest(string? FactionName, Guid? ParticipantId = null);

// ParticipantId targets a guest seat the host drives; omitted means the caller's own seat.
public sealed record SetListRequest(Guid? ListId, Guid? ParticipantId = null);

public sealed record UpdateUnitRequest(int? StartingModels, int? CurrentModels, bool? Destroyed);

public sealed record SecondaryInput(string Name, int Score);

public sealed record RoundScoreRequest(
    int PrimaryScore,
    int CpGained,
    IReadOnlyList<SecondaryInput>? Secondaries,
    Guid? ParticipantId = null);

public sealed record LogActionRequest(
    int? RoundNumber, string Kind, string Name, int? CpCost, string? Note, Guid? ParticipantId = null);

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
    IReadOnlyList<EnhancementDto> Enhancements);

public sealed record SecondaryDto(string Name, int Score);

public sealed record RoundDto(
    int RoundNumber,
    int PrimaryScore,
    int CpGained,
    int CpSpent,
    IReadOnlyList<SecondaryDto> Secondaries,
    int SecondaryTotal,
    int RoundTotal);

public sealed record StepRequest(bool Forward);

public sealed record ActionDto(Guid Id, int RoundNumber, string? Phase, string Kind, string Name, int? CpCost, string? Note);

public sealed record ParticipantDto(
    Guid Id,
    Guid? UserId,
    string Username,
    string Status,
    int Seat,
    Guid? ArmyListId,
    string? FactionName,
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
    IReadOnlyList<DetachmentDto> Detachments);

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
    // tracks them, and the current position: whose turn (null when phases are not
    // tracked or the round is not split into player turns) and phase.
    IReadOnlyList<string> Phases,
    bool PerPlayerTurns,
    bool TrackPhases,
    int CurrentPhase,
    Guid? TurnParticipantId,
    // Accepted players in turn order; the first goes first.
    IReadOnlyList<Guid> TurnOrder,
    Guid CreatedByUserId,
    bool IsHost,
    int MaxParticipants,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<ParticipantDto> Participants);
