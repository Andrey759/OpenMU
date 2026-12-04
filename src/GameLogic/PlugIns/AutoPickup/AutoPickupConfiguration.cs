// <copyright file="AutoPickupConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;

/// <summary>
/// The configuration of the <see cref="AutoPickupPlugIn"/>.
/// </summary>
public class AutoPickupConfiguration
{
    /// <summary>
    /// Gets or sets the maximum distance in tiles between the player and a drop which is picked up.
    /// The default is the range of the Evil Spirit skill.
    /// </summary>
    [Display(Name = "Radius", Description = "The maximum distance in tiles between the player and a drop which is picked up, when the delay is over.")]
    public int Radius { get; set; } = 7;

    /// <summary>
    /// Gets or sets how long a drop lies on the ground before it's picked up, so that the player sees it.
    /// </summary>
    [Display(Name = "Delay (ms)", Description = "How long a drop lies on the ground before it's picked up, in milliseconds, so that the player sees it.")]
    public int DelayMilliseconds { get; set; } = 500;
}
