using System.ComponentModel;
using BattleLibrary.Api.Lists;
using BattleLibrary.Infrastructure.Persistence;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using static BattleLibrary.Api.Mcp.BattleLibraryTools;

namespace BattleLibrary.Api.Mcp;

// List-editing tools for connections the player allowed to edit. Each wraps an
// endpoint handler, so ownership and clipping match the app; none deletes. Rules
// pack tools are in BattleLibraryPackTools.
[McpServerToolType]
public sealed class BattleLibraryEditTools
{
    private const string DatasheetHelp =
        "The unit's datasheet, copied as printed. statLines: one per profile, each with stats as {label, value} pairs " +
        "labelled with the game system's unit stat columns, and a name, such as the model it belongs to. A unit whose models " +
        "share one profile has one line, and its name may be blank. weapons: each has a name, a type naming one of the system's weapon types (such as Ranged or Melee), " +
        "stats labelled with that type's columns, keywords, and an optional carriedBy naming the models that carry it " +
        "(such as \"9 Rubric Marines\" or \"Aspiring Sorcerer\"; leave it out when the whole unit has it). abilities: a name, the full text, and an optional phase " +
        "(one of the system's phases, or Any) that lists the ability on the reference sheet's turn checklist; set fromPack true, with no text, " +
        "for an ability whose text is a rule in the list's rules packs with the same name (such as an army rule), so it isn't copied. keywords and " +
        "factionKeywords: lists of words. Blank entries are dropped.";

    private const string EnhancementHelp =
        "Enhancements (or whatever the game system calls them), each a name with optional points that add to the unit's cost, " +
        "and optional text: what the enhancement does, copied for the player's reference.";

    private const string DetachmentHelp =
        "Detachments (or whatever the game system calls them), in order. Each has a name, optional points that add to the " +
        "list's total, and optional rules: the detachment's rules as the player wants them noted.";

    private const string GameModeHelp =
        "The game mode the list is for, such as Boarding Actions or Crusade; leave it out for standard play. Rules pack items " +
        "tagged with game modes print only for lists in one of them.";

    [McpServerTool(Name = "create_army_list", Title = "Create an army list", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates an empty army list for the player and returns it with its id. Call list_game_systems first to choose the game system key.")]
    public static async Task<string> CreateArmyList(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list's name.")] string name,
        [Description("A game system key from list_game_systems, such as wh40k or kill-team. Unknown keys become other.")] string gameSystemKey,
        [Description("Faction, as the player writes it.")] string? factionName = null,
        [Description(DetachmentHelp)] IReadOnlyList<DetachmentDto>? detachments = null,
        [Description("Points limit, if the list has one.")] int? pointsLimit = null,
        [Description("Notes for the whole list.")] string? notes = null,
        [Description(GameModeHelp)] string? gameMode = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.CreateList(
            new ListFieldsRequest(name, gameSystemKey, factionName, detachments, pointsLimit, notes, gameMode), Principal(context), db, ct));
    }

    [McpServerTool(Name = "update_army_list", Title = "Update an army list's details", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes one of the player's army lists: its name, game system, faction, detachments, points limit, notes or game mode. Only the fields given change; the rest keep their values. A text field given as an empty string is cleared. Detachments, when given, replace the current ones whole; use set_detachment to add or change one.")]
    public static async Task<string> UpdateArmyList(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The list's name.")] string? name = null,
        [Description("A game system key from list_game_systems.")] string? gameSystemKey = null,
        [Description("Faction, as the player writes it.")] string? factionName = null,
        [Description(DetachmentHelp)] IReadOnlyList<DetachmentDto>? detachments = null,
        [Description("Points limit.")] int? pointsLimit = null,
        [Description("Notes for the whole list.")] string? notes = null,
        [Description(GameModeHelp + " An empty string clears it.")] string? gameMode = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var current = ListOf(await ListEndpoints.GetList(listId, principal, db, ct));
        return ListResult(ListOf(await ListEndpoints.UpdateList(
            listId,
            new ListFieldsRequest(
                name ?? current.Name,
                gameSystemKey ?? current.GameSystemKey,
                factionName ?? current.FactionName,
                detachments ?? current.Detachments,
                pointsLimit ?? current.PointsLimit,
                notes ?? current.Notes,
                gameMode ?? current.GameMode),
            principal, db, ct)));
    }

    [McpServerTool(Name = "set_detachment", Title = "Add or replace a detachment", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a detachment to one of the player's army lists. A detachment with the same name (ignoring case) is replaced in place; the list's other detachments and everything else are kept. Its points add to the list's total.")]
    public static async Task<string> SetDetachment(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The detachment's name.")] string name,
        [Description("The detachment's points, if it costs any.")] int? points = null,
        [Description("The detachment's rules, as the player wants them noted.")] string? rules = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A detachment needs a name.");
        }
        var principal = Principal(context);
        var current = ListOf(await ListEndpoints.GetList(listId, principal, db, ct));
        var detachments = current.Detachments.ToList();
        var detachment = new DetachmentDto(name.Trim(), points, rules);
        var at = detachments.FindIndex(d => string.Equals(d.Name.Trim(), detachment.Name, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            detachments[at] = detachment;
        }
        else
        {
            detachments.Add(detachment);
        }
        return ListResult(ListOf(await ListEndpoints.UpdateList(
            listId,
            new ListFieldsRequest(current.Name, current.GameSystemKey, current.FactionName, detachments, current.PointsLimit, current.Notes, current.GameMode),
            principal, db, ct)));
    }

    [McpServerTool(Name = "add_unit", Title = "Add a unit to a list", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Adds one unit to one of the player's army lists and returns it with the list's new total. Before typing a unit from a datasheet image, call get_army_list for the list's game system and list_game_systems for that system's stat columns, weapon types and labels. Call once per unit. After adding units, use set_warlord, attach_unit and embark_unit for the warlord, characters leading units, and units starting in transports.")]
    public static async Task<string> AddUnit(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id, from list_army_lists or create_army_list.")] Guid listId,
        [Description("Unit name.")] string name,
        [Description("The unit's points.")] int? points = null,
        [Description("Number of models.")] int? modelCount = null,
        [Description("Wargear the unit takes, one item per line.")] string? wargear = null,
        [Description(EnhancementHelp)] IReadOnlyList<EnhancementDto>? enhancements = null,
        [Description("Notes on the unit.")] string? notes = null,
        [Description("A section id from get_army_list; omitted puts the unit in the first section.")] Guid? sectionId = null,
        [Description(DatasheetHelp)] DatasheetDto? datasheet = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var list = ListOf(await ListEndpoints.AddEntry(
            listId,
            new EntryFieldsRequest(name, points, modelCount, wargear, enhancements, notes, sectionId, datasheet),
            Principal(context), db, ct));
        return UnitResult(list, list.Entries.MaxBy(e => e.SortOrder)!);
    }

    [McpServerTool(Name = "update_unit", Title = "Update a unit", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes a unit in one of the player's army lists. Only the fields given change; the rest keep their values. A text field given as an empty string is cleared. Enhancements and datasheet, when given, replace the current ones whole.")]
    public static async Task<string> UpdateUnit(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The unit id, from get_army_list.")] Guid unitId,
        [Description("Unit name.")] string? name = null,
        [Description("The unit's points.")] int? points = null,
        [Description("Number of models.")] int? modelCount = null,
        [Description("Wargear the unit takes, one item per line.")] string? wargear = null,
        [Description(EnhancementHelp)] IReadOnlyList<EnhancementDto>? enhancements = null,
        [Description("Notes on the unit.")] string? notes = null,
        [Description("Move the unit to this section id.")] Guid? sectionId = null,
        [Description(DatasheetHelp)] DatasheetDto? datasheet = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var current = ListOf(await ListEndpoints.GetList(listId, principal, db, ct));
        var unit = current.Entries.FirstOrDefault(e => e.Id == unitId) ?? throw new McpException("Not found, or not visible to you.");

        var list = ListOf(await ListEndpoints.UpdateEntry(
            listId, unitId,
            new EntryFieldsRequest(
                name ?? unit.Name, points ?? unit.Points, modelCount ?? unit.ModelCount, wargear ?? unit.Wargear,
                enhancements ?? unit.Enhancements, notes ?? unit.Notes, sectionId, datasheet ?? unit.Datasheet),
            principal, db, ct));
        return UnitResult(list, list.Entries.First(e => e.Id == unitId));
    }

    [McpServerTool(Name = "set_stat_line", Title = "Add or replace a named stat line", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a named stat line to a unit's datasheet, for models with their own profile such as a sergeant or a second model type. A line with the same name (ignoring case) is replaced in place; the unit's other lines and everything else are kept. Label stats with the game system's unit stat columns from list_game_systems.")]
    public static async Task<string> SetStatLine(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The unit id, from get_army_list.")] Guid unitId,
        [Description("The line's name, such as the model it belongs to.")] string name,
        [Description("{label, value} pairs, labelled with the system's unit stat columns.")] IReadOnlyList<StatDto> stats,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name) || !stats.Any(s => !string.IsNullOrWhiteSpace(s.Value)))
        {
            throw new McpException("A stat line needs a name and at least one stat with a value.");
        }
        var principal = Principal(context);
        var current = ListOf(await ListEndpoints.GetList(listId, principal, db, ct));
        var unit = current.Entries.FirstOrDefault(e => e.Id == unitId) ?? throw new McpException("Not found, or not visible to you.");

        var sheet = unit.Datasheet ?? new DatasheetDto();
        var lines = (sheet.StatLines ?? []).ToList();
        var line = new StatLineDto(name.Trim(), stats);
        var at = lines.FindIndex(l => string.Equals(l.Name.Trim(), line.Name, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            lines[at] = line;
        }
        else
        {
            lines.Add(line);
        }

        var list = ListOf(await ListEndpoints.UpdateEntry(
            listId, unitId,
            new EntryFieldsRequest(
                unit.Name, unit.Points, unit.ModelCount, unit.Wargear, unit.Enhancements, unit.Notes, null,
                sheet with { StatLines = lines }),
            principal, db, ct));
        return UnitResult(list, list.Entries.First(e => e.Id == unitId));
    }

    [McpServerTool(Name = "set_warlord", Title = "Set the warlord", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Makes a unit the list's warlord. A list has one warlord, so any other unit loses the mark. isWarlord false clears it from this unit.")]
    public static async Task<string> SetWarlord(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The unit id, from get_army_list.")] Guid unitId,
        [Description("False clears the warlord mark from this unit.")] bool isWarlord = true,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var list = ListOf(await ListEndpoints.SetWarlord(listId, unitId, new SetWarlordRequest(isWarlord), Principal(context), db, ct));
        return UnitResult(list, list.Entries.First(e => e.Id == unitId));
    }

    [McpServerTool(Name = "attach_unit", Title = "Attach a unit to another", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Attaches a unit to another unit in the same list, such as a character leading a squad; the unit moves into the other unit's section. Attachments are one level deep: a unit that has units attached can't be attached, and nothing can attach to an attached unit. Omitting attachToUnitId detaches the unit.")]
    public static async Task<string> AttachUnit(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The unit to attach, such as the character, from get_army_list.")] Guid unitId,
        [Description("The unit it joins, such as the squad it leads. Omitted detaches.")] Guid? attachToUnitId = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var list = ListOf(await ListEndpoints.AttachEntry(listId, unitId, new AttachEntryRequest(attachToUnitId), Principal(context), db, ct));
        return UnitResult(list, list.Entries.First(e => e.Id == unitId));
    }

    [McpServerTool(Name = "embark_unit", Title = "Embark a unit in a transport", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Puts a unit in a transport in the same list; the unit moves into the transport's section. A unit with leaders attached embarks with them, and embarking a leader embarks the unit it leads. One level deep: a transport can't embark, a unit carrying others can't embark, and a unit attached to another can't be a transport. Omitting transportUnitId disembarks the unit.")]
    public static async Task<string> EmbarkUnit(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The unit to embark, from get_army_list.")] Guid unitId,
        [Description("The transport unit. Omitted disembarks.")] Guid? transportUnitId = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var list = ListOf(await ListEndpoints.EmbarkEntry(listId, unitId, new EmbarkEntryRequest(transportUnitId), Principal(context), db, ct));
        return UnitResult(list, list.Entries.First(e => e.Id == unitId));
    }

    [McpServerTool(Name = "save_preset", Title = "Save a unit preset", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Saves a unit as a preset, so the player can drop it into any of their lists for the same game system from the app. Saving the same preset name for the same unit and system overwrites it.")]
    public static async Task<string> SavePreset(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("A game system key from list_game_systems.")] string gameSystemKey,
        [Description("Unit name.")] string unitName,
        [Description("Preset name, such as a loadout. Omitted uses the unit name.")] string? presetName = null,
        [Description("The unit's points.")] int? points = null,
        [Description("Number of models.")] int? modelCount = null,
        [Description("Wargear the unit takes, one item per line.")] string? wargear = null,
        [Description(EnhancementHelp)] IReadOnlyList<EnhancementDto>? enhancements = null,
        [Description("Notes on the unit.")] string? notes = null,
        [Description(DatasheetHelp)] DatasheetDto? datasheet = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.CreatePreset(
            new PresetFieldsRequest(gameSystemKey, presetName, unitName, points, modelCount, wargear, enhancements, notes, datasheet),
            Principal(context), db, ct));
    }

    internal static void RequireEdit(RequestContext<CallToolRequestParams> context)
    {
        if (!McpSetup.CanEdit(context.User))
        {
            throw new McpException(
                "This connection can only read. To let it edit, disconnect it under Profile > Connected apps, then connect again and allow editing.");
        }
    }

    private static ArmyListDto ListOf(IResult result) => (ArmyListDto)Value(result)!;

    // The list's own fields, without its units.
    private static string ListResult(ArmyListDto list) => Serialize(new
    {
        list.Id, list.Name, list.GameSystemKey, list.FactionName, list.Detachments, list.PointsLimit, list.Notes,
        list.GameMode, list.Total, Units = list.Entries.Count, list.RulesPackId, list.RulesPackIds,
    });

    private static string UnitResult(ArmyListDto list, ListEntryDto unit) => Serialize(new
    {
        Unit = unit,
        List = new { list.Id, list.Name, list.Total, list.PointsLimit, Units = list.Entries.Count },
    });
}
