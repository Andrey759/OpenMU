// <copyright file="SortItemsActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using Moq;

/// <summary>
/// Tests for the sorting of items: <see cref="ItemGridPacker"/>, <see cref="ItemSortOrder"/> and <see cref="SortItemsAction"/>.
/// </summary>
[TestFixture]
public class SortItemsActionTest
{
    private const int FirstSlot = 12;

    private static readonly GridSection[] Inventory = [new(FirstSlot, 8)];

    /// <summary>
    /// Items are placed column by column from the upper left corner.
    /// </summary>
    [Test]
    public void PackerFillsColumnByColumn()
    {
        var slots = ItemGridPacker.TryPack([(2, 4), (1, 1), (1, 1)], Inventory, columnMajor: true);

        Assert.That(slots, Is.EqualTo(new[] { FirstSlot, FirstSlot + 32, FirstSlot + 40 }));
    }

    /// <summary>
    /// An item which doesn't fit anywhere makes the packing fail.
    /// </summary>
    [Test]
    public void PackerFailsWhenFull()
    {
        var sizes = Enumerable.Repeat((2, 4), 9).ToList();

        Assert.That(ItemGridPacker.TryPack(sizes, Inventory, columnMajor: true), Is.Null);
    }

    /// <summary>
    /// An item never crosses the border between two sections, e.g. two vault pages.
    /// </summary>
    [Test]
    public void PackerDoesNotCrossSections()
    {
        GridSection[] sections = [new(0, 3), new(24, 3)];

        var slots = ItemGridPacker.TryPack([(1, 2), (1, 2), (1, 2), (1, 2), (1, 2), (1, 2), (1, 2), (1, 2), (1, 2)], sections, columnMajor: false);

        Assert.That(slots![8], Is.EqualTo(24));
    }

    /// <summary>
    /// Weapons come first, then armor, then jewels, then potions; the grid is filled row by row.
    /// </summary>
    [Test]
    public void CategoriesAreOrdered()
    {
        var potion = CreateItem(14, 1, 1, 1);
        var jewel = CreateItem(14, 13, 1, 1);
        var armor = CreateItem(8, 0, 2, 3, slots: [3]);
        var sword = CreateItem(0, 0, 1, 3, slots: [0, 1]);

        var layout = ItemSortOrder.ComputeLayout([potion, jewel, armor, sword], Inventory)!;

        Assert.That(layout[sword], Is.EqualTo(FirstSlot));
        Assert.That(layout[armor], Is.EqualTo(FirstSlot + 1));
        Assert.That(layout[jewel], Is.EqualTo(FirstSlot + 3));
        Assert.That(layout[potion], Is.EqualTo(FirstSlot + 4));
    }

    /// <summary>
    /// The most valuable item of a kind comes first, or the cheapest when asked for.
    /// </summary>
    /// <param name="cheapestFirst">If the cheapest item comes first.</param>
    [TestCase(false)]
    [TestCase(true)]
    public void ValueOrderCanBeReversed(bool cheapestFirst)
    {
        var definition = new ItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 1, Value = 1000 };
        var cheap = new Persistence.BasicModel.Item { Definition = definition, Level = 0, Durability = 1 };
        var valuable = new Persistence.BasicModel.Item { Definition = definition, Level = 11, Durability = 1 };
        var priceCalculator = new ItemPriceCalculator();
        Assume.That(priceCalculator.CalculateSellingPrice(valuable), Is.GreaterThan(priceCalculator.CalculateSellingPrice(cheap)));

        var layout = ItemSortOrder.ComputeLayout([cheap, valuable], Inventory, cheapestFirst)!;

        Assert.That(layout[cheapestFirst ? cheap : valuable], Is.EqualTo(FirstSlot));
        Assert.That(layout[cheapestFirst ? valuable : cheap], Is.EqualTo(FirstSlot + 1));
    }

    /// <summary>
    /// When the sorted order doesn't fit, the bigger items are placed first.
    /// </summary>
    [Test]
    public void BiggerItemsFirstWhenSortedOrderDoesNotFit()
    {
        var small = Enumerable.Range(0, 8).Select(_ => CreateItem(0, 0, 1, 1, slots: [0])).ToList();
        var big = Enumerable.Range(0, 7).Select(_ => CreateItem(8, 0, 2, 4, slots: [3])).ToList();

        var layout = ItemSortOrder.ComputeLayout(small.Concat(big).ToList(), Inventory);

        Assert.That(layout, Is.Not.Null);
        Assert.That(layout!.Values.Distinct().Count(), Is.EqualTo(15));
    }

    /// <summary>
    /// Partial stacks are merged onto the first stack, the emptied one is returned.
    /// </summary>
    [Test]
    public void StacksAreMerged()
    {
        var definition = new ItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 20 };
        var first = new Item { Definition = definition, ItemSlot = 12, Durability = 15 };
        var second = new Item { Definition = definition, ItemSlot = 13, Durability = 10 };
        var third = new Item { Definition = definition, ItemSlot = 14, Durability = 5 };

        var emptied = SortItemsAction.MergeStacks([third, first, second]);

        Assert.That(first.Durability, Is.EqualTo(20));
        Assert.That(second.Durability, Is.EqualTo(10));
        Assert.That(third.Durability, Is.EqualTo(0));
        Assert.That(emptied, Is.EquivalentTo(new[] { third }));
    }

    /// <summary>
    /// The inventory is sorted, merged stacks are removed.
    /// </summary>
    [Test]
    public async ValueTask InventoryIsSortedAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var inventory = player.Inventory!;
        var potionDefinition = new ItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 20 };
        var potion1 = new Item { Definition = potionDefinition, Durability = 5 };
        var potion2 = new Item { Definition = potionDefinition, Durability = 5 };
        var sword = CreateItem(0, 0, 1, 3, slots: [0, 1]);
        await inventory.AddItemAsync(20, potion1).ConfigureAwait(false);
        await inventory.AddItemAsync(30, potion2).ConfigureAwait(false);
        await inventory.AddItemAsync(40, sword).ConfigureAwait(false);

        var sorted = await SortItemsAction.SortAsync(player, inventory, Inventory).ConfigureAwait(false);

        Assert.That(sorted, Is.True);
        Assert.That(sword.ItemSlot, Is.EqualTo(FirstSlot));
        Assert.That(potion1.ItemSlot, Is.EqualTo(FirstSlot + 1));
        Assert.That(potion1.Durability, Is.EqualTo(10));
        Assert.That(inventory.Items, Does.Not.Contain(potion2));
        Assert.That(inventory.GetItem(FirstSlot), Is.SameAs(sword));
    }

    private static Item CreateItem(byte group, short number, byte width, byte height, int[]? slots = null)
    {
        var definition = new ItemDefinition { Group = group, Number = number, Width = width, Height = height, Durability = 50 };
        if (slots is not null)
        {
            var slotType = new Mock<ItemSlotType>();
            slotType.Setup(s => s.ItemSlots).Returns(slots.ToList());
            definition.ItemSlot = slotType.Object;
        }

        return new Item { Definition = definition, Durability = 50 };
    }
}
