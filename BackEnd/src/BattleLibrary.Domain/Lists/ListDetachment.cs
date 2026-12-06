namespace BattleLibrary.Domain.Lists;

// One detachment a list takes: a name, optional points that add to the list's
// total, and its rules as the player writes them. Stored as JSON on the list.
public class ListDetachment
{
    public string Name { get; set; } = string.Empty;
    public int? Points { get; set; }
    public string? Rules { get; set; }

    public ListDetachment Copy() => new() { Name = Name, Points = Points, Rules = Rules };
}
