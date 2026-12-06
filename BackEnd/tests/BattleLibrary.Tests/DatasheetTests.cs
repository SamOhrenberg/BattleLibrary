using BattleLibrary.Domain.Lists;
using Xunit;

namespace BattleLibrary.Tests;

public class DatasheetTests
{
    [Fact]
    public void Cost_adds_enhancement_points_to_unit_points()
    {
        var entry = new ListEntry
        {
            Points = 455,
            Enhancements = [new() { Name = "Relic", Points = 20 }, new() { Name = "Free", Points = null }],
        };
        Assert.Equal(475, entry.Cost);
    }

    [Fact]
    public void Cost_counts_enhancements_without_unit_points() =>
        Assert.Equal(15, new ListEntry { Enhancements = [new() { Name = "Relic", Points = 15 }] }.Cost);

    [Fact]
    public void A_new_sheet_is_empty() => Assert.True(new Datasheet().IsEmpty);

    [Fact]
    public void Copy_is_independent_of_the_source()
    {
        var source = new Datasheet
        {
            StatLines = [new() { Stats = [new() { Label = "M", Value = "14\"" }] }],
            Weapons = [new() { Name = "Gaze", Stats = [new() { Label = "S", Value = "11" }], Keywords = ["Psychic"] }],
            Abilities = [new() { Name = "Time Flux", Text = "Adds 2\" to Move." }],
            Keywords = ["Monster"],
            FactionKeywords = ["Thousand Sons"],
        };

        var copy = source.Copy();
        copy.StatLines[0].Stats[0].Value = "12\"";
        copy.Weapons[0].Stats[0].Value = "10";
        copy.Weapons[0].Keywords.Add("Blast");
        copy.Keywords.Clear();

        Assert.Equal("14\"", source.StatLines[0].Stats[0].Value);
        Assert.Equal("11", source.Weapons[0].Stats[0].Value);
        Assert.Single(source.Weapons[0].Keywords);
        Assert.Single(source.Keywords);
        Assert.Equal("Time Flux", copy.Abilities[0].Name);
    }
}
