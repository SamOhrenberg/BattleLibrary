using BattleLibrary.Domain.Common;

namespace BattleLibrary.Domain.Lists;

// A game system an instance admin defines: the columns its datasheets start
// with, its weapon types, its live-game round structure and its field names.
// Lists, presets and games refer to it by Key, which never changes.
public class GameSystem : Entity
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public List<string> UnitStats { get; set; } = [];
    public List<WeaponType> WeaponTypes { get; set; } = [];

    // Phases of a battle round; empty tracks the game by round only.
    public List<string> Phases { get; set; } = [];
    public bool PerPlayerTurns { get; set; }
    public int Rounds { get; set; } = GameSystems.DefaultRounds;

    // Whether games track points and CP; battle sizes only apply when they do.
    public bool UsesPoints { get; set; } = true;
    public List<BattleSize> BattleSizes { get; set; } = [];

    public string UnitLabel { get; set; } = "Unit";
    public string UnitsLabel { get; set; } = "Units";
    public string EnhancementLabel { get; set; } = "Enhancement";
    public string EnhancementsLabel { get; set; } = "Enhancements";
    public string DetachmentLabel { get; set; } = "Detachment";

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

// A named game size and the points cap it sets, e.g. Strike Force = 2000.
public class BattleSize
{
    public string Name { get; set; } = string.Empty;
    public int Points { get; set; }
}

// A kind of weapon (e.g. Ranged, Melee) and the stat columns it starts with.
public class WeaponType
{
    public string Name { get; set; } = string.Empty;
    public List<string> Columns { get; set; } = [];
}
