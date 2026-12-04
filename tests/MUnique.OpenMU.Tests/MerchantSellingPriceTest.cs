// <copyright file="MerchantSellingPriceTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for <see cref="ItemPriceCalculator.CalculateMerchantSellingPrice"/>: on the personal server a merchant
/// pays half of the buying price, while the selling price of the original game stays a third.
/// </summary>
[TestFixture]
public class MerchantSellingPriceTest
{
    private readonly ItemPriceCalculator _calculator = new();

    /// <summary>
    /// Tests that a merchant pays half of the buying price of a jewel, and the original selling price is still a third.
    /// </summary>
    [Test]
    public void MerchantPaysHalfOfJewelPrice()
    {
        var bless = CreateItem("9000000", maximumDurability: 1, durability: 1, ItemPriceRounding.Tens);

        Assert.That(this._calculator.CalculateFinalBuyingPrice(bless), Is.EqualTo(9_000_000));
        Assert.That(this._calculator.CalculateMerchantSellingPrice(bless, (byte)bless.Durability), Is.EqualTo(4_500_000));
        Assert.That(this._calculator.CalculateSellingPrice(bless, (byte)bless.Durability), Is.EqualTo(3_000_000));
    }

    /// <summary>
    /// Tests that the loss of a worn item is the same share of the selling price as before:
    /// up to 60 percent, proportional to the lost durability.
    /// </summary>
    [Test]
    public void WornItemLosesSameShare()
    {
        var worn = CreateItem("100000", maximumDurability: 100, durability: 50, ItemPriceRounding.Default);
        worn.Definition!.ItemSlot = new BasicModel.ItemSlotType(); // only wearable items have a durability which wears off

        // Half of 100000 is 50000, half of the durability is lost: 50000 - 50000 * 0.6 * 0.5 = 35000.
        Assert.That(this._calculator.CalculateMerchantSellingPrice(worn, (byte)worn.Durability), Is.EqualTo(35_000));
    }

    private static Item CreateItem(string formula, byte maximumDurability, byte durability, ItemPriceRounding rounding)
    {
        var definition = new BasicModel.ItemDefinition
        {
            Group = 14,
            Number = 200,
            Durability = maximumDurability,
            PriceDefinition = new BasicModel.ItemPriceDefinition
            {
                Name = "Test price",
                BasePriceFormula = formula,
                QuantityScaling = ItemPriceQuantityScaling.None,
                Modifiers = ItemPriceModifiers.None,
                SellingPriceRounding = rounding,
            },
        };

        return new BasicModel.Item { Definition = definition, Durability = durability };
    }
}
