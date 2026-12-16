// <copyright file="IRewardItemDroppedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when a reward item of an event was dropped to the ground for a player,
/// e.g. the jewels and ancient items of the Chaos Castle.
/// </summary>
/// <remarks>
/// Items dropped by killed monsters are handled by the <see cref="IMonsterItemDroppedPlugIn"/>.
/// </remarks>
[Guid("6B1D2E93-4C57-4A0E-9F31-7D8A2C5E4B16")]
[PlugInPoint("Reward item dropped", "Plugins which will be executed when a reward item of an event was dropped for a player.")]
public interface IRewardItemDroppedPlugIn
{
    /// <summary>
    /// Is called when a reward item was dropped to the ground for a player.
    /// </summary>
    /// <param name="player">The rewarded player, who owns the drop.</param>
    /// <param name="droppedItem">The dropped item, which is already on the map.</param>
    ValueTask RewardItemDroppedAsync(Player player, DroppedItem droppedItem);
}
