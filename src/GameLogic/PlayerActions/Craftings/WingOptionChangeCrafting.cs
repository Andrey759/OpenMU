// <copyright file="WingOptionChangeCrafting.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Craftings;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Personal server: changes the type of the regular option of wings (e.g. health recovery to additional damage)
/// to the next one of the wings, and keeps its level.
/// </summary>
public class WingOptionChangeCrafting : ItemOptionModificationCrafting
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WingOptionChangeCrafting"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public WingOptionChangeCrafting(SimpleCraftingSettings settings)
        : base(settings)
    {
    }

    /// <inheritdoc />
    protected override bool CanModify(Item item)
    {
        return item.ItemOptions.Any(link => link.ItemOption?.OptionType == ItemOptionTypes.Option)
               && GetRegularOptions(item).Count > 1;
    }

    /// <inheritdoc />
    protected override void Modify(Item item, Player player)
    {
        var link = item.ItemOptions.First(o => o.ItemOption?.OptionType == ItemOptionTypes.Option);
        var options = GetRegularOptions(item);
        var next = NextOption(options, link.ItemOption);
        var maximumLevel = next.LevelDependentOptions.Select(o => o.Level).DefaultIfEmpty(1).Max();
        link.ItemOption = next;
        link.Level = Math.Min(link.Level, maximumLevel);
    }

    private static IReadOnlyList<IncreasableItemOption> GetRegularOptions(Item item)
    {
        return item.Definition!.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .Where(o => o.OptionType == ItemOptionTypes.Option)
            .Distinct()
            .OrderBy(o => o.Number)
            .ToList();
    }
}
