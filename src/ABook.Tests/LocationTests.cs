using ABook.Agents;
using ABook.Core.Models;

namespace ABook.Tests;

public class LocationTests
{
    private static RawChatAction A(string type, string? name = null, params (string, string)[] changes) =>
        new(type, "", null, name, changes.Select(c => KeyValuePair.Create(c.Item1, c.Item2)).ToList(),
            null, null, null, null, null);

    private static BookChatState State(params string[] locations) => new(false, ["Mara"], ["The Map"], [], Locations: locations);

    [Fact]
    public void Normalize_UpsertLocation_AddsANewOne_AndUpdatesAKnownOneByItsName()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.UpsertLocation, "the citadel", ("RULES", "No blades inside."), ("colour", "grey")),
                A(BookChatActions.UpsertLocation, "Salt Marsh", ("description", "Flat and wet.")),
            ],
            State("The Citadel"));

        Assert.Empty(dropped);
        Assert.Equal(2, actions.Count);
        Assert.Equal("The Citadel", actions[0].Payload.Name);
        Assert.Equal(new Dictionary<string, string> { ["rules"] = "No blades inside." }, actions[0].Payload.Changes);
        Assert.Equal("Salt Marsh", actions[1].Payload.Name);
        Assert.Equal(BookContentService.LocationTarget("Salt Marsh"), actions[1].Target);
    }

    [Fact]
    public void Normalize_ArchiveLocation_NeedsAKnownLocation_AndAnUpdateNeedsAChange()
    {
        var (actions, dropped) = BookChatActions.Normalize(
            [
                A(BookChatActions.ArchiveLocation, "Nowhere"),
                A(BookChatActions.UpsertLocation, "The Citadel"),
                A(BookChatActions.ArchiveLocation, "the citadel"),
            ],
            State("The Citadel"));

        var action = Assert.Single(actions);
        Assert.Equal((BookChatActions.ArchiveLocation, "The Citadel"), (action.Payload.Type, action.Payload.Name));
        Assert.Equal(2, dropped.Count);
    }

    [Fact]
    public void ResolveParts_ServesALocationByName_AndSaysWhenThereIsNone()
    {
        var locations = new List<LocationCard> { new() { Name = "The Citadel", Description = "Grey walls.", Rules = "No blades inside." } };

        var (parts, missing, labels) = BookChatAgent.ResolveParts(
            [new(BookChatActions.PartLocation, null, "the citadel"), new(BookChatActions.PartLocation, null, "Atlantis")],
            [], [], [], locations: locations);

        Assert.Equal(["The Citadel"], labels);
        Assert.Contains("No blades inside.", Assert.Single(parts).Body);
        Assert.Single(missing);
    }

    [Fact]
    public void LocationsNamedIn_FindsTheNamesAChapterUses()
    {
        var locations = new List<LocationCard> { new() { Name = "The Citadel" }, new() { Name = "Salt Marsh" }, new() { Name = " " } };
        var chapter = new Chapter { Title = "Return", Outline = "Mara walks back to the citadel at dusk." };

        Assert.Equal(["The Citadel"], AgentBase.LocationsNamedIn(locations, chapter).Select(l => l.Name));
    }

    [Fact]
    public void LocationsBlock_ListsRules_AndIsEmptyWithoutLocations()
    {
        Assert.Equal("", Prompts.Current.LocationsBlock([]));
        var block = Prompts.Current.LocationsBlock([new LocationCard { Name = "The Citadel", Rules = "No blades inside." }]);
        Assert.Contains("**The Citadel**", block);
        Assert.Contains("Rules: No blades inside.", block);
    }
}
