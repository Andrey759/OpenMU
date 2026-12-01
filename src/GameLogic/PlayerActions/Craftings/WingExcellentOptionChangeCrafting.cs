// <copyright file="WingExcellentOptionChangeCrafting.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Craftings;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Personal server: changes the excellent option of wings (e.g. ignore defense, +health) to the next one of the wings.
/// Wings without such an option get the first one.
/// </summary>
public class WingExcellentOptionChangeCrafting : ItemOptionModificationCrafting
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WingExcellentOptionChangeCrafting"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public WingExcellentOptionChangeCrafting(SimpleCraftingSettings settings)
        : base(settings)
    {
    }

    /// <inheritdoc />
    protected override bool CanModify(Item item)
    {
        var options = GetWingOptions(item);
        var hasOption = item.ItemOptions.Any(link => link.ItemOption?.OptionType == ItemOptionTypes.Wing);
        return options.Count > 1 || (options.Count == 1 && !hasOption);
    }

    /// <inheritdoc />
    protected override void Modify(Item item, Player player)
    {
        var options = GetWingOptions(item);
        if (item.ItemOptions.FirstOrDefault(o => o.ItemOption?.OptionType == ItemOptionTypes.Wing) is { } link)
        {
            link.ItemOption = NextOption(options, link.ItemOption);
            return;
        }

        var newLink = player.PersistenceContext.CreateNew<ItemOptionLink>();
        newLink.ItemOption = options[0];
        item.ItemOptions.Add(newLink);
    }

    private static IReadOnlyList<IncreasableItemOption> GetWingOptions(Item item)
    {
        return item.Definition!.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .Where(o => o.OptionType == ItemOptionTypes.Wing)
            .Distinct()
            .OrderBy(o => o.Number)
            .ToList();
    }
}
