// <copyright file="AutoPickupRuleTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.AutoPickup;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests for the rules of the auto pickup, <see cref="AutoPickupRule"/> and <see cref="AutoPickupRules"/>.
/// </summary>
[TestFixture]
public class AutoPickupRuleTest
{
    private Player _player = null!;

    /// <summary>
    /// Creates a test player.
    /// </summary>
    [SetUp]
    public async ValueTask SetUpAsync()
    {
        this._player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that the words of a rule are normalized, and names keep their case and quotes.
    /// </summary>
    [Test]
    public void TextIsNormalized()
    {
        Assert.That(AutoPickupRule.TryParse("  EXC2   Luck \"Legendary Helm\"  +9 ", out var rule, out var error), Is.True, error);
        Assert.That(rule!.Text, Is.EqualTo("exc2 luck \"Legendary Helm\" +9"));
    }

    /// <summary>
    /// Tests that invalid rules are refused with an error.
    /// </summary>
    /// <param name="text">The text of the rule.</param>
    [TestCase("")]
    [TestCase("excellent")]
    [TestCase("+16")]
    [TestCase("exc7")]
    [TestCase("opt0")]
    [TestCase("zen luck")]
    [TestCase("all +9")]
    [TestCase("\"Legendary")]
    [TestCase("\"\"")]
    public void InvalidRuleIsRefused(string text)
    {
        Assert.That(AutoPickupRule.TryParse(text, out var rule, out var error), Is.False);
        Assert.That(rule, Is.Null);
        Assert.That(error, Is.Not.Empty);
    }

    /// <summary>
    /// Tests that several rules separated by '|' are parsed and formatted again the same way.
    /// </summary>
    [Test]
    public void RulesAreParsedAndFormatted()
    {
        Assert.That(AutoPickupRules.TryParse("zen|jewel |  anc | exc2 my | \"Legendary\" +9 opt12", out var rules, out var error), Is.True, error);
        Assert.That(AutoPickupRules.Format(rules!), Is.EqualTo("zen | jewel | anc | exc2 my | \"Legendary\" +9 opt12"));
    }

    /// <summary>
    /// Tests that a character without own rules gets the default rules, and one which removed all rules gets none.
    /// </summary>
    [Test]
    public void DefaultAndEmptyRules()
    {
        var character = this._player.SelectedCharacter!;
        character.AutoPickupFilter = null;
        Assert.That(AutoPickupRules.Format(AutoPickupRules.Of(character).Rules), Is.EqualTo(AutoPickupRules.DefaultText));

        character.AutoPickupFilter = string.Empty;
        Assert.That(AutoPickupRules.Of(character).Rules, Is.Empty);
    }

    /// <summary>
    /// Tests that money matches only 'zen' and 'all'.
    /// </summary>
    [Test]
    public void MoneyMatchesZenAndAll()
    {
        var money = new DroppedMoney(100, default, this._player.CurrentMap!);

        Assert.That(Parse("zen").Matches(this._player, money), Is.True);
        Assert.That(Parse("all").Matches(this._player, money), Is.True);
        Assert.That(Parse("jewel").Matches(this._player, money), Is.False);
        Assert.That(Parse("+0").Matches(this._player, money), Is.False);
    }

    /// <summary>
    /// Tests that 'jewel' matches the jewels only, and 'zen' no item.
    /// </summary>
    [Test]
    public void JewelMatchesJewelsOnly()
    {
        var bless = this.Drop(CreateItem(14, 13, "Jewel of Bless"));
        var potion = this.Drop(CreateItem(14, 3, "Large Healing Potion"));

        Assert.That(Parse("jewel").Matches(this._player, bless), Is.True);
        Assert.That(Parse("jewel").Matches(this._player, potion), Is.False);
        Assert.That(Parse("zen").Matches(this._player, bless), Is.False);
        Assert.That(Parse("all").Matches(this._player, potion), Is.True);
    }

    /// <summary>
    /// Tests that 'quest' matches the items which a quest requires, but not the wearable ones of random quests.
    /// </summary>
    [Test]
    public void QuestMatchesQuestItemsOnly()
    {
        var scroll = CreateItem(14, 23, "Scroll of Emperor");
        var sword = CreateItem(0, 16, "Sword of Destruction");
        sword.Definition!.ItemSlot = new ItemSlotType();
        var monster = new MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition();
        var quest = new MUnique.OpenMU.Persistence.BasicModel.QuestDefinition();
        quest.RequiredItems.Add(new MUnique.OpenMU.Persistence.BasicModel.QuestItemRequirement { Item = scroll.Definition });
        quest.RequiredItems.Add(new MUnique.OpenMU.Persistence.BasicModel.QuestItemRequirement { Item = sword.Definition });
        monster.Quests.Add(quest);
        this._player.GameContext.Configuration.Monsters.Add(monster);

        Assert.That(Parse("quest").Matches(this._player, this.Drop(scroll)), Is.True);
        Assert.That(Parse("quest").Matches(this._player, this.Drop(sword)), Is.False);
        Assert.That(Parse("quest").Matches(this._player, this.Drop(CreateItem(14, 13, "Jewel of Bless"))), Is.False);
        Assert.That(Parse("\"Flame of Condor\"").Matches(this._player, this.Drop(CreateItem(13, 52, "Flame of Condor"))), Is.True);
    }

    /// <summary>
    /// Tests that an item matches a rule only if it has all of its words.
    /// </summary>
    [Test]
    public void ItemNeedsAllWordsOfRule()
    {
        var item = CreateItem(7, 1, "Legendary Helm");
        item.Level = 9;
        item.ItemOptions.Add(Option(ItemOptionTypes.Luck, 0));
        item.ItemOptions.Add(Option(ItemOptionTypes.Option, 3));
        item.ItemOptions.Add(Option(ItemOptionTypes.Excellent, 0));
        item.ItemOptions.Add(Option(ItemOptionTypes.Excellent, 0));
        var drop = this.Drop(item);

        Assert.That(Parse("\"legendary\" +9 opt12 luck exc2 armor").Matches(this._player, drop), Is.True);
        Assert.That(Parse("+10").Matches(this._player, drop), Is.False);
        Assert.That(Parse("opt16").Matches(this._player, drop), Is.False);
        Assert.That(Parse("exc3").Matches(this._player, drop), Is.False);
        Assert.That(Parse("luck skill").Matches(this._player, drop), Is.False);
        Assert.That(Parse("weapon").Matches(this._player, drop), Is.False);
        Assert.That(Parse("anc").Matches(this._player, drop), Is.False);
        Assert.That(Parse("\"Dark Soul\"").Matches(this._player, drop), Is.False);
    }

    /// <summary>
    /// Tests that the drop is picked up, if it matches one of the rules.
    /// </summary>
    [Test]
    public void DropNeedsOneMatchingRule()
    {
        Assert.That(AutoPickupRules.TryParse("zen | +9 | exc", out var parsed, out var error), Is.True, error);
        this._player.SelectedCharacter!.AutoPickupFilter = AutoPickupRules.Format(parsed!);
        var rules = AutoPickupRules.Of(this._player.SelectedCharacter);
        var plain = CreateItem(7, 1, "Legendary Helm");
        var upgraded = CreateItem(7, 1, "Legendary Helm");
        upgraded.Level = 9;

        Assert.That(rules.Matches(this._player, this.Drop(plain)), Is.False);
        Assert.That(rules.Matches(this._player, this.Drop(upgraded)), Is.True);
    }

    private static AutoPickupRule Parse(string text)
    {
        Assert.That(AutoPickupRule.TryParse(text, out var rule, out var error), Is.True, error);
        return rule!;
    }

    private static ItemOptionLink Option(ItemOptionType type, int level)
    {
        return new ItemOptionLink { ItemOption = new IncreasableItemOption { OptionType = type }, Level = level };
    }

    private static Item CreateItem(byte group, short number, string name)
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Object.Group = group;
        definition.Object.Number = number;
        definition.Object.Name = name;
        definition.Object.Width = 1;
        definition.Object.Height = 1;
        definition.Setup(d => d.QualifiedCharacters).Returns(new List<CharacterClass>());

        var item = new Mock<Item>();
        item.SetupAllProperties();
        item.Setup(i => i.Definition).Returns(definition.Object);
        item.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        return item.Object;
    }

    private DroppedItem Drop(Item item)
    {
        return new DroppedItem(item, new Point(100, 100), this._player.CurrentMap!, this._player);
    }
}
