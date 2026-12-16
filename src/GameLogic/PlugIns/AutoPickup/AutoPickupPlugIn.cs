// <copyright file="AutoPickupPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The auto pickup of the personal server: the server picks up the drops of the monsters which a player
/// killed and the event rewards which were dropped for the player (e.g. in the Chaos Castle),
/// if the player turned it on with '/pick' and the drop matches one of the player's rules.
/// </summary>
/// <remarks>
/// The server is the only source of truth, the client has no timer or state of its own for it:
/// each drop lies on the ground for <see cref="AutoPickupConfiguration.DelayMilliseconds"/>, so that the
/// player sees it, then the server decides once, with the state of that moment - whether the player is
/// still in the game, alive, on the same map and in the radius, whether the drop still lies there and
/// whether auto pickup is still on and the drop still matches a rule. The pick up itself is the same as for
/// a request of the client, under the lock of the drop, so only one can take it. The client gets the same
/// packets as for its own pick up. A drop which can't be picked up (e.g. full inventory, the player went
/// away) just stays on the ground; there is no second try.
/// Each drop has its own delay, so every drop is visible for the same time, nothing runs when nothing drops
/// and items which the player dropped himself are never picked up again.
/// </remarks>
[PlugIn]
[Display(Name = "Auto pickup", Description = "Picks up the drops of the monsters which a player killed and the dropped event rewards, after a delay and in a radius, if the player turned it on with '/pick' and the drop matches one of the player's rules.")]
[Guid("2BE24FD2-C129-489D-9E1E-E2EE85E59763")]
public sealed class AutoPickupPlugIn : IFeaturePlugIn, IMonsterItemDroppedPlugIn, IMonsterMoneyDroppedPlugIn, IRewardItemDroppedPlugIn,
    ISupportCustomConfiguration<AutoPickupConfiguration>, ISupportDefaultCustomConfiguration
{
    private readonly PickupItemAction _pickupAction = new();

    /// <inheritdoc />
    public AutoPickupConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig()
    {
        return new AutoPickupConfiguration();
    }

    /// <inheritdoc />
    public ValueTask MonsterItemDroppedAsync(AttackableNpcBase monster, Player killer, DroppedItem droppedItem)
    {
        this.SchedulePickup(killer, droppedItem);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask MonsterMoneyDroppedAsync(AttackableNpcBase monster, Player killer, DroppedMoney droppedMoney)
    {
        this.SchedulePickup(killer, droppedMoney);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask RewardItemDroppedAsync(Player player, DroppedItem droppedItem)
    {
        this.SchedulePickup(player, droppedItem);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Determines whether the player wants the drop now: auto pickup is on and the drop matches a rule.
    /// </summary>
    private static bool IsWanted(Player player, ILocateable drop)
    {
        return player.SelectedCharacter is { AutoPickupEnabled: true } character
               && AutoPickupRules.Of(character).Matches(player, drop);
    }

    private void SchedulePickup(Player player, ILocateable drop)
    {
        if (!IsWanted(player, drop))
        {
            return;
        }

        var configuration = this.Configuration ??= new AutoPickupConfiguration();
        _ = this.PickupLaterAsync(player, drop, configuration.DelayMilliseconds, configuration.Radius); // don't wait for completion.
    }

    private async ValueTask PickupLaterAsync(Player player, ILocateable drop, int delayMilliseconds, int radius)
    {
        try
        {
            if (delayMilliseconds > 0)
            {
                await Task.Delay(delayMilliseconds).ConfigureAwait(false);
            }

            if (player.PlayerState.CurrentState != PlayerState.EnteredWorld || !IsWanted(player, drop))
            {
                return;
            }

            await this._pickupAction.AutoPickupAsync(player, drop, radius).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Auto pickup of {Drop} failed for {Player}.", drop, player);
        }
    }
}
