using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The lamps that take the Ghost King's shield down. The game puts each out after a random time, which every machine rolled for itself, so
    /// the players saw different lamps burning. Now the host's do, and a guest follows. Read every frame rather than patched: whether the
    /// game's own calls to <c>Complete</c> and <c>Deactivate</c> can be caught is not known.
    /// </summary>
    internal static class BossLamps
    {
        /// <summary>Far above what the host counts up to. A guest used to continue from its own last id, which need not be the host's.</summary>
        private const uint FirstId = 4_000_000_000;

        private static bool[] wasOn = [];

        private static ISynchronizationService Session => Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static INetTransport Transport => Plugin.Services.GetRequiredService<INetTransport>();
        private static ISpawnedObjectManagerService Objects => Plugin.Services.GetRequiredService<ISpawnedObjectManagerService>();

        /// <summary>On every machine as the fight begins. The room is part of the scene, so the order is the same for all.</summary>
        internal static void Register(GraveyardBossRoom room)
        {
            wasOn = new bool[room.lamps.Length];
            for (var i = 0; i < room.lamps.Length; i++)
            {
                Register(FirstId + (uint)i, room.lamps[i].gameObject);
            }

            Register(FirstId + (uint)room.lamps.Length, room.interactableGhostBossLeave.gameObject);
        }

        private static void Register(uint id, GameObject thing)
        {
            Objects.SetSpawnedObject(id, thing);
            DynamicData.For(thing).Set("netplayId", (uint?)id);
        }

        internal static void Tick(GraveyardBossRoom room)
        {
            if (!room.isFightingBoss || !Session.HasNetplaySessionStarted() || room.lamps.Length != wasOn.Length)
            {
                return;
            }

            var isHost = Session.IsServerMode() ?? false;
            for (var i = 0; i < wasOn.Length; i++)
            {
                var lamp = room.lamps[i];
                if (!isHost)
                {
                    lamp.timeToDeactivate = float.MaxValue; // the host says when
                }

                if (lamp.isTurnedOn == wasOn[i])
                {
                    continue;
                }

                wasOn[i] = lamp.isTurnedOn;
                Plugin.Log.LogDebug($"[lamps] {i} {(wasOn[i] ? "on" : "out")} here; {room.lampCount} burning.");
                var state = new BossLampState { LampNetplayId = FirstId + (uint)i, IsOn = wasOn[i] };
                if (isHost)
                {
                    Transport.SendToAllClients(state, NetDelivery.ReliableOrdered);
                }
                else if (state.IsOn)
                {
                    Transport.SendToHost(state, NetDelivery.ReliableOrdered);
                }
            }
        }

        internal static void OnState(BossLampState state)
        {
            var isHost = Session.IsServerMode() ?? false;
            var index = (long)state.LampNetplayId - FirstId;
            var thing = Objects.GetSpawnedObject(state.LampNetplayId);
            var lamp = thing == null ? null : thing.GetComponent<BossLamp>();
            if (lamp == null || index < 0 || index >= wasOn.Length || lamp.isTurnedOn == state.IsOn || (isHost && !state.IsOn))
            {
                return;
            }

            if (isHost && !lamp.charging)
            {
                // Nobody stands in it here: the guest's goes out again.
                Transport.SendToAllClients(new BossLampState { LampNetplayId = state.LampNetplayId, IsOn = false }, NetDelivery.ReliableOrdered);
                return;
            }

            using (Plugin.SuppressOutbound())
            {
                if (state.IsOn)
                {
                    lamp.Complete();
                }
                else
                {
                    lamp.Deactivate();
                }
            }

            if (!isHost)
            {
                wasOn[index] = lamp.isTurnedOn; // not news for the host
                Plugin.Log.LogDebug($"[lamps] {index} {(state.IsOn ? "on" : "out")} from the host.");
            }
        }
    }
}
