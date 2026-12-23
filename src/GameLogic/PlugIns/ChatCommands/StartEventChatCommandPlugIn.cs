// <copyright file="StartEventChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlayerActions.MiniGames;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command which lets a player start a scheduled event right now, e.g. '/event bc'.
/// Mini games start one minute after the command: their entrance stays open for the time before
/// the countdown, so the player can start it while standing next to the entrance NPC. An entrance
/// which is already open is moved as well, no matter if it would close earlier or later.
/// Invasions and the happy hour start immediately.
/// </summary>
[Guid("3E0C2B7A-5D41-4F8E-9A63-2C7B1E4D8F10")]
[PlugIn]
[Display(Name = "Start event chat command", Description = "Starts a scheduled event now, e.g. '/event bc'. Mini games start in one minute.")]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class StartEventChatCommandPlugIn : IChatCommandPlugIn
{
    /// <summary>
    /// The time from the command until a mini game starts, i.e. after its entrance closed and its countdown passed.
    /// </summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    private const string Command = "/event";

    /// <summary>
    /// The minimum time to enter a mini game after the command, for games with a long countdown.
    /// </summary>
    private static readonly TimeSpan MinimumEnterDuration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The maximum time to wait until the games of a started event are created on the next start check.
    /// </summary>
    private static readonly TimeSpan GameCreationTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan GameCreationCheckInterval = TimeSpan.FromMilliseconds(100);

    private static readonly IReadOnlyList<EventEntry> Events =
    [
        new("bc", "Blood Castle", MiniGameType.BloodCastle, null),
        new("ds", "Devil Square", MiniGameType.DevilSquare, null),
        new("cc", "Chaos Castle", MiniGameType.ChaosCastle, null),
        new("it", "Illusion Temple", MiniGameType.IllusionTemple, null),
        new("kanturu", "Kanturu", MiniGameType.Kanturu, null),
        new("golden", "Golden Invasion", null, typeof(GoldenInvasionPlugIn)),
        new("reddragon", "Red Dragon Invasion", null, typeof(RedDragonInvasionPlugIn)),
        new("whitewizard", "White Wizard Invasion", null, typeof(WhiteWizardInvasionPlugIn)),
        new("happyhour", "Happy Hour", null, typeof(HappyHourPlugIn)),
    ];

    /// <summary>
    /// Gets the keys and names of the available events, for the help command.
    /// </summary>
    public static IEnumerable<(string Key, string Name)> EventNames => Events.Select(e => (e.Key, e.Name));

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var key = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        var entry = Events.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            await player.ShowBlueMessageAsync($"Usage: {Command} <name>. Names: {string.Join(", ", Events.Select(e => e.Key))}").ConfigureAwait(false);
            return;
        }

        if (entry.MiniGame is { } miniGameType)
        {
            await StartMiniGameAsync(player, entry, miniGameType).ConfigureAwait(false);
        }
        else
        {
            await StartPeriodicTaskAsync(player, entry).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gets the open games of a mini game type. Waits until all of them are created.
    /// </summary>
    /// <param name="context">The game context.</param>
    /// <param name="miniGameType">The type of the mini game.</param>
    /// <param name="expectedCount">The number of games to wait for.</param>
    /// <param name="timeout">The maximum time to wait.</param>
    /// <returns>The open games, which can be less than expected after the timeout.</returns>
    internal static async ValueTask<List<MiniGameContext>> GetOpenGamesAsync(IGameContext context, MiniGameType miniGameType, int expectedCount, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (true)
        {
            var openGames = context.MiniGames.GetRunningMiniGames(miniGameType)
                .Where(game => game is { IsDisposed: false, IsDisposing: false, State: MiniGameState.Open })
                .ToList();
            if (openGames.Count >= expectedCount || DateTime.UtcNow >= deadline)
            {
                return openGames;
            }

            await Task.Delay(GameCreationCheckInterval).ConfigureAwait(false);
        }
    }

    private static async ValueTask StartMiniGameAsync(Player player, EventEntry entry, MiniGameType miniGameType)
    {
        var context = player.GameContext;
        var starter = context.PlugInManager.GetStrategy<MiniGameType, IPeriodicMiniGameStartPlugIn>(miniGameType);
        if (starter is null || !starter.IsEnabledOn(context))
        {
            await player.ShowBlueMessageAsync($"{entry.Name} is not available on this server.").ConfigureAwait(false);
            return;
        }

        var startsAtUtc = DateTime.UtcNow.Add(StartDelay);
        var alreadyActive = starter.IsEventActive(context);
        if (!alreadyActive)
        {
            var durationOverride = starter as IMiniGameEntranceDurationOverride;
            durationOverride?.SetNextEnterDuration(StartDelay);
            var result = await GameMasterEventActions.StartAsync(context, miniGameType, false, CancellationToken.None).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                durationOverride?.SetNextEnterDuration(null);
                await player.ShowBlueMessageAsync($"{entry.Name} could not be started: {result.Error}").ConfigureAwait(false);
                return;
            }

            player.Logger.LogInformation("Player {player} started {event} by chat command.", player, entry.Name);
        }

        // A scheduled run may be open for minutes, or close in a few seconds: it starts in one minute, too.
        // A started run creates its games on the next start check of the event plug-in, one level after another.
        var expectedGameCount = context.Configuration.MiniGameDefinitions
            .Count(d => d.Type == miniGameType && d.MapCreationPolicy == MiniGameMapCreationPolicy.Shared && d.IsAvailable());
        var openGames = await GetOpenGamesAsync(context, miniGameType, expectedGameCount, alreadyActive ? TimeSpan.Zero : GameCreationTimeout).ConfigureAwait(false);
        var moved = false;
        foreach (var game in openGames)
        {
            moved |= game.TryMoveStart(startsAtUtc, MinimumEnterDuration);
        }

        if (moved && alreadyActive)
        {
            player.Logger.LogInformation("Player {player} moved the start of the open {event} by chat command.", player, entry.Name);
        }

        var now = DateTime.UtcNow;
        var startsAt = openGames.Select(game => (DateTime?)game.StartsAtUtc).Max();
        var entranceClosesAt = openGames.Select(game => (DateTime?)game.EnterEndsAtUtc).Max();
        string message;
        if (startsAt is { } start && entranceClosesAt is { } close && close > now)
        {
            var prefix = alreadyActive ? $"{entry.Name} is already open." : $"{entry.Name} is open now.";
            message = $"{prefix} It starts in {Math.Ceiling((start - now).TotalSeconds)} seconds, the entrance closes in {Math.Ceiling((close - now).TotalSeconds)} seconds.";
        }
        else if (alreadyActive)
        {
            message = $"{entry.Name} is already running. Try again when it is over.";
        }
        else
        {
            message = $"{entry.Name} starts now. The entrance closes in 1 minute.";
        }

        await player.ShowBlueMessageAsync(message).ConfigureAwait(false);
    }

    private static async ValueTask StartPeriodicTaskAsync(Player player, EventEntry entry)
    {
        var plugIn = player.GameContext.PlugInManager.GetActivePlugInsOf<IPeriodicTaskPlugIn>()
            .FirstOrDefault(p => entry.PlugInType!.IsInstanceOfType(p));
        if (plugIn is null)
        {
            await player.ShowBlueMessageAsync($"{entry.Name} is not available on this server.").ConfigureAwait(false);
            return;
        }

        plugIn.ForceStart();
        player.Logger.LogInformation("Player {player} started {event} by chat command.", player, entry.Name);
        await player.ShowBlueMessageAsync($"{entry.Name} starts in a few seconds. If it is still running, it starts again after it ends.").ConfigureAwait(false);
    }

    /// <summary>
    /// The arguments of this command, used for the help text.
    /// </summary>
    public class Arguments : ArgumentsBase
    {
        /// <summary>
        /// Gets or sets the name of the event.
        /// </summary>
        [ValidValues("bc", "ds", "cc", "it", "kanturu", "golden", "reddragon", "whitewizard", "happyhour")]
        public string? Name { get; set; }
    }

    private sealed record EventEntry(string Key, string Name, MiniGameType? MiniGame, Type? PlugInType);
}
