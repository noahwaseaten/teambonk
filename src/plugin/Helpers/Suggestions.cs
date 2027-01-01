using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>What guests would like to have changed in the options. The host has those of everyone, a guest only their own.</summary>
    internal static class Suggestions
    {
        /// <summary>After a no, before the same can be asked again.</summary>
        private const float QuietSeconds = 30f;

        internal readonly record struct Suggestion(uint Player, int Rule, bool On);

        private static readonly List<Suggestion> open = [];
        private static readonly Dictionary<int, float> declinedAt = [];

        private static INetTransport Transport => Plugin.Services.GetRequiredService<INetTransport>();

        /// <summary>Set by an answer, until the lobby has shown it.</summary>
        internal static Suggestion? Declined { get; set; }

        internal static IReadOnlyList<Suggestion> Open => open;

        internal static bool IsAsked(int rule) => open.Any(s => s.Rule == rule);

        internal static bool IsDeclined(int rule) => declinedAt.TryGetValue(rule, out var at) && Time.unscaledTime < at + QuietSeconds;

        /// <summary>Guest: asks, or takes it back.</summary>
        internal static void Toggle(uint me, int rule, bool on)
        {
            var isAsked = IsAsked(rule);
            open.RemoveAll(s => s.Rule == rule);
            if (!isAsked)
            {
                open.Add(new(me, rule, on));
            }

            Transport.SendToHost(new RuleSuggested { OwnerId = me, Rule = (byte)rule, On = on, Step = isAsked ? SuggestionStep.TakeBack : SuggestionStep.Ask }, NetDelivery.ReliableOrdered);
        }

        /// <summary>Host: no to everyone who asked for this.</summary>
        internal static void Decline(int rule)
        {
            foreach (var suggestion in open.Where(s => s.Rule == rule).ToList())
            {
                Transport.SendToAllClients(new RuleSuggested { OwnerId = suggestion.Player, Rule = (byte)rule, On = suggestion.On, Step = SuggestionStep.Decline }, NetDelivery.ReliableOrdered);
                open.Remove(suggestion);
            }
        }

        /// <summary>Host.</summary>
        internal static void OnAsked(RuleSuggested message)
        {
            open.RemoveAll(s => s.Player == message.OwnerId && s.Rule == message.Rule);
            if (message.Step == SuggestionStep.Ask)
            {
                open.Add(new(message.OwnerId, message.Rule, message.On));
            }
        }

        /// <summary>Guest.</summary>
        internal static void OnAnswered(RuleSuggested message)
        {
            if (message.Step == SuggestionStep.Decline && Plugin.Services.GetRequiredService<IPlayerManagerService>().IsLocalConnectionId(message.OwnerId)
                && open.RemoveAll(s => s.Rule == message.Rule) > 0)
            {
                declinedAt[message.Rule] = Time.unscaledTime;
                Declined = new(message.OwnerId, message.Rule, message.On);
            }
        }

        /// <summary>Takes out what does not matter any more, and returns it.</summary>
        internal static List<Suggestion> Settle(System.Func<Suggestion, bool> isSettled)
        {
            var settled = open.Where(isSettled).ToList();
            open.RemoveAll(settled.Contains);
            return settled;
        }

        internal static void Reset()
        {
            open.Clear();
            declinedAt.Clear();
            Declined = null;
        }
    }
}
