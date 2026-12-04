// <copyright file="AutoPickupPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.AutoPickup;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests for the <see cref="AutoPickupPlugIn"/> and <see cref="PickupItemAction.AutoPickupAsync"/>.
/// </summary>
[TestFixture]
public class AutoPickupPlugInTest
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    private Player _player = null!;

    /// <summary>
    /// Creates a test player with auto pickup turned on.
    /// </summary>
    [SetUp]
    public async ValueTask SetUpAsync()
    {
        this._player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        this._player.SelectedCharacter!.AutoPickupEnabled = true;
        this._player.SelectedCharacter.AutoPickupFilter = null;
    }

    /// <summary>
    /// Tests that a wanted drop in the radius, but out of the reach of a manual pick up, is picked up after the delay.
    /// </summary>
    [Test]
    public async ValueTask PicksUpWantedDropInRadiusAsync()
    {
        var drop = await this.DropAsync(CreateJewel(), 6).ConfigureAwait(false);
        var plugIn = new AutoPickupPlugIn { Configuration = new AutoPickupConfiguration { Radius = 7, DelayMilliseconds = 50 } };

        await plugIn.MonsterItemDroppedAsync(null!, this._player, drop).ConfigureAwait(false);

        Assert.That(this._player.CurrentMap!.GetDrop(drop.Id), Is.SameAs(drop), "The drop lies on the ground during the delay");
        await WaitUntilAsync(() => this._player.Inventory!.Items.Contains(drop.Item)).ConfigureAwait(false);
        Assert.That(this._player.CurrentMap.GetDrop(drop.Id), Is.Null);
    }

    /// <summary>
    /// Tests that a drop which doesn't match a rule stays on the ground.
    /// </summary>
    [Test]
    public async ValueTask LeavesUnwantedDropAsync()
    {
        this._player.SelectedCharacter!.AutoPickupFilter = "zen";
        var drop = await this.DropAsync(CreateJewel(), 1).ConfigureAwait(false);
        var plugIn = new AutoPickupPlugIn { Configuration = new AutoPickupConfiguration { DelayMilliseconds = 0 } };

        await plugIn.MonsterItemDroppedAsync(null!, this._player, drop).ConfigureAwait(false);
        await Task.Delay(100).ConfigureAwait(false);

        Assert.That(this._player.CurrentMap!.GetDrop(drop.Id), Is.SameAs(drop));
        Assert.That(this._player.Inventory!.Items, Does.Not.Contain(drop.Item));
    }

    /// <summary>
    /// Tests that a drop isn't picked up, if the player turned the auto pickup off during the delay.
    /// </summary>
    [Test]
    public async ValueTask LeavesDropWhenTurnedOffDuringDelayAsync()
    {
        var drop = await this.DropAsync(CreateJewel(), 1).ConfigureAwait(false);
        var plugIn = new AutoPickupPlugIn { Configuration = new AutoPickupConfiguration { DelayMilliseconds = 100 } };

        await plugIn.MonsterItemDroppedAsync(null!, this._player, drop).ConfigureAwait(false);
        this._player.SelectedCharacter!.AutoPickupEnabled = false;
        await Task.Delay(300).ConfigureAwait(false);

        Assert.That(this._player.CurrentMap!.GetDrop(drop.Id), Is.SameAs(drop));
    }

    /// <summary>
    /// Tests that a drop out of the radius stays on the ground.
    /// </summary>
    [Test]
    public async ValueTask LeavesDropOutOfRadiusAsync()
    {
        var drop = await this.DropAsync(CreateJewel(), 8).ConfigureAwait(false);

        var pickedUp = await new PickupItemAction().AutoPickupAsync(this._player, drop, 7).ConfigureAwait(false);

        Assert.That(pickedUp, Is.False);
        Assert.That(this._player.CurrentMap!.GetDrop(drop.Id), Is.SameAs(drop));
    }

    /// <summary>
    /// Tests that a drop which isn't on the map anymore isn't picked up, even if another drop has its id now:
    /// the auto pickup holds the drop object, not its id.
    /// </summary>
    [Test]
    public async ValueTask IgnoresAnotherDropWithTheSameIdAsync()
    {
        var map = this._player.CurrentMap!;
        var first = await this.DropAsync(CreateJewel(), 1).ConfigureAwait(false);
        await map.RemoveAsync(first).ConfigureAwait(false);
        var second = await this.DropAsync(CreateJewel(), 1).ConfigureAwait(false);
        second.Id = first.Id;

        var pickedUp = await new PickupItemAction().AutoPickupAsync(this._player, first, 7).ConfigureAwait(false);

        Assert.That(pickedUp, Is.False);
        Assert.That(this._player.Inventory!.Items, Does.Not.Contain(first.Item).And.Not.Contain(second.Item));
    }

    private static async ValueTask WaitUntilAsync(Func<bool> condition)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.That(stopwatch.Elapsed, Is.LessThan(WaitTimeout), "Timed out");
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    private static Item CreateJewel()
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Object.Group = 14;
        definition.Object.Number = 13;
        definition.Object.Name = "Jewel of Bless";
        definition.Object.Width = 1;
        definition.Object.Height = 1;
        definition.Setup(d => d.QualifiedCharacters).Returns(new List<CharacterClass>());

        var item = new Mock<Item>();
        item.SetupAllProperties();
        item.Setup(i => i.Definition).Returns(definition.Object);
        item.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        return item.Object;
    }

    private async ValueTask<DroppedItem> DropAsync(Item item, byte distance)
    {
        var map = this._player.CurrentMap!;
        var position = new Point((byte)(this._player.Position.X + distance), this._player.Position.Y);
        var drop = new DroppedItem(item, position, map, null, this._player.GetAsEnumerable());
        await map.AddAsync(drop).ConfigureAwait(false);
        return drop;
    }
}
