namespace BattleLibrary.Api.Lists;

// List-level fields. Everything except the name is optional; a blank name falls
// back to a default. Detachments replace the list's current ones.
public sealed record ListFieldsRequest(
    string? Name,
    string? GameSystemKey,
    string? FactionName = null,
    IReadOnlyList<DetachmentDto>? Detachments = null,
    int? PointsLimit = null,
    string? Notes = null,
    // Free text, e.g. "Boarding Actions"; blank is standard play.
    string? GameMode = null);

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
// FromPack: the text is the list's rules pack rule with this name, not a copy.
public sealed record AbilityDto(string Name, string? Text = null, string? Phase = null, bool FromPack = false);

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
    // The first of RulesPackIds, for callers that know one pack per list.
    Guid? RulesPackId = null,
    // The owner's rules packs for the reference sheet, in priority order.
    IReadOnlyList<Guid>? RulesPackIds = null,
    string? GameMode = null);

// Sets the list to just this pack; null clears its packs.
public sealed record SetRulesPackRequest(Guid? RulesPackId);

// The list's packs in priority order; empty clears them.
public sealed record SetRulesPacksRequest(IReadOnlyList<Guid>? RulesPackIds);

// Where rules were copied from. All blank clears it.
public sealed record SourceDto(string? Name = null, string? Url = null, DateOnly? Retrieved = null, string? Version = null);

// A rules pack's fields. The game system is set on create and kept after that.
// Rules, stratagems, checklist and lookups replace the pack's whole; null counts
// as empty. Source, detachments and enhancements left null stay as they are.
public sealed record RulesPackRequest(
    string? GameSystemKey,
    string? Name,
    string? Legend = null,
    IReadOnlyList<PackRuleDto>? Rules = null,
    IReadOnlyList<StratagemDto>? Stratagems = null,
    IReadOnlyList<ChecklistLineDto>? Checklist = null,
    IReadOnlyList<string>? LookupKeywords = null,
    SourceDto? Source = null,
    IReadOnlyList<PackDetachmentDto>? Detachments = null,
    IReadOnlyList<PackEnhancementDto>? Enhancements = null);

// Detachment limits an item to lists with that detachment and game modes to
// lists in one of those modes; phase is a phase name or "Any" and puts it on the
// turn checklist. Use is "sheet" (the default) or "building": shown while
// building a list, never printed. Rows are table cells.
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
    string? Note = null,
    string? Usage = null,
    string? Use = null,
    IReadOnlyList<string>? GameModes = null,
    SourceDto? Source = null);

// Phase is the first of Phases, for callers that know one; Phases wins when both
// are given. Turn: yours, opponents or either. Limit: once per phase, turn,
// round or battle.
public sealed record StratagemDto(
    string Name,
    string? Type = null,
    string? Cp = null,
    string? Detachment = null,
    string? Phase = null,
    string? When = null,
    string? Target = null,
    string? Effect = null,
    IReadOnlyList<string>? Phases = null,
    string? Turn = null,
    string? Limit = null,
    string? Restrictions = null,
    IReadOnlyList<string>? GameModes = null,
    SourceDto? Source = null);

public sealed record ChecklistLineDto(string Phase, string Text, string? Detachment = null, IReadOnlyList<string>? GameModes = null);

// CantCombineWith names detachments or tags a list can't take alongside it.
public sealed record PackDetachmentDto(
    string Name,
    int? Points = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? CantCombineWith = null,
    IReadOnlyList<string>? GameModes = null,
    string? Note = null,
    SourceDto? Source = null);

// Bearer is the restriction as printed; BearerKeywords are what a bearer's
// datasheet needs, for warnings only.
public sealed record PackEnhancementDto(
    string Name,
    int? Points = null,
    string? Detachment = null,
    string? Bearer = null,
    IReadOnlyList<string>? BearerKeywords = null,
    string? Effect = null,
    bool Upgrade = false,
    IReadOnlyList<string>? GameModes = null,
    SourceDto? Source = null);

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
    DateTimeOffset UpdatedAt,
    // Every detachment named by its items or declared, in first-use order.
    IReadOnlyList<DetachmentUseDto>? DetachmentsUsed = null,
    SourceDto? Source = null,
    IReadOnlyList<PackDetachmentDto>? Detachments = null,
    IReadOnlyList<PackEnhancementDto>? Enhancements = null);

// A detachment a pack names, spelled as first written, with how many items it has.
public sealed record DetachmentUseDto(string Name, int Rules, int Stratagems, int Enhancements, bool Declared);

public sealed record NamedRefDto(Guid Id, string Name);

// What deleting a pack did: the lists that used it no longer do.
public sealed record DeletedPackDto(Guid Id, string Name, IReadOnlyList<NamedRefDto> ClearedLists);

// One thing worth a look when a list and its packs don't line up; never blocks a
// save. Subject is what it's about: a detachment, item, unit or enhancement name.
public sealed record PackWarningDto(string Kind, string Subject, string? Suggestion, string Message);

public sealed record RulesPackCheckDto(
    Guid ListId,
    IReadOnlyList<NamedRefDto> Packs,
    IReadOnlyList<string> ListDetachments,
    IReadOnlyList<DetachmentUseDto> PackDetachments,
    IReadOnlyList<PackWarningDto> Warnings);
