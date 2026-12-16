// <copyright file="AutoPickupRules.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.AutoPickup;

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

/// <summary>
/// The rules of the auto pickup ('/pick') of a character: a drop is picked up, if it matches at least one rule.
/// They are stored as text in <see cref="Character.AutoPickupFilter"/>, the rules separated by '|',
/// e.g. "zen | jewel | box | exc2 my", in the same words as they are typed in the chat.
/// </summary>
public sealed class AutoPickupRules
{
    /// <summary>
    /// The rules of a character which never changed them.
    /// </summary>
    public const string DefaultText = "zen | jewel | box | anc | quest | \"Flame of Condor\"";

    /// <summary>
    /// The maximum number of rules, so that the list fits into a few chat messages.
    /// </summary>
    public const int MaximumRules = 20;

    private const char Separator = '|';

    /// <summary>
    /// The maximum number of cached parsed rule lists; one per character with own rules is enough.
    /// </summary>
    private const int MaximumCachedTexts = 100;

    private static readonly ConcurrentDictionary<string, AutoPickupRules> Cache = new();

    private AutoPickupRules(IReadOnlyList<AutoPickupRule> rules)
    {
        this.Rules = rules;
    }

    /// <summary>
    /// Gets the rules.
    /// </summary>
    public IReadOnlyList<AutoPickupRule> Rules { get; }

    /// <summary>
    /// Gets the rules of the character. They are parsed only once per text.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>The rules.</returns>
    public static AutoPickupRules Of(Character character)
    {
        var text = character.AutoPickupFilter ?? DefaultText;
        if (Cache.TryGetValue(text, out var rules))
        {
            return rules;
        }

        if (Cache.Count >= MaximumCachedTexts)
        {
            Cache.Clear();
        }

        return Cache.GetOrAdd(text, Parse);
    }

    /// <summary>
    /// Parses the rules from a text, the rules separated by '|', e.g. "zen | jewel | exc2 my".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="rules">The parsed rules.</param>
    /// <param name="error">The error, if the text contains an invalid rule.</param>
    /// <returns><c>True</c>, if all rules of the text are valid; Otherwise, <c>false</c>.</returns>
    public static bool TryParse(string text, [NotNullWhen(true)] out IReadOnlyList<AutoPickupRule>? rules, [NotNullWhen(false)] out string? error)
    {
        var list = new List<AutoPickupRule>();
        foreach (var part in text.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!AutoPickupRule.TryParse(part, out var rule, out error))
            {
                rules = null;
                return false;
            }

            list.Add(rule);
        }

        rules = list;
        error = null;
        return true;
    }

    /// <summary>
    /// Formats the rules as text, the way they are stored and shown.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <returns>The text, e.g. "zen | jewel | exc2 my".</returns>
    public static string Format(IEnumerable<AutoPickupRule> rules)
    {
        return string.Join($" {Separator} ", rules.Select(r => r.Text));
    }

    /// <summary>
    /// Determines whether the drop matches at least one rule.
    /// </summary>
    /// <param name="player">The player who picks up the drop.</param>
    /// <param name="drop">The drop.</param>
    /// <returns><c>True</c>, if the drop matches a rule; Otherwise, <c>false</c>.</returns>
    public bool Matches(Player player, ILocateable drop)
    {
        foreach (var rule in this.Rules)
        {
            if (rule.Matches(player, drop))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Parses the stored text. It was validated when the rules were added; a rule which is invalid anyway
    /// (e.g. edited in the database) is skipped, the others still work.
    /// </summary>
    private static AutoPickupRules Parse(string text)
    {
        var rules = new List<AutoPickupRule>();
        foreach (var part in text.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (AutoPickupRule.TryParse(part, out var rule, out _))
            {
                rules.Add(rule);
            }
        }

        return new AutoPickupRules(rules);
    }
}
