namespace BattleLibrary.Api.Lists;

// List-level fields. Everything except the name is optional; a blank name falls
// back to a default. Detachments replace the list's current ones.
public sealed record ListFieldsRequest(
    string? Name,
    string? GameSystemKey,
    string? FactionName = null,
    IReadOnlyList<DetachmentDto>? Detachments = null,
    int? PointsLimit = null,
    string? Notes = null);

// A detachment: points add to the list's total; rules are free text.
public sealed record DetachmentDto(string Name, int? Points = null, string? Rules = null);

public sealed record SetFeaturedRequest(bool Featured);

public sealed record SetWarlordRequest(bool IsWarlord);

// Attach this entry to another entry; null detaches.
public sealed record AttachEntryRequest(Guid? AttachToEntryId);

// Embark this entry (with any units attached to it) in a transport; null disembarks.
public sealed record EmbarkEntryRequest(Guid? TransportEntryId);

// The fields of one unit. ForceId picks the section; null keeps the current one
// (or the primary section for a new entry).
public sealed record EntryFieldsRequest(
    string? Name,
    int? Points = null,
    int? ModelCount = null,
    string? Wargear = null,
    IReadOnlyList<EnhancementDto>? Enhancements = null,
    string? Notes = null,
    Guid? ForceId = null,
    DatasheetDto? Datasheet = null);

public sealed record EnhancementDto(string Name, int? Points = null, string? Text = null);

public sealed record StatDto(string Label, string Value);

// A stat line; name it when models have their own profile, e.g. a sergeant.
public sealed record StatLineDto(string Name, IReadOnlyList<StatDto>? Stats = null);

public sealed record WeaponDto(
    string Name, string? Type = null, IReadOnlyList<StatDto>? Stats = null, IReadOnlyList<string>? Keywords = null);

public sealed record AbilityDto(string Name, string? Text = null);

// The same shape is read and written; null lists count as empty.
public sealed record DatasheetDto(
    IReadOnlyList<StatLineDto>? StatLines = null,
    IReadOnlyList<WeaponDto>? Weapons = null,
    IReadOnlyList<AbilityDto>? Abilities = null,
    IReadOnlyList<string>? Keywords = null,
    IReadOnlyList<string>? FactionKeywords = null);

public sealed record ForceFieldsRequest(string? Name);

public sealed record ListForceDto(Guid Id, string Name, int SortOrder);

// The owner's full custom ordering of a list's entries, by entry id.
public sealed record SetEntryOrderRequest(IReadOnlyList<Guid> EntryIds);

public sealed record PresetFieldsRequest(
    string? GameSystemKey,
    string? Name,
    string? UnitName,
    int? Points = null,
    int? ModelCount = null,
    string? Wargear = null,
    IReadOnlyList<EnhancementDto>? Enhancements = null,
    string? Notes = null,
    DatasheetDto? Datasheet = null);

public sealed record LoadoutPresetDto(
    Guid Id,
    string GameSystemKey,
    string Name,
    string UnitName,
    int? Points,
    int? ModelCount,
    string? Wargear,
    IReadOnlyList<EnhancementDto> Enhancements,
    string? Notes,
    DatasheetDto? Datasheet,
    DateTimeOffset UpdatedAt);

public sealed record ListEntryDto(
    Guid Id,
    Guid ForceId,
    string Name,
    int? Points,
    int? ModelCount,
    string? Wargear,
    IReadOnlyList<EnhancementDto> Enhancements,
    string? Notes,
    DatasheetDto? Datasheet,
    // Points plus enhancement points.
    int Cost,
    int SortOrder,
    bool IsWarlord,
    Guid? AttachedToEntryId,
    // The transport this entry rides in; attached units ride with theirs.
    Guid? EmbarkedInEntryId);

public sealed record ArmyListSummaryDto(
    Guid Id,
    string Name,
    string GameSystemKey,
    string FactionName,
    int? PointsLimit,
    int Total,
    int EntryCount,
    bool Featured,
    bool AiEdited,
    bool AiRead,
    DateTimeOffset UpdatedAt);

public sealed record ArmyListDto(
    Guid Id,
    string Name,
    string GameSystemKey,
    string FactionName,
    IReadOnlyList<DetachmentDto> Detachments,
    int? PointsLimit,
    string? Notes,
    int Total,
    bool Featured,
    // Changed at some point by an AI assistant through MCP.
    bool AiEdited,
    // Shown at some point to an AI assistant through MCP.
    bool AiRead,
    IReadOnlyList<ListForceDto> Forces,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ListEntryDto> Entries);
