// <copyright file="CollapsingFloorTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.Pathfinding;
using MonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using MonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Tests that monsters get off the floor of the Chaos Castle before it falls down.
/// The areas are the ones of the first two collapses.
/// </summary>
[TestFixture]
public class CollapsingFloorTests
{
    private static readonly MiniGameTerrainChange[] FirstCollapse =
    [
        CreateArea(23, 75, 44, 76),
        CreateArea(43, 77, 44, 108),
        CreateArea(23, 107, 42, 108),
        CreateArea(23, 77, 24, 106),
    ];

    private static readonly MiniGameTerrainChange[] SecondCollapse =
    [
        CreateArea(25, 77, 42, 78),
        CreateArea(41, 79, 42, 106),
        CreateArea(25, 105, 40, 106),
        CreateArea(25, 79, 26, 104),
    ];

    /// <summary>
    /// Tests that a monster on the closed area walks to the floor which remains, over ground which is still there.
    /// </summary>
    /// <param name="x">The x coordinate of the monster.</param>
    /// <param name="y">The y coordinate of the monster.</param>
    /// <param name="targetX">The expected x coordinate of the target.</param>
    /// <param name="targetY">The expected y coordinate of the target.</param>
    [TestCase(23, 90, 25, 90)]
    [TestCase(44, 90, 42, 90)]
    [TestCase(30, 76, 30, 77)]
    [TestCase(30, 108, 30, 106)]
    [TestCase(23, 75, 25, 77)]
    [TestCase(44, 107, 42, 105)]
    public async Task MonsterWalksOffClosedAreaAsync(byte x, byte y, byte targetX, byte targetY)
    {
        var monster = await CreateMonsterAsync(new Point(x, y)).ConfigureAwait(false);
        var terrain = monster.CurrentMap.Terrain;
        CollapsingFloor.CloseForMonsters(terrain, FirstCollapse);

        await CollapsingFloor.LeaveAsync(monster, CollapsingFloor.GetMiddle(FirstCollapse)).ConfigureAwait(false);

        Assert.That(monster.WalkTarget, Is.EqualTo(new Point(targetX, targetY)));
        Assert.That(terrain.WalkMap[x, y], Is.True, "Players can still walk on the closed area.");
        await WaitUntilAsync(() => monster.Position == new Point(targetX, targetY)).ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that a monster changes its way, when its current walk ends on the closed area.
    /// </summary>
    [Test]
    public async Task MonsterWalkingWithinClosedAreaTurnsBackAsync()
    {
        var monster = await CreateMonsterAsync(new Point(23, 90)).ConfigureAwait(false);
        Assert.That(await monster.WalkToAsync(new Point(23, 97)).ConfigureAwait(false), Is.True);
        CollapsingFloor.CloseForMonsters(monster.CurrentMap.Terrain, FirstCollapse);

        await CollapsingFloor.LeaveAsync(monster, CollapsingFloor.GetMiddle(FirstCollapse)).ConfigureAwait(false);

        Assert.That(monster.WalkTarget.X, Is.EqualTo(25));
    }

    /// <summary>
    /// Tests that no monster walks to a closed area anymore.
    /// </summary>
    [Test]
    public async Task MonsterDoesntWalkToClosedAreaAsync()
    {
        var monster = await CreateMonsterAsync(new Point(27, 90)).ConfigureAwait(false);
        CollapsingFloor.CloseForMonsters(monster.CurrentMap.Terrain, FirstCollapse);

        Assert.That(await monster.WalkToAsync(new Point(24, 90)).ConfigureAwait(false), Is.False);
        Assert.That(await monster.WalkToAsync(new Point(25, 90)).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// Tests that monsters which can't walk and monsters on the remaining floor stay where they are.
    /// </summary>
    [Test]
    public async Task FrozenAndSafeMonstersStayAsync()
    {
        var frozenMonster = await CreateMonsterAsync(new Point(23, 90)).ConfigureAwait(false);
        frozenMonster.Attributes.AddElement(new SimpleElement(1, AggregateType.AddRaw), Stats.IsFrozen);
        var safeMonster = await CreateMonsterAsync(new Point(25, 90)).ConfigureAwait(false);

        foreach (var monster in new[] { frozenMonster, safeMonster })
        {
            CollapsingFloor.CloseForMonsters(monster.CurrentMap.Terrain, FirstCollapse);
            await CollapsingFloor.LeaveAsync(monster, CollapsingFloor.GetMiddle(FirstCollapse)).ConfigureAwait(false);
            Assert.That(monster.IsWalking, Is.False);
        }
    }

    /// <summary>
    /// Tests that a monster on the fallen floor isn't pulled to the part which falls next.
    /// </summary>
    [Test]
    public async Task MonsterIsNotPulledToNextClosedAreaAsync()
    {
        var monster = await CreateMonsterAsync(new Point(23, 90)).ConfigureAwait(false);
        var terrain = monster.CurrentMap.Terrain;
        CollapsingFloor.CloseForMonsters(terrain, FirstCollapse);
        CollapsingFloor.CloseForMonsters(terrain, SecondCollapse);
        var middle = CollapsingFloor.GetMiddle(FirstCollapse);

        Assert.That(CollapsingFloor.FindRemainingFloor(terrain, monster.Position, middle), Is.EqualTo(new Point(27, 90)));
        Assert.That(CollapsingFloor.FindRemainingFloor(terrain, new Point(23, 75), middle), Is.EqualTo(new Point(27, 79)));
    }

    private static MiniGameTerrainChange CreateArea(byte startX, byte startY, byte endX, byte endY)
    {
        return new MiniGameTerrainChange
        {
            TerrainAttribute = TerrainAttributeType.NoGround,
            SetTerrainAttribute = true,
            StartX = startX,
            StartY = startY,
            EndX = endX,
            EndY = endY,
        };
    }

    private static async Task<Monster> CreateMonsterAsync(Point position)
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);
        for (byte x = 23; x <= 44; x++)
        {
            for (byte y = 75; y <= 108; y++)
            {
                map!.Terrain.ApplyTerrainAttribute(x, y, TerrainAttributeType.Blocked, false, openArea: true);
                map.Terrain.ApplyTerrainAttribute(x, y, TerrainAttributeType.Safezone, false);
            }
        }

        var definition = new MonsterDefinition
        {
            Id = Guid.NewGuid(),
            ObjectKind = NpcObjectKind.Monster,
            AttackDelay = TimeSpan.FromHours(1),
            MoveDelay = TimeSpan.FromMilliseconds(20),
        };
        definition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 100 });
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = definition,
            GameMap = map!.Definition,
            X1 = position.X,
            Y1 = position.Y,
            X2 = position.X,
            Y2 = position.Y,
            Quantity = 1,
        };

        var monster = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, new NullMonsterIntelligence(), gameContext.PlugInManager, gameContext.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        monster.OnSpawn();
        Assert.That(monster.Position, Is.EqualTo(position));
        return monster;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20).ConfigureAwait(false);
        }

        Assert.That(condition(), Is.True, "The condition wasn't met in time.");
    }
}
