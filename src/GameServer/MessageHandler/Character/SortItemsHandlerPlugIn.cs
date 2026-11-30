// <copyright file="SortItemsHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.Character;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handles the request of the client to sort the inventory or the shown vault tab (C1 06 F3 60 target order).
/// The target is 0 for the inventory and 1 for the vault; the order is 0 for the most valuable first and 1 for the cheapest first (optional). It's a packet of the personal server, the original clients don't send it.
/// </summary>
[PlugIn]
[Display(Name = "Sort items handler", Description = "Handles the request of the client to sort the inventory or the shown vault tab (C1 06 F3 60 target order).")]
[Guid("A7D3C2E1-60F3-4B8E-9C5A-2E7F1D4B8C60")]
[BelongsToGroup(CharacterGroupHandlerPlugIn.GroupKey)]
internal class SortItemsHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <summary>
    /// The sub code of the packet.
    /// </summary>
    internal const byte SubCode = 0x60;

    private readonly SortItemsAction _action = new();

    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < 5)
        {
            return;
        }

        var cheapestFirst = packet.Length > 5 && packet.Span[5] == 1;
        if (packet.Span[4] == 1)
        {
            await this._action.SortVaultAsync(player, cheapestFirst).ConfigureAwait(false);
        }
        else
        {
            await this._action.SortInventoryAsync(player, cheapestFirst).ConfigureAwait(false);
        }
    }
}
