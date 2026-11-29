// <copyright file="VaultTab.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.DataModel.Entities;

/// <summary>
/// An additional tab of the vault of an account.
/// The first tab is <see cref="Account.Vault"/>, the additional tabs have the numbers from 1 on.
/// </summary>
public class VaultTab
{
    /// <summary>
    /// Gets or sets the number of the tab, starting at 1.
    /// </summary>
    public byte Number { get; set; }

    /// <summary>
    /// Gets or sets the items of the tab.
    /// </summary>
    [MemberOfAggregate]
    public virtual ItemStorage? Items { get; set; }

    /// <inheritdoc />
    public override string ToString()
    {
        return $"Vault tab {this.Number + 1}";
    }
}
