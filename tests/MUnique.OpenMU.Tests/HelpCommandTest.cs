// <copyright file="HelpCommandTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Resets;

/// <summary>
/// Tests for the short answers of the <see cref="HelpCommand"/>.
/// </summary>
[TestFixture]
public class HelpCommandTest
{
    /// <summary>
    /// The places of the warp list of the personal server, in the order of the minimum level and index.
    /// </summary>
    private static readonly (string Name, int Level)[] Places =
    [
        ("Lorencia", 10), ("Noria", 10), ("Elveland", 10), ("Elveland2", 10), ("Elveland3", 10),
        ("Devias", 20), ("Devias2", 20), ("Devias3", 20), ("Devias4", 20),
        ("Dungeon", 30), ("Vulcanus", 30), ("Dungeon2", 40),
        ("Arena", 50), ("Dungeon3", 50), ("LostTower", 50), ("LostTower2", 50), ("LostTower3", 50),
        ("LostTower4", 60), ("LostTower5", 60),
        ("Atlans", 70), ("LostTower6", 70), ("LostTower7", 70), ("Atlans2", 80), ("Atlans3", 90),
        ("Tarkan", 140), ("Tarkan2", 140), ("Aida1", 150), ("Aida2", 150),
        ("KanturuRuins1", 160), ("KanturuRuins2", 160), ("KanturuRuins3", 160),
        ("Icarus", 170), ("Karutan1", 170), ("Karutan2", 170),
        ("Crywolf", 190), ("LorenMarket", 200), ("KanturuRelics", 230),
        ("Raklion", 280), ("LaCleon", 280), ("PeaceSwamp", 400),
    ];

    /// <summary>
    /// The commands which a normal player has on the personal server.
    /// </summary>
    private static readonly Type[] PlayerCommands =
    [
        typeof(HelpCommand), typeof(MoveChatCommandPlugIn), typeof(StartEventChatCommandPlugIn), typeof(SortChatCommandPlugIn),
        typeof(AddStatChatCommandPlugIn), typeof(ResetChatCommandPlugIn), typeof(ResetInfoChatCommandPlugIn),
        typeof(ResetStatsChatCommandPlugIn), typeof(WaitingItemsChatCommandPlugIn), typeof(PkClearChatCommandPlugIn),
        typeof(OfflineLevelingChatCommandPlugIn), typeof(ListCommand), typeof(ChangeLanguageChatCommandPlugIn),
        typeof(PostChatCommandPlugIn), typeof(WorldChatChatCommandPlugIn), typeof(GuildWarChatCommandPlugIn),
        typeof(GuildBattleSoccerChatCommandPlugIn), typeof(DiscordChatCommandPlugIn),
    ];

    /// <summary>
    /// Tests that the list has three messages: the hint about the details, the commands without and the commands with arguments.
    /// </summary>
    [Test]
    public void CommandListHasThreeShortMessages()
    {
        var commands = PlayerCommands.Select(t => ChatCommandTypeExtensions.TryCreateChatCommandInfo(t)!).ToList();

        var messages = HelpCommand.FormatCommandList(commands);

        Print(messages);
        Assert.That(messages, Is.EqualTo(new[]
        {
            "/help <command> - details of a command, e.g. /help move",
            "No arguments: /reset, /resetinfo, /resetstats, /waiting, /pkclear, /offlevel, /list",
            "With arguments: /move, /event, /sort, /add, /language, /post, /world, /war, /battlesoccer, /discord",
        }));
    }

    /// <summary>
    /// Tests that consecutive numbers of the same name are collapsed into a range.
    /// </summary>
    [Test]
    public void ConsecutiveNumbersAreCollapsed()
    {
        Assert.That(HelpCommand.CollapseRanges(["Lorencia", "Noria", "Elveland", "Elveland2", "Elveland3"]), Is.EqualTo("Lorencia, Noria, Elveland, Elveland2-3"));
        Assert.That(HelpCommand.CollapseRanges(["Aida1", "Aida2"]), Is.EqualTo("Aida1-2"));
        Assert.That(HelpCommand.CollapseRanges(["Tarkan", "Tarkan2"]), Is.EqualTo("Tarkan, Tarkan2"));
        Assert.That(HelpCommand.CollapseRanges(["LostTower2", "LostTower4", "Atlans3", "Atlans4"]), Is.EqualTo("LostTower2, LostTower4, Atlans3-4"));
    }

    /// <summary>
    /// Tests that the places are grouped by their minimum level and fit into four messages with the description.
    /// </summary>
    [Test]
    public void PlacesFitIntoFourMessages()
    {
        var places = HelpCommand.FormatPlaces(Places);
        var messages = HelpCommand.FormatCommandDetails("Teleport to a place, e.g. '/move losttower7'. Places by min. level:", places, "; ");

        Print(messages);
        Assert.That(places[0], Is.EqualTo("10: Lorencia, Noria, Elveland, Elveland2-3"));
        Assert.That(places[1], Is.EqualTo("20: Devias, Devias2-4"));
        Assert.That(places[^1], Is.EqualTo("400: PeaceSwamp"));
        Assert.That(messages, Has.Count.LessThanOrEqualTo(1 + HelpCommand.MaxValueMessages));
        Assert.That(string.Join(" ", messages), Does.Contain("LostTower, LostTower2-3").And.Contain("KanturuRuins1-3"));
    }

    /// <summary>
    /// Tests that the events are short and fit into four messages with the description.
    /// </summary>
    [Test]
    public void EventsFitIntoFourMessages()
    {
        var events = HelpCommand.FormatEvents(StartEventChatCommandPlugIn.EventNames);
        var messages = HelpCommand.FormatCommandDetails("Start an event now with 1 minute to enter, e.g. '/event bc'.", events, ", ");

        Print(messages);
        Assert.That(events, Does.Contain("bc=Blood Castle").And.Contain("kanturu").And.Contain("happyhour"));
        Assert.That(messages, Has.Count.LessThanOrEqualTo(1 + HelpCommand.MaxValueMessages));
    }

    /// <summary>
    /// Tests that the accepted values of all parameters are in one stream.
    /// </summary>
    [Test]
    public void ParameterValuesAreInOneStream()
    {
        var sort = ChatCommandTypeExtensions.TryCreateChatCommandInfo(typeof(SortChatCommandPlugIn))!;

        var messages = HelpCommand.PackValues(HelpCommand.FormatParameterValues(sort), "; ");

        Assert.That(messages, Is.EqualTo(new[] { "target: inventory, vault; order: cheap, expensive" }));
    }

    /// <summary>
    /// Tests that a long list is packed into at most three messages, each continued message ends with the separator.
    /// </summary>
    [Test]
    public void LongValuesArePackedIntoThreeMessages()
    {
        var values = Enumerable.Range(1, 60).Select(i => $"value{i}").ToList();

        var messages = HelpCommand.PackValues(values, ", ");

        Assert.That(messages, Has.Count.LessThanOrEqualTo(HelpCommand.MaxValueMessages));
        Assert.That(messages.SkipLast(1), Has.All.EndsWith(","));
        Assert.That(string.Join(" ", messages), Is.EqualTo(string.Join(", ", values)));
    }

    private static void Print(IEnumerable<string> messages)
    {
        foreach (var message in messages)
        {
            TestContext.Out.WriteLine($"[{message.Length}] {message}");
        }
    }
}
