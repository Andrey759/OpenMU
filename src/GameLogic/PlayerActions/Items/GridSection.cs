// <copyright file="GridSection.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

/// <summary>
/// A rectangular part of an item grid with <see cref="InventoryConstants.RowSize"/> columns,
/// e.g. the inventory, an inventory extension or one page of the vault.
/// An item never crosses the border of a section.
/// </summary>
/// <param name="FirstSlot">The slot of the upper left cell.</param>
/// <param name="Rows">The number of rows.</param>
public readonly record struct GridSection(int FirstSlot, int Rows);
