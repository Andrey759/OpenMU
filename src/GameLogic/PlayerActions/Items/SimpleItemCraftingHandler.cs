// <copyright file="SimpleItemCraftingHandler.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

using System.Runtime.CompilerServices;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Views.NPC;

/// <summary>
/// The simple item crafting handler which can be configured to handle the most crafting requirements.
/// </summary>
public class SimpleItemCraftingHandler : BaseItemCraftingHandler
{
    private readonly ItemPriceCalculator _priceCalculator = new();

    private readonly SimpleCraftingSettings _settings;

    /// <summary>
    /// The options of the input items of the currently running mixes, until the result items are created.
    /// </summary>
    private readonly ConditionalWeakTable<IList<CraftingRequiredItemLink>, MixInput> _mixInputs = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SimpleItemCraftingHandler"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public SimpleItemCraftingHandler(SimpleCraftingSettings settings)
    {
        this._settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <inheritdoc />
    public override CraftingResult? TryGetRequiredItems(Player player, out IList<CraftingRequiredItemLink> items, out byte successRate)
    {
        successRate = 0;
        int rate = this._settings.SuccessPercent;
        int addedRateByFixedPercentage = 0;
        long totalCraftingPrice = 0;
        items = new List<CraftingRequiredItemLink>(this._settings.RequiredItems.Count);
        var storage = player.TemporaryStorage?.Items.ToList() ?? new List<Item>();
        var setCount = this.GetSetCount(storage);
        foreach (var requiredItem in this._settings.RequiredItems.OrderByDescending(i => i.MinimumAmount))
        {
            var foundItems = storage.Where(item => this.RequiredItemMatches(item, requiredItem)).ToList();
            var itemCount = foundItems.Sum(i => i.IsStackable() ? i.Durability : 1);
            var minimumAmount = requiredItem.MinimumAmount * setCount;
            if (itemCount < minimumAmount)
            {
                player.Logger.LogWarning("LackingMixItems: Suspicious action for player with name: {0}, could be hack attempt. Missing item(s): {1}", player.Name, requiredItem);
                return CraftingResult.LackingMixItems;
            }

            if (itemCount > requiredItem.MaximumAmount * setCount && requiredItem.MaximumAmount > 0)
            {
                player.Logger.LogWarning("TooManyItems: Suspicious action for player with name: {0}, could be hack attempt. ItemCount: {1}, Required: {2}", player.Name, itemCount, requiredItem);
                return CraftingResult.TooManyItems;
            }

            if (this._settings.NpcPriceDivisor > 0)
            {
                // An item which adds a fixed percentage per piece, like the Talisman of Luck, adds it on top
                // of the rate which is based on the price of the other items.
                if (requiredItem.AddPercentage > 0)
                {
                    addedRateByFixedPercentage += (int)(requiredItem.AddPercentage * (itemCount - minimumAmount));
                }
                else
                {
                    totalCraftingPrice += foundItems.Sum(this._priceCalculator.CalculateFinalOldBuyingPrice);
                }
            }
            else
            {
                rate += (int)Math.Min(byte.MaxValue, requiredItem.AddPercentage * (itemCount - minimumAmount));
                if (requiredItem.NpcPriceDivisor > 0)
                {
                    // Clamp before casting: high-value items would otherwise overflow the byte and wrap around to a low rate.
                    var totalBuyingPrice = foundItems.Sum(this._priceCalculator.CalculateFinalBuyingPrice);
                    rate += (byte)Math.Min(byte.MaxValue, totalBuyingPrice / requiredItem.NpcPriceDivisor);
                }

                foreach (var item in foundItems)
                {
                    if (this._settings.SuccessPercentageAdditionForLuck != default
                        && item.ItemOptions.Any(o => o.ItemOption?.OptionType == ItemOptionTypes.Luck))
                    {
                        rate = (byte)(rate + this._settings.SuccessPercentageAdditionForLuck);
                    }

                    if (this._settings.SuccessPercentageAdditionForExcellentItem != default
                        && item.IsExcellent())
                    {
                        rate = (byte)(rate + this._settings.SuccessPercentageAdditionForExcellentItem);
                    }

                    if (this._settings.SuccessPercentageAdditionForAncientItem != default
                        && item.IsAncient())
                    {
                        rate = (byte)(rate + this._settings.SuccessPercentageAdditionForAncientItem);
                    }

                    if (this._settings.SuccessPercentageAdditionForGuardianItem != default
                        && item.IsGuardian())
                    {
                        rate = (byte)(rate + this._settings.SuccessPercentageAdditionForGuardianItem);
                    }

                    if (this._settings.SuccessPercentageAdditionForSocketItem != default && item.SocketCount > 0)
                    {
                        rate = (byte)(rate + this._settings.SuccessPercentageAdditionForSocketItem);
                    }
                }
            }

            foundItems.ForEach(i => storage.Remove(i));
            items.Add(new CraftingRequiredItemLink(foundItems, requiredItem));
        }

        // The list of unprocessed items must be empty now; otherwise, something is wrong.
        if (storage.Any())
        {
            return CraftingResult.IncorrectMixItems;
        }

        if (totalCraftingPrice > 0)
        {
            // The rate is a byte; an expensive item (e.g. an excellent weapon with options) can be worth more
            // than 255 times the divisor, which wrapped the rate around to a small value instead of capping it.
            rate = (byte)Math.Min(byte.MaxValue, totalCraftingPrice / this._settings.NpcPriceDivisor);
        }

        rate += addedRateByFixedPercentage;
        if (this._settings.MaximumSuccessPercent > 0)
        {
            rate = Math.Min(this._settings.MaximumSuccessPercent, rate);
        }

        successRate = (byte)Math.Min(100, rate);

        return default;
    }

    /// <summary>
    /// Adds the regular item option (<see cref="ItemOptionTypes.Option"/>) with the level of a random input item.
    /// The level is limited to the maximum level of the option.
    /// </summary>
    /// <param name="resultItem">The result item.</param>
    /// <param name="player">The player.</param>
    /// <param name="input">The options of the input items.</param>
    /// <param name="selectOption">Selects the option out of the possible regular options of the result item.</param>
    protected static void AddInheritedItemOption(Item resultItem, Player player, MixInput input, Func<IReadOnlyList<IncreasableItemOption>, IncreasableItemOption?> selectOption)
    {
        var level = input.RollOptionLevel();
        if (level <= 0)
        {
            return;
        }

        var options = resultItem.Definition!.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .Where(o => o.OptionType == ItemOptionTypes.Option)
            .ToList();
        if (options.Count == 0 || selectOption(options) is not { } option)
        {
            return;
        }

        var maximumLevel = option.LevelDependentOptions.Select(o => o.Level).DefaultIfEmpty(level).Max();
        var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
        link.ItemOption = option;
        link.Level = Math.Min(level, maximumLevel);
        resultItem.ItemOptions.Add(link);
    }

    /// <inheritdoc />
    protected override int GetPrice(byte successRate, IList<CraftingRequiredItemLink> requiredItems)
    {
        var price = this._settings.Money + (this._settings.MoneyPerFinalSuccessPercentage * successRate);

        // Personal server: a mix of several sets of ingredients (e.g. fruits) costs per set. A mix of one kind of
        // ingredient, like the potions of bless and soul, keeps its price for any amount.
        var hasFurtherIngredients = requiredItems.Any(link => link.ItemRequirement.Reference == 0 && link.ItemRequirement.MinimumAmount > 0);
        if (this._settings.MultipleAllowed && hasFurtherIngredients
            && requiredItems.FirstOrDefault(link => link.ItemRequirement.Reference > 0) is { } reference)
        {
            price = (int)Math.Min(int.MaxValue, (long)price * Math.Max(1, reference.Items.Count()));
        }

        return price;
    }

    /// <summary>
    /// Determines whether the actual item matches with the required item definition.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="requiredItem">The required item.</param>
    /// <returns><c>true</c>, if the actual item matches with the required item definition.</returns>
    protected virtual bool RequiredItemMatches(Item item, ItemCraftingRequiredItem requiredItem)
    {
        item.ThrowNotInitializedProperty(item.Definition is null, nameof(item.Definition));

        return (!requiredItem.PossibleItems.Any() || requiredItem.PossibleItems.Contains(item.Definition))
               && item.Level >= requiredItem.MinimumItemLevel
               && item.Level <= requiredItem.MaximumItemLevel
               && requiredItem.RequiredItemOptions.All(r => item.ItemOptions.Any(o => o.ItemOption!.OptionType == r));
    }

    /// <summary>
    /// Selects the result item when only one of the <see cref="SimpleCraftingSettings.ResultItems"/> is created.
    /// </summary>
    /// <param name="results">The possible result items.</param>
    /// <param name="requiredItems">The required items of the mix.</param>
    /// <param name="player">The player.</param>
    /// <returns>The selected result item.</returns>
    protected virtual ItemCraftingResultItem SelectResultItem(ICollection<ItemCraftingResultItem> results, IList<CraftingRequiredItemLink> requiredItems, Player player)
    {
        return results.SelectRandom()!;
    }

    /// <inheritdoc />
    protected override async ValueTask<List<Item>> CreateOrModifyResultItemsAsync(IList<CraftingRequiredItemLink> requiredItems, Player player, byte socketSlot, byte successRate)
    {
        var resultItems = this._settings.ResultItemSelect == ResultItemSelection.All
            ? this._settings.ResultItems
            : this.SelectResultItem(this._settings.ResultItems, requiredItems, player).GetAsEnumerable();

        var resultList = new List<Item>();
        foreach (var craftingResultItem in resultItems)
        {
            if (craftingResultItem.Reference > 0
                && requiredItems.FirstOrDefault(i => i.ItemRequirement.Reference == craftingResultItem.Reference) is { } referencedItem)
            {
                foreach (var item in referencedItem.Items)
                {
                    var previousMaxDurability = item.GetMaximumDurabilityOfOnePiece();
                    item.Level += craftingResultItem.AddLevel;
                    item.Durability = item.GetMaximumDurabilityOfOnePiece() * item.Durability / previousMaxDurability;
                    resultList.Add(item);
                }

                continue;
            }

            if (craftingResultItem.ItemDefinition is null)
            {
                // Should never happen
                player.Logger.LogWarning($"CraftingResultItem has no {nameof(ItemCraftingResultItem.Reference)} and no {nameof(ItemCraftingResultItem.ItemDefinition)}. It's ignored.");
                continue;
            }

            resultList.AddRange(await this.CreateResultItemsAsync(player, requiredItems, craftingResultItem, successRate).ConfigureAwait(false));
        }

        return resultList;
    }

    /// <summary>
    /// Randomly adds an excellent option to the <paramref name="resultItem"/>.
    /// </summary>
    /// <param name="resultItem">The result item.</param>
    /// <param name="player">The player.</param>
    protected virtual void AddRandomExcellentOptions(Item resultItem, Player player)
    {
        if (this._settings.ResultItemExcellentOptionChance > 0
            && resultItem.Definition!.PossibleItemOptions.FirstOrDefault(o =>
                    o.PossibleOptions.Any(p => p.OptionType == ItemOptionTypes.Excellent || p.OptionType == ItemOptionTypes.Wing))
                is { } optionDefinition)
        {
            for (int j = 0;
                j < optionDefinition.MaximumOptionsPerItem && Rand.NextRandomBool(this._settings.ResultItemExcellentOptionChance);
                j++)
            {
                var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
                link.ItemOption = optionDefinition.PossibleOptions
                    .Except(resultItem.ItemOptions.Select(io => io.ItemOption)).SelectRandom();
                resultItem.ItemOptions.Add(link);
                if (resultItem.Definition.Skill != null)
                {
                    // Excellent items always have skill.
                    resultItem.HasSkill = true;
                }
            }
        }
    }

    /// <summary>
    /// Randomly adds item option to the <paramref name="resultItem"/>.
    /// </summary>
    /// <param name="resultItem">The result item.</param>
    /// <param name="player">The player.</param>
    /// <param name="successRate">The crafting combination success rate.</param>
    /// <param name="input">The options of the input items.</param>
    protected virtual void AddRandomItemOption(Item resultItem, Player player, byte successRate, MixInput input)
    {
    }

    /// <summary>
    /// Randomly adds luck option to the <paramref name="resultItem"/>.
    /// </summary>
    /// <param name="resultItem">The result item.</param>
    /// <param name="player">The player.</param>
    /// <param name="successRate">The crafting combination success rate.</param>
    /// <param name="input">The options of the input items.</param>
    /// <remarks>
    /// If equipment was mixed, the result gets luck with the share of the input items which had luck.
    /// </remarks>
    protected virtual void AddRandomLuckOption(Item resultItem, Player player, byte successRate, MixInput input)
    {
        var getsLuck = input.HasEquipment
            ? input.RollLuck()
            : this._settings.ResultItemLuckOptionChance > 0 && Rand.NextRandomBool(this._settings.ResultItemLuckOptionChance);
        if (getsLuck
            && resultItem.Definition!.PossibleItemOptions.FirstOrDefault(o =>
                    o.PossibleOptions.Any(po => po.OptionType == ItemOptionTypes.Luck))
                is { } luck)
        {
            var luckOption = player.PersistenceContext.CreateNew<ItemOptionLink>();
            luckOption.ItemOption = luck.PossibleOptions.First();
            resultItem.ItemOptions.Add(luckOption);
        }
    }

    /// <summary>
    /// Randomly adds skill to the <paramref name="resultItem"/>.
    /// </summary>
    /// <param name="resultItem">The result item.</param>
    /// <param name="successRate">The crafting combination success rate.</param>
    /// <param name="input">The options of the input items.</param>
    protected virtual void AddRandomSkill(Item resultItem, byte successRate, MixInput input)
    {
        if (this._settings.ResultItemSkillChance > 0 && Rand.NextRandomBool(this._settings.ResultItemSkillChance)
            && !resultItem.HasSkill
            && resultItem.Definition!.Skill is { })
        {
            resultItem.HasSkill = true;
        }
    }

    /// <inheritdoc />
    protected override void OnMixSucceeding(IList<CraftingRequiredItemLink> requiredItems)
    {
        this._mixInputs.AddOrUpdate(requiredItems, MixInput.Create(requiredItems.SelectMany(link => link.Items)));
    }

    /// <summary>
    /// Personal server: a mix which allows multiple results (<see cref="SimpleCraftingSettings.MultipleAllowed"/>) takes
    /// several sets of its ingredients, e.g. three Jewels of Creation and three Jewels of Chaos for three fruits.
    /// The amount of the referenced item is the number of sets. The minimum and maximum amount of each ingredient count
    /// per set; only the pieces beyond the sets add their <see cref="ItemCraftingRequiredItem.AddPercentage"/>
    /// (e.g. an additional Jewel of Chaos).
    /// </summary>
    /// <param name="storage">The items in the crafting dialog.</param>
    /// <returns>The number of sets, at least one.</returns>
    private int GetSetCount(IReadOnlyCollection<Item> storage)
    {
        if (!this._settings.MultipleAllowed
            || this._settings.RequiredItems.FirstOrDefault(r => r.Reference > 0) is not { } reference)
        {
            return 1;
        }

        var count = storage.Where(item => this.RequiredItemMatches(item, reference)).Sum(i => i.IsStackable() ? i.Durability : 1);
        return Math.Max(1, (int)count);
    }

    private async ValueTask<List<Item>> CreateResultItemsAsync(Player player, IList<CraftingRequiredItemLink> referencedItems, ItemCraftingResultItem craftingResultItem, byte successRate)
    {
        int resultItemCount = this._settings.MultipleAllowed
            ? referencedItems.FirstOrDefault(r => r.ItemRequirement.Reference > 0)?.Items.Count() ?? 1
            : 1;

        var input = this._mixInputs.TryGetValue(referencedItems, out var mixInput) ? mixInput : MixInput.Empty;
        var resultList = new List<Item>(resultItemCount);
        for (int i = 0; i < resultItemCount; i++)
        {
            // Create new Item
            var resultItem = player.PersistenceContext.CreateNew<Item>();
            resultItem.Definition = craftingResultItem.ItemDefinition ?? throw Error.NotInitializedProperty(craftingResultItem, nameof(craftingResultItem.ItemDefinition));
            resultItem.Level = resultItem.Definition.Group == ItemConstants.Fruits.Group && resultItem.Definition.Number == ItemConstants.Fruits.Number
                ? SelectFruitLevel(player, referencedItems)
                : (byte)Rand.NextInt(craftingResultItem.RandomMinimumLevel, craftingResultItem.RandomMaximumLevel + 1);

            this.AddRandomLuckOption(resultItem, player, successRate, input);
            this.AddRandomItemOption(resultItem, player, successRate, input);
            this.AddRandomSkill(resultItem, successRate, input);
            this.AddRandomExcellentOptions(resultItem, player);

            resultItem.Durability = craftingResultItem.Durability ?? resultItem.GetMaximumDurabilityOfOnePiece();

            await player.TemporaryStorage!.AddItemAsync(resultItem).ConfigureAwait(false);
            resultList.Add(resultItem);
        }

        return resultList;
    }

    /// <summary>
    /// Personal server: the type (level) of a crafted fruit follows the nature of the character class, and the fruit
    /// type change (a fruit as ingredient) never gives the type of the fruit which went in.
    /// </summary>
    /// <param name="player">The crafting player.</param>
    /// <param name="ingredients">The ingredients of the mix.</param>
    /// <returns>The fruit level: 0 energy, 1 vitality, 2 agility, 3 strength, 4 command.</returns>
    private static byte SelectFruitLevel(Player player, IList<CraftingRequiredItemLink> ingredients)
    {
        var weights = GetFruitWeights(player.SelectedCharacter?.CharacterClass);
        if (!CanIncreaseCommand(player))
        {
            weights[4] = 0;
        }

        var inputFruit = ingredients.SelectMany(link => link.Items)
            .FirstOrDefault(i => i.Definition?.Group == ItemConstants.Fruits.Group && i.Definition.Number == ItemConstants.Fruits.Number);
        if (inputFruit is not null && inputFruit.Level < weights.Length)
        {
            weights[inputFruit.Level] = 0;
        }

        return (byte)new List<int> { 0, 1, 2, 3, 4 }.SelectWeightedRandom(weights);
    }

    /// <summary>
    /// Gets the weights of the fruit types (energy, vitality, agility, strength, command) for a class family.
    /// </summary>
    private static int[] GetFruitWeights(CharacterClass? characterClass)
    {
        return (characterClass?.Number / 4) switch
        {
            0 => [50, 20, 20, 10, 0], // Dark Wizard
            1 => [10, 25, 20, 45, 0], // Dark Knight
            2 => [15, 20, 45, 20, 0], // Fairy Elf
            3 => [35, 20, 15, 30, 0], // Magic Gladiator
            4 => [15, 15, 15, 30, 25], // Dark Lord
            5 => [50, 20, 20, 10, 0], // Summoner
            6 => [10, 30, 20, 40, 0], // Rage Fighter
            _ => [30, 25, 20, 20, 5],
        };
    }

    /// <summary>
    /// Personal server: a fruit of command is useless for classes without command, so they don't get it.
    /// </summary>
    private static bool CanIncreaseCommand(Player player)
    {
        return player.SelectedCharacter?.CharacterClass?.StatAttributes
            .Any(a => a.IncreasableByPlayer && a.Attribute == Stats.BaseLeadership) ?? true;
    }
}