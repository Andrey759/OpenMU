// <copyright file="AutoPickupRule.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// A rule of the auto pickup ('/pick'): a drop matches it, if it has all words of the rule,
/// e.g. "exc2 luck my" matches excellent items with at least two excellent options and luck,
/// which the class of the player can wear.
/// </summary>
/// <remarks>
/// The words are kept short, because they are typed into the chat window of the game:
/// zen, all, jewel, box, quest, weapon, shield, armor, wings, jewelry, pet, exc, exc1-6, anc, luck,
/// skill, my, +0 to +15 (minimum item level), opt1 to opt28 (minimum value of the regular option,
/// as the client shows it: 4 per option level) and a part of the item name in quotes.
/// </remarks>
public sealed class AutoPickupRule
{
    /// <summary>
    /// The last item group of weapons in the item data of the game: swords, axes, maces, spears, bows and staffs.
    /// </summary>
    private const byte LastWeaponGroup = 5;

    /// <summary>
    /// The item group of shields in the item data of the game.
    /// </summary>
    private const byte ShieldGroup = 6;

    /// <summary>
    /// The first item group of armor in the item data of the game: helms, armors, pants, gloves and boots follow.
    /// </summary>
    private const byte FirstArmorGroup = 7;

    /// <summary>
    /// The last item group of armor in the item data of the game.
    /// </summary>
    private const byte LastArmorGroup = 11;

    /// <summary>
    /// The item group of the boxes (Box of Kundun, Heart of Love, Christmas boxes, …) in the item data of the game.
    /// The group holds also potions and other consumables, so the boxes are recognized by their name.
    /// </summary>
    private const byte BoxGroup = 14;

    /// <summary>
    /// The value which the client shows per level of the regular item option, e.g. "+12" for level 3.
    /// </summary>
    private const int OptionValuePerLevel = 4;

    private const int MaximumExcellentOptions = 6;

    private const int MaximumItemLevel = 15;

    private const int MaximumOptionValue = 28;

    /// <summary>
    /// The quest items of a game configuration, see <see cref="IsQuestItem"/>.
    /// </summary>
    private static readonly ConditionalWeakTable<GameConfiguration, HashSet<ItemDefinition>> QuestItems = new();

    private readonly List<Func<Player, Item, bool>> _conditions;

    private readonly bool _isZen;

    private readonly bool _isAll;

    private AutoPickupRule(string text, List<Func<Player, Item, bool>> conditions, bool isZen, bool isAll)
    {
        this.Text = text;
        this._conditions = conditions;
        this._isZen = isZen;
        this._isAll = isAll;
    }

    /// <summary>
    /// Gets the normalized text of the rule, e.g. "exc2 luck my".
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Parses a rule, e.g. "exc2 luck my" or "\"Legendary\" +9 opt12".
    /// </summary>
    /// <param name="text">The text of the rule.</param>
    /// <param name="rule">The parsed rule.</param>
    /// <param name="error">The error, if the text isn't a valid rule.</param>
    /// <returns><c>True</c>, if the text is a valid rule; Otherwise, <c>false</c>.</returns>
    public static bool TryParse(string text, [NotNullWhen(true)] out AutoPickupRule? rule, [NotNullWhen(false)] out string? error)
    {
        rule = null;
        if (!TryTokenize(text, out var words, out error))
        {
            return false;
        }

        if (words.Count == 0)
        {
            error = "A rule needs at least one word.";
            return false;
        }

        var conditions = new List<Func<Player, Item, bool>>();
        var isZen = false;
        var isAll = false;
        foreach (var word in words)
        {
            if (word.StartsWith('"'))
            {
                var name = word[1..^1];
                conditions.Add((_, item) => GetName(item).Contains(name, StringComparison.OrdinalIgnoreCase));
                continue;
            }

            switch (word)
            {
                case "zen":
                    isZen = true;
                    break;
                case "all":
                    isAll = true;
                    break;
                case "jewel":
                    conditions.Add((_, item) => item.Definition is { } d && ItemPickupHandler.Jewels.Contains(new ItemIdentifier(d.Number, d.Group)));
                    break;
                case "box":
                    conditions.Add((_, item) => item.Definition?.Group == BoxGroup && GetName(item).Contains("Box", StringComparison.OrdinalIgnoreCase));
                    break;
                case "quest":
                    conditions.Add(IsQuestItem);
                    break;
                case "weapon":
                    conditions.Add((_, item) => item.Definition?.Group <= LastWeaponGroup);
                    break;
                case "shield":
                    conditions.Add((_, item) => item.Definition?.Group == ShieldGroup);
                    break;
                case "armor":
                    conditions.Add((_, item) => item.Definition?.Group is >= FirstArmorGroup and <= LastArmorGroup);
                    break;
                case "wings":
                    conditions.Add((_, item) => FitsSlot(item, InventoryConstants.WingsSlot));
                    break;
                case "jewelry":
                    conditions.Add((_, item) => FitsSlot(item, InventoryConstants.PendantSlot) || FitsSlot(item, InventoryConstants.Ring1Slot));
                    break;
                case "pet":
                    conditions.Add((_, item) => FitsSlot(item, InventoryConstants.PetSlot));
                    break;
                case "anc":
                    conditions.Add((_, item) => item.IsAncient());
                    break;
                case "luck":
                    conditions.Add((_, item) => item.ItemOptions.Any(o => o.ItemOption?.OptionType == ItemOptionTypes.Luck));
                    break;
                case "skill":
                    conditions.Add((_, item) => item.HasSkill);
                    break;
                case "my":
                    conditions.Add(FitsClassOf);
                    break;
                default:
                    if (!TryParseNumberWord(word, conditions, out error))
                    {
                        return false;
                    }

                    break;
            }
        }

        if ((isZen || isAll) && words.Count > 1)
        {
            error = $"'{(isZen ? "zen" : "all")}' stands alone in a rule.";
            return false;
        }

        rule = new AutoPickupRule(string.Join(' ', words), conditions, isZen, isAll);
        error = null;
        return true;
    }

    /// <summary>
    /// Determines whether the drop matches this rule.
    /// </summary>
    /// <param name="player">The player who picks up the drop.</param>
    /// <param name="drop">The drop.</param>
    /// <returns><c>True</c>, if the drop matches this rule; Otherwise, <c>false</c>.</returns>
    public bool Matches(Player player, ILocateable drop)
    {
        if (this._isAll)
        {
            return drop is DroppedMoney or DroppedItem;
        }

        if (drop is DroppedMoney)
        {
            return this._isZen;
        }

        if (this._isZen || drop is not DroppedItem { Item: var item })
        {
            return false;
        }

        foreach (var condition in this._conditions)
        {
            if (!condition(player, item))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override string ToString() => this.Text;

    private static bool TryTokenize(string text, out List<string> words, [NotNullWhen(false)] out string? error)
    {
        words = new List<string>();
        var index = 0;
        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                index++;
                continue;
            }

            if (text[index] == '"')
            {
                var end = text.IndexOf('"', index + 1);
                if (end < 0)
                {
                    error = "A name in quotes isn't closed.";
                    return false;
                }

                var name = text[(index + 1)..end].Trim();
                if (name.Length == 0)
                {
                    error = "A name in quotes is empty.";
                    return false;
                }

                words.Add($"\"{name}\"");
                index = end + 1;
                continue;
            }

            var start = index;
            while (index < text.Length && !char.IsWhiteSpace(text[index]) && text[index] != '"')
            {
                index++;
            }

            words.Add(text[start..index].ToLowerInvariant());
        }

        error = null;
        return true;
    }

    private static bool TryParseNumberWord(string word, List<Func<Player, Item, bool>> conditions, [NotNullWhen(false)] out string? error)
    {
        error = null;
        if (word == "exc")
        {
            conditions.Add((_, item) => item.IsExcellent());
            return true;
        }

        if (TryParseSuffix(word, "exc", 1, MaximumExcellentOptions, out var excellentOptions))
        {
            conditions.Add((_, item) => item.ItemOptions.Count(o => o.ItemOption?.OptionType == ItemOptionTypes.Excellent) >= excellentOptions);
            return true;
        }

        if (TryParseSuffix(word, "+", 0, MaximumItemLevel, out var level))
        {
            conditions.Add((_, item) => item.Level >= level);
            return true;
        }

        if (TryParseSuffix(word, "opt", 1, MaximumOptionValue, out var optionValue))
        {
            conditions.Add((_, item) => item.ItemOptions
                .Where(o => o.ItemOption?.OptionType == ItemOptionTypes.Option)
                .Any(o => o.Level * OptionValuePerLevel >= optionValue));
            return true;
        }

        error = $"Unknown word '{word}', see /help pick.";
        return false;
    }

    private static bool TryParseSuffix(string word, string prefix, int minimum, int maximum, out int value)
    {
        value = 0;
        return word.Length > prefix.Length
               && word.StartsWith(prefix, StringComparison.Ordinal)
               && int.TryParse(word.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value)
               && value >= minimum
               && value <= maximum;
    }

    private static string GetName(Item item)
    {
        return item.Definition?.Name.GetTranslation(CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>
    /// Determines whether the item is a quest item: one which a quest of any class requires (Scroll of Emperor, Broken
    /// Sword, Tear of Elf, Soul Shard of Wizard, Eye of Abyssal, Flame of Death Beam Knight, …) and which can't be worn.
    /// Weapons and pets which some random quests require are regular items, so they don't count.
    /// </summary>
    private static bool IsQuestItem(Player player, Item item)
    {
        if (item.Definition is not { ItemSlot: null } definition)
        {
            return false;
        }

        var questItems = QuestItems.GetValue(player.GameContext.Configuration, configuration =>
            configuration.Monsters
                .SelectMany(monster => monster.Quests)
                .SelectMany(quest => quest.RequiredItems)
                .Select(requirement => requirement.Item)
                .OfType<ItemDefinition>()
                .ToHashSet());
        return questItems.Contains(definition);
    }

    private static bool FitsSlot(Item item, byte slot)
    {
        return item.Definition?.ItemSlot?.ItemSlots.Contains(slot) == true;
    }

    /// <summary>
    /// Determines whether the class of the player or a class it can still evolve into (e.g. Dark Wizard,
    /// Soul Master, Grand Master) can wear the item, like the drops which are filtered by class.
    /// Items without class requirements fit every class.
    /// </summary>
    private static bool FitsClassOf(Player player, Item item)
    {
        if (item.Definition?.QualifiedCharacters is not { Count: > 0 } qualifiedClasses)
        {
            return true;
        }

        var family = new HashSet<byte>();
        for (var characterClass = player.SelectedCharacter?.CharacterClass; characterClass is not null && family.Add(characterClass.Number); characterClass = characterClass.NextGenerationClass)
        {
        }

        return qualifiedClasses.Any(qualifiedClass => family.Contains(qualifiedClass.Number));
    }
}
