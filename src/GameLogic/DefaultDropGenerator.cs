// <copyright file="DefaultDropGenerator.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using Nito.AsyncEx;

/// <summary>
/// The default drop generator.
/// </summary>
public class DefaultDropGenerator : IDropGenerator
{
    /// <summary>
    /// The amount of money which is dropped at least, and added to the gained experience.
    /// </summary>
    private const int BaseMoneyDrop = 7;

    /// <summary>
    /// The maximum difference between the level of a monster and the drop level of a randomly
    /// selected item, so that a monster doesn't drop items which are far below its level.
    /// It doesn't apply to items which are configured explicitly in a drop item group.
    /// </summary>
    private const int DropLevelMaxGap = 12;

    private const int SkillDropChancePercent = 50;

    private const byte DefaultMaxItemOptionLevelDrop = 3;
    private const byte MinItemOptionLevelDrop = 1;
    private const byte MaxItemOptionLevelDrop = 4;

    /// <summary>
    /// Excellent options from the most to the least useful, by the attribute they increase. Damage comes first, then
    /// the attack speed; for armor the damage decrease and health. Attributes of other option sets are ranked last.
    /// </summary>
    private static readonly AttributeDefinition[] DefaultExcellentOptionOrder =
    [
        Stats.ExcellentDamageChance,
        Stats.PhysicalBaseDmgIncrease,
        Stats.WizardryBaseDmgIncrease,
        Stats.PhysicalBaseDmg,
        Stats.WizardryBaseDmg,
        Stats.AttackSpeedAny,
        Stats.HealthAfterMonsterKillMultiplier,
        Stats.ManaAfterMonsterKillMultiplier,
        Stats.ArmorDamageDecrease,
        Stats.MaximumHealth,
        Stats.DefenseRatePvm,
        Stats.DamageReflection,
        Stats.MaximumMana,
    ];

    /// <summary>
    /// The order for the classes which live on their mana (Dark Wizard, Summoner): the mana options come before the
    /// health recovery, the defense rate and the reflection.
    /// </summary>
    private static readonly AttributeDefinition[] CasterExcellentOptionOrder =
    [
        Stats.ExcellentDamageChance,
        Stats.PhysicalBaseDmgIncrease,
        Stats.WizardryBaseDmgIncrease,
        Stats.PhysicalBaseDmg,
        Stats.WizardryBaseDmg,
        Stats.AttackSpeedAny,
        Stats.ManaAfterMonsterKillMultiplier,
        Stats.HealthAfterMonsterKillMultiplier,
        Stats.ArmorDamageDecrease,
        Stats.MaximumHealth,
        Stats.MaximumMana,
        Stats.DefenseRatePvm,
        Stats.DamageReflection,
    ];

    /// <summary>
    /// A re-usable list of drop item groups.
    /// </summary>
    private readonly List<DropItemGroup> _chanceDropGroups = new(64);
    private readonly List<DropItemGroup> _guaranteedDropGroups = new(16);

    private readonly AsyncLock _lock = new();
    private readonly IRandomizer _randomizer;
    private readonly IList<ItemDefinition> _ancientItems;
    private readonly IList<ItemDefinition> _droppableItems;
    private readonly IList<ItemDefinition>?[] _droppableItemsPerMonsterLevel = new IList<ItemDefinition>?[byte.MaxValue + 1];
    private readonly IList<ItemDefinition>?[] _droppableSocketItemsPerMonsterLevel = new IList<ItemDefinition>?[byte.MaxValue + 1];

    private readonly byte _maxItemOptionLevelDrop;
    private readonly byte _excellentItemDropLevelDelta;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultDropGenerator" /> class.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <param name="randomizer">The randomizer.</param>
    public DefaultDropGenerator(GameConfiguration config, IRandomizer randomizer)
    {
        this._excellentItemDropLevelDelta = config.ExcellentItemDropLevelDelta;
        this._randomizer = randomizer;
        this._maxItemOptionLevelDrop = IsValidOptionLevelDrop(config.MaximumItemOptionLevelDrop)
            ? config.MaximumItemOptionLevelDrop
            : DefaultMaxItemOptionLevelDrop;
        this._droppableItems = config.Items.Where(i => i.DropsFromMonsters).ToList();
        this._ancientItems = this._droppableItems.Where(
            i => i.PossibleItemSetGroups.Any(
                g => g.Options?.PossibleOptions.Any(
                    o => object.Equals(o.OptionType, ItemOptionTypes.AncientOption)) ?? false))
            .ToList();
    }

    /// <inheritdoc/>
    public async ValueTask<(IEnumerable<Item> Items, uint? Money)> GenerateItemDropsAsync(MonsterDefinition monster, int gainedExperience, Player player)
    {
        var character = player.SelectedCharacter;
        var map = player.CurrentMap?.Definition;
        if (map is null || character is null)
        {
            return ([], null);
        }

        using var l = await this._lock.LockAsync().ConfigureAwait(false);
        this._guaranteedDropGroups.Clear();
        this._chanceDropGroups.Clear();

        if (monster.ObjectKind == NpcObjectKind.Destructible)
        {
            this.PartitionDropGroups(monster.DropItemGroups ?? []);
        }
        else
        {
            this.PartitionDropGroups(monster.DropItemGroups ?? []);
            this.PartitionDropGroups(character.DropItemGroups ?? [], monster);
            this.PartitionDropGroups(map.DropItemGroups ?? [], monster);
            this.PartitionDropGroups(await GetQuestItemGroupsAsync(player).ConfigureAwait(false) ?? [], monster);
        }

        uint money = 0;
        var itemDropRate = 1.0 + (player.Attributes?[Stats.BonusItemDropRate] ?? 0);
        var (droppedItems, moneyResult) = this.GenerateDrops(monster, gainedExperience, itemDropRate, character);
        if (moneyResult > 0)
        {
            money = moneyResult;
        }

        this._guaranteedDropGroups.Clear();
        this._chanceDropGroups.Clear();
        return (droppedItems ?? Enumerable.Empty<Item>(), money > 0 ? money : null);
    }

    /// <inheritdoc/>
    public Item? GenerateItemDrop(DropItemGroup selectedGroup, Character? character = null)
    {
        return this.GenerateItemDrop(selectedGroup, selectedGroup.PossibleItems, character);
    }

    /// <inheritdoc/>
    public (Item? Item, uint? Money, ItemDropEffect DropEffect) GenerateItemDrop(IEnumerable<DropItemGroup> groups, Character? character = null)
    {
        var group = this.SelectRandomGroup(groups.OrderBy(group => group.Chance), 1.0);
        if (group is null)
        {
            return (null, null, ItemDropEffect.Undefined);
        }

        var dropEffect = ItemDropEffect.Undefined;
        if (group is ItemDropItemGroup itemDropItemGroup)
        {
            dropEffect = itemDropItemGroup.DropEffect;

            if (group.ItemType == SpecialItemType.Money)
            {
                return (null, (uint)itemDropItemGroup.MoneyAmount, dropEffect);
            }
        }

        return (this.GenerateItemDrop(group, character), null, dropEffect);
    }

    /// <summary>
    /// Gets a random item.
    /// </summary>
    /// <param name="monsterLevel">The monster level.</param>
    /// <param name="isSocketItem">If set to <c>true</c>, it selects only socket items; otherwise, only items without sockets.</param>
    /// <returns>A random item.</returns>
    protected Item? GenerateRandomItem(int monsterLevel, bool isSocketItem)
    {
        var possible = this.GetPossibleList(monsterLevel, isSocketItem);
        var item = this.GenerateRandomItem(possible);
        if (item is null)
        {
            return null;
        }

        item.Level = GetItemLevelByMonsterLevel(item.Definition!, monsterLevel);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    /// <summary>
    /// Applies random options to the item.
    /// </summary>
    /// <param name="item">The item.</param>
    protected void ApplyRandomOptions(Item item)
    {
        foreach (var option in item.Definition!.PossibleItemOptions.Where(o =>
            o.AddsRandomly &&
            !o.PossibleOptions.Any(po => object.Equals(po.OptionType, ItemOptionTypes.Excellent))))
        {
            this.ApplyOption(item, option);
        }

        if (item.Definition.MaximumSockets > 0)
        {
            item.SocketCount = this._randomizer.NextInt(1, item.Definition.MaximumSockets + 1);
        }

        if (item.CanHaveSkill())
        {
            item.HasSkill = this._randomizer.NextRandomBool(SkillDropChancePercent);
        }
    }

    /// <summary>
    /// Gets a random excellent item.
    /// </summary>
    /// <param name="monsterLevel">The monster level, if it's a monster drop.</param>
    /// <param name="possibleItems">The possible items, if the drop is from an item box (e.g. box of kundun).</param>
    /// <param name="dropGroup">The drop group, which may override the chance and the maximum number of excellent options.</param>
    /// <param name="character">The character for which the item drops, if known; its class decides which excellent options are the most useful.</param>
    /// <returns>A random excellent item.</returns>
    protected Item? GenerateRandomExcellentItem(int monsterLevel = 0, ICollection<ItemDefinition>? possibleItems = null, DropItemGroup? dropGroup = null, Character? character = null)
    {
        if (monsterLevel < this._excellentItemDropLevelDelta && possibleItems is null)
        {
            return null;
        }

        var possible = possibleItems ?? this.GetPossibleList(monsterLevel - this._excellentItemDropLevelDelta);

        // Socket items can't be excellent, so they are never selected for an excellent drop.
        var withoutSocketItems = possible?.Where(it => it.MaximumSockets == 0).ToList();
        var item = this.GenerateRandomItem(withoutSocketItems);
        if (item is null)
        {
            return null;
        }

        item.HasSkill = item.CanHaveSkill(); // every excellent item got skill

        this.AddRandomExcOptions(item, dropGroup, character);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    /// <summary>
    /// Gets a random ancient item.
    /// </summary>
    /// <param name="possibleItems">The possible items of the drop group. These are only considered when a character is supplied.</param>
    /// <param name="character">The character for which the item is generated, if class filtering is required.</param>
    /// <returns>A random ancient item.</returns>
    protected Item? GenerateRandomAncient(ICollection<ItemDefinition>? possibleItems = null, Character? character = null)
    {
        var ancientItems = this._ancientItems;
        if (character is not null && possibleItems?.Count > 0)
        {
            ancientItems = this._ancientItems.Intersect(possibleItems).ToList();
        }

        var item = this.GenerateRandomItem(FilterForCharacter(ancientItems, character));
        if (item is null)
        {
            return null;
        }

        item.HasSkill = item.CanHaveSkill(); // every ancient item got skill

        this.ApplyRandomAncientOption(item);
        this.ApplyMaximumRandomOptions(item);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    /// <summary>
    /// Gets the highest level of an option, e.g. 4 (+16) for the additional damage or defense option.
    /// </summary>
    /// <param name="option">The option.</param>
    /// <returns>The highest level; 0 for an option without levels, like luck.</returns>
    private static int GetMaximumOptionLevel(IncreasableItemOption option)
    {
        if (option.LevelDependentOptions.Count == 0)
        {
            return 0;
        }

        // Level 1 of the base damage and defense options has no entry of its own.
        return Math.Max(1, option.LevelDependentOptions.Max(o => o.Level));
    }

    private static byte GetItemLevelByMonsterLevel(ItemDefinition itemDefinition, int monsterLevel)
    {
        return Math.Min((byte)((monsterLevel - itemDefinition.DropLevel) / 3), itemDefinition.MaximumItemLevel);
    }

    private static async ValueTask<IEnumerable<DropItemGroup>> GetQuestItemGroupsAsync(Player player)
    {
        if (player.SelectedCharacter is not { } character)
        {
            return [];
        }

        if (player.Party is { } party)
        {
            return await party.GetQuestDropItemGroupsAsync(player).ConfigureAwait(false);
        }

        return character.GetQuestDropItemGroups();
    }

    private static bool IsGroupRelevant(MonsterDefinition monsterDefinition, DropItemGroup group)
    {
        if (group.MinimumMonsterLevel.HasValue && monsterDefinition[Stats.Level] < group.MinimumMonsterLevel)
        {
            return false;
        }

        if (group.MaximumMonsterLevel.HasValue && monsterDefinition[Stats.Level] > group.MaximumMonsterLevel)
        {
            return false;
        }

        if (group.Monster is { } monster && !monster.Equals(monsterDefinition))
        {
            return false;
        }

        return true;
    }

    private static bool IsValidOptionLevelDrop(byte value)
        => value is >= MinItemOptionLevelDrop and <= MaxItemOptionLevelDrop;

    private static bool CanDropAtMonsterLevel(ItemDefinition itemDefinition, int monsterLevel)
    {
        if (itemDefinition.DropLevel > monsterLevel)
        {
            return false;
        }

        return itemDefinition.MaximumDropLevel is not { } maxDropLevel || monsterLevel <= maxDropLevel;
    }

    private static ICollection<ItemDefinition> FilterForCharacter(ICollection<ItemDefinition> possibleItems, Character? character)
    {
        if (character?.CharacterClass is not { } characterClass)
        {
            return possibleItems;
        }

        // The class itself and the classes it can still evolve into (e.g. Dark Wizard -> Soul Master -> Grand Master).
        var family = new HashSet<byte>();
        for (var current = characterClass; current is not null && family.Add(current.Number); current = current.NextGenerationClass)
        {
        }

        return possibleItems
            .Where(item => item.QualifiedCharacters is not { Count: > 0 } qualifiedClasses
                           || qualifiedClasses.Any(qualifiedClass => family.Contains(qualifiedClass.Number)))
            .ToList();
    }

    /// <summary>
    /// Gets the chance of a drop item group, raised by the item drop rate when it drops items.
    /// </summary>
    /// <param name="group">The drop item group.</param>
    /// <param name="itemDropRate">The item drop rate of the player, 1.0 by default.</param>
    /// <returns>The chance of the group.</returns>
    private static double GetChance(DropItemGroup group, double itemDropRate)
    {
        return group.ItemType == SpecialItemType.Money ? group.Chance : group.Chance * itemDropRate;
    }

    private static bool IsCasterClass(Character? character)
    {
        return character?.CharacterClass?.Number is
            BotClassNumbers.DarkWizardNumber or BotClassNumbers.SoulMasterNumber or BotClassNumbers.GrandMasterNumber or
            BotClassNumbers.SummonerNumber or BotClassNumbers.BloodySummonerNumber or BotClassNumbers.DimensionMasterNumber;
    }

    private static int GetExcellentOptionRank(IncreasableItemOption option, AttributeDefinition[] optionOrder)
    {
        var index = Array.IndexOf(optionOrder, option.PowerUpDefinition?.TargetAttribute);
        return index < 0 ? optionOrder.Length : index;
    }

    private (IList<Item>? Items, uint Money) GenerateDrops(MonsterDefinition monster, int gainedExperience, double itemDropRate, Character character)
    {
        uint money = 0;
        List<Item>? droppedItems = null;
        var remainingDrops = monster.NumberOfMaximumItemDrops;

        // Guaranteed groups.
        foreach (var group in this._guaranteedDropGroups)
        {
            if (remainingDrops <= 0)
            {
                break;
            }

            var item = this.GenerateItemDropOrMoney(monster, group, gainedExperience, character, out var droppedMoney);
            if (item is not null)
            {
                droppedItems ??= new List<Item>(monster.NumberOfMaximumItemDrops);
                droppedItems.Add(item);
            }

            if (droppedMoney is not null)
            {
                money += droppedMoney.Value;
            }

            remainingDrops--;
        }

        // Chance based groups.
        if (remainingDrops > 0 && this._chanceDropGroups.Count > 0)
        {
            double totalChance = 0;
            foreach (var group in this._chanceDropGroups)
            {
                totalChance += GetChance(group, itemDropRate);
            }

            for (int i = 0; i < remainingDrops; i++)
            {
                var group = this.SelectRandomGroup(this._chanceDropGroups, totalChance, itemDropRate);
                if (group is null)
                {
                    continue;
                }

                var item = this.GenerateItemDropOrMoney(monster, group, gainedExperience, character, out var droppedMoney);
                if (item is not null)
                {
                    droppedItems ??= new List<Item>(monster.NumberOfMaximumItemDrops);
                    droppedItems.Add(item);
                }

                if (droppedMoney is not null)
                {
                    money += droppedMoney.Value;
                }
            }
        }

        return (droppedItems, money);
    }

    private void PartitionDropGroups(IEnumerable<DropItemGroup> groups, MonsterDefinition? monster = null)
    {
        foreach (var group in groups)
        {
            if (monster is not null && !IsGroupRelevant(monster, group))
            {
                continue;
            }

            if (group.Chance >= 1.0)
            {
                this._guaranteedDropGroups.Add(group);
            }
            else
            {
                this._chanceDropGroups.Add(group);
            }
        }
    }

    private Item? GenerateItemDrop(DropItemGroup selectedGroup, ICollection<ItemDefinition> possibleItems, Character? character = null)
    {
        var item = selectedGroup.ItemType switch
        {
            SpecialItemType.Ancient => this.GenerateRandomAncient(possibleItems, character),
            SpecialItemType.Excellent => this.GenerateRandomExcellentItem(possibleItems: FilterForCharacter(possibleItems, character), dropGroup: selectedGroup, character: character),
            _ => this.GenerateRandomItem(FilterForCharacter(possibleItems, character)),
        };

        if (item is null)
        {
            return null;
        }

        if (item.Durability == 0)
        {
            item.Durability = item.GetMaximumDurabilityOfOnePiece();
        }

        if (selectedGroup is ItemDropItemGroup itemDropItemGroup)
        {
            item.Level = (byte)this._randomizer.NextInt(itemDropItemGroup.MinimumLevel, itemDropItemGroup.MaximumLevel + 1);
        }
        else if (selectedGroup.ItemLevel is { } itemLevel)
        {
            item.Level = itemLevel;
        }
        else
        {
            // no level defined, so it stays at 0.
        }

        item.Level = Math.Min(item.Level, item.Definition!.MaximumItemLevel);

        return item;
    }

    private void ApplyOption(Item item, ItemOptionDefinition option)
    {
        for (int i = 0; i < option.MaximumOptionsPerItem; i++)
        {
            if (this._randomizer.NextRandomBool(option.AddChance))
            {
                var remainingOptions = option.PossibleOptions.Where(possibleOption => item.ItemOptions.All(link => link.ItemOption != possibleOption));
                var newOption = remainingOptions.SelectRandom(this._randomizer);
                if (newOption is null)
                {
                    break;
                }

                var itemOptionLink = new ItemOptionLink
                {
                    ItemOption = newOption,
                    Level = newOption.LevelDependentOptions
                        .Select(ldo => ldo.Level)
                        .Concat(newOption.LevelDependentOptions.Count > 0 ? [1] : []) // For base def/dmg opts level 1 is not an ItemOptionOfLevel entry
                        .Distinct()
                        .Where(l => l <= this._maxItemOptionLevelDrop)
                        .DefaultIfEmpty(0)
                        .SelectRandom(),
                };
                item.ItemOptions.Add(itemOptionLink);
            }
        }
    }

    private Item? GenerateRandomItem(ICollection<ItemDefinition>? possibleItems)
    {
        if (possibleItems is null || possibleItems.Count == 0)
        {
            return null;
        }

        if (possibleItems.Any(definition => !definition.IsActive))
        {
            possibleItems = possibleItems.Where(definition => definition.IsActive).ToList();
            if (possibleItems.Count == 0)
            {
                return null;
            }
        }

        var item = new TemporaryItem
        {
            Definition = possibleItems.ElementAt(this._randomizer.NextInt(0, possibleItems.Count)),
        };

        this.ApplyRandomOptions(item);

        return item;
    }

    /// <summary>
    /// Personal server: an ancient item gets every random option it can have, like luck and the additional option,
    /// each at its highest level, so two ancient items of the same kind are equally good.
    /// </summary>
    /// <param name="item">The ancient item.</param>
    private void ApplyMaximumRandomOptions(Item item)
    {
        foreach (var option in item.Definition!.PossibleItemOptions.Where(o =>
            o.AddsRandomly &&
            !o.PossibleOptions.Any(po => object.Equals(po.OptionType, ItemOptionTypes.Excellent))))
        {
            var links = item.ItemOptions.Where(link => option.PossibleOptions.Contains(link.ItemOption!)).ToList();
            while (links.Count < option.MaximumOptionsPerItem)
            {
                var newOption = option.PossibleOptions
                    .Where(possibleOption => item.ItemOptions.All(link => link.ItemOption != possibleOption))
                    .SelectRandom(this._randomizer);
                if (newOption is null)
                {
                    break;
                }

                var newLink = new ItemOptionLink { ItemOption = newOption };
                item.ItemOptions.Add(newLink);
                links.Add(newLink);
            }

            foreach (var link in links)
            {
                link.Level = GetMaximumOptionLevel(link.ItemOption!);
            }
        }
    }

    private void ApplyRandomAncientOption(Item item)
    {
        var ancientSet = item.Definition?.PossibleItemSetGroups
            .Where(g => g!.Options?.PossibleOptions.Any(o => object.Equals(o.OptionType, ItemOptionTypes.AncientOption)) ?? false)
            .SelectRandom(this._randomizer);
        if (ancientSet is null)
        {
            return;
        }

        var itemOfSet = ancientSet.Items.First(i => object.Equals(i.ItemDefinition, item.Definition));
        item.ItemSetGroups.Add(itemOfSet);

        // For example: +5str or +10str. On this server always the highest bonus.
        if (itemOfSet.BonusOption is { } bonusOption)
        {
            var bonusOptionLink = new ItemOptionLink();
            bonusOptionLink.ItemOption = bonusOption;
            bonusOptionLink.Level = bonusOption.LevelDependentOptions.Select(o => o.Level).DefaultIfEmpty(1).Max();
            item.ItemOptions.Add(bonusOptionLink);
        }
    }

    private void AddRandomExcOptions(Item item, DropItemGroup? dropGroup, Character? character)
    {
        var excellentOptions = item.Definition!.PossibleItemOptions.FirstOrDefault(
            o => o.PossibleOptions.Any(p => object.Equals(p.OptionType, ItemOptionTypes.Excellent)));

        if (excellentOptions is null)
        {
            return;
        }

        // A drop source, like a specific level of the Box of Kundun, can override the chance and the
        // maximum count of its excellent options. Otherwise, the values of the item definition apply.
        var maximumOptions = Math.Max(0, dropGroup?.ExcellentOptionsMaximumOptionsPerItem ?? excellentOptions.MaximumOptionsPerItem);
        var addChance = dropGroup?.ExcellentOptionsAddChance ?? excellentOptions.AddChance;

        // Only the number of options is random: this server gives the most useful ones for the class, so two items
        // of the same drop source are equally good. The "increase zen drop rate" option is never given.
        var optionOrder = IsCasterClass(character) ? CasterExcellentOptionOrder : DefaultExcellentOptionOrder;
        var remainingOptions = new Queue<IncreasableItemOption>(excellentOptions.PossibleOptions
            .Where(possibleOption => possibleOption.PowerUpDefinition?.TargetAttribute != Stats.MoneyAmountRate)
            .Where(possibleOption => item.ItemOptions.All(link => !object.Equals(link.ItemOption, possibleOption)))
            .OrderBy(possibleOption => GetExcellentOptionRank(possibleOption, optionOrder))
            .ThenBy(possibleOption => possibleOption.Number));

        var existingOptionCount = item.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent));

        // The drop group may allow more options than the item definition provides, so it stops when there is nothing left.
        for (int i = existingOptionCount; i < maximumOptions && remainingOptions.Count > 0; i++)
        {
            // The first option is always added without a chance
            if (i == 0 || this._randomizer.NextRandomBool(addChance))
            {
                item.ItemOptions.Add(new ItemOptionLink { ItemOption = remainingOptions.Dequeue() });
            }
        }
    }

    private Item? GenerateItemDropOrMoney(MonsterDefinition monster, DropItemGroup selectedGroup, int gainedExperience, Character character, out uint? droppedMoney)
    {
        droppedMoney = null;

        if (selectedGroup.PossibleItems?.Count > 0)
        {
            return this.GenerateItemFromGroup(monster, selectedGroup, character);
        }

        var item = this.GenerateSpecialItem(monster, selectedGroup);
        if (item is null && selectedGroup.ItemType == SpecialItemType.Money)
        {
            droppedMoney = (uint)(gainedExperience + BaseMoneyDrop);
        }

        return item;
    }

    private Item? GenerateItemFromGroup(MonsterDefinition monster, DropItemGroup selectedGroup, Character character)
    {
        var isDropSpecificForMonster = monster.DropItemGroups.Contains(selectedGroup);
        if (isDropSpecificForMonster)
        {
            return this.GenerateItemDrop(selectedGroup, selectedGroup.PossibleItems!, character);
        }

        // A group which restricts the monster levels itself (e.g. the gear tier of a map on this server)
        // decides on its own which monsters drop its items, so the items' drop levels don't apply.
        if (selectedGroup.MinimumMonsterLevel.HasValue || selectedGroup.MaximumMonsterLevel.HasValue)
        {
            return this.GenerateItemDrop(selectedGroup, selectedGroup.PossibleItems!, character);
        }

        // The items of the group are configured explicitly, so only their own drop level
        // range applies. The drop level gap is just for randomly selected items, see GetPossibleList.
        var monsterLevel = (int)monster[Stats.Level];
        var filteredPossibleItems = selectedGroup.PossibleItems!
            .Where(it => CanDropAtMonsterLevel(it, monsterLevel))
            .ToList();

        return this.GenerateItemDrop(selectedGroup, filteredPossibleItems, character);
    }

    private Item? GenerateSpecialItem(MonsterDefinition monster, DropItemGroup selectedGroup)
    {
        var monsterLevel = (int)monster[Stats.Level];
        return selectedGroup.ItemType switch
        {
            SpecialItemType.Ancient => this.GenerateRandomAncient(),
            SpecialItemType.Excellent => this.GenerateRandomExcellentItem(monsterLevel, dropGroup: selectedGroup),
            SpecialItemType.RandomItem => this.GenerateRandomItem(monsterLevel, false),
            SpecialItemType.SocketItem => this.GenerateRandomItem(monsterLevel, true),
            _ => null,
        };
    }

    private DropItemGroup? SelectRandomGroup(IEnumerable<DropItemGroup> groups, double totalChance, double itemDropRate = 1.0)
    {
        var remainingThreshold = this._randomizer.NextDouble();
        if (totalChance > 1.0)
        {
            remainingThreshold *= totalChance;
        }

        foreach (var group in groups)
        {
            var chance = GetChance(group, itemDropRate);
            if (remainingThreshold > chance)
            {
                remainingThreshold -= chance;
            }
            else
            {
                return group;
            }
        }

        return null;
    }

    private IList<ItemDefinition>? GetPossibleList(int monsterLevel, bool isSocketItem = false)
    {
        if (monsterLevel is < byte.MinValue or > byte.MaxValue)
        {
            return null;
        }

        var cache = isSocketItem ? this._droppableSocketItemsPerMonsterLevel : this._droppableItemsPerMonsterLevel;
        return cache[monsterLevel]
            ??= (from it in this._droppableItems
                 where CanDropAtMonsterLevel(it, monsterLevel)
                       && (it.DropLevel > monsterLevel - DropLevelMaxGap)
                       && (it.MaximumSockets > 0) == isSocketItem
                 select it).ToList();
    }
}
