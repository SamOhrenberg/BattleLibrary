using System.Text;

namespace BattleLibrary.Domain.Lists;

// Keys of the seeded game systems, and key rules. The systems themselves are
// GameSystem rows an admin can edit; Other is the fallback for unknown keys.
public static class GameSystems
{
    public const string Warhammer40k = "wh40k";
    public const string KillTeam = "kill-team";
    public const string Other = "other";

    public const int DefaultRounds = 5;

    // A lowercase, dash-separated key built from a display name.
    public static string Slug(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                sb.Append(c);
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }
        var slug = sb.ToString().Trim('-');
        if (slug.Length > 40)
        {
            slug = slug[..40].TrimEnd('-');
        }
        return slug.Length == 0 ? "system" : slug;
    }
}
