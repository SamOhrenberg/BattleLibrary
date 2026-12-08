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
    string Name,
    string? Type = null,
    IReadOnlyList<StatDto>? Stats = null,
    IReadOnlyList<string>? Keywords = null,
    string? CarriedBy = null);

// Phase is a phase name or "Any", for the reference sheet's turn checklist.
public sealed record AbilityDto(string Name, string? Text = null, string? Phase = null);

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
    IReadOnlyList<ListEntryDto> Entries,
    Guid? RulesPackId = null);

// Picks the owner's rules pack for a list's reference sheet; null clears it.
public sealed record SetRulesPackRequest(Guid? RulesPackId);

// A rules pack's fields. The game system is set on create and kept after that.
// Lists replace the pack's current ones whole; null counts as empty.
public sealed record RulesPackRequest(
    string? GameSystemKey,
    string? Name,
    string? Legend = null,
    IReadOnlyList<PackRuleDto>? Rules = null,
    IReadOnlyList<StratagemDto>? Stratagems = null,
    IReadOnlyList<ChecklistLineDto>? Checklist = null,
    IReadOnlyList<string>? LookupKeywords = null);

// Detachment limits a rule or stratagem to lists with that detachment; phase is
// a phase name or "Any" and puts it on the turn checklist. Rows are table cells.
public sealed record PackRuleDto(
    string Name,
    string? Kind = null,
    string? Detachment = null,
    string? Summary = null,
    string? Phase = null,
    string? Text = null,
    IReadOnlyList<string>? Steps = null,
    IReadOnlyList<string>? Columns = null,
    IReadOnlyList<IReadOnlyList<string>>? Rows = null,
    string? Note = null);

public sealed record StratagemDto(
    string Name,
    string? Type = null,
    string? Cp = null,
    string? Detachment = null,
    string? Phase = null,
    string? When = null,
    string? Target = null,
    string? Effect = null);

public sealed record ChecklistLineDto(string Phase, string Text);

public sealed record RulesPackDto(
    Guid Id,
    string GameSystemKey,
    string Name,
    string? Legend,
    IReadOnlyList<PackRuleDto> Rules,
    IReadOnlyList<StratagemDto> Stratagems,
    IReadOnlyList<ChecklistLineDto> Checklist,
    IReadOnlyList<string> LookupKeywords,
    // How many of the owner's lists use it.
    int ListCount,
    DateTimeOffset UpdatedAt);
