// <copyright file="AddLuckCrafting.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Craftings;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Personal server: adds the luck option to an item which can have it, but doesn't have it yet.
/// </summary>
public class AddLuckCrafting : ItemOptionModificationCrafting
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddLuckCrafting"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public AddLuckCrafting(SimpleCraftingSettings settings)
        : base(settings)
    {
    }

    /// <inheritdoc />
    protected override bool CanModify(Item item)
    {
        return GetLuckOption(item) is not null
               && item.ItemOptions.All(link => link.ItemOption?.OptionType != ItemOptionTypes.Luck);
    }

    /// <inheritdoc />
    protected override void Modify(Item item, Player player)
    {
        var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
        link.ItemOption = GetLuckOption(item);
        item.ItemOptions.Add(link);
    }

    private static IncreasableItemOption? GetLuckOption(Item item)
    {
        return item.Definition?.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .FirstOrDefault(o => o.OptionType == ItemOptionTypes.Luck);
    }
}
