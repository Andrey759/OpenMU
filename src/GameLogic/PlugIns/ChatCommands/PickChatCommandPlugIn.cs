// <copyright file="PickChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The chat command of the auto pickup: '/pick' turns it on and off, '/pick list', '/pick add &lt;words&gt;',
/// '/pick del &lt;n&gt;' and '/pick reset' manage the rules of the character, see <see cref="AutoPickupRule"/>.
/// </summary>
/// <remarks>
/// The state lives only on the server, in the character; the client neither knows nor mirrors it.
/// Every answer shows the new state, so the chat always tells the truth.
/// </remarks>
[Guid("34B1B916-CAE6-4B53-B083-6E179AC1E6D0")]
[PlugIn]
[Display(Name = "Pick chat command", Description = "Turns the auto pickup on and off ('/pick') and manages its rules ('/pick list', '/pick add <words>', '/pick del <n>', '/pick reset').")]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class PickChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/pick";

    /// <summary>
    /// Gets the help of the command, shown by '/help pick': four short messages.
    /// </summary>
    internal static IReadOnlyList<string> HelpMessages { get; } =
    [
        "/pick - auto pickup on/off. The server picks up what your kills and event rewards drop nearby, if it matches one of your rules.",
        "/pick list - your rules, add <words> - new rule, del <n> - remove rule n, reset - zen | jewel | box | anc | quest | \"Flame of Condor\".",
        "Words, a drop needs all of a rule: zen all jewel box quest weapon shield armor wings jewelry pet exc exc2 anc luck skill my(class) +7(level) opt12(option) \"name\"",
        "Example: /pick add zen | jewel | anc | exc2 my | wings luck | \"Legendary\" +9 opt12",
    ];

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        if (player.SelectedCharacter is not { } character)
        {
            return;
        }

        if (player.GameContext.FeaturePlugIns.GetPlugIn<AutoPickupPlugIn>() is null)
        {
            await player.ShowBlueMessageAsync("The auto pickup is turned off on this server.").ConfigureAwait(false);
            return;
        }

        var arguments = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        var spaceIndex = arguments.IndexOf(' ');
        var action = (spaceIndex < 0 ? arguments : arguments[..spaceIndex]).ToLowerInvariant();
        var rest = spaceIndex < 0 ? string.Empty : arguments[(spaceIndex + 1)..].Trim();
        switch (action)
        {
            case "":
                character.AutoPickupEnabled = !character.AutoPickupEnabled;
                await ShowStateAsync(player, character).ConfigureAwait(false);
                break;
            case "list":
                await ShowRulesAsync(player, character).ConfigureAwait(false);
                break;
            case "add":
                await AddRulesAsync(player, character, rest).ConfigureAwait(false);
                break;
            case "del":
                await RemoveRuleAsync(player, character, rest).ConfigureAwait(false);
                break;
            case "reset":
                character.AutoPickupFilter = null;
                await player.ShowBlueMessageAsync($"Rules reset: {AutoPickupRules.DefaultText}").ConfigureAwait(false);
                break;
            default:
                await player.ShowBlueMessageAsync($"Usage: {Command} [list | add <words> | del <n> | reset], see /help pick").ConfigureAwait(false);
                break;
        }
    }

    private static async ValueTask ShowStateAsync(Player player, Character character)
    {
        if (!character.AutoPickupEnabled)
        {
            await player.ShowBlueMessageAsync("Auto pickup: OFF").ConfigureAwait(false);
            return;
        }

        var rules = AutoPickupRules.Of(character).Rules;
        await player.ShowBlueMessageAsync(rules.Count == 0
            ? "Auto pickup: ON, but there are no rules, see /help pick"
            : $"Auto pickup: ON. Rules: {AutoPickupRules.Format(rules)}").ConfigureAwait(false);
    }

    private static async ValueTask ShowRulesAsync(Player player, Character character)
    {
        var rules = AutoPickupRules.Of(character).Rules;
        if (rules.Count == 0)
        {
            await player.ShowBlueMessageAsync("No rules, see /help pick").ConfigureAwait(false);
            return;
        }

        var values = rules.Select((rule, index) => $"{index + 1}) {rule.Text}").ToList();
        values[0] = $"Rules ({(character.AutoPickupEnabled ? "ON" : "OFF")}): {values[0]}";
        foreach (var message in HelpCommand.PackValues(values, "  "))
        {
            await player.ShowBlueMessageAsync(message).ConfigureAwait(false);
        }
    }

    private static async ValueTask AddRulesAsync(Player player, Character character, string text)
    {
        if (!AutoPickupRules.TryParse(text, out var newRules, out var error))
        {
            await player.ShowBlueMessageAsync(error).ConfigureAwait(false);
            return;
        }

        if (newRules.Count == 0)
        {
            await player.ShowBlueMessageAsync($"Usage: {Command} add <words>, e.g. {Command} add exc2 my").ConfigureAwait(false);
            return;
        }

        var rules = AutoPickupRules.Of(character).Rules.Concat(newRules).ToList();
        if (rules.Count > AutoPickupRules.MaximumRules)
        {
            await player.ShowBlueMessageAsync($"At most {AutoPickupRules.MaximumRules} rules.").ConfigureAwait(false);
            return;
        }

        character.AutoPickupFilter = AutoPickupRules.Format(rules);
        var firstNumber = rules.Count - newRules.Count + 1;
        await player.ShowBlueMessageAsync(newRules.Count == 1
            ? $"Rule {firstNumber} added: {newRules[0].Text}"
            : $"Rules {firstNumber}-{rules.Count} added: {AutoPickupRules.Format(newRules)}").ConfigureAwait(false);
    }

    private static async ValueTask RemoveRuleAsync(Player player, Character character, string text)
    {
        var rules = AutoPickupRules.Of(character).Rules.ToList();
        if (!int.TryParse(text, out var number) || number < 1 || number > rules.Count)
        {
            await player.ShowBlueMessageAsync(rules.Count == 0
                ? "No rules to remove."
                : $"Usage: {Command} del <1-{rules.Count}>, see {Command} list").ConfigureAwait(false);
            return;
        }

        var removed = rules[number - 1];
        rules.RemoveAt(number - 1);
        character.AutoPickupFilter = AutoPickupRules.Format(rules);
        await player.ShowBlueMessageAsync($"Rule {number} removed: {removed.Text}").ConfigureAwait(false);
    }

    /// <summary>
    /// The arguments of this command, used for the help text.
    /// </summary>
    private class Arguments
    {
        /// <summary>
        /// Gets or sets what the command does; without it, the auto pickup is turned on or off.
        /// </summary>
        [ValidValues("list", "add", "del", "reset")]
        public string? Action { get; set; }
    }
}
