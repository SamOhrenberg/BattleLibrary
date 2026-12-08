using System.ComponentModel;
using BattleLibrary.Api.Lists;
using BattleLibrary.Infrastructure.Persistence;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using static BattleLibrary.Api.Mcp.BattleLibraryTools;

namespace BattleLibrary.Api.Mcp;

// List-editing tools for connections the player allowed to edit. Each wraps an
// endpoint handler, so ownership and clipping match the app; none deletes.
[McpServerToolType]
public sealed class BattleLibraryEditTools
{
    private const string DatasheetHelp =
        "The unit's datasheet, copied as printed. statLines: one per profile, each with stats as {label, value} pairs " +
        "labelled with the game system's unit stat columns, and a name, such as the model it belongs to. A unit whose models " +
        "share one profile has one line, and its name may be blank. weapons: each has a name, a type naming one of the system's weapon types (such as Ranged or Melee), " +
        "stats labelled with that type's columns, keywords, and an optional carriedBy naming the models that carry it " +
        "(such as \"9 Rubric Marines\" or \"Aspiring Sorcerer\"; leave it out when the whole unit has it). abilities: a name, the full text, and an optional phase " +
        "(one of the system's phases, or Any) that lists the ability on the reference sheet's turn checklist. keywords and " +
        "factionKeywords: lists of words. Blank entries are dropped.";

    private const string EnhancementHelp =
        "Enhancements (or whatever the game system calls them), each a name with optional points that add to the unit's cost, " +
        "and optional text: what the enhancement does, copied for the player's reference.";

    private const string DetachmentHelp =
        "Detachments (or whatever the game system calls them), in order. Each has a name, optional points that add to the " +
        "list's total, and optional rules: the detachment's rules as the player wants them noted.";

    private const string PhaseHelp =
        "A phase name from the game system's phases (list_game_systems), or Any for any phase or a triggered moment. It puts the item " +
        "on the reference sheet's turn checklist; leave it out to keep it off.";

    private const string PackDetachmentHelp =
        "A detachment name: the item only prints for lists that take that detachment. Leave it out for every list.";

    private const string ChecklistHelp =
        "Extra turn checklist lines, each a phase (a phase name, or Any) and short text. Text before a colon prints bold, " +
        "such as \"Start: attempt Rituals\". They print beside the lines built from phase tags.";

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
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.CreateList(
            new ListFieldsRequest(name, gameSystemKey, factionName, detachments, pointsLimit, notes), Principal(context), db, ct));
    }

    [McpServerTool(Name = "update_army_list", Title = "Update an army list's details", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes one of the player's army lists: its name, game system, faction, detachments, points limit or notes. Only the fields given change; the rest keep their values. A text field given as an empty string is cleared. Detachments, when given, replace the current ones whole; use set_detachment to add or change one.")]
    public static async Task<string> UpdateArmyList(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The list's name.")] string? name = null,
        [Description("A game system key from list_game_systems.")] string? gameSystemKey = null,
        [Description("Faction, as the player writes it.")] string? factionName = null,
        [Description(DetachmentHelp)] IReadOnlyList<DetachmentDto>? detachments = null,
        [Description("Points limit.")] int? pointsLimit = null,
        [Description("Notes for the whole list.")] string? notes = null,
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
                notes ?? current.Notes),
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
            new ListFieldsRequest(current.Name, current.GameSystemKey, current.FactionName, detachments, current.PointsLimit, current.Notes),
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

    [McpServerTool(Name = "create_rules_pack", Title = "Create a rules pack", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates a rules pack: the player's own notes on an army's rules for one game system, which their lists pick for the printed reference sheet. Add rules with set_pack_rule and stratagems with set_stratagem, then pick it for a list with use_rules_pack. One pack can cover several detachments: give each detachment-only rule or stratagem its detachment.")]
    public static async Task<string> CreateRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("A game system key from list_game_systems. It can't change later.")] string gameSystemKey,
        [Description("The pack's name, such as the faction.")] string name,
        [Description("Abbreviations and notes for the sheet's header, such as \"MW = mortal wounds\".")] string? legend = null,
        [Description("Keywords the sheet's quick lookup lists units and weapons for, such as Psyker or Psychic. Up to 8.")] IReadOnlyList<string>? lookupKeywords = null,
        [Description(ChecklistHelp)] IReadOnlyList<ChecklistLineDto>? checklist = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.CreateRulesPack(
            new RulesPackRequest(gameSystemKey, name, legend, null, null, checklist, lookupKeywords), Principal(context), db, ct));
    }

    [McpServerTool(Name = "update_rules_pack", Title = "Update a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes a rules pack's name, legend, lookup keywords or checklist lines. Only the fields given change. Lookup keywords and checklist lines, when given, replace the current ones whole. Use set_pack_rule and set_stratagem for rules and stratagems.")]
    public static async Task<string> UpdateRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The pack's name.")] string? name = null,
        [Description("Abbreviations and notes for the sheet's header. An empty string clears it.")] string? legend = null,
        [Description("Keywords the sheet's quick lookup lists units and weapons for. Up to 8.")] IReadOnlyList<string>? lookupKeywords = null,
        [Description(ChecklistHelp)] IReadOnlyList<ChecklistLineDto>? checklist = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        return Unwrap(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Name = name ?? pack.Name,
            Legend = legend ?? pack.Legend,
            LookupKeywords = lookupKeywords ?? pack.LookupKeywords,
            Checklist = checklist ?? pack.Checklist,
        }, principal, db, ct));
    }

    [McpServerTool(Name = "set_pack_rule", Title = "Add or replace a rule in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a rule to a rules pack, such as an army rule or a detachment rule. A rule with the same name and detachment (ignoring case) is replaced in place. Write it in any mix of text, numbered steps, a table and a note; keep wording short for print. Text before a colon in a step or table cell prints bold.")]
    public static async Task<string> SetPackRule(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The rule's name, such as Cabal of Sorcerers.")] string name,
        [Description("What it is, such as Army rule or Detachment rule.")] string? kind = null,
        [Description(PackDetachmentHelp)] string? detachment = null,
        [Description("A short line printed beside the name: who has it, or when it's used.")] string? summary = null,
        [Description(PhaseHelp)] string? phase = null,
        [Description("The rule as prose.")] string? text = null,
        [Description("Numbered steps, in order.")] IReadOnlyList<string>? steps = null,
        [Description("Table column names; leave out for a table without a header, such as a list of options with their effects.")] IReadOnlyList<string>? columns = null,
        [Description("Table rows, each a list of cells in column order.")] IReadOnlyList<IReadOnlyList<string>>? rows = null,
        [Description("A note printed under the rule, such as a clarification.")] string? note = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A rule needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var rule = new PackRuleDto(name.Trim(), kind, detachment, summary, phase, text, steps, columns, rows, note);
        var rules = Upsert(pack.Rules, rule, r => r.Name, r => r.Detachment);
        return Unwrap(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Rules = rules }, principal, db, ct));
    }

    [McpServerTool(Name = "set_stratagem", Title = "Add or replace a stratagem in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a stratagem to a rules pack. One with the same name and detachment (ignoring case) is replaced in place. Keep when, target and effect short for print.")]
    public static async Task<string> SetStratagem(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The stratagem's name.")] string name,
        [Description("Its type, such as Battle Tactic or Epic Deed.")] string? type = null,
        [Description("Its CP cost, as text, such as 1 or 1/2.")] string? cp = null,
        [Description(PackDetachmentHelp)] string? detachment = null,
        [Description(PhaseHelp)] string? phase = null,
        [Description("When it's used.")] string? when = null,
        [Description("What it targets.")] string? target = null,
        [Description("What it does.")] string? effect = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A stratagem needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var stratagem = new StratagemDto(name.Trim(), type, cp, detachment, phase, when, target, effect);
        var stratagems = Upsert(pack.Stratagems, stratagem, s => s.Name, s => s.Detachment);
        return Unwrap(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Stratagems = stratagems }, principal, db, ct));
    }

    [McpServerTool(Name = "use_rules_pack", Title = "Pick a list's rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Picks the rules pack an army list prints on its reference sheet. The pack must be for the list's game system. Omitting packId clears it.")]
    public static async Task<string> UseRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("The pack id. Omitted clears the list's pack.")] Guid? packId = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var list = ListOf(await ListEndpoints.SetRulesPack(listId, new SetRulesPackRequest(packId), Principal(context), db, ct));
        return Serialize(new { list.Id, list.Name, list.GameSystemKey, list.RulesPackId });
    }

    private static RulesPackDto PackOf(IResult result) => (RulesPackDto)Value(result)!;

    private static RulesPackRequest RequestOf(RulesPackDto pack) => new(
        pack.GameSystemKey, pack.Name, pack.Legend, pack.Rules, pack.Stratagems, pack.Checklist, pack.LookupKeywords);

    // Replaces the item with the same name and detachment, ignoring case, or adds it.
    private static List<T> Upsert<T>(IEnumerable<T> items, T item, Func<T, string> name, Func<T, string?> detachment)
    {
        static string Key(string? s) => s?.Trim() ?? string.Empty;
        var list = items.ToList();
        var at = list.FindIndex(x =>
            string.Equals(Key(name(x)), Key(name(item)), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Key(detachment(x)), Key(detachment(item)), StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            list[at] = item;
        }
        else
        {
            list.Add(item);
        }
        return list;
    }

    private static void RequireEdit(RequestContext<CallToolRequestParams> context)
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
        list.Total, Units = list.Entries.Count, list.RulesPackId,
    });

    private static string UnitResult(ArmyListDto list, ListEntryDto unit) => Serialize(new
    {
        Unit = unit,
        List = new { list.Id, list.Name, list.Total, list.PointsLimit, Units = list.Entries.Count },
    });
}
