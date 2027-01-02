using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The game puts tornadoes in random places and lets them wander, so every machine had its own. The host says where they are, and
    /// those of the guests go there. They still run their own script, which does the rest: what they pull, the sound, the look.
    /// </summary>
    [HarmonyPatch(typeof(Tornado))]
    internal static class TornadoSync
    {
        private const float SendSeconds = 0.15f;
        private const float CatchUpPerSecond = 6f;
        private const float JumpDistance = 15f;

        private sealed class Followed
        {
            internal Tornado Tornado;
            internal Vector3 At;
            internal float Size;
        }

        private static readonly List<Tornado> here = [];
        private static readonly Dictionary<uint, Followed> followed = [];

        /// <summary>Host only.</summary>
        private static readonly List<(uint Id, Tornado Tornado)> named = [];

        private static uint lastId;
        private static float nextSend;
        private static bool hasSentAny;

        private static readonly ISynchronizationService session = Plugin.Services.GetRequiredService<ISynchronizationService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Tornado.Start))]
        public static void Start_Postfix(Tornado __instance)
        {
            if (here.All(t => t != __instance))
            {
                here.Add(__instance);
            }
        }

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            if (here.Count == 0 && !hasSentAny || Time.unscaledTime < nextSend || session.IsServerMode() != true || !session.HasNetplaySessionStarted())
            {
                return;
            }

            nextSend = Time.unscaledTime + SendSeconds;
            here.RemoveAll(t => t == null);
            named.RemoveAll(n => n.Tornado == null);
            foreach (var tornado in here)
            {
                if (named.All(n => n.Tornado != tornado))
                {
                    named.Add((++lastId, tornado));
                }
            }

            hasSentAny = named.Count > 0; // once more when the last one is gone
            Plugin.Services.GetRequiredService<INetTransport>().SendToAllClients(new TornadoesMoved
            {
                Tornadoes = [.. named.Select(n => new TornadoModel { Id = n.Id, Position = Quantizer.Quantize(n.Tornado.transform.position), Size = SizeOf(n.Tornado) })],
            }, NetDelivery.ReliableOrdered);
        }

        private static float SizeOf(Tornado tornado) => tornado.defaultScale.x > 0f ? tornado.transform.localScale.x / tornado.defaultScale.x : 1f;

        /// <summary>Guests.</summary>
        internal static void OnMoved(TornadoesMoved message)
        {
            if (!session.HasNetplaySessionStarted() || session.IsServerMode() != false || EffectManager.Instance == null)
            {
                return;
            }

            here.RemoveAll(t => t == null);
            foreach (var (id, gone) in followed.Where(f => f.Value.Tornado == null || message.Tornadoes.All(t => t.Id != f.Key)).ToList())
            {
                Remove(gone.Tornado);
                followed.Remove(id);
            }

            foreach (var model in message.Tornadoes)
            {
                var at = Quantizer.Dequantize(model.Position);
                if (!followed.TryGetValue(model.Id, out var mine))
                {
                    // One that this game made itself when it heard that there are some, or else a new one.
                    var tornado = here.FirstOrDefault(t => followed.Values.All(f => f.Tornado != t));
                    if (tornado == null)
                    {
                        tornado = UnityEngine.Object.Instantiate(EffectManager.Instance.tornado, at, Quaternion.identity).GetComponent<Tornado>();
                        if (tornado == null)
                        {
                            return;
                        }

                        here.Add(tornado);
                    }

                    followed[model.Id] = mine = new Followed { Tornado = tornado };
                    Plugin.Log.LogInfo($"[tornado] {model.Id} is where the host has it; {followed.Count} here.");
                }

                (mine.At, mine.Size) = (at, model.Size);
            }

            foreach (var extra in here.Where(t => followed.Values.All(f => f.Tornado != t)).ToList())
            {
                Remove(extra);
            }
        }

        private static void Remove(Tornado tornado)
        {
            if (tornado != null)
            {
                here.Remove(tornado);
                UnityEngine.Object.Destroy(tornado.gameObject);
            }
        }

        private static Followed Of(Tornado tornado)
        {
            foreach (var one in followed.Values)
            {
                if (one.Tornado == tornado)
                {
                    return one;
                }
            }

            return null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Tornado.FixedUpdate))]
        public static void FixedUpdate_Postfix(Tornado __instance)
        {
            if (followed.Count == 0 || Of(__instance) is not { } mine)
            {
                return;
            }

            var gap = mine.At - __instance.transform.position;
            if (gap.sqrMagnitude > JumpDistance * JumpDistance)
            {
                __instance.transform.position = mine.At;
                gap = Vector3.zero;
            }

            __instance.rb.velocity = gap * CatchUpPerSecond;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Tornado.Update))]
        public static void Update_Postfix(Tornado __instance)
        {
            if (followed.Count == 0 || Of(__instance) is not { } mine)
            {
                return;
            }

            __instance.stopTime = float.MaxValue; // the host says when it goes
            __instance.transform.localScale = __instance.defaultScale * mine.Size;
            if (__instance.audio != null)
            {
                __instance.audio.volume = __instance.defaultVolume * Mathf.Clamp01(mine.Size);
            }
        }

#if DEBUG
        private static float nextTestReport;

        /// <summary>TB_TORNADO=1, both copies: where each one is, at the same moment.</summary>
        internal static void Report()
        {
            if (Time.unscaledTime >= nextTestReport)
            {
                nextTestReport = Time.unscaledTime + 0.25f;
                var ids = session.IsServerMode() == true ? named : followed.Select(f => (f.Key, f.Value.Tornado)).ToList();
                Plugin.Log.LogInfo($"[tornado-test] {System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} all {here.Count(t => t != null)}:" + string.Concat(ids.Where(n => n.Item2 != null).Select(n =>
                {
                    var at = n.Item2.transform.position;
                    return $" {n.Item1},{at.x:F2},{at.y:F2},{at.z:F2},{SizeOf(n.Item2):F2}";
                })));
            }
        }
#endif

        internal static void Reset()
        {
            here.Clear();
            followed.Clear();
            named.Clear();
            hasSentAny = false;
        }
    }
}
