// <copyright file="VaultTabSelectPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.Vault;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Vault;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handles the request of the client to show another tab of the vault (C1 05 83 50 tab).
/// </summary>
[PlugIn]
[Display(Name = "Vault tab select handler", Description = "Handles the request of the client to show another tab of the vault (C1 05 83 50 tab).")]
[Guid("6C0B3E51-2E8B-4E4A-9F3B-7D3A9E5C1A50")]
[BelongsToGroup(VaultLockGroupPlugIn.GroupKey)]
internal class VaultTabSelectPlugIn : ISubPacketHandlerPlugIn
{
    /// <summary>
    /// The sub code of the packet. It's a code of the personal server, the original clients don't send it.
    /// </summary>
    internal const byte SubCode = 0x50;

    private readonly VaultTabAction _vaultTabAction = new();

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

        await this._vaultTabAction.SelectTabAsync(player, packet.Span[4]).ConfigureAwait(false);
    }
}
