using BattleLibrary.Domain.Lists;

namespace BattleLibrary.Api.Lists;

// Compares a list with its rules packs. Every finding is a warning for the
// player; nothing here blocks a save or uses game data beyond their own packs.
internal static class PackCheck
{
    public static RulesPackCheckDto Run(ArmyList list, IReadOnlyList<RulesPack> packs)
    {
        var taken = list.Detachments.Select(d => d.Name)
            .Where(n => PackNames.Key(n).Length > 0)
            .DistinctBy(PackNames.Key)
            .ToList();
        var named = DetachmentUses(packs);
        var warnings = new List<PackWarningDto>();
        if (packs.Count > 0)
        {
            Detachments(taken, named, warnings);
            Duplicates(packs, warnings);
            Undeclared(packs, named, warnings);
            Declared(list, packs, taken, warnings);
            Enhancements(list, packs, taken, warnings);
            Abilities(list, packs, warnings);
        }
        return new RulesPackCheckDto(list.Id, [.. packs.Select(p => new NamedRefDto(p.Id, p.Name))], taken, named, warnings);
    }

    // Detachments the packs declare or their items name, merged by key, in first-use order.
    public static List<DetachmentUseDto> DetachmentUses(IEnumerable<RulesPack> packs)
    {
        var found = new List<DetachmentUseDto>();
        void Add(string? name, int rules, int stratagems, int enhancements, bool declared)
        {
            if (PackNames.Key(name).Length == 0)
            {
                return;
            }
            var at = found.FindIndex(d => PackNames.Same(d.Name, name));
            if (at < 0)
            {
                found.Add(new(name!.Trim(), rules, stratagems, enhancements, declared));
                return;
            }
            var d = found[at];
            found[at] = d with
            {
                Rules = d.Rules + rules,
                Stratagems = d.Stratagems + stratagems,
                Enhancements = d.Enhancements + enhancements,
                Declared = d.Declared || declared,
            };
        }
        foreach (var pack in packs)
        {
            pack.Detachments.ForEach(d => Add(d.Name, 0, 0, 0, true));
            pack.Rules.ForEach(r => Add(r.Detachment, 1, 0, 0, false));
            pack.Stratagems.ForEach(s => Add(s.Detachment, 0, 1, 0, false));
            pack.Enhancements.ForEach(e => Add(e.Detachment, 0, 0, 1, false));
        }
        return found;
    }

    private static void Detachments(List<string> taken, List<DetachmentUseDto> named, List<PackWarningDto> warnings)
    {
        foreach (var name in taken.Where(n => !named.Any(d => PackNames.Same(d.Name, n))))
        {
            var close = named.FirstOrDefault(d => PackNames.Close(d.Name, name))?.Name;
            warnings.Add(new("list-only", name, close, close is null
                ? $"The list takes \"{name}\" but its rules packs have nothing for it."
                : $"The list takes \"{name}\" but its rules packs have nothing for it. Did you mean \"{close}\"?"));
        }
        foreach (var d in named.Where(d => !taken.Any(n => PackNames.Same(d.Name, n)) && d.Rules + d.Stratagems + d.Enhancements > 0))
        {
            var close = taken.FirstOrDefault(n => PackNames.Close(d.Name, n));
            warnings.Add(new("pack-only", d.Name, close, close is null
                ? $"The packs' {Items(d)} for \"{d.Name}\" don't print for this list, which doesn't take it."
                : $"The packs' {Items(d)} for \"{d.Name}\" don't print for this list. Did you mean \"{close}\"?"));
        }
        for (var i = 0; i < named.Count; i++)
        {
            foreach (var other in named.Skip(i + 1).Where(o => PackNames.Close(o.Name, named[i].Name)))
            {
                warnings.Add(new("spelling", other.Name, named[i].Name,
                    $"The packs name both \"{named[i].Name}\" and \"{other.Name}\". Is one a typo?"));
            }
        }
    }

    // The same item in two packs prints once: the first pack's copy.
    private static void Duplicates(IReadOnlyList<RulesPack> packs, List<PackWarningDto> warnings)
    {
        void Find<T>(string what, Func<RulesPack, IEnumerable<T>> items, Func<T, string> name, Func<T, string?> detachment)
        {
            var seen = new Dictionary<(string, string), (string Name, RulesPack Pack)>();
            foreach (var pack in packs)
            {
                foreach (var item in items(pack))
                {
                    var key = (PackNames.Key(name(item)), PackNames.Key(detachment(item)));
                    if (!seen.TryGetValue(key, out var first))
                    {
                        seen[key] = (name(item), pack);
                    }
                    else if (first.Pack != pack)
                    {
                        warnings.Add(new("duplicate", name(item), null,
                            $"The {what} \"{name(item)}\" is in both \"{first.Pack.Name}\" and \"{pack.Name}\"; the copy in \"{first.Pack.Name}\" prints."));
                    }
                }
            }
        }
        Find("rule", p => p.Rules, r => r.Name, r => r.Detachment);
        Find("stratagem", p => p.Stratagems, s => s.Name, s => s.Detachment);
        Find("enhancement", p => p.Enhancements, e => e.Name, e => e.Detachment);
    }

    // Once a pack declares detachments, an item naming any other is likely a typo.
    private static void Undeclared(IReadOnlyList<RulesPack> packs, List<DetachmentUseDto> named, List<PackWarningDto> warnings)
    {
        var declared = packs.SelectMany(p => p.Detachments).Select(d => d.Name).ToList();
        if (declared.Count == 0)
        {
            return;
        }
        foreach (var d in named.Where(d => !d.Declared))
        {
            var close = declared.FirstOrDefault(n => PackNames.Close(n, d.Name));
            warnings.Add(new("undeclared", d.Name, close,
                $"\"{d.Name}\" isn't one of the declared detachments ({string.Join(", ", declared)})." +
                (close is null ? "" : $" Did you mean \"{close}\"?")));
        }
    }

    // Combinations the declared detachments rule out, and points that differ.
    private static void Declared(ArmyList list, IReadOnlyList<RulesPack> packs, List<string> taken, List<PackWarningDto> warnings)
    {
        var declared = packs.SelectMany(p => p.Detachments).DistinctBy(d => PackNames.Key(d.Name)).ToList();
        PackDetachment? Find(string name) => declared.FirstOrDefault(d => PackNames.Same(d.Name, name));

        var reported = new HashSet<(string, string)>();
        foreach (var a in taken)
        {
            if (Find(a) is not { } rule)
            {
                continue;
            }
            foreach (var b in taken.Where(b => !PackNames.Same(a, b)))
            {
                var tags = Find(b)?.Tags ?? [];
                var clash = rule.CantCombineWith.FirstOrDefault(c => PackNames.Same(c, b) || tags.Any(t => PackNames.Same(t, c)));
                var pair = string.CompareOrdinal(PackNames.Key(a), PackNames.Key(b)) < 0 ? (PackNames.Key(a), PackNames.Key(b)) : (PackNames.Key(b), PackNames.Key(a));
                if (clash is not null && reported.Add(pair))
                {
                    warnings.Add(new("cant-combine", a, null, PackNames.Same(clash, b)
                        ? $"\"{a}\" can't be taken with \"{b}\"."
                        : $"\"{a}\" can't be taken with {clash} detachments, and \"{b}\" is one."));
                }
            }
        }
        foreach (var d in list.Detachments)
        {
            if (Find(d.Name) is { Points: { } points } rule && d.Points != points)
            {
                warnings.Add(new("detachment-points", d.Name, points.ToString(),
                    $"\"{d.Name}\" costs {points} pts in the pack but {(d.Points is { } p ? $"{p} pts" : "nothing")} in the list."));
            }
        }
    }

    private static void Enhancements(ArmyList list, IReadOnlyList<RulesPack> packs, List<string> taken, List<PackWarningDto> warnings)
    {
        var known = packs.SelectMany(p => p.Enhancements).ToList();
        bool Taken(string? detachment) => PackNames.Key(detachment).Length == 0 || taken.Any(t => PackNames.Same(t, detachment));
        foreach (var entry in list.Entries)
        {
            foreach (var had in entry.Enhancements)
            {
                var matches = known.Where(k => PackNames.Same(k.Name, had.Name)).ToList();
                var pack = matches.FirstOrDefault(m => Taken(m.Detachment)) ?? matches.FirstOrDefault();
                if (pack is null)
                {
                    continue;
                }
                if (!Taken(pack.Detachment))
                {
                    warnings.Add(new("enhancement-detachment", had.Name, pack.Detachment,
                        $"{entry.Name} has \"{had.Name}\", an enhancement for \"{pack.Detachment}\", which the list doesn't take."));
                }
                if (pack.Points is { } points && had.Points != points)
                {
                    warnings.Add(new("enhancement-points", had.Name, points.ToString(),
                        $"{entry.Name}: \"{had.Name}\" costs {points} pts in the pack but {(had.Points is { } p ? $"{p} pts" : "nothing")} on the unit."));
                }
                if (entry.Datasheet is { } sheet && pack.BearerKeywords.Count > 0)
                {
                    var words = sheet.Keywords.Concat(sheet.FactionKeywords).ToList();
                    var missing = pack.BearerKeywords.Where(k => !words.Any(w => PackNames.Same(w, k) || PackNames.Same(Last(w), k))).ToList();
                    if (missing.Count > 0)
                    {
                        warnings.Add(new("enhancement-bearer", had.Name, null,
                            $"{entry.Name} has \"{had.Name}\", but its datasheet lacks {string.Join(", ", missing)}" +
                            (pack.Bearer is null ? "." : $" ({pack.Bearer}).")));
                    }
                }
            }
        }
    }

    // A copy whose pack-linked abilities carry the pack rule's text.
    public static Datasheet? WithPackText(Datasheet? sheet, IReadOnlyList<RulesPack> packs)
    {
        var copy = sheet?.Copy();
        foreach (var ability in copy?.Abilities.Where(a => a.FromPack) ?? [])
        {
            ability.Text ??= RuleText(packs.SelectMany(p => p.Rules).FirstOrDefault(r => PackNames.Same(r.Name, ability.Name)));
        }
        return copy;
    }

    // A copy that takes the pack's effect when the unit has no text of its own.
    public static EntryEnhancement WithPackText(EntryEnhancement enhancement, IReadOnlyList<RulesPack> packs)
    {
        var copy = enhancement.Copy();
        copy.Text ??= packs.SelectMany(p => p.Enhancements).FirstOrDefault(e => PackNames.Same(e.Name, enhancement.Name))?.Effect;
        return copy;
    }

    // A rule's text, steps and note as one block of plain text.
    private static string? RuleText(PackRule? rule)
    {
        if (rule is null)
        {
            return null;
        }
        var parts = new List<string?> { rule.Text };
        parts.AddRange(rule.Steps.Select((s, i) => $"{i + 1}. {s}"));
        parts.AddRange(rule.Rows.Select(r => string.Join(" | ", r.Cells)));
        parts.Add(rule.Note);
        var text = string.Join("\n", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return text.Length == 0 ? null : text;
    }

    // "Aspiring Sorcerer: Psyker" counts as Psyker.
    private static string Last(string keyword) => keyword.Contains(':') ? keyword[(keyword.LastIndexOf(':') + 1)..] : keyword;

    private static void Abilities(ArmyList list, IReadOnlyList<RulesPack> packs, List<PackWarningDto> warnings)
    {
        var rules = packs.SelectMany(p => p.Rules).ToList();
        var copies = new Dictionary<string, (string Ability, string Rule, List<string> Units)>();
        foreach (var entry in list.Entries)
        {
            foreach (var ability in entry.Datasheet?.Abilities ?? [])
            {
                if (ability.FromPack)
                {
                    if (!rules.Any(r => PackNames.Same(r.Name, ability.Name)))
                    {
                        warnings.Add(new("ability-missing", ability.Name, rules.FirstOrDefault(r => PackNames.Close(r.Name, ability.Name))?.Name,
                            $"{entry.Name}'s ability \"{ability.Name}\" takes its text from the rules pack, but no pack rule has that name."));
                    }
                    continue;
                }
                var key = PackNames.Key(ability.Text);
                if (key.Length == 0 || rules.FirstOrDefault(r => PackNames.Key(r.Text) == key) is not { } same)
                {
                    continue;
                }
                var id = PackNames.Key(ability.Name);
                if (copies.TryGetValue(id, out var seen))
                {
                    seen.Units.Add(entry.Name);
                }
                else
                {
                    copies[id] = (ability.Name, same.Name, [entry.Name]);
                }
            }
        }
        foreach (var (ability, rule, units) in copies.Values)
        {
            warnings.Add(new("could-reference", ability, rule,
                $"\"{ability}\" on {string.Join(", ", units.Distinct())} repeats the pack rule \"{rule}\" word for word; it could take its text from the pack instead."));
        }
    }

    private static string Items(DetachmentUseDto d)
    {
        var parts = new[] { (d.Rules, "rule", "rules"), (d.Stratagems, "stratagem", "stratagems"), (d.Enhancements, "enhancement", "enhancements") }
            .Where(x => x.Item1 > 0)
            .Select(x => Count(x.Item1, x.Item2, x.Item3))
            .ToList();
        return parts.Count switch
        {
            1 => parts[0],
            _ => $"{string.Join(", ", parts[..^1])} and {parts[^1]}",
        };
    }

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
