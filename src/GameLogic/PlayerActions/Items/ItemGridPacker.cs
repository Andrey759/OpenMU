// <copyright file="ItemGridPacker.cs" company="MUnique">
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

/// <summary>
/// Places items of different sizes into the sections of a grid.
/// Each item takes the first free place where it fits ("first fit"); the order of the items decides the result.
/// </summary>
public static class ItemGridPacker
{
    /// <summary>
    /// Places the items in the given order.
    /// </summary>
    /// <param name="sizes">The sizes of the items, in the order of placement.</param>
    /// <param name="sections">The sections of the grid, filled one after the other.</param>
    /// <param name="columnMajor">If <c>true</c>, a section is scanned column by column (top to bottom, then the next column); otherwise row by row.</param>
    /// <returns>The slot of each item, or <c>null</c> when an item finds no place.</returns>
    public static int[]? TryPack(IReadOnlyList<(int Width, int Height)> sizes, IReadOnlyList<GridSection> sections, bool columnMajor)
    {
        var columns = InventoryConstants.RowSize;
        var used = sections.Select(s => new bool[s.Rows, columns]).ToArray();
        var result = new int[sizes.Count];
        for (var i = 0; i < sizes.Count; i++)
        {
            var (width, height) = sizes[i];
            var slot = PlaceFirstFit(width, height, sections, used, columnMajor);
            if (slot is null)
            {
                return null;
            }

            result[i] = slot.Value;
        }

        return result;
    }

    private static int? PlaceFirstFit(int width, int height, IReadOnlyList<GridSection> sections, bool[][,] used, bool columnMajor)
    {
        var columns = InventoryConstants.RowSize;
        for (var s = 0; s < sections.Count; s++)
        {
            var rows = sections[s].Rows;
            var outer = columnMajor ? columns : rows;
            var inner = columnMajor ? rows : columns;
            for (var a = 0; a < outer; a++)
            {
                for (var b = 0; b < inner; b++)
                {
                    var (row, column) = columnMajor ? (b, a) : (a, b);
                    if (Fits(used[s], row, column, width, height))
                    {
                        Mark(used[s], row, column, width, height);
                        return sections[s].FirstSlot + (row * columns) + column;
                    }
                }
            }
        }

        return null;
    }

    private static bool Fits(bool[,] used, int row, int column, int width, int height)
    {
        if (row + height > used.GetLength(0) || column + width > used.GetLength(1))
        {
            return false;
        }

        for (var r = row; r < row + height; r++)
        {
            for (var c = column; c < column + width; c++)
            {
                if (used[r, c])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Mark(bool[,] used, int row, int column, int width, int height)
    {
        for (var r = row; r < row + height; r++)
        {
            for (var c = column; c < column + width; c++)
            {
                used[r, c] = true;
            }
        }
    }
}
