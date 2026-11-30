// <copyright file="SortChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command which sorts the inventory ('/sort') or the shown tab of the opened vault ('/sort vault').
/// The most valuable items of a category come first; with 'cheap' the cheapest ('/sort vault cheap').
/// </summary>
[Guid("5B8E1F3A-9C2D-4E7B-8A16-3F0D2C9E7B41")]
[PlugIn]
[Display(Name = "Sort chat command", Description = "Sorts the inventory ('/sort') or the shown vault tab ('/sort vault'); 'cheap' puts the cheapest items first.")]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class SortChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/sort";

    private readonly SortItemsAction _action = new();

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var vault = false;
        var cheapestFirst = false;
        var words = command.Length > Command.Length ? command[Command.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
        foreach (var word in words)
        {
            switch (word.ToLowerInvariant())
            {
                case "vault":
                    vault = true;
                    break;
                case "inventory" or "inv":
                    vault = false;
                    break;
                case "cheap" or "asc":
                    cheapestFirst = true;
                    break;
                case "expensive" or "desc":
                    cheapestFirst = false;
                    break;
                default:
                    await player.ShowBlueMessageAsync($"Usage: {Command} [vault] [cheap]").ConfigureAwait(false);
                    return;
            }
        }

        if (vault)
        {
            await this._action.SortVaultAsync(player, cheapestFirst).ConfigureAwait(false);
        }
        else
        {
            await this._action.SortInventoryAsync(player, cheapestFirst).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The arguments of this command, used for the help text.
    /// </summary>
    private class Arguments
    {
        /// <summary>
        /// Gets or sets what is sorted.
        /// </summary>
        [ValidValues("inventory", "vault")]
        public string? Target { get; set; }

        /// <summary>
        /// Gets or sets the order: the most valuable ('expensive', the default) or the cheapest items first.
        /// </summary>
        [ValidValues("expensive", "cheap")]
        public string? Order { get; set; }
    }
}
