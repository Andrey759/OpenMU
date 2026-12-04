// <copyright file="HelpCommand.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using System.Text;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The help command. Without an argument it lists the available commands; with a command
/// name it shows the description of the command and the accepted values.
/// </summary>
/// <remarks>
/// Personal server: the chat window of the client shows only a few lines of about 40 characters,
/// so the answers are short. The list takes three messages, the details of a command up to four.
/// </remarks>
[Guid("EFE9399A-9A14-4B94-BBC1-20718584C4C2")]
[PlugIn]
[Display(Name = nameof(PlugInResources.HelpCommand_Name), Description = nameof(PlugInResources.HelpCommand_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class HelpCommand : IChatCommandPlugIn
{
    /// <summary>
    /// The maximum number of messages with the accepted values of a command.
    /// </summary>
    internal const int MaxValueMessages = 3;

    private const string Command = "/help";

    /// <summary>
    /// The length up to which the values are packed into one message.
    /// </summary>
    private const int MessageLength = 120;

    /// <summary>
    /// The length up to which a message may grow, so that the values fit into <see cref="MaxValueMessages"/>.
    /// A server message can't hold much more.
    /// </summary>
    private const int MaxMessageLength = 240;

    /// <summary>
    /// Short descriptions in simple English and whether the command needs arguments.
    /// The order is also the order of the list. Commands which aren't listed here use
    /// the description of their plugin.
    /// </summary>
    private static readonly IReadOnlyList<(string Command, bool NeedsArguments, string Description)> ShortDescriptions =
    [
        ("/help", true, "Show commands. '/help move' shows details of a command."),
        ("/move", true, "Teleport to a place, e.g. '/move losttower7'."),
        ("/event", true, "Start an event now with 1 minute to enter, e.g. '/event bc'."),
        ("/sort", true, "Sort the inventory. '/sort vault': the open vault tab, 'cheap': cheapest first."),
        ("/pick", false, "Auto pickup on/off. '/help pick' shows the rules."),
        ("/add", true, "Add stat points, e.g. '/add str 100'."),
        ("/addstr", true, "Add points to strength, e.g. '/addstr 100'."),
        ("/addagi", true, "Add points to agility, e.g. '/addagi 100'."),
        ("/addvit", true, "Add points to vitality, e.g. '/addvit 100'."),
        ("/addene", true, "Add points to energy, e.g. '/addene 100'."),
        ("/addcmd", true, "Add points to command (Dark Lord), e.g. '/addcmd 100'."),
        ("/reset", false, "Reset the character to level 1 for more stat points."),
        ("/resetinfo", false, "Show the cost and the points of the next reset."),
        ("/resetstats", false, "Return all stat points to spend them again."),
        ("/openware", false, "Open the vault anywhere."),
        ("/npc", false, "Open a merchant shop anywhere."),
        ("/waiting", false, "Show items which wait for free inventory space."),
        ("/pkclear", false, "Clear your PK status."),
        ("/offlevel", false, "Keep leveling after you close the game."),
        ("/shopprice", true, "Set prices in your personal store."),
        ("/clearinv", false, "Delete all items in your inventory. Careful!"),
        ("/list", false, "Show the syntax of all commands."),
        ("/language", true, "Change the language of the game messages."),
        ("/post", true, "Send a message to all players, e.g. '/post hello'."),
        ("/world", true, "Send a message to the world chat, e.g. '/world hello'."),
        ("/war", true, "Challenge a guild to a guild war, e.g. '/war guildname'."),
        ("/battlesoccer", true, "Challenge a guild to battle soccer, e.g. '/battlesoccer guildname'."),
        ("/discord", true, "Link your account to Discord."),
    ];

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var argument = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        var commands = player.GetAvailableChatCommandInfos().ToList();
        if (argument.Length == 0)
        {
            await ShowMessagesAsync(player, FormatCommandList(commands)).ConfigureAwait(false);
            return;
        }

        var commandName = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        if (!commandName.StartsWith('/'))
        {
            commandName = "/" + commandName;
        }

        var info = commands.FirstOrDefault(c => c.Command.Equals(commandName, StringComparison.OrdinalIgnoreCase));
        if (info is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CommandDoesNotExist), commandName).ConfigureAwait(false);
            return;
        }

        await ShowMessagesAsync(player, GetCommandDetails(player, info)).ConfigureAwait(false);
    }

    /// <summary>
    /// Formats the list of commands: a line about the details, then the commands without
    /// and the commands with arguments, separated by commas.
    /// </summary>
    /// <param name="commands">The available commands.</param>
    /// <returns>The messages.</returns>
    internal static IReadOnlyList<string> FormatCommandList(IEnumerable<ChatCommandInfo> commands)
    {
        var ordered = commands
            .Where(c => !c.Command.Equals(Command, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => IndexOf(c.Command) is var index && index >= 0 ? index : int.MaxValue)
            .ThenBy(c => c.Command, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var messages = new List<string> { "/help <command> - details of a command, e.g. /help move" };
        AddGroup(messages, "No arguments:", ordered.Where(c => !NeedsArguments(c)));
        AddGroup(messages, "With arguments:", ordered.Where(NeedsArguments));
        return messages;
    }

    /// <summary>
    /// Formats the details of a command: its description, then the accepted values.
    /// </summary>
    /// <param name="firstLine">The first line with the description.</param>
    /// <param name="values">The accepted values.</param>
    /// <param name="separator">The separator between the values.</param>
    /// <returns>The messages.</returns>
    internal static IReadOnlyList<string> FormatCommandDetails(string firstLine, IReadOnlyList<string> values, string separator)
    {
        var messages = new List<string> { firstLine };
        messages.AddRange(PackValues(values, separator));
        return messages;
    }

    /// <summary>
    /// Packs the values into at most <see cref="MaxValueMessages"/> messages. A message which
    /// is continued by the next one ends with the separator.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="separator">The separator between the values.</param>
    /// <returns>The messages.</returns>
    internal static IReadOnlyList<string> PackValues(IReadOnlyList<string> values, string separator)
    {
        for (var length = MessageLength; ; length += 20)
        {
            var messages = Pack(values, separator, length);
            if (messages.Count <= MaxValueMessages || length >= MaxMessageLength)
            {
                return messages;
            }
        }
    }

    /// <summary>
    /// Formats the places of the warp list, grouped by their minimum level, e.g.
    /// "20: Devias, Devias2-4".
    /// </summary>
    /// <param name="places">The places with their minimum level, in the order of the warp list.</param>
    /// <returns>One value per level.</returns>
    internal static IReadOnlyList<string> FormatPlaces(IEnumerable<(string Name, int Level)> places)
    {
        return places
            .GroupBy(p => p.Level)
            .OrderBy(g => g.Key)
            .Select(g => $"{g.Key}: {CollapseRanges(g.Select(p => p.Name))}")
            .ToList();
    }

    /// <summary>
    /// Joins the names by commas and collapses consecutive numbers of the same name into a range,
    /// e.g. "Devias, Devias2, Devias3" into "Devias, Devias2-3".
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The joined names.</returns>
    internal static string CollapseRanges(IEnumerable<string> names)
    {
        var parts = new List<string>();
        string? runName = null;
        var runStart = 0;
        var runEnd = 0;

        void EndRun()
        {
            if (runName is not null)
            {
                parts.Add(runEnd > runStart ? $"{runName}{runStart}-{runEnd}" : $"{runName}{runStart}");
                runName = null;
            }
        }

        foreach (var name in names)
        {
            var (baseName, number) = SplitNumber(name);
            if (number is not { } value)
            {
                EndRun();
                parts.Add(name);
            }
            else if (runName == baseName && value == runEnd + 1)
            {
                runEnd = value;
            }
            else
            {
                EndRun();
                runName = baseName;
                runStart = value;
                runEnd = value;
            }
        }

        EndRun();
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Formats the events, e.g. "bc=Blood Castle". A key which is the name already stands alone.
    /// </summary>
    /// <param name="events">The keys and names of the events.</param>
    /// <returns>One value per event.</returns>
    internal static IReadOnlyList<string> FormatEvents(IEnumerable<(string Key, string Name)> events)
    {
        return events
            .Select(e => e.Key.Equals(e.Name.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
                ? e.Key
                : $"{e.Key}={e.Name}")
            .ToList();
    }

    /// <summary>
    /// Formats the accepted values of the parameters of a command, e.g. "target: inventory, vault".
    /// </summary>
    /// <param name="info">The command.</param>
    /// <returns>One value per parameter which accepts only some values.</returns>
    internal static IReadOnlyList<string> FormatParameterValues(ChatCommandInfo info)
    {
        return info.Parameters
            .Where(p => p.ValidValues.Count > 0)
            .Select(p => $"{GetParameterName(p)}: {string.Join(", ", p.ValidValues)}")
            .ToList();
    }

    private static IReadOnlyList<string> GetCommandDetails(Player player, ChatCommandInfo info)
    {
        var description = GetDescription(info);
        if (info.Command.Equals("/move", StringComparison.OrdinalIgnoreCase))
        {
            var places = player.GameContext.Configuration.WarpList
                .OrderBy(w => w.LevelRequirement)
                .ThenBy(w => w.Index)
                .Select(w => (Name: w.Name.GetTranslation(player.Culture) ?? string.Empty, Level: w.LevelRequirement));
            return FormatCommandDetails(description + " Places by min. level:", FormatPlaces(places), "; ");
        }

        if (info.Command.Equals("/event", StringComparison.OrdinalIgnoreCase))
        {
            return FormatCommandDetails(description, FormatEvents(StartEventChatCommandPlugIn.EventNames), ", ");
        }

        if (info.Command.Equals("/pick", StringComparison.OrdinalIgnoreCase))
        {
            return PickChatCommandPlugIn.HelpMessages;
        }

        return FormatCommandDetails(description, FormatParameterValues(info), "; ");
    }

    private static async ValueTask ShowMessagesAsync(Player player, IEnumerable<string> messages)
    {
        foreach (var message in messages)
        {
            await player.ShowBlueMessageAsync(message).ConfigureAwait(false);
        }
    }

    private static void AddGroup(List<string> messages, string label, IEnumerable<ChatCommandInfo> commands)
    {
        var names = commands.Select(c => c.Command).ToList();
        if (names.Count == 0)
        {
            return;
        }

        names[0] = $"{label} {names[0]}";
        messages.AddRange(Pack(names, ", ", MaxMessageLength));
    }

    private static List<string> Pack(IReadOnlyList<string> values, string separator, int maxLength)
    {
        var messages = new List<string>();
        var message = new StringBuilder();
        foreach (var value in values)
        {
            if (message.Length > 0 && message.Length + separator.Length + value.Length > maxLength)
            {
                messages.Add(message.Append(separator.TrimEnd()).ToString());
                message.Clear();
            }

            if (message.Length > 0)
            {
                message.Append(separator);
            }

            message.Append(value);
        }

        if (message.Length > 0)
        {
            messages.Add(message.ToString());
        }

        return messages;
    }

    private static (string BaseName, int? Number) SplitNumber(string name)
    {
        var start = name.Length;
        while (start > 0 && char.IsAsciiDigit(name[start - 1]))
        {
            start--;
        }

        return start > 0 && start < name.Length && int.TryParse(name.AsSpan(start), out var number)
            ? (name[..start], number)
            : (name, null);
    }

    private static bool NeedsArguments(ChatCommandInfo info)
    {
        var index = IndexOf(info.Command);
        return index >= 0
            ? ShortDescriptions[index].NeedsArguments
            : info.Parameters.Any(p => p.IsRequired) || info.Usage.Contains('<');
    }

    private static string GetParameterName(ChatCommandParameterInfo parameter)
    {
        return parameter.ShortName ?? char.ToLowerInvariant(parameter.Name[0]) + parameter.Name[1..];
    }

    private static int IndexOf(string command)
    {
        for (var i = 0; i < ShortDescriptions.Count; i++)
        {
            if (ShortDescriptions[i].Command.Equals(command, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string GetDescription(ChatCommandInfo info)
    {
        var index = IndexOf(info.Command);
        if (index >= 0)
        {
            return ShortDescriptions[index].Description;
        }

        var description = info.Description;
        const string prefix = "Handles the chat command";
        if (description.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            // "Handles the chat command '/x'. Does something." -> "Does something."
            var sentenceEnd = description.IndexOf(". ", StringComparison.Ordinal);
            description = sentenceEnd > 0 ? description[(sentenceEnd + 2)..] : info.Name;
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            description = info.Name;
        }

        var usage = info.Usage.Trim();
        return usage.Equals(info.Command, StringComparison.OrdinalIgnoreCase)
            ? description
            : $"{description} Usage: {usage}";
    }

    /// <summary>
    /// The arguments of this command, used for the help text.
    /// </summary>
    private class Arguments
    {
        /// <summary>
        /// Gets or sets the name of the command.
        /// </summary>
        public string? CommandName { get; set; }
    }
}
