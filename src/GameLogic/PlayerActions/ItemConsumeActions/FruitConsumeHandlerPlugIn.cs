// <copyright file="FruitConsumeHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Implementation of a consume handler for fruits.
/// </summary>
[Guid("151E4292-96FE-4FF5-A51B-060B510D3DF8")]
[PlugIn]
[Display(Name = nameof(PlugInResources.FruitConsumeHandlerPlugIn_Name), Description = nameof(PlugInResources.FruitConsumeHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
public class FruitConsumeHandlerPlugIn : BaseConsumeHandlerPlugIn
{
    /// <summary>
    /// The stat points which a fruit adds (personal server; the original adds 1 to 3 points).
    /// </summary>
    public const byte PointsPerAddedFruit = 10;

    /// <summary>
    /// The stat points which a fruit removes (personal server; the original removes 1 to 9 points at random).
    /// Fewer are removed when the stat would fall below the base value of the class.
    /// </summary>
    public const byte PointsPerRemovedFruit = 50;

    /// <inheritdoc />
    public override ItemIdentifier Key => ItemConstants.Fruits;

    /// <inheritdoc />
    public override async ValueTask<bool> ConsumeItemAsync(Player player, Item item, Item? targetItem, FruitUsage fruitUsage)
    {
        if (!this.CheckPreconditions(player, item))
        {
            return false;
        }

        var isAdding = fruitUsage != FruitUsage.RemovePoints;
        var statAttribute = this.GetStatAttribute(item);
        if (player.Level < 10 || item.Level > 4)
        {
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(
                p => p.ShowResponseAsync(isAdding ? FruitConsumptionResult.PlusPrevented : FruitConsumptionResult.MinusPrevented, 0, statAttribute)).ConfigureAwait(false);
            return false;
        }

        var statAttributeDefinition = player.SelectedCharacter!.CharacterClass?.StatAttributes.FirstOrDefault(a =>
            a.IncreasableByPlayer && a.Attribute == statAttribute);
        if (statAttributeDefinition is null)
        {
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(
                p => p.ShowResponseAsync(isAdding ? FruitConsumptionResult.PlusPrevented : FruitConsumptionResult.MinusPrevented, 0, statAttribute)).ConfigureAwait(false);
            return false;
        }

        // Personal server: only removing points needs the items taken off, so no equipped item loses its requirements.
        if (!isAdding && player.Inventory!.EquippedItems.Any())
        {
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(p => p.ShowResponseAsync(FruitConsumptionResult.PreventedByEquippedItems, 0, statAttribute)).ConfigureAwait(false);
            return false;
        }

        var maximumRemainingPoints = player.SelectedCharacter.GetMaximumFruitPoints()
                                     - (isAdding
                                         ? player.SelectedCharacter.UsedFruitPoints
                                         : player.SelectedCharacter.UsedNegFruitPoints);

        if (maximumRemainingPoints <= 0)
        {
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(p => p.ShowResponseAsync(isAdding ? FruitConsumptionResult.PlusPreventedByMaximum : FruitConsumptionResult.MinusPreventedByMaximum, 0, statAttribute)).ConfigureAwait(false);
            return false;
        }

        if (!isAdding && player.Attributes![statAttribute] <= statAttributeDefinition.BaseValue)
        {
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(p => p.ShowResponseAsync(FruitConsumptionResult.MinusPreventedByDefault, 0, statAttribute)).ConfigureAwait(false);
            return false;
        }

        // Personal server: a fruit always succeeds, so the last fruit before the limit isn't a gamble.
        var points = isAdding
            ? (byte)Math.Min(maximumRemainingPoints, PointsPerAddedFruit)
            : (byte)Math.Min(Math.Min(maximumRemainingPoints, PointsPerRemovedFruit), player.Attributes![statAttribute] - statAttributeDefinition.BaseValue);
        if (isAdding)
        {
            player.Attributes![statAttribute] += points;
            player.SelectedCharacter.UsedFruitPoints += points;
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(p => p.ShowResponseAsync(FruitConsumptionResult.PlusSuccess, points, statAttribute)).ConfigureAwait(false);
        }
        else
        {
            player.Attributes![statAttribute] -= points;
            player.SelectedCharacter.UsedNegFruitPoints += points;

            // The removed points can be spent again, like the client shows it.
            player.SelectedCharacter.LevelUpPoints += points;
            await player.InvokeViewPlugInAsync<IFruitConsumptionResponsePlugIn>(p => p.ShowResponseAsync(FruitConsumptionResult.MinusSuccess, points, statAttribute)).ConfigureAwait(false);
        }

        await this.ConsumeSourceItemAsync(player, item).ConfigureAwait(false);
        return true;
    }

    private AttributeDefinition GetStatAttribute(Item item)
    {
        return item.Level switch
        {
            0 => Stats.BaseEnergy,
            1 => Stats.BaseVitality,
            2 => Stats.BaseAgility,
            3 => Stats.BaseStrength,
            4 => Stats.BaseLeadership,
            _ => throw new ArgumentException($"Invalid item level {item.Level}"),
        };
    }
}
