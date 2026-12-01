// <copyright file="ItemOptionModificationCraftingTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Craftings;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.Views.NPC;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the craftings of the personal server which change the options of an item: the type of the regular option
/// and the excellent option of wings, and the luck option.
/// </summary>
[TestFixture]
public class ItemOptionModificationCraftingTest
{
    private const int Money = 10_000_000;

    private GameConfiguration _gameConfiguration = null!;

    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up the test environment by initializing the season 6 configuration data.
    /// </summary>
    [OneTimeSetUp]
    public async ValueTask SetupAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        this._gameConfiguration = (await contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();

        var mapInitializer = new MapInitializer(this._gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameContext(this._gameConfiguration, contextProvider, mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
    }

    /// <summary>
    /// Tests that the regular option of the Wings of Soul goes from health recovery to wizardry damage and back,
    /// and keeps its level.
    /// </summary>
    [Test]
    public async ValueTask WingOptionTypeChangesAndKeepsLevelAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var wings = await this.AddWingsAsync(player, 4).ConfigureAwait(false);
        var healthRecovery = this.AddRegularOption(player, wings, Stats.HealthRecoveryMultiplier, 3);
        await this.AddItemAsync(player, 14, 16).ConfigureAwait(false);
        await this.AddItemAsync(player, 12, 15).ConfigureAwait(false);

        var (result, item) = await new WingOptionChangeCrafting(this.CreateSettings(true, (14, 16), (12, 15))).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(CraftingResult.Success));
        Assert.That(item, Is.SameAs(wings));
        var option = wings.ItemOptions.Single(o => o.ItemOption!.OptionType == ItemOptionTypes.Option);
        Assert.That(option.ItemOption!.PowerUpDefinition!.TargetAttribute, Is.EqualTo(Stats.WizardryBaseDmg));
        Assert.That(option.Level, Is.EqualTo(3));
        Assert.That(player.TemporaryStorage!.Items, Is.EquivalentTo(new[] { wings }));

        await this.AddItemAsync(player, 14, 16).ConfigureAwait(false);
        await this.AddItemAsync(player, 12, 15).ConfigureAwait(false);
        await new WingOptionChangeCrafting(this.CreateSettings(true, (14, 16), (12, 15))).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(option.ItemOption, Is.SameAs(healthRecovery));
    }

    /// <summary>
    /// Tests that wings without a regular option aren't accepted by the option change.
    /// </summary>
    [Test]
    public async ValueTask WingsWithoutOptionAreRefusedAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddWingsAsync(player, 4).ConfigureAwait(false);
        await this.AddItemAsync(player, 14, 16).ConfigureAwait(false);
        await this.AddItemAsync(player, 12, 15).ConfigureAwait(false);

        var result = new WingOptionChangeCrafting(this.CreateSettings(true, (14, 16), (12, 15))).TryGetRequiredItems(player, out _, out _);

        Assert.That(result, Is.Not.Null);
    }

    /// <summary>
    /// Tests that the excellent option of the Wings of Eternal goes through all four options, one by one.
    /// </summary>
    [Test]
    public async ValueTask WingExcellentOptionGoesThroughAllOptionsAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var wings = await this.AddWingsAsync(player, 37).ConfigureAwait(false);
        var wingOptions = wings.Definition!.PossibleItemOptions.SelectMany(o => o.PossibleOptions).Where(o => o.OptionType == ItemOptionTypes.Wing).OrderBy(o => o.Number).ToList();
        var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
        link.ItemOption = wingOptions[0];
        wings.ItemOptions.Add(link);

        var seen = new List<IncreasableItemOption>();
        for (var i = 0; i < wingOptions.Count; i++)
        {
            await this.AddItemAsync(player, 14, 22).ConfigureAwait(false);
            await this.AddItemAsync(player, 12, 15).ConfigureAwait(false);
            var (result, _) = await new WingExcellentOptionChangeCrafting(this.CreateSettings(false, (14, 22), (12, 15))).DoMixAsync(player, 0).ConfigureAwait(false);
            Assert.That(result, Is.EqualTo(CraftingResult.Success));
            seen.Add(wings.ItemOptions.Single(o => o.ItemOption!.OptionType == ItemOptionTypes.Wing).ItemOption!);
        }

        Assert.That(wingOptions, Has.Count.EqualTo(4));
        Assert.That(seen, Is.EqualTo(wingOptions.Skip(1).Append(wingOptions[0])));
    }

    /// <summary>
    /// Tests that an item without luck gets luck, and keeps its other options.
    /// </summary>
    [Test]
    public async ValueTask ItemGetsLuckAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var wings = await this.AddWingsAsync(player, 4).ConfigureAwait(false);
        this.AddRegularOption(player, wings, Stats.WizardryBaseDmg, 4);
        await this.AddLuckIngredientsAsync(player).ConfigureAwait(false);

        var (result, _) = await new AddLuckCrafting(this.CreateLuckSettings()).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(CraftingResult.Success));
        Assert.That(wings.ItemOptions.Select(o => o.ItemOption!.OptionType), Is.EquivalentTo(new[] { ItemOptionTypes.Option, ItemOptionTypes.Luck }));
        Assert.That(player.TemporaryStorage!.Items, Is.EquivalentTo(new[] { wings }));
    }

    /// <summary>
    /// Tests that an item which already has luck isn't accepted.
    /// </summary>
    [Test]
    public async ValueTask ItemWithLuckIsRefusedAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var wings = await this.AddWingsAsync(player, 4).ConfigureAwait(false);
        var luck = player.PersistenceContext.CreateNew<ItemOptionLink>();
        luck.ItemOption = wings.Definition!.PossibleItemOptions.SelectMany(o => o.PossibleOptions).First(o => o.OptionType == ItemOptionTypes.Luck);
        wings.ItemOptions.Add(luck);
        await this.AddLuckIngredientsAsync(player).ConfigureAwait(false);

        var result = new AddLuckCrafting(this.CreateLuckSettings()).TryGetRequiredItems(player, out _, out _);

        Assert.That(result, Is.Not.Null);
    }

    private async ValueTask<Player> CreatePlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        player.Money = Money;
        return player;
    }

    private ValueTask<Item> AddWingsAsync(Player player, byte number) => this.AddItemAsync(player, 12, number, 9);

    private async ValueTask<Item> AddItemAsync(Player player, byte group, short number, byte level = 0)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = this._gameConfiguration.Items.First(i => i.Group == group && i.Number == number);
        item.Level = level;
        item.Durability = 1;
        Assert.That(await player.TemporaryStorage!.AddItemAsync(item).ConfigureAwait(false), Is.True);
        return item;
    }

    private IncreasableItemOption AddRegularOption(Player player, Item item, AttributeSystem.AttributeDefinition target, int level)
    {
        var option = item.Definition!.PossibleItemOptions.SelectMany(o => o.PossibleOptions)
            .First(o => o.OptionType == ItemOptionTypes.Option && o.PowerUpDefinition?.TargetAttribute == target);
        var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
        link.ItemOption = option;
        link.Level = level;
        item.ItemOptions.Add(link);
        return option;
    }

    private async ValueTask AddLuckIngredientsAsync(Player player)
    {
        await this.AddItemAsync(player, 12, 30).ConfigureAwait(false);
        await this.AddItemAsync(player, 12, 31).ConfigureAwait(false);
        await this.AddItemAsync(player, 14, 16).ConfigureAwait(false);
        await this.AddItemAsync(player, 14, 22).ConfigureAwait(false);
        await this.AddItemAsync(player, 12, 15).ConfigureAwait(false);
    }

    private SimpleCraftingSettings CreateLuckSettings()
    {
        var settings = this.CreateSettings(false, (12, 30), (12, 31), (14, 16), (14, 22), (12, 15));
        var item = settings.RequiredItems.Single(r => r.Reference == ItemOptionModificationCrafting.ItemReference);
        item.PossibleItems.Clear();
        return settings;
    }

    private SimpleCraftingSettings CreateSettings(bool requiresOption, params (byte Group, short Number)[] jewels)
    {
        var settings = new Persistence.BasicModel.SimpleCraftingSettings { Money = 1_000_000, SuccessPercent = 100, MaximumSuccessPercent = 100 };
        var wings = new Persistence.BasicModel.ItemCraftingRequiredItem
        {
            MinimumAmount = 1,
            MaximumAmount = 1,
            MaximumItemLevel = 15,
            Reference = ItemOptionModificationCrafting.ItemReference,
            SuccessResult = MixResult.StaysAsIs,
            FailResult = MixResult.StaysAsIs,
        };
        wings.PossibleItems.Add(this._gameConfiguration.Items.First(i => i.Group == 12 && i.Number == 4));
        wings.PossibleItems.Add(this._gameConfiguration.Items.First(i => i.Group == 12 && i.Number == 37));
        if (requiresOption)
        {
            wings.RequiredItemOptions.Add(this._gameConfiguration.ItemOptionTypes.First(o => o == ItemOptionTypes.Option));
        }

        settings.RequiredItems.Add(wings);
        foreach (var (group, number) in jewels)
        {
            var jewel = new Persistence.BasicModel.ItemCraftingRequiredItem
            {
                MinimumAmount = 1,
                MaximumAmount = 1,
                SuccessResult = MixResult.Disappear,
                FailResult = MixResult.Disappear,
            };
            jewel.PossibleItems.Add(this._gameConfiguration.Items.First(i => i.Group == group && i.Number == number));
            settings.RequiredItems.Add(jewel);
        }

        return settings;
    }
}
