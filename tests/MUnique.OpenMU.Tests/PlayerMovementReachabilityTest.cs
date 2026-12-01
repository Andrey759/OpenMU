// <copyright file="PlayerMovementReachabilityTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests for the reachability check which is used before a client position is taken over.
/// </summary>
[TestFixture]
public class PlayerMovementReachabilityTest
{
    /// <summary>
    /// A position behind a wall (e.g. a closed castle gate) isn't reachable, even if it's close.
    /// </summary>
    [Test]
    public void PositionBehindWallIsNotReachable()
    {
        var walkMap = CreateOpenMap();
        for (var x = 0; x < 256; x++)
        {
            walkMap[x, 76] = false;
            walkMap[x, 77] = false;
        }

        Assert.That(PlayerMovement.IsReachable(walkMap, new Point(15, 75), new Point(13, 79), 6), Is.False);
    }

    /// <summary>
    /// A position on open terrain is reachable, also around a wall with a gap.
    /// </summary>
    [Test]
    public void PositionAroundWallIsReachable()
    {
        var walkMap = CreateOpenMap();
        for (var x = 0; x < 15; x++)
        {
            walkMap[x, 76] = false;
        }

        Assert.That(PlayerMovement.IsReachable(walkMap, new Point(13, 75), new Point(13, 78), 6), Is.True);
        Assert.That(PlayerMovement.IsReachable(walkMap, new Point(13, 75), new Point(13, 78), 2), Is.False);
    }

    private static bool[,] CreateOpenMap()
    {
        var walkMap = new bool[256, 256];
        for (var x = 0; x < 256; x++)
        {
            for (var y = 0; y < 256; y++)
            {
                walkMap[x, y] = true;
            }
        }

        return walkMap;
    }
}
