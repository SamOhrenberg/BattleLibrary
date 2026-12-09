using System.Text;

namespace BattleLibrary.Api.Lists;

// How free-text names in rules packs match: detachments, rule and stratagem names.
public static class PackNames
{
    // Lower case, single spaces, plain quotes and dashes. Blank is "".
    public static string Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }
        var text = name.Normalize(NormalizationForm.FormKC);
        var key = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = key.Length > 0;
                continue;
            }
            if (space)
            {
                key.Append(' ');
                space = false;
            }
            key.Append(c switch
            {
                '\u2018' or '\u2019' or '\u02BC' or '`' => '\'',
                '\u201C' or '\u201D' => '"',
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' => '-',
                _ => char.ToLowerInvariant(c),
            });
        }
        return key.ToString();
    }

    public static bool Same(string? a, string? b) => Key(a) == Key(b);

    // Different names close enough to be a typo of each other.
    public static bool Close(string? a, string? b)
    {
        var x = Key(a);
        var y = Key(b);
        if (x.Length == 0 || y.Length == 0 || x == y)
        {
            return false;
        }
        var allowed = Math.Max(1, Math.Min(x.Length, y.Length) / 6);
        return Math.Abs(x.Length - y.Length) <= allowed && Distance(x, y) <= allowed;
    }

    private static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var row = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            prev[j] = j;
        }
        for (var i = 1; i <= a.Length; i++)
        {
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                row[j] = Math.Min(Math.Min(row[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, row) = (row, prev);
        }
        return prev[b.Length];
    }
}
