// <copyright file="SortItemsAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.GameLogic.Views.NPC;

/// <summary>
/// Sorts the inventory or the shown vault tab: partial stacks are merged, then the items are placed again
/// in the order of <see cref="ItemSortOrder"/>. Equipped items and the personal store are not touched.
/// When no layout is found, the items stay where they are, so sorting never loses an item.
/// </summary>
public class SortItemsAction
{
    /// <summary>
    /// Sorts the inventory of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="cheapestFirst">If <c>true</c>, the cheapest items of a category come first; otherwise the most valuable.</param>
    public async ValueTask SortInventoryAsync(Player player, bool cheapestFirst = false)
    {
        if (player.Inventory is not { } inventory || player.SelectedCharacter is not { } character)
        {
            return;
        }

        if (GetInventoryBlockReason(player) is { } reason)
        {
            await player.ShowBlueMessageAsync(reason).ConfigureAwait(false);
            return;
        }

        var sections = new List<GridSection> { new(InventoryConstants.EquippableSlotsCount, InventoryConstants.InventoryRows) };
        for (var i = 0; i < character.InventoryExtensions; i++)
        {
            sections.Add(new(InventoryConstants.FirstExtensionItemSlotIndex + (i * InventoryConstants.RowsOfOneExtension * InventoryConstants.RowSize), InventoryConstants.RowsOfOneExtension));
        }

        if (!await SortAsync(player, inventory, sections, cheapestFirst).ConfigureAwait(false))
        {
            await player.ShowBlueMessageAsync("Not enough free space to sort the inventory.").ConfigureAwait(false);
        }

        await player.InvokeViewPlugInAsync<IUpdateInventoryListPlugIn>(p => p.UpdateInventoryListAsync()).ConfigureAwait(false);
    }

    /// <summary>
    /// Sorts the shown tab of the opened vault.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="cheapestFirst">If <c>true</c>, the cheapest items of a category come first; otherwise the most valuable.</param>
    public async ValueTask SortVaultAsync(Player player, bool cheapestFirst = false)
    {
        if (player.Vault is not { } vault
            || player.Account is not { } account
            || player.PlayerState.CurrentState != PlayerState.NpcDialogOpened
            || player.OpenedNpc?.Definition.NpcWindow != NpcWindow.VaultStorage)
        {
            await player.ShowBlueMessageAsync("Open the vault to sort it.").ConfigureAwait(false);
            return;
        }

        if (player.IsVaultLocked)
        {
            await player.ShowBlueMessageAsync("Unlock the vault to sort it.").ConfigureAwait(false);
            return;
        }

        // The first tab of an extended vault has two pages; an item doesn't cross a page.
        var pages = player.VaultTab == 0 && account.IsVaultExtended ? 2 : 1;
        var sections = Enumerable.Range(0, pages)
            .Select(page => new GridSection(page * InventoryConstants.WarehouseSize, InventoryConstants.WarehouseRows))
            .ToList();

        if (!await SortAsync(player, vault, sections, cheapestFirst).ConfigureAwait(false))
        {
            await player.ShowBlueMessageAsync("Not enough free space to sort the vault tab.").ConfigureAwait(false);
        }

        await player.InvokeViewPlugInAsync<IShowMerchantStoreItemListPlugIn>(p => p.ShowMerchantStoreItemListAsync(vault.ItemStorage.Items, StoreKind.Normal)).ConfigureAwait(false);
    }

    /// <summary>
    /// Merges the stacks and places the items of the sections again.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="storage">The storage.</param>
    /// <param name="sections">The sections of the storage which are sorted.</param>
    /// <param name="cheapestFirst">If <c>true</c>, the cheapest items of a category come first; otherwise the most valuable.</param>
    /// <returns><c>false</c>, if no layout was found and the items stayed where they were.</returns>
    internal static async ValueTask<bool> SortAsync(Player player, IStorage storage, IReadOnlyList<GridSection> sections, bool cheapestFirst = false)
    {
        bool IsInSections(Item item) => sections.Any(s => item.ItemSlot >= s.FirstSlot && item.ItemSlot < s.FirstSlot + (s.Rows * InventoryConstants.RowSize));

        var items = storage.Items.Where(item => item.Definition is not null && IsInSections(item)).ToList();
        foreach (var emptied in MergeStacks(items))
        {
            items.Remove(emptied);
            await storage.RemoveItemAsync(emptied).ConfigureAwait(false);
            await player.PersistenceContext.DeleteAsync(emptied).ConfigureAwait(false);
        }

        if (ItemSortOrder.ComputeLayout(items, sections, cheapestFirst) is not { } layout)
        {
            return false;
        }

        if (items.All(item => layout[item] == item.ItemSlot))
        {
            return true;
        }

        var originalSlots = items.ToDictionary<Item, Item, byte>(item => item, item => item.ItemSlot, ReferenceEqualityComparer.Instance);
        foreach (var item in items)
        {
            await storage.RemoveItemAsync(item).ConfigureAwait(false);
        }

        var placed = new List<Item>(items.Count);
        foreach (var item in items)
        {
            if (!await storage.AddItemAsync(layout[item], item).ConfigureAwait(false))
            {
                player.Logger.LogWarning("Sorting: item {0} didn't fit into slot {1}, restoring the previous layout.", item, layout[item]);
                await RestoreAsync(storage, placed, originalSlots).ConfigureAwait(false);
                return false;
            }

            placed.Add(item);
        }

        return true;
    }

    /// <summary>
    /// Moves the durability (the count) of partial stacks onto the first stacks of the same item.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The items which became empty and have to be removed.</returns>
    internal static List<Item> MergeStacks(IEnumerable<Item> items)
    {
        var emptied = new List<Item>();
        var groups = items
            .Where(item => item.IsStackable())
            .GroupBy(item => (item.Definition, item.Level));
        foreach (var group in groups)
        {
            var stacks = group.OrderBy(item => item.ItemSlot).ToList();
            var maximum = stacks[0].Definition!.Durability;
            var target = 0;
            for (var source = 1; source < stacks.Count; source++)
            {
                while (target < source && stacks[target].Durability >= maximum)
                {
                    target++;
                }

                while (target < source && stacks[source].Durability > 0)
                {
                    var amount = Math.Min(maximum - stacks[target].Durability, stacks[source].Durability);
                    stacks[target].Durability += amount;
                    stacks[source].Durability -= amount;
                    if (stacks[target].Durability >= maximum)
                    {
                        target++;
                    }
                }

                if (stacks[source].Durability <= 0)
                {
                    emptied.Add(stacks[source]);
                }
            }
        }

        return emptied;
    }

    private static async ValueTask RestoreAsync(IStorage storage, List<Item> placed, Dictionary<Item, byte> originalSlots)
    {
        foreach (var item in placed)
        {
            await storage.RemoveItemAsync(item).ConfigureAwait(false);
        }

        foreach (var (item, slot) in originalSlots)
        {
            await storage.AddItemAsync(slot, item).ConfigureAwait(false);
        }
    }

    private static string? GetInventoryBlockReason(Player player)
    {
        var state = player.PlayerState.CurrentState;
        if (state == PlayerState.TradeOpened || state == PlayerState.TradeButtonPressed)
        {
            return "Finish the trade before sorting.";
        }

        if (player.ShopStorage?.StoreOpen is true)
        {
            return "Close your personal store before sorting.";
        }

        if (state == PlayerState.NpcDialogOpened
            && player.OpenedNpc?.Definition.NpcWindow is not (NpcWindow.VaultStorage or NpcWindow.Merchant or NpcWindow.Merchant1 or NpcWindow.Undefined))
        {
            return "Close the dialog before sorting.";
        }

        return state == PlayerState.EnteredWorld || state == PlayerState.NpcDialogOpened
            ? null
            : "You can't sort the inventory now.";
    }
}
