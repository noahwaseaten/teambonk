using System;
using System.Collections.Generic;
using Assets.Scripts.Actors.Enemies;
using TeamBonk.Configuration;
using TeamBonk.Patches;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// OB-30: guests update far enemies less often, but do not hide them (the cutoff was visible). Asked several times per frame
    /// for every enemy, so how far away it is gets measured only now and then.
    /// </summary>
    public class DistanceThrottler
    {
        private const long MeasureMs = 250;
        private const long MediumIntervalMs = (long)(Tunables.MEDIUM_DISTANCE_UPDATE_INTERVAL_SECONDS * 1000f);

        private sealed class State
        {
            public long MeasuredAt = -MeasureMs;
            public long UpdatedAt = -MediumIntervalMs;
            public bool IsBoss;
            public DistanceToPlayer Distance;
        }

        private readonly Dictionary<IntPtr, State> states = [];

        public bool ShouldUpdate(Enemy enemy) => ShouldUpdate(enemy.NativePointer());

        /// <summary>By address, so that .NET needs an object for the enemy only when it is measured.</summary>
        public bool ShouldUpdate(IntPtr pointer)
        {
            if (!states.TryGetValue(pointer, out var state))
            {
                states[pointer] = state = new State();
            }

            var now = Environment.TickCount64;
            if (now - state.MeasuredAt >= MeasureMs)
            {
                var enemy = NativeGate.Wrapper<Enemy>.Of(pointer);
                state.MeasuredAt = now;
                state.IsBoss = enemy.IsBoss() || enemy.IsStageBoss() || enemy.IsFinalBoss();
                state.Distance = Plugin.GetDistanceToPlayer(enemy.transform.position);
            }

            if (state.IsBoss || state.Distance == DistanceToPlayer.Close)
            {
                return true;
            }

            if (state.Distance == DistanceToPlayer.Far || now - state.UpdatedAt < MediumIntervalMs)
            {
                return false;
            }

            state.UpdatedAt = now;
            return true;
        }

        public void Cleanup(Enemy enemy) => states.Remove(enemy.NativePointer());

        public void ClearAll() => states.Clear();
    }
}
