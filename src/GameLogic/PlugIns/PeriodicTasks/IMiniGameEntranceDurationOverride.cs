// <copyright file="IMiniGameEntranceDurationOverride.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

/// <summary>
/// A mini game start which can open the entrance of its next run for a different duration
/// than configured in the mini game definitions.
/// </summary>
public interface IMiniGameEntranceDurationOverride
{
    /// <summary>
    /// Sets the entering duration of the next start. It's consumed by that start.
    /// </summary>
    /// <param name="enterDuration">The entering duration, or <c>null</c> to use the configured one.</param>
    void SetNextEnterDuration(TimeSpan? enterDuration);
}
