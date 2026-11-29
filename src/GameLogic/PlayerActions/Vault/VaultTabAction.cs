// <copyright file="VaultTabAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Vault;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.NPC;

/// <summary>
/// Switches the opened vault to another tab and moves items between the tabs.
/// The first tab is <see cref="Account.Vault"/>, the others are <see cref="Account.VaultTabs"/>.
/// </summary>
public class VaultTabAction
{
    /// <summary>
    /// The number of vault tabs, including the first one.
    /// </summary>
    public const byte TabCount = 10;

    /// <summary>
    /// Creates the storage of a vault tab. The item storage of an additional tab is created when it's used the first time.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="tab">The tab, starting at 0.</param>
    /// <param name="putAsideItemWithoutPlace">Puts an item aside which has no place in the first tab.</param>
    /// <returns>The storage of the tab.</returns>
    public static IStorage CreateTabStorage(Player player, byte tab, Func<Item, bool>? putAsideItemWithoutPlace = null)
    {
        var account = player.Account!;
        account.Vault ??= player.PersistenceContext.CreateNew<ItemStorage>();
        if (tab == 0)
        {
            var size = account.IsVaultExtended ? InventoryConstants.WarehouseSize * 2 : InventoryConstants.WarehouseSize;
            return new Storage(size, 0, 0, account.Vault, putAsideItemWithoutPlace);
        }

        var vaultTab = account.VaultTabs.FirstOrDefault(t => t.Number == tab);
        if (vaultTab is null)
        {
            vaultTab = player.PersistenceContext.CreateNew<VaultTab>();
            vaultTab.Number = tab;
            account.VaultTabs.Add(vaultTab);
        }

        vaultTab.Items ??= player.PersistenceContext.CreateNew<ItemStorage>();
        return new VaultTabStorage(InventoryConstants.WarehouseSize, vaultTab.Items, account.Vault);
    }

    /// <summary>
    /// Shows another tab of the opened vault.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="tab">The tab, starting at 0.</param>
    public async ValueTask SelectTabAsync(Player player, byte tab)
    {
        if (tab >= TabCount || !IsVaultOpened(player))
        {
            return;
        }

        player.VaultTab = tab;
        player.Vault = CreateTabStorage(player, tab);
        await ShowItemsAsync(player).ConfigureAwait(false);
    }

    /// <summary>
    /// Moves an item of the shown tab to the first free place of another tab.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="fromSlot">The slot of the item in the shown tab.</param>
    /// <param name="tab">The target tab, starting at 0.</param>
    public async ValueTask MoveItemToTabAsync(Player player, byte fromSlot, byte tab)
    {
        if (tab >= TabCount || tab == player.VaultTab || !IsVaultOpened(player) || player.IsVaultLocked
            || player.Vault?.GetItem(fromSlot) is not { } item)
        {
            return;
        }

        var target = CreateTabStorage(player, tab);
        if (target.CheckInvSpace(item) is not { } toSlot)
        {
            await player.ShowBlueMessageAsync($"Vault tab {tab + 1} is full.").ConfigureAwait(false);
            return;
        }

        await player.Vault.RemoveItemAsync(item).ConfigureAwait(false);
        item.ItemSlot = toSlot;
        await target.AddItemAsync(toSlot, item).ConfigureAwait(false);
        await ShowItemsAsync(player).ConfigureAwait(false);
    }

    private static bool IsVaultOpened(Player player)
    {
        return player.Vault is not null
               && player.Account is not null
               && player.PlayerState.CurrentState == PlayerState.NpcDialogOpened
               && player.OpenedNpc?.Definition.NpcWindow == NpcWindow.VaultStorage;
    }

    private static ValueTask ShowItemsAsync(Player player)
    {
        return player.InvokeViewPlugInAsync<IShowMerchantStoreItemListPlugIn>(p => p.ShowMerchantStoreItemListAsync(player.Vault!.ItemStorage.Items, StoreKind.Normal));
    }
}
