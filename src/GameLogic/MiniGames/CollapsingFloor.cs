// <copyright file="CollapsingFloor.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Gets monsters off a part of the floor which falls down during a mini game, e.g. in the Chaos Castle.
/// The part is first closed for monsters, then they walk off it while the ground is still there.
/// </summary>
internal static class CollapsingFloor
{
    /// <summary>
    /// The value of a coordinate in the <see cref="GameMapTerrain.AIgrid"/> on which a monster may walk.
    /// </summary>
    private const byte OpenForMonsters = 1;

    /// <summary>
    /// The maximum number of steps to the remaining floor. A collapse takes two coordinates of each side, so this
    /// reaches over the fallen floor and the next part which is already closed.
    /// </summary>
    private const int MaximumSteps = 5;

    /// <summary>
    /// Closes the areas for monsters, so that none of them walks there anymore. Players can still walk there.
    /// </summary>
    /// <param name="terrain">The terrain.</param>
    /// <param name="areas">The areas which are about to fall.</param>
    public static void CloseForMonsters(GameMapTerrain terrain, IEnumerable<MiniGameTerrainChange> areas)
    {
        foreach (var area in areas)
        {
            for (int x = area.StartX; x <= area.EndX; x++)
            {
                for (int y = area.StartY; y <= area.EndY; y++)
                {
                    terrain.AIgrid[x, y] = 0;
                }
            }
        }
    }

    /// <summary>
    /// Gets the middle of the areas, towards which the monsters leave them.
    /// </summary>
    /// <param name="areas">The areas.</param>
    /// <returns>The middle of the areas.</returns>
    public static Point GetMiddle(ICollection<MiniGameTerrainChange> areas)
    {
        var x = (areas.Min(a => a.StartX) + areas.Max(a => a.EndX)) / 2;
        var y = (areas.Min(a => a.StartY) + areas.Max(a => a.EndY)) / 2;
        return new Point((byte)x, (byte)y);
    }

    /// <summary>
    /// Lets the monster walk to the floor which remains, if it stands on a closed area and isn't leaving it yet.
    /// </summary>
    /// <param name="monster">The monster.</param>
    /// <param name="middle">The middle of the floor.</param>
    public static async ValueTask LeaveAsync(Monster monster, Point middle)
    {
        var terrain = monster.CurrentMap.Terrain;
        var position = monster.Position;
        if (!monster.IsAlive
            || IsOpen(terrain, position)
            || !terrain.WalkMap[position.X, position.Y]
            || (monster.IsWalking && IsOpen(terrain, monster.WalkTarget))
            || monster.Attributes[Stats.IsFrozen] > 0
            || monster.Attributes[Stats.IsStunned] > 0
            || monster.Attributes[Stats.IsAsleep] > 0)
        {
            return;
        }

        if (FindRemainingFloor(terrain, position, middle) is { } target)
        {
            await monster.WalkToAsync(target, CreateSteps(position, target)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Finds the nearest coordinate towards the middle on which a monster may walk.
    /// </summary>
    /// <param name="terrain">The terrain.</param>
    /// <param name="start">The start, usually on a closed or fallen area.</param>
    /// <param name="middle">The middle of the floor.</param>
    /// <returns>The coordinate, or <c>null</c> if there is none within reach.</returns>
    public static Point? FindRemainingFloor(GameMapTerrain terrain, Point start, Point middle)
    {
        for (var distance = 1; distance <= MaximumSteps; distance++)
        {
            var x = MoveTowards(start.X, middle.X, distance);
            var y = MoveTowards(start.Y, middle.Y, distance);
            foreach (var target in new[] { new Point(start.X, y), new Point(x, start.Y), new Point(x, y) })
            {
                if (IsOpen(terrain, target))
                {
                    return target;
                }
            }
        }

        return null;
    }

    private static bool IsOpen(GameMapTerrain terrain, Point point) => terrain.AIgrid[point.X, point.Y] == OpenForMonsters;

    private static byte MoveTowards(byte value, byte target, int distance)
    {
        return (byte)(value + Math.Clamp(target - value, -distance, distance));
    }

    private static WalkingStep[] CreateSteps(Point start, Point target)
    {
        var steps = new List<WalkingStep>(MaximumSteps);
        var current = start;
        while (current != target)
        {
            var next = new Point(MoveTowards(current.X, target.X, 1), MoveTowards(current.Y, target.Y, 1));
            steps.Add(new WalkingStep(current, next, current.GetDirectionTo(next)));
            current = next;
        }

        return steps.ToArray();
    }
}
