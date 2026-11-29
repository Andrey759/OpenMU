// <copyright file="VaultTabStorage.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// The storage of an additional vault tab.
/// The items are kept in the item storage of the tab, the money stays in the first tab, so all tabs share it.
/// </summary>
public class VaultTabStorage : Storage
{
    private readonly ItemStorage _moneyStorage;

    /// <summary>
    /// Initializes a new instance of the <see cref="VaultTabStorage"/> class.
    /// </summary>
    /// <param name="numberOfSlots">The number of slots.</param>
    /// <param name="itemStorage">The item storage of the tab.</param>
    /// <param name="moneyStorage">The item storage of the first tab, which keeps the money.</param>
    public VaultTabStorage(int numberOfSlots, ItemStorage itemStorage, ItemStorage moneyStorage)
        : base(numberOfSlots, itemStorage)
    {
        this._moneyStorage = moneyStorage;
    }

    /// <inheritdoc/>
    public override bool TryAddMoney(int value)
    {
        if (this._moneyStorage.Money + value < 0)
        {
            return false;
        }

        this._moneyStorage.Money += value;
        return true;
    }

    /// <inheritdoc/>
    public override bool TryRemoveMoney(int value)
    {
        if (this._moneyStorage.Money - value < 0)
        {
            return false;
        }

        this._moneyStorage.Money -= value;
        return true;
    }
}
