// <copyright file="ItemSortOrder.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

/// <summary>
/// Decides where the items of a grid go when it's sorted: by category first (weapons, shields, armor, wings, ...),
/// then by value (the most valuable or the cheapest first), equal items next to each other.
/// Armor pieces of one set stay together (helm, armor, pants, gloves, boots).
/// </summary>
public static class ItemSortOrder
{
    private static readonly HashSet<(byte Group, short Number)> Jewels =
    [
        (12, 15), // Jewel of Chaos
        (12, 30), // Bundled Jewel of Bless
        (12, 31), // Bundled Jewel of Soul
        (14, 13), // Jewel of Bless
        (14, 14), // Jewel of Soul
        (14, 16), // Jewel of Life
        (14, 22), // Jewel of Creation
        (14, 31), // Jewel of Guardian
        (14, 41), // Gemstone
        (14, 42), // Jewel of Harmony
        (14, 43), // Lower Refine Stone
        (14, 44), // Higher Refine Stone
    ];

    /// <summary>
    /// The categories in the order of sorting.
    /// </summary>
    public enum Category
    {
        /// <summary>Swords, axes, maces, spears, bows and staffs.</summary>
        Weapon,

        /// <summary>Shields.</summary>
        Shield,

        /// <summary>Helms, armors, pants, gloves and boots.</summary>
        Armor,

        /// <summary>Wings and capes.</summary>
        Wings,

        /// <summary>Rings and pendants.</summary>
        Jewelry,

        /// <summary>Pets and mounts.</summary>
        Pet,

        /// <summary>Jewels and refine stones.</summary>
        Jewel,

        /// <summary>Potions, arrows and other consumables.</summary>
        Consumable,

        /// <summary>Orbs and scrolls which teach a skill.</summary>
        SkillItem,

        /// <summary>Quest items.</summary>
        Quest,

        /// <summary>Everything else, e.g. tickets, boxes and event items.</summary>
        Other,
    }

    /// <summary>
    /// Computes the new slots of the items. The grid is filled row by row from the top.
    /// First the sorted order is tried; when it doesn't fit (the grid is quite full), the bigger items are placed
    /// first, which fills the grid tighter.
    /// </summary>
    /// <param name="items">The items of the grid.</param>
    /// <param name="sections">The sections of the grid.</param>
    /// <param name="cheapestFirst">If <c>true</c>, the cheapest items of a category come first; otherwise the most valuable.</param>
    /// <returns>The new slot of each item, or <c>null</c> when no layout was found; then the items should stay where they are.</returns>
    public static IReadOnlyDictionary<Item, byte>? ComputeLayout(IReadOnlyList<Item> items, IReadOnlyList<GridSection> sections, bool cheapestFirst = false)
    {
        var priceCalculator = new ItemPriceCalculator();
        var keys = items.Select(item => new SortKey(item, GetCategory(item), GetKind(item), GetPrice(priceCalculator, item))).ToList();

        // Armor pieces of a set stay together: the set is ordered by its most valuable piece.
        var setValues = keys
            .Where(k => k.Category == Category.Armor)
            .GroupBy(k => k.Item.Definition!.Number)
            .ToDictionary(g => g.Key, g => g.Max(k => k.Price));
        long GroupValue(SortKey k) => k.Category == Category.Armor ? setValues[k.Item.Definition!.Number] : k.Price;
        int GroupId(SortKey k) => k.Category == Category.Armor ? k.Item.Definition!.Number : k.Kind;
        var sign = cheapestFirst ? 1 : -1;

        var sorted = keys
            .OrderBy(k => k.Category)
            .ThenBy(k => sign * GroupValue(k))
            .ThenBy(GroupId)
            .ThenBy(k => sign * k.Price)
            .ThenBy(k => k.Kind)
            .ThenBy(k => k.Item.ItemSlot)
            .ToList();
        var biggerFirstInCategory = keys
            .OrderBy(k => k.Category)
            .ThenByDescending(k => k.Area)
            .ThenByDescending(k => k.Height)
            .ThenBy(k => sign * k.Price)
            .ThenBy(k => k.Kind)
            .ThenBy(k => k.Item.ItemSlot)
            .ToList();
        var biggerFirst = keys
            .OrderByDescending(k => k.Height)
            .ThenByDescending(k => k.Width)
            .ThenBy(k => k.Category)
            .ThenBy(k => sign * k.Price)
            .ThenBy(k => k.Kind)
            .ThenBy(k => k.Item.ItemSlot)
            .ToList();

        (List<SortKey> Order, bool ColumnMajor)[] attempts =
        [
            (sorted, false),
            (biggerFirstInCategory, false),
            (biggerFirst, false),
            (biggerFirst, true),
        ];

        foreach (var (order, columnMajor) in attempts)
        {
            var slots = ItemGridPacker.TryPack(order.Select(k => (k.Width, k.Height)).ToList(), sections, columnMajor);
            if (slots is not null)
            {
                var result = new Dictionary<Item, byte>(order.Count, ReferenceEqualityComparer.Instance);
                for (var i = 0; i < order.Count; i++)
                {
                    result[order[i].Item] = (byte)slots[i];
                }

                return result;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the category of an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The category.</returns>
    public static Category GetCategory(Item item)
    {
        var definition = item.Definition!;
        if (definition.IsQuestItem)
        {
            return Category.Quest;
        }

        if (Jewels.Contains((definition.Group, definition.Number)))
        {
            return Category.Jewel;
        }

        if (definition.IsAmmunition)
        {
            return Category.Consumable;
        }

        var slots = definition.ItemSlot?.ItemSlots;
        if (slots is { Count: > 0 })
        {
            if (definition.Group <= 5)
            {
                return Category.Weapon;
            }

            if (definition.Group == 6)
            {
                return Category.Shield;
            }

            if (definition.Group is >= 7 and <= 11)
            {
                return Category.Armor;
            }

            if (slots.Contains(InventoryConstants.WingsSlot))
            {
                return Category.Wings;
            }

            if (slots.Contains(InventoryConstants.PetSlot))
            {
                return Category.Pet;
            }

            if (slots.Any(s => s >= InventoryConstants.PendantSlot && s <= InventoryConstants.Ring2Slot))
            {
                return Category.Jewelry;
            }
        }

        if (definition.Skill is not null && definition.Group is 12 or 15)
        {
            return Category.SkillItem;
        }

        if (definition.Group == 14 && (definition.Number <= 10 || definition.Number is >= 35 and <= 40 || definition.ConsumeEffect is not null))
        {
            return Category.Consumable;
        }

        return Category.Other;
    }

    /// <summary>
    /// Gets a number for the kind of item, so equal items are next to each other.
    /// Armor is ordered by its set first, so the pieces of a set stay together.
    /// </summary>
    private static int GetKind(Item item)
    {
        var definition = item.Definition!;
        return definition.Group is >= 7 and <= 11
            ? (definition.Number * 16) + definition.Group
            : (definition.Group * 1024) + definition.Number;
    }

    private static long GetPrice(ItemPriceCalculator calculator, Item item)
    {
        try
        {
            return calculator.CalculateSellingPrice(item);
        }
        catch
        {
            return 0;
        }
    }

    private sealed record SortKey(Item Item, Category Category, int Kind, long Price)
    {
        public int Width => this.Item.Definition!.Width;

        public int Height => this.Item.Definition!.Height;

        public int Area => this.Width * this.Height;
    }
}
