using System.ComponentModel;
using BattleLibrary.Api.Lists;
using BattleLibrary.Infrastructure.Persistence;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using static BattleLibrary.Api.Mcp.BattleLibraryEditTools;
using static BattleLibrary.Api.Mcp.BattleLibraryTools;

namespace BattleLibrary.Api.Mcp;

// Rules pack editing tools, for connections allowed to edit. Writes answer with
// the item changed and the pack's counts, not the whole pack.
[McpServerToolType]
public sealed class BattleLibraryPackTools
{
    private const string PhaseHelp =
        "A phase name from the game system's phases (list_game_systems), or Any for any phase or a triggered moment. It puts the item " +
        "on the reference sheet's turn checklist; leave it out to keep it off.";

    private const string PackDetachmentHelp =
        "A detachment name: the item only prints for lists that take that detachment. Leave it out for every list. " +
        "Names match ignoring case, spacing and curly quotes.";

    private const string ChecklistHelp =
        "Extra turn checklist lines, each a phase (a phase name, or Any), short text, and optionally a detachment and game modes " +
        "that limit which lists print it. Text before a colon prints bold, such as \"Start: attempt Rituals\". They print beside " +
        "the lines built from phase tags.";

    private const string GameModesHelp =
        "Game modes the item is for, such as Boarding Actions or Crusade: it prints only for lists in one of them. " +
        "Leave it out for every game mode.";

    private const string SourceHelp =
        "Where it was copied from: name (such as Wahapedia or a codex), url (http or https), retrieved (a date, YYYY-MM-DD) and " +
        "version (an errata or dataslate note). Leave it out to use the pack's source.";

    private const string MatchHelp = "Matched with the detachment, ignoring case, spacing and curly quotes.";

    [McpServerTool(Name = "create_rules_pack", Title = "Create a rules pack", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Creates a rules pack: the player's own notes on an army's rules for one game system, which their lists pick for the printed reference sheet. " +
        "Add rules with set_pack_rule or set_pack_rules, stratagems with set_stratagem or set_stratagems, enhancements with set_pack_enhancement or " +
        "set_pack_enhancements, and detachments with set_pack_detachment, then pick it for a list with use_rules_pack. One pack can cover several " +
        "detachments, and a list can use several packs, such as a faction pack and a detachment pack. A pack holds up to 100 rules, 200 stratagems, " +
        "100 enhancements, 40 detachments and 100 checklist lines; going over is an error.")]
    public static async Task<string> CreateRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("A game system key from list_game_systems. It can't change later.")] string gameSystemKey,
        [Description("The pack's name, such as the faction.")] string name,
        [Description("Abbreviations and notes for the sheet's header, such as \"MW = mortal wounds\".")] string? legend = null,
        [Description("Keywords the sheet's quick lookup lists units and weapons for, such as Psyker or Psychic. Up to 8.")] IReadOnlyList<string>? lookupKeywords = null,
        [Description(ChecklistHelp)] IReadOnlyList<ChecklistLineDto>? checklist = null,
        [Description("Where the pack's rules were copied from: name, url, retrieved (YYYY-MM-DD) and version. Printed on the reference sheet.")] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.CreateRulesPack(
            new RulesPackRequest(gameSystemKey, name, legend, null, null, checklist, lookupKeywords, source), Principal(context), db, ct));
    }

    [McpServerTool(Name = "update_rules_pack", Title = "Update a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Changes a rules pack's name, legend, source, lookup keywords or checklist lines. Only the fields given change. Lookup keywords and checklist lines, " +
        "when given, replace the current ones whole. Use set_pack_rule, set_stratagem, set_pack_enhancement and set_pack_detachment for the rest. " +
        "Answers with those fields and the pack's counts.")]
    public static async Task<string> UpdateRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The pack's name.")] string? name = null,
        [Description("Abbreviations and notes for the sheet's header. An empty string clears it.")] string? legend = null,
        [Description("Keywords the sheet's quick lookup lists units and weapons for. Up to 8.")] IReadOnlyList<string>? lookupKeywords = null,
        [Description(ChecklistHelp)] IReadOnlyList<ChecklistLineDto>? checklist = null,
        [Description("Where the pack's rules were copied from: name, url, retrieved (YYYY-MM-DD) and version. An empty object clears it.")] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Name = name ?? pack.Name,
            Legend = legend ?? pack.Legend,
            LookupKeywords = lookupKeywords ?? pack.LookupKeywords,
            Checklist = checklist ?? pack.Checklist,
            Source = source ?? pack.Source,
        }, principal, db, ct));
        return Serialize(new { saved.Name, saved.Legend, saved.Source, saved.LookupKeywords, saved.Checklist, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "set_pack_rule", Title = "Add or replace a rule in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a rule to a rules pack, such as an army rule or a detachment rule. A rule with the same name and detachment (ignoring case, spacing and curly quotes) " +
        "is replaced in place. Write it in any mix of text, numbered steps, a table and a note; keep wording short for print. Text before a colon in a step or table cell " +
        "prints bold. Use use \"building\" for an army-building constraint (such as a points cap by battle size): it shows while building the list and never prints. " +
        "Answers with the rule as saved, whether it was added or replaced, and the pack's counts. A full pack or text over a limit is an error naming the limit.")]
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
        [Description("How often it can be used, such as \"Each ability once per battle\". Printed under the name.")] string? usage = null,
        [Description("sheet (the default) prints it on the reference sheet; building shows it while building the list instead.")] string? use = null,
        [Description(GameModesHelp)] IReadOnlyList<string>? gameModes = null,
        [Description(SourceHelp)] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A rule needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var rule = new PackRuleDto(name.Trim(), kind, detachment, summary, phase, text, steps, columns, rows, note, usage, use, gameModes, source);
        var (rules, replaced) = Upsert(pack.Rules, rule, r => r.Name, r => r.Detachment);
        if (!replaced && rules.Count > ListEndpoints.MaxPackRules)
        {
            throw new McpException(Full(pack, "rules", ListEndpoints.MaxPackRules));
        }
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Rules = rules }, principal, db, ct));
        return Serialize(new
        {
            Result = replaced ? "replaced" : "added",
            Rule = saved.Rules.FirstOrDefault(r => Matches(r.Name, r.Detachment, rule.Name, rule.Detachment)),
            Pack = Summary(saved),
        });
    }

    [McpServerTool(Name = "set_pack_rules", Title = "Add or replace several rules in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds or replaces many rules in one call, each as set_pack_rule would: a rule with the same name and detachment (ignoring case, spacing and curly quotes) " +
        "is replaced in place. Each rule has name (required), kind, detachment, summary, phase, text, steps, columns, rows, note, usage, use, gameModes and source, " +
        "as in set_pack_rule. Every rule that fits is saved; one that doesn't (no name, text over a limit, or a full pack) is skipped. " +
        "Answers with a result per rule (added, replaced or failed with the reason) and the pack's counts.")]
    public static async Task<string> SetPackRules(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The rules, in order.")] IReadOnlyList<PackRuleDto> rules,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var (all, results) = UpsertMany(
            pack.Rules, rules, r => r.Name, r => r.Detachment, r => r with { Name = r.Name.Trim() },
            "A rule needs a name.", ListEndpoints.RuleProblems, Full(pack, "rules", ListEndpoints.MaxPackRules), ListEndpoints.MaxPackRules);
        var saved = results.Any(r => r.Error is null)
            ? PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Rules = all }, principal, db, ct))
            : pack;
        return Batch(results, saved);
    }

    [McpServerTool(Name = "remove_pack_rule", Title = "Remove a rule from a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes one rule from a rules pack, found by name and detachment the way set_pack_rule matches them. Answers with the removed rule and the pack's counts. " +
        "Nothing matching is an error that names the detachments a rule with that name has.")]
    public static async Task<string> RemovePackRule(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The rule's name. " + MatchHelp)] string name,
        [Description("The rule's detachment; leave out for a rule that prints for every list.")] string? detachment = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var removed = pack.Rules.FirstOrDefault(r => Matches(r.Name, r.Detachment, name, detachment))
            ?? throw new McpException(NotFound("rule", name, detachment, pack.Rules.Where(r => PackNames.Same(r.Name, name)).Select(r => r.Detachment)));
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Rules = [.. pack.Rules.Where(r => !ReferenceEquals(r, removed))],
        }, principal, db, ct));
        return Serialize(new { Removed = removed, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "set_stratagem", Title = "Add or replace a stratagem in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds a stratagem to a rules pack. One with the same name and detachment (ignoring case, spacing and curly quotes) is replaced in place. " +
        "Keep when, target and effect short for print. Answers with the stratagem as saved, whether it was added or replaced, and the pack's counts. " +
        "A full pack or text over a limit is an error naming the limit.")]
    public static async Task<string> SetStratagem(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The stratagem's name.")] string name,
        [Description("Its type, such as Battle Tactic or Epic Deed.")] string? type = null,
        [Description("Its CP cost, as text, such as 1 or 1/2.")] string? cp = null,
        [Description(PackDetachmentHelp)] string? detachment = null,
        [Description(PhaseHelp + " For a stratagem used in several phases, give phases instead.")] string? phase = null,
        [Description("When it's used.")] string? when = null,
        [Description("What it targets.")] string? target = null,
        [Description("What it does.")] string? effect = null,
        [Description("Every phase it can be used in, such as [\"Shooting\", \"Fight\"]. Wins over phase when both are given.")] IReadOnlyList<string>? phases = null,
        [Description("Whose turn: yours, opponents or either.")] string? turn = null,
        [Description("How often: phase, turn, round or battle, printed as \"Once per battle\" and so on.")] string? limit = null,
        [Description("Restrictions, such as \"Not on Titanic units\".")] string? restrictions = null,
        [Description(GameModesHelp)] IReadOnlyList<string>? gameModes = null,
        [Description(SourceHelp)] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A stratagem needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var stratagem = new StratagemDto(name.Trim(), type, cp, detachment, phase, when, target, effect, phases, turn, limit, restrictions, gameModes, source);
        var (stratagems, replaced) = Upsert(pack.Stratagems, stratagem, s => s.Name, s => s.Detachment);
        if (!replaced && stratagems.Count > ListEndpoints.MaxStratagems)
        {
            throw new McpException(Full(pack, "stratagems", ListEndpoints.MaxStratagems));
        }
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Stratagems = stratagems }, principal, db, ct));
        return Serialize(new
        {
            Result = replaced ? "replaced" : "added",
            Stratagem = saved.Stratagems.FirstOrDefault(s => Matches(s.Name, s.Detachment, stratagem.Name, stratagem.Detachment)),
            Pack = Summary(saved),
        });
    }

    [McpServerTool(Name = "set_stratagems", Title = "Add or replace several stratagems in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds or replaces many stratagems in one call, each as set_stratagem would: one with the same name and detachment (ignoring case, spacing and curly quotes) " +
        "is replaced in place. Each stratagem has name (required), type, cp, detachment, phase or phases, turn, limit, when, target, effect, restrictions, gameModes " +
        "and source, as in set_stratagem. Every stratagem that fits is saved; one that doesn't (no name, text over a limit, or a full pack) is skipped. " +
        "Answers with a result per stratagem (added, replaced or failed with the reason) and the pack's counts.")]
    public static async Task<string> SetStratagems(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The stratagems, in order.")] IReadOnlyList<StratagemDto> stratagems,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var (all, results) = UpsertMany(
            pack.Stratagems, stratagems, s => s.Name, s => s.Detachment, s => s with { Name = s.Name.Trim() },
            "A stratagem needs a name.", ListEndpoints.StratagemProblems, Full(pack, "stratagems", ListEndpoints.MaxStratagems), ListEndpoints.MaxStratagems);
        var saved = results.Any(r => r.Error is null)
            ? PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Stratagems = all }, principal, db, ct))
            : pack;
        return Batch(results, saved);
    }

    [McpServerTool(Name = "remove_stratagem", Title = "Remove a stratagem from a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes one stratagem from a rules pack, found by name and detachment the way set_stratagem matches them. Answers with the removed stratagem and the " +
        "pack's counts. Nothing matching is an error that names the detachments a stratagem with that name has.")]
    public static async Task<string> RemoveStratagem(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The stratagem's name. " + MatchHelp)] string name,
        [Description("The stratagem's detachment; leave out for one that prints for every list.")] string? detachment = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var removed = pack.Stratagems.FirstOrDefault(s => Matches(s.Name, s.Detachment, name, detachment))
            ?? throw new McpException(NotFound("stratagem", name, detachment, pack.Stratagems.Where(s => PackNames.Same(s.Name, name)).Select(s => s.Detachment)));
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Stratagems = [.. pack.Stratagems.Where(s => !ReferenceEquals(s, removed))],
        }, principal, db, ct));
        return Serialize(new { Removed = removed, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "set_pack_enhancement", Title = "Add or replace an enhancement in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds an enhancement to a rules pack. One with the same name and detachment (ignoring case, spacing and curly quotes) is replaced in place. " +
        "A unit's enhancement with the same name links to it: the reference sheet prints the pack's effect, and check_rules_pack warns when the unit's points " +
        "or keywords don't match. Answers with the enhancement as saved, whether it was added or replaced, and the pack's counts.")]
    public static async Task<string> SetPackEnhancement(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The enhancement's name.")] string name,
        [Description("Its points cost.")] int? points = null,
        [Description(PackDetachmentHelp)] string? detachment = null,
        [Description("Who can take it, as printed, such as \"Thousand Sons Psyker model only\".")] string? bearer = null,
        [Description("Keywords a bearer's datasheet needs, such as [\"Psyker\"], for check_rules_pack's warnings.")] IReadOnlyList<string>? bearerKeywords = null,
        [Description("What it does.")] string? effect = null,
        [Description("True for an upgrade bought for a unit rather than an enhancement given to a character.")] bool upgrade = false,
        [Description(GameModesHelp)] IReadOnlyList<string>? gameModes = null,
        [Description(SourceHelp)] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("An enhancement needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var enhancement = new PackEnhancementDto(name.Trim(), points, detachment, bearer, bearerKeywords, effect, upgrade, gameModes, source);
        var (enhancements, replaced) = Upsert(pack.Enhancements ?? [], enhancement, e => e.Name, e => e.Detachment);
        if (!replaced && enhancements.Count > ListEndpoints.MaxEnhancements)
        {
            throw new McpException(Full(pack, "enhancements", ListEndpoints.MaxEnhancements));
        }
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Enhancements = enhancements }, principal, db, ct));
        return Serialize(new
        {
            Result = replaced ? "replaced" : "added",
            Enhancement = saved.Enhancements?.FirstOrDefault(e => Matches(e.Name, e.Detachment, enhancement.Name, enhancement.Detachment)),
            Pack = Summary(saved),
        });
    }

    [McpServerTool(Name = "set_pack_enhancements", Title = "Add or replace several enhancements in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Adds or replaces many enhancements in one call, each as set_pack_enhancement would. Each has name (required), points, detachment, bearer, " +
        "bearerKeywords, effect, upgrade, gameModes and source. Every enhancement that fits is saved; one that doesn't is skipped. " +
        "Answers with a result per enhancement (added, replaced or failed with the reason) and the pack's counts.")]
    public static async Task<string> SetPackEnhancements(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The enhancements, in order.")] IReadOnlyList<PackEnhancementDto> enhancements,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var (all, results) = UpsertMany(
            pack.Enhancements ?? [], enhancements, e => e.Name, e => e.Detachment, e => e with { Name = e.Name.Trim() },
            "An enhancement needs a name.", ListEndpoints.EnhancementProblems, Full(pack, "enhancements", ListEndpoints.MaxEnhancements), ListEndpoints.MaxEnhancements);
        var saved = results.Any(r => r.Error is null)
            ? PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Enhancements = all }, principal, db, ct))
            : pack;
        return Batch(results, saved);
    }

    [McpServerTool(Name = "remove_pack_enhancement", Title = "Remove an enhancement from a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes one enhancement from a rules pack, found by name and detachment the way set_pack_enhancement matches them. Answers with the removed " +
        "enhancement and the pack's counts. Nothing matching is an error.")]
    public static async Task<string> RemovePackEnhancement(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The enhancement's name. " + MatchHelp)] string name,
        [Description("The enhancement's detachment; leave out for one for every list.")] string? detachment = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var current = pack.Enhancements ?? [];
        var removed = current.FirstOrDefault(e => Matches(e.Name, e.Detachment, name, detachment))
            ?? throw new McpException(NotFound("enhancement", name, detachment, current.Where(e => PackNames.Same(e.Name, name)).Select(e => e.Detachment)));
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Enhancements = [.. current.Where(e => !ReferenceEquals(e, removed))],
        }, principal, db, ct));
        return Serialize(new { Removed = removed, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "set_pack_detachment", Title = "Declare a detachment in a rules pack", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Declares a detachment in a rules pack, or replaces the one with the same name (ignoring case, spacing and curly quotes). Declaring is optional: " +
        "items name their detachment as text either way. Once a pack declares any, check_rules_pack warns about items naming an undeclared one, about lists " +
        "taking detachments that can't be combined, and about detachment points that differ. Answers with the detachment and the pack's counts.")]
    public static async Task<string> SetPackDetachment(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The detachment's name.")] string name,
        [Description("Its points cost, if it has one.")] int? points = null,
        [Description("Tags other detachments can name in cantCombineWith, such as [\"Mutant\"].")] IReadOnlyList<string>? tags = null,
        [Description("Detachment names or tags a list can't take alongside it.")] IReadOnlyList<string>? cantCombineWith = null,
        [Description("Game modes it exists in, such as [\"Boarding Actions\"]; leave out for every mode.")] IReadOnlyList<string>? gameModes = null,
        [Description("A short note, such as who can take it.")] string? note = null,
        [Description(SourceHelp)] SourceDto? source = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var detachment = new PackDetachmentDto(name, points, tags, cantCombineWith, gameModes, note, source);
        if (ListEndpoints.DetachmentProblems(detachment) is { Count: > 0 } wrong)
        {
            throw new McpException(string.Join(" ", wrong));
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("A detachment needs a name.");
        }
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var (detachments, replaced) = Upsert(pack.Detachments ?? [], detachment with { Name = name.Trim() }, d => d.Name, _ => null);
        if (!replaced && detachments.Count > ListEndpoints.MaxPackDetachments)
        {
            throw new McpException(Full(pack, "detachments", ListEndpoints.MaxPackDetachments));
        }
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with { Detachments = detachments }, principal, db, ct));
        return Serialize(new
        {
            Result = replaced ? "replaced" : "added",
            Detachment = saved.Detachments?.FirstOrDefault(d => PackNames.Same(d.Name, name)),
            Pack = Summary(saved),
        });
    }

    [McpServerTool(Name = "remove_pack_detachment", Title = "Remove a declared detachment from a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes a declared detachment from a rules pack. Its rules, stratagems and enhancements stay; remove those separately. Answers with the removed " +
        "detachment and the pack's counts. Nothing matching is an error.")]
    public static async Task<string> RemovePackDetachment(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The detachment's name, matched ignoring case, spacing and curly quotes.")] string name,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        var current = pack.Detachments ?? [];
        var removed = current.FirstOrDefault(d => PackNames.Same(d.Name, name))
            ?? throw new McpException($"The pack declares no detachment named \"{name.Trim()}\".");
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Detachments = [.. current.Where(d => !ReferenceEquals(d, removed))],
        }, principal, db, ct));
        return Serialize(new { Removed = removed, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "remove_checklist_line", Title = "Remove a checklist line from a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes the rules pack's checklist lines with this text (ignoring case and spacing), only in one phase when a phase is given. " +
        "Answers with the lines removed and the pack's counts. Nothing matching is an error.")]
    public static async Task<string> RemoveChecklistLine(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("The line's text.")] string text,
        [Description("Only lines in this phase (a phase name, or Any).")] string? phase = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var principal = Principal(context);
        var pack = PackOf(await ListEndpoints.GetRulesPack(packId, principal, db, ct));
        bool Hit(ChecklistLineDto c) => PackNames.Same(c.Text, text) && (phase is null || PackNames.Same(c.Phase, phase));
        var removed = pack.Checklist.Where(Hit).ToList();
        if (removed.Count == 0)
        {
            throw new McpException($"The pack has no checklist line \"{text.Trim()}\"{(phase is null ? "" : $" in {phase.Trim()}")}.");
        }
        var saved = PackOf(await ListEndpoints.UpdateRulesPack(packId, RequestOf(pack) with
        {
            Checklist = [.. pack.Checklist.Where(c => !Hit(c))],
        }, principal, db, ct));
        return Serialize(new { Removed = removed, Pack = Summary(saved) });
    }

    [McpServerTool(Name = "delete_rules_pack", Title = "Delete a rules pack", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Deletes one of the player's rules packs for good. While lists use it, it is refused with their names, unless clearLists is true: then it is " +
        "taken out of those lists first. Answers with the deleted pack and the lists it was taken out of.")]
    public static async Task<string> DeleteRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The pack id.")] Guid packId,
        [Description("True takes the pack out of lists that use it; false (the default) refuses while any do.")] bool clearLists = false,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        return Unwrap(await ListEndpoints.DeleteRulesPack(packId, clearLists, Principal(context), db, ct));
    }

    [McpServerTool(Name = "use_rules_pack", Title = "Pick a list's rules packs", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Picks the rules packs an army list prints on its reference sheet. packId sets just that one pack; packIds sets several in priority order " +
        "(up to 5, such as a faction pack then a detachment pack), and when two packs have the same item the first one's copy prints. Omitting both clears them. " +
        "Every pack must be for the list's game system. check_rules_pack then shows whether the list matches the packs.")]
    public static async Task<string> UseRulesPack(
        RequestContext<CallToolRequestParams> context, BattleLibraryDbContext db,
        [Description("The list id.")] Guid listId,
        [Description("One pack id for the list. Omitted with packIds also omitted clears the list's packs.")] Guid? packId = null,
        [Description("Several pack ids in priority order. Wins over packId when both are given.")] IReadOnlyList<Guid>? packIds = null,
        CancellationToken ct = default)
    {
        RequireEdit(context);
        var ids = packIds ?? (packId is { } one ? [one] : []);
        var list = (ArmyListDto)Value(await ListEndpoints.SetRulesPacks(listId, new SetRulesPacksRequest(ids), Principal(context), db, ct))!;
        return Serialize(new { list.Id, list.Name, list.GameSystemKey, list.RulesPackId, list.RulesPackIds });
    }

    internal sealed record ItemResult(int Index, string? Name, string? Detachment, string Result, string? Error = null);

    private static RulesPackDto PackOf(IResult result) => (RulesPackDto)Value(result)!;

    private static RulesPackRequest RequestOf(RulesPackDto pack) => new(
        pack.GameSystemKey, pack.Name, pack.Legend, pack.Rules, pack.Stratagems, pack.Checklist, pack.LookupKeywords,
        pack.Source ?? new SourceDto(), pack.Detachments ?? [], pack.Enhancements ?? []);

    // The pack without its contents: counts, limits and detachments.
    internal static object Summary(RulesPackDto p) => new
    {
        p.Id,
        p.Name,
        p.UpdatedAt,
        Rules = p.Rules.Count,
        Stratagems = p.Stratagems.Count,
        Enhancements = p.Enhancements?.Count ?? 0,
        DeclaredDetachments = p.Detachments?.Count ?? 0,
        ChecklistLines = p.Checklist.Count,
        Limits = new
        {
            Rules = ListEndpoints.MaxPackRules,
            Stratagems = ListEndpoints.MaxStratagems,
            Enhancements = ListEndpoints.MaxEnhancements,
            DeclaredDetachments = ListEndpoints.MaxPackDetachments,
            ChecklistLines = ListEndpoints.MaxChecklist,
        },
        ForEveryList = new
        {
            Rules = p.Rules.Count(r => PackNames.Key(r.Detachment).Length == 0),
            Stratagems = p.Stratagems.Count(s => PackNames.Key(s.Detachment).Length == 0),
            Enhancements = (p.Enhancements ?? []).Count(e => PackNames.Key(e.Detachment).Length == 0),
        },
        Detachments = p.DetachmentsUsed ?? [],
    };

    private static string Batch(List<ItemResult> results, RulesPackDto saved) => Serialize(new
    {
        Saved = results.Count(r => r.Error is null),
        Failed = results.Count(r => r.Error is not null),
        Results = results,
        Pack = Summary(saved),
    });

    private static bool Matches(string name, string? detachment, string otherName, string? otherDetachment) =>
        PackNames.Same(name, otherName) && PackNames.Same(detachment, otherDetachment);

    private static string Full(RulesPackDto pack, string items, int max) =>
        $"The pack is full: \"{pack.Name}\" holds at most {max} {items}. Remove some, or put some in another pack.";

    private static string NotFound(string item, string name, string? detachment, IEnumerable<string?> elsewhere)
    {
        var where = string.IsNullOrWhiteSpace(detachment) ? "for every list" : $"for {detachment.Trim()}";
        var others = elsewhere.Select(d => string.IsNullOrWhiteSpace(d) ? "every list" : d).ToList();
        return others.Count == 0
            ? $"The pack has no {item} named \"{name.Trim()}\"."
            : $"The pack has no {item} named \"{name.Trim()}\" {where}. It has one for: {string.Join(", ", others)}.";
    }

    // Replaces the item with the same name and detachment, or adds it.
    private static (List<T> Items, bool Replaced) Upsert<T>(IEnumerable<T> items, T item, Func<T, string> name, Func<T, string?> detachment)
    {
        var list = items.ToList();
        var at = list.FindIndex(x => Matches(name(x), detachment(x), name(item), detachment(item)));
        if (at >= 0)
        {
            list[at] = item;
        }
        else
        {
            list.Add(item);
        }
        return (list, at >= 0);
    }

    private static (List<T> Items, List<ItemResult> Results) UpsertMany<T>(
        IEnumerable<T> current, IReadOnlyList<T> incoming, Func<T, string> name, Func<T, string?> detachment, Func<T, T> tidy,
        string nameless, Func<T, IReadOnlyList<string>> problems, string full, int max)
    {
        var items = current.ToList();
        var results = new List<ItemResult>();
        for (var i = 0; i < incoming.Count; i++)
        {
            var item = incoming[i];
            var (n, d) = (name(item), detachment(item));
            if (string.IsNullOrWhiteSpace(n))
            {
                results.Add(new(i, n, d, "failed", nameless));
                continue;
            }
            if (problems(item) is { Count: > 0 } wrong)
            {
                results.Add(new(i, n.Trim(), d, "failed", string.Join(" ", wrong)));
                continue;
            }
            var (next, replaced) = Upsert(items, tidy(item), name, detachment);
            if (!replaced && next.Count > max)
            {
                results.Add(new(i, n.Trim(), d, "failed", full));
                continue;
            }
            items = next;
            results.Add(new(i, n.Trim(), d, replaced ? "replaced" : "added"));
        }
        return (items, results);
    }
}
