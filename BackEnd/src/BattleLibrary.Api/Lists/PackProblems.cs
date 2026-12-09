using System.Globalization;

namespace BattleLibrary.Api.Lists;

// What's wrong with a rules pack request, by field.
internal sealed class PackProblems
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public bool Any => _errors.Count > 0;

    public IReadOnlyList<string> Messages => [.. _errors.Values.SelectMany(m => m)];

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            _errors[field] = messages = [];
        }
        messages.Add(message);
    }

    // Trimmed text, or null when blank. Longer than max is an error.
    public string? Text(string? value, int max, string field, string what)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        if (trimmed.Length > max)
        {
            Add(field, string.Create(CultureInfo.InvariantCulture, $"{what} is {trimmed.Length:N0} characters; the limit is {max:N0}."));
        }
        return trimmed;
    }

    // Distinct short words (tags, keywords, game modes), first spelling kept.
    public List<string> Words(IEnumerable<string>? values, int maxLength, int maxCount, string field, string what, string items)
    {
        var words = (values ?? [])
            .Select(v => Text(v, maxLength, field, $"{what}: \"{v?.Trim()}\""))
            .OfType<string>()
            .DistinctBy(PackNames.Key)
            .ToList();
        Most(field, words.Count, maxCount, items, what);
        return words;
    }

    public void Most(string field, int count, int max, string items, string? owner = null)
    {
        if (count > max)
        {
            Add(field, owner is null
                ? $"A rules pack holds at most {max} {items}; this one would have {count}."
                : $"{owner} has {count} {items}; the limit is {max}.");
        }
    }

    public IResult ToResult() =>
        Results.ValidationProblem(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
}
