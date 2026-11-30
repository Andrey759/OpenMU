// <copyright file="SortChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command which sorts the inventory ('/sort') or the shown tab of the opened vault ('/sort vault').
/// </summary>
[Guid("5B8E1F3A-9C2D-4E7B-8A16-3F0D2C9E7B41")]
[PlugIn]
[Display(Name = "Sort chat command", Description = "Sorts the inventory ('/sort') or the shown vault tab ('/sort vault').")]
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
        var target = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        if (target.Length == 0 || target.Equals("inventory", StringComparison.OrdinalIgnoreCase) || target.Equals("inv", StringComparison.OrdinalIgnoreCase))
        {
            await this._action.SortInventoryAsync(player).ConfigureAwait(false);
        }
        else if (target.Equals("vault", StringComparison.OrdinalIgnoreCase))
        {
            await this._action.SortVaultAsync(player).ConfigureAwait(false);
        }
        else
        {
            await player.ShowBlueMessageAsync($"Usage: {Command} or {Command} vault").ConfigureAwait(false);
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
    }
}
