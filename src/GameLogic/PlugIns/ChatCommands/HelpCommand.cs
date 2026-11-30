// <copyright file="HelpCommand.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using System.Text;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The help command. Without an argument it lists the available commands with a short
/// description; with a command name it shows the usage and the accepted values.
/// </summary>
[Guid("EFE9399A-9A14-4B94-BBC1-20718584C4C2")]
[PlugIn]
[Display(Name = nameof(PlugInResources.HelpCommand_Name), Description = nameof(PlugInResources.HelpCommand_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class HelpCommand : IChatCommandPlugIn
{
    private const string Command = "/help";

    private const int MaxLineLength = 70;

    /// <summary>
    /// Short descriptions in simple English. The order is also the order of the list.
    /// Commands which aren't listed here use the description of their plugin.
    /// </summary>
    private static readonly IReadOnlyList<(string Command, string Description)> ShortDescriptions =
    [
        ("/help", "Show commands. '/help move' shows details of a command."),
        ("/move", "Teleport to a place, e.g. '/move losttower7'."),
        ("/event", "Start an event now with 1 minute to enter, e.g. '/event bc'."),
        ("/sort", "Sort the inventory. '/sort vault': the open vault tab, 'cheap': cheapest first."),
        ("/add", "Add stat points, e.g. '/add str 100'."),
        ("/addstr", "Add points to strength, e.g. '/addstr 100'."),
        ("/addagi", "Add points to agility, e.g. '/addagi 100'."),
        ("/addvit", "Add points to vitality, e.g. '/addvit 100'."),
        ("/addene", "Add points to energy, e.g. '/addene 100'."),
        ("/addcmd", "Add points to command (Dark Lord), e.g. '/addcmd 100'."),
        ("/reset", "Reset the character to level 1 for more stat points."),
        ("/resetinfo", "Show the cost and the points of the next reset."),
        ("/resetstats", "Return all stat points to spend them again."),
        ("/openware", "Open the vault anywhere."),
        ("/npc", "Open a merchant shop anywhere."),
        ("/waiting", "Show items which wait for free inventory space."),
        ("/pkclear", "Clear your PK status."),
        ("/offlevel", "Keep leveling after you close the game."),
        ("/shopprice", "Set prices in your personal store."),
        ("/clearinv", "Delete all items in your inventory. Careful!"),
        ("/list", "Show the syntax of all commands."),
        ("/language", "Change the language of the game messages."),
        ("/post", "Send a message to all players."),
        ("/world", "Send a message to the world chat."),
        ("/war", "Challenge a guild to a guild war."),
        ("/battlesoccer", "Challenge a guild to battle soccer."),
        ("/discord", "Link your account to Discord."),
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
            await ShowCommandListAsync(player, commands).ConfigureAwait(false);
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

        await ShowCommandDetailsAsync(player, info).ConfigureAwait(false);
    }

    private static async ValueTask ShowCommandListAsync(Player player, IReadOnlyList<ChatCommandInfo> commands)
    {
        await player.ShowBlueMessageAsync("Commands (type '/help <command>' for details):").ConfigureAwait(false);
        var ordered = commands
            .OrderBy(c => IndexOf(c.Command) is var index && index >= 0 ? index : int.MaxValue)
            .ThenBy(c => c.Command, StringComparer.OrdinalIgnoreCase);
        foreach (var info in ordered)
        {
            await player.ShowBlueMessageAsync($"{info.Command} - {GetDescription(info)}").ConfigureAwait(false);
        }
    }

    private static async ValueTask ShowCommandDetailsAsync(Player player, ChatCommandInfo info)
    {
        await player.ShowBlueMessageAsync(GetDescription(info)).ConfigureAwait(false);
        await player.ShowBlueMessageAsync("Usage: " + info.Usage.Trim()).ConfigureAwait(false);

        IEnumerable<string> lines;
        if (info.Command.Equals("/move", StringComparison.OrdinalIgnoreCase))
        {
            var places = player.GameContext.Configuration.WarpList
                .OrderBy(w => w.LevelRequirement)
                .ThenBy(w => w.Index)
                .Select(w => $"{w.Name.GetTranslation(player.Culture)}({w.LevelRequirement})");
            lines = Pack("Places (min. level), type without spaces:", places);
        }
        else if (info.Command.Equals("/event", StringComparison.OrdinalIgnoreCase))
        {
            lines = new[] { "Events:" }.Concat(StartEventChatCommandPlugIn.HelpLines);
        }
        else
        {
            lines = info.Parameters
                .Where(p => p.ValidValues.Count > 0)
                .SelectMany(p => Pack($"{p.Name}:", p.ValidValues));
        }

        foreach (var line in lines)
        {
            await player.ShowBlueMessageAsync(line).ConfigureAwait(false);
        }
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

        return string.IsNullOrWhiteSpace(description) ? info.Name : description;
    }

    private static IEnumerable<string> Pack(string header, IEnumerable<string> values)
    {
        var line = new StringBuilder(header);
        foreach (var value in values)
        {
            if (line.Length > 0 && line.Length + value.Length + 1 > MaxLineLength)
            {
                yield return line.ToString();
                line.Clear();
            }

            if (line.Length > 0)
            {
                line.Append(' ');
            }

            line.Append(value);
        }

        if (line.Length > 0)
        {
            yield return line.ToString();
        }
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
