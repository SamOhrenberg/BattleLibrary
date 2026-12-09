using BattleLibrary.Domain.Lists;

namespace BattleLibrary.Api.Lists;

// Converts typed datasheets and enhancements between the wire and the domain,
// trimming text, clipping it to size, capping counts and dropping blank rows.
internal static class DatasheetMapper
{
    private const int MaxStats = 20;
    private const int MaxLabel = 12;
    private const int MaxValue = 24;
    private const int MaxWeapons = 30;
    private const int MaxWeaponStats = 10;
    private const int MaxName = 120;
    private const int MaxTypeName = 30;
    private const int MaxCarriedBy = 60;
    private const int MaxAbilities = 30;
    private const int MaxAbilityText = 3000;
    internal const int MaxPhase = 40;
    private const int MaxKeywords = 40;
    private const int MaxKeyword = 60;
    private const int MaxStatLines = 10;
    private const int MaxEnhancements = 10;
    private const int MaxEnhancementName = 200;

    // Null when nothing survives, so an untouched sheet stores nothing.
    public static Datasheet? ToDomain(DatasheetDto? dto)
    {
        if (dto is null)
        {
            return null;
        }
        var sheet = new Datasheet
        {
            // A line needs at least one stat; its name may be blank.
            StatLines = [.. (dto.StatLines ?? [])
                .Select(l => new DatasheetStatLine { Name = Clip(l.Name, MaxName) ?? string.Empty, Stats = Stats(l.Stats, MaxStats) })
                .Where(l => l.Stats.Count > 0)
                .Take(MaxStatLines)],
            Weapons = [.. (dto.Weapons ?? [])
                .Select(w => new DatasheetWeapon
                {
                    Name = Clip(w.Name, MaxName) ?? string.Empty,
                    Type = Clip(w.Type, MaxTypeName) ?? string.Empty,
                    Stats = Stats(w.Stats, MaxWeaponStats),
                    Keywords = Keywords(w.Keywords),
                    CarriedBy = Clip(w.CarriedBy, MaxCarriedBy),
                })
                .Where(w => w.Name.Length > 0)
                .Take(MaxWeapons)],
            Abilities = [.. (dto.Abilities ?? [])
                .Select(a => new DatasheetAbility { Name = Clip(a.Name, MaxName) ?? string.Empty, Text = a.FromPack ? null : Clip(a.Text, MaxAbilityText), Phase = Clip(a.Phase, MaxPhase), FromPack = a.FromPack })
                .Where(a => a.Name.Length > 0 || a.Text is not null)
                .Take(MaxAbilities)],
            Keywords = Keywords(dto.Keywords),
            FactionKeywords = Keywords(dto.FactionKeywords),
        };
        return sheet.IsEmpty ? null : sheet;
    }

    public static DatasheetDto? ToDto(Datasheet? sheet) => sheet is null
        ? null
        : new DatasheetDto(
            [.. (sheet.StatLines ?? []).Select(l => new StatLineDto(l.Name, [.. l.Stats.Select(s => new StatDto(s.Label, s.Value))]))],
            [.. sheet.Weapons.Select(w => new WeaponDto(
                w.Name, w.Type, [.. w.Stats.Select(s => new StatDto(s.Label, s.Value))], [.. w.Keywords], w.CarriedBy))],
            [.. sheet.Abilities.Select(a => new AbilityDto(a.Name, a.Text, a.Phase, a.FromPack))],
            [.. sheet.Keywords],
            [.. sheet.FactionKeywords]);

    public static List<EntryEnhancement> ToDomain(IReadOnlyList<EnhancementDto>? enhancements) =>
        [.. (enhancements ?? [])
            .Select(e => new EntryEnhancement
            {
                Name = Clip(e.Name, MaxEnhancementName) ?? string.Empty,
                Points = e.Points,
                Text = Clip(e.Text, MaxAbilityText),
            })
            .Where(e => e.Name.Length > 0)
            .Take(MaxEnhancements)];

    public static IReadOnlyList<EnhancementDto> ToDto(IEnumerable<EntryEnhancement> enhancements) =>
        [.. enhancements.Select(e => new EnhancementDto(e.Name, e.Points, e.Text))];

    // A stat needs a value; its label may be blank.
    private static List<DatasheetStat> Stats(IReadOnlyList<StatDto>? stats, int max) =>
        [.. (stats ?? [])
            .Select(s => new DatasheetStat { Label = Clip(s.Label, MaxLabel) ?? string.Empty, Value = Clip(s.Value, MaxValue) ?? string.Empty })
            .Where(s => s.Value.Length > 0)
            .Take(max)];

    private static List<string> Keywords(IReadOnlyList<string>? keywords) =>
        [.. (keywords ?? [])
            .Select(k => Clip(k, MaxKeyword))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxKeywords)];

    private static string? Clip(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
