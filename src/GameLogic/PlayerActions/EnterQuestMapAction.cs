// <copyright file="EnterQuestMapAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using MUnique.OpenMU.GameLogic.PlayerActions.Quests;

/// <summary>
/// Abstract base class for actions to enter maps which are only available when
/// in a specific quest.
/// </summary>
public abstract class EnterQuestMapAction
{
    /// <summary>
    /// The range around the NPC in which the player can enter the map.
    /// </summary>
    private const byte NpcRange = 5;

    private readonly byte _questGroup;
    private readonly short[] _questNumbers;

    private readonly short _npcNumber;
    private readonly int _price;
    private readonly short _targetMapNumber;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnterQuestMapAction"/> class.
    /// </summary>
    /// <param name="npcNumber">The NPC number.</param>
    /// <param name="price">The price.</param>
    /// <param name="targetMapNumber">The target map number.</param>
    /// <param name="questGroup">The quest group.</param>
    /// <param name="questNumbers">The quest numbers.</param>
    protected EnterQuestMapAction(short npcNumber, int price, short targetMapNumber, byte questGroup, params short[] questNumbers)
    {
        this._questGroup = questGroup;
        this._questNumbers = questNumbers;
        this._npcNumber = npcNumber;
        this._price = price;
        this._targetMapNumber = targetMapNumber;
    }

    /// <summary>
    /// Gets the number of the map which this action enters.
    /// </summary>
    public short TargetMapNumber => this._targetMapNumber;

    /// <summary>
    /// Determines whether the player may be on the map: during one of its quests, or when
    /// <see cref="CanEnterWithoutQuest"/> allows it. A warp to the map checks the same.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player may enter the map.</returns>
    public bool MayEnter(Player player)
    {
        if (this.CanEnterWithoutQuest(player))
        {
            return true;
        }

        var activeQuestNumber = player.GetQuestState(this._questGroup)?.ActiveQuest?.Number;
        if (activeQuestNumber is null)
        {
            player.Logger.LogWarning("No quest is active.");
            return false;
        }

        if (!this._questNumbers.Contains(activeQuestNumber.Value))
        {
            player.Logger.LogWarning($"Quest {activeQuestNumber} does not qualify to enter the map.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Tries the enter quest map.
    /// </summary>
    /// <param name="player">The player.</param>
    public async ValueTask TryEnterQuestMapAsync(Player player)
    {
        if (!this.IsAtNpc(player))
        {
            player.Logger.LogWarning($"NPC {this._npcNumber} not opened.");
            return;
        }

        if (!this.MayEnter(player))
        {
            return;
        }

        var targetMap = player.GameContext.Configuration.Maps.FirstOrDefault(m => m.Number == this._targetMapNumber);
        if (targetMap is null)
        {
            player.Logger.LogError($"Map {this._targetMapNumber} wasn't found in the game configuration.");
            return;
        }

        // The map instance may still exist, after the map got deactivated.
        if (!targetMap.IsActive)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MapIsNotActive)).ConfigureAwait(false);
            return;
        }

        var targetGate = targetMap.ExitGates.FirstOrDefault();
        if (targetGate is null)
        {
            player.Logger.LogError("Map {targetMap} has no exit gate", targetMap.Name.ValueInNeutralLanguage);
            return;
        }

        if (this._price > 0 && !player.TryRemoveMoney(this._price))
        {
            player.Logger.LogError($"Not enough money to enter the map.");
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.NotEnoughMoneyToEnter), targetMap.Name.GetTranslation(player.Culture)).ConfigureAwait(false);
            return;
        }

        var partyPlayers = player.Party?.PartyList.Where(p => p.IsInRange(player.Position, 10)).OfType<Player>().ToList();
        if (partyPlayers is null)
        {
            await player.WarpToAsync(targetGate).ConfigureAwait(false);
            return;
        }

        foreach (var partyPlayer in partyPlayers)
        {
            await partyPlayer.WarpToAsync(targetGate).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Determines whether the player can enter the map without being in one of the quests, e.g. after finishing them.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player can enter the map without an active quest.</returns>
    protected virtual bool CanEnterWithoutQuest(Player player) => false;

    /// <summary>
    /// Determines whether the player is at the NPC. The client sends the request to enter without opening the
    /// dialog of the NPC, so it's enough when the player stands next to it.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player opened the NPC or stands next to it.</returns>
    private bool IsAtNpc(Player player)
    {
        if (player.OpenedNpc?.Definition?.Number == this._npcNumber)
        {
            return true;
        }

        return player.CurrentMap?.GetNpcsInRange(player.Position, NpcRange).Any(npc => npc.Definition.Number == this._npcNumber) ?? false;
    }
}