// <copyright file="ItemOptionModificationCrafting.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Craftings;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;

/// <summary>
/// A crafting of the personal server which changes the options of one item instead of creating a new one.
/// The item (the required item with the <see cref="ItemReference"/>) keeps its level and its other options.
/// </summary>
public abstract class ItemOptionModificationCrafting : SimpleItemCraftingHandler
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ItemOptionModificationCrafting"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    protected ItemOptionModificationCrafting(SimpleCraftingSettings settings)
        : base(settings)
    {
    }

    /// <summary>
    /// Gets the reference of the required item whose options are changed.
    /// </summary>
    public static byte ItemReference { get; } = 0x90;

    /// <summary>
    /// Gets the option which follows the current one in the list, so that a repeated crafting goes through all of them.
    /// </summary>
    /// <param name="options">The options, in a stable order.</param>
    /// <param name="current">The current option.</param>
    /// <returns>The next option, or the first one if the current one isn't in the list.</returns>
    protected static IncreasableItemOption NextOption(IReadOnlyList<IncreasableItemOption> options, IncreasableItemOption? current)
    {
        var index = current is null ? -1 : options.ToList().IndexOf(current);
        return options[(index + 1) % options.Count];
    }

    /// <summary>
    /// Determines whether the options of the item can be changed by this crafting.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c>, if the options of the item can be changed.</returns>
    protected abstract bool CanModify(Item item);

    /// <summary>
    /// Changes the options of the item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="player">The player who crafts.</param>
    protected abstract void Modify(Item item, Player player);

    /// <inheritdoc />
    protected override ValueTask<List<Item>> CreateOrModifyResultItemsAsync(IList<CraftingRequiredItemLink> requiredItems, Player player, byte socketSlot, byte successRate)
    {
        var item = requiredItems.First(link => link.ItemRequirement.Reference == ItemReference && link.Items.Any()).Items.First();
        this.Modify(item, player);
        return ValueTask.FromResult(new List<Item> { item });
    }

    /// <inheritdoc />
    protected override bool RequiredItemMatches(Item item, ItemCraftingRequiredItem requiredItem)
    {
        return base.RequiredItemMatches(item, requiredItem)
               && (requiredItem.Reference != ItemReference || this.CanModify(item));
    }
}
