// <copyright file="CraftingSetsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.Views.NPC;

/// <summary>
/// Tests the sets of a mix which allows multiple results, like the fruits of the personal server:
/// N Jewels of Creation and N Jewels of Chaos give N fruits, each further Jewel of Chaos adds its percentage.
/// The live fruit mix has a success rate of 100 %, so it always succeeds.
/// </summary>
[TestFixture]
public class CraftingSetsTest
{
    private const int Money = 3_000_000;

    private readonly ItemDefinition _creation = new Persistence.BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 14, Number = 22, Width = 1, Height = 1, Durability = 1 };

    private readonly ItemDefinition _chaos = new Persistence.BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 12, Number = 15, Width = 1, Height = 1, Durability = 1 };

    /// <summary>
    /// Tests the success rate for the number of sets and further Jewels of Chaos.
    /// </summary>
    /// <param name="creations">The number of Jewels of Creation.</param>
    /// <param name="chaos">The number of Jewels of Chaos.</param>
    /// <returns>The success rate, or -1 when the items are lacking.</returns>
    [TestCase(1, 1, ExpectedResult = 90)]
    [TestCase(1, 2, ExpectedResult = 100)]
    [TestCase(3, 3, ExpectedResult = 90)]
    [TestCase(3, 4, ExpectedResult = 100)]
    [TestCase(3, 2, ExpectedResult = -1)]
    public async ValueTask<int> SuccessRateCountsFurtherJewelsOfChaosAsync(int creations, int chaos)
    {
        var player = await this.CreatePlayerAsync(creations, chaos).ConfigureAwait(false);

        var result = new TestHandler(this.CreateFruitSettings()).TryGetRequiredItems(player, out _, out var successRate);

        return result == CraftingResult.LackingMixItems ? -1 : successRate;
    }

    /// <summary>
    /// Tests that the fruit mix of the personal server (base rate 100 %) always succeeds,
    /// for one fruit as well as for several sets and further Jewels of Chaos.
    /// </summary>
    /// <param name="creations">The number of Jewels of Creation.</param>
    /// <param name="chaos">The number of Jewels of Chaos.</param>
    [TestCase(1, 1)]
    [TestCase(1, 2)]
    [TestCase(5, 5)]
    [TestCase(5, 7)]
    public async ValueTask FruitMixAlwaysSucceedsAsync(int creations, int chaos)
    {
        var player = await this.CreatePlayerAsync(creations, chaos).ConfigureAwait(false);
        var handler = new TestHandler(this.CreateFruitSettings(successPercent: 100));

        var (error, _, successRate, _) = handler.GetRequiredItemsAndPrice(player);

        Assert.That(error, Is.Null);
        Assert.That(successRate, Is.EqualTo(100));
    }

    /// <summary>
    /// Tests that a mix of several sets costs per set.
    /// </summary>
    [Test]
    public async ValueTask PriceIsPerSetAsync()
    {
        var player = await this.CreatePlayerAsync(3, 4).ConfigureAwait(false);
        var handler = new TestHandler(this.CreateFruitSettings());

        handler.TryGetRequiredItems(player, out var items, out var successRate);

        Assert.That(handler.Price(successRate, items), Is.EqualTo(3 * Money));
    }

    /// <summary>
    /// Tests that a mix of one kind of ingredient, like the potion of bless, keeps its price for any amount.
    /// </summary>
    [Test]
    public async ValueTask SingleIngredientMixKeepsItsPriceAsync()
    {
        var player = await this.CreatePlayerAsync(3, 0).ConfigureAwait(false);
        var settings = new Persistence.BasicModel.SimpleCraftingSettings { SuccessPercent = 100, Money = Money, MultipleAllowed = true };
        settings.RequiredItems.Add(this.CreateRequirement(this._creation, reference: 1, addPercentage: 0));
        var handler = new TestHandler(settings);

        handler.TryGetRequiredItems(player, out var items, out var successRate);

        Assert.That(handler.Price(successRate, items), Is.EqualTo(Money));
    }

    private SimpleCraftingSettings CreateFruitSettings(byte successPercent = 90)
    {
        var settings = new Persistence.BasicModel.SimpleCraftingSettings { SuccessPercent = successPercent, Money = Money, MultipleAllowed = true };
        settings.RequiredItems.Add(this.CreateRequirement(this._creation, reference: 1, addPercentage: 0));
        settings.RequiredItems.Add(this.CreateRequirement(this._chaos, reference: 0, addPercentage: 10));
        return settings;
    }

    private ItemCraftingRequiredItem CreateRequirement(ItemDefinition definition, byte reference, byte addPercentage)
    {
        var requirement = new Persistence.BasicModel.ItemCraftingRequiredItem
        {
            MinimumAmount = 1,
            MaximumAmount = 0,
            Reference = reference,
            AddPercentage = addPercentage,
            SuccessResult = MixResult.Disappear,
            FailResult = MixResult.Disappear,
        };
        requirement.PossibleItems.Add(definition);
        return requirement;
    }

    private async ValueTask<Player> CreatePlayerAsync(int creations, int chaos)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        for (var i = 0; i < creations; i++)
        {
            await this.AddItemAsync(player, this._creation).ConfigureAwait(false);
        }

        for (var i = 0; i < chaos; i++)
        {
            await this.AddItemAsync(player, this._chaos).ConfigureAwait(false);
        }

        return player;
    }

    private async ValueTask AddItemAsync(Player player, ItemDefinition definition)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        item.Durability = 1;
        Assert.That(await player.TemporaryStorage!.AddItemAsync(item).ConfigureAwait(false), Is.True);
    }

    private sealed class TestHandler : SimpleItemCraftingHandler
    {
        public TestHandler(SimpleCraftingSettings settings)
            : base(settings)
        {
        }

        public int Price(byte successRate, IList<CraftingRequiredItemLink> items) => this.GetPrice(successRate, items);
    }
}
