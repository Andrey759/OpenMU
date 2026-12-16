// <copyright file="StartEventChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command which lets a player start a scheduled event right now, e.g. '/event bc'.
/// Mini games open their entrance for one minute only, so the player can start it while
/// standing next to the entrance NPC. An entrance which is already open for longer closes in one minute, too.
/// Invasions and the happy hour start immediately.
/// </summary>
[Guid("3E0C2B7A-5D41-4F8E-9A63-2C7B1E4D8F10")]
[PlugIn]
[Display(Name = "Start event chat command", Description = "Starts a scheduled event now, e.g. '/event bc'. Mini games get a one minute entrance.")]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class StartEventChatCommandPlugIn : IChatCommandPlugIn
{
    /// <summary>
    /// The entering duration of a mini game which is started by this command.
    /// </summary>
    public static readonly TimeSpan EnterDuration = TimeSpan.FromMinutes(1);

    private const string Command = "/event";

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

    private static async ValueTask StartMiniGameAsync(Player player, EventEntry entry, MiniGameType miniGameType)
    {
        var context = player.GameContext;
        var starter = context.PlugInManager.GetStrategy<MiniGameType, IPeriodicMiniGameStartPlugIn>(miniGameType);
        if (starter is null || !starter.IsEnabledOn(context))
        {
            await player.ShowBlueMessageAsync($"{entry.Name} is not available on this server.").ConfigureAwait(false);
            return;
        }

        if (starter.IsEventActive(context))
        {
            // A scheduled run may still be open for minutes: it closes in one minute like a started one.
            var openGames = context.MiniGames.GetRunningMiniGames(miniGameType)
                .Where(game => game is { IsDisposed: false, IsDisposing: false, State: MiniGameState.Open })
                .ToList();
            var shortened = false;
            foreach (var game in openGames)
            {
                shortened |= game.TryShortenEntrance(EnterDuration);
            }

            if (shortened)
            {
                player.Logger.LogInformation("Player {player} shortened the open entrance of {event} by chat command.", player, entry.Name);
            }

            var openUntil = openGames.Select(game => (DateTime?)game.EnterEndsAtUtc).Max();
            var message = openUntil is { } until && until > DateTime.UtcNow
                ? $"{entry.Name} is already open, the entrance closes in {Math.Ceiling((until - DateTime.UtcNow).TotalSeconds)} seconds."
                : $"{entry.Name} is already running. Try again when it is over.";
            await player.ShowBlueMessageAsync(message).ConfigureAwait(false);
            return;
        }

        var durationOverride = starter as IMiniGameEntranceDurationOverride;
        durationOverride?.SetNextEnterDuration(EnterDuration);
        var result = await GameMasterEventActions.StartAsync(context, miniGameType, false, CancellationToken.None).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            durationOverride?.SetNextEnterDuration(null);
            await player.ShowBlueMessageAsync($"{entry.Name} could not be started: {result.Error}").ConfigureAwait(false);
            return;
        }

        player.Logger.LogInformation("Player {player} started {event} by chat command.", player, entry.Name);
        await player.ShowBlueMessageAsync($"{entry.Name} starts now. The entrance closes in 1 minute.").ConfigureAwait(false);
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
