using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TeamBonk.Configuration;
using System;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Services
{
    /// <summary>Lows, worst frame and hitches, since averages hide stutter. Measures game and mod together.</summary>
    internal static class FrameTimeDiagnostics
    {
        private const float REPORT_INTERVAL_SECONDS = Tunables.DIAGNOSTIC_REPORT_INTERVAL_SECONDS;

        /// <summary>Room for a 10 s window at 400 FPS. Faster frames overwrite the oldest.</summary>
        private const int MAX_SAMPLES = 4096;

        private const float SLOW_FRAME_SECONDS = 1f / 30f;
        private const float HITCH_FRAME_SECONDS = 0.1f;

        private static readonly float[] samples = new float[MAX_SAMPLES];
        private static readonly float[] sorted = new float[MAX_SAMPLES];
        private static int count;
        private static int next;
        private static int pausedFrames;
        private static int downFrames, downHitches;
        private static float downSeconds;

        /// <summary>Of the whole time, not only of the samples that still fit.</summary>
        private static int frames;
        private static float longest;
        private static float seconds;
        private static float pausedSeconds;
        private static int lastGen2;
        private static float lastReportTime = -999f;
        private static float lastFixedTime;
        private static bool primed;

        /// <summary>True when <see cref="Report"/> is due, so its LINQ-built context is gathered once per window.</summary>
        /// <param name="often">Every 10 s instead of once a minute.</param>
        internal static bool Sample(bool often)
        {
            var now = Time.unscaledTime;
            if (!primed)
            {
                Prime(now);
                return false;
            }

            var took = Time.unscaledDeltaTime;
            samples[next] = took;
            longest = Math.Max(longest, took);
            seconds += took;
            frames++;
            if (took > 1f)
            {
                Plugin.Log.LogWarning($"[perf] {DateTime.Now:HH:mm:ss} one frame took {took:F1} s.");
            }

            next = (next + 1) % MAX_SAMPLES;
            if (count < MAX_SAMPLES)
            {
                count++;
            }

            if (MyTime.paused)
            {
                pausedFrames++;
                pausedSeconds += took;
            }
            else if (Patches.PlayerHealthPatches.IsLocalPlayerDown)
            {
                downFrames++;
                downSeconds += took;
                downHitches += took > HITCH_FRAME_SECONDS ? 1 : 0;
            }

            return now - lastReportTime >= (often ? REPORT_INTERVAL_SECONDS : 60f) && count > 0;
        }

        internal static void Report(int trackedEnemies, int projectiles, int players, bool isHost)
        {
            var now = Time.unscaledTime;
            var elapsed = now - lastReportTime;
            if (!primed || count == 0)
            {
                return;
            }

            var total = 0f;
            var slow = 0;
            var hitches = 0;
            for (var i = 0; i < count; i++)
            {
                var dt = samples[i];
                total += dt;
                if (dt > SLOW_FRAME_SECONDS)
                {
                    slow++;
                }

                if (dt > HITCH_FRAME_SECONDS)
                {
                    hitches++;
                }
            }

            Array.Copy(samples, sorted, count);
            Array.Sort(sorted, 0, count);

            var averageFps = count / Math.Max(total, 1e-6f);
            var low1 = 1f / Math.Max(Percentile(0.99f), 1e-6f);
            var low01 = 1f / Math.Max(Percentile(0.999f), 1e-6f);
            var worstMs = sorted[count - 1] * 1000f;
            var gen2 = GC.CollectionCount(2);

            Plugin.Log.LogInfo(
                $"[perf] {DateTime.Now:HH:mm:ss} {averageFps:F0} FPS avg, 1% low {low1:F0}, 0.1% low {low01:F0}, worst {worstMs:F0} ms " +
                $"over {count} frames / {elapsed:F1}s; {slow} frame(s) >33 ms, {hitches} >100 ms; " +
                $"gen2 GC +{gen2 - lastGen2}; {trackedEnemies} enemies, {projectiles} projectiles, {Orbs()} orbs, {players} player(s), " +
                $"{(isHost ? "host" : "client")}, paused {100f * pausedFrames / frames:F0}%, longest of all {longest * 1000f:F0} ms, " +
                $"{(frames - pausedFrames) / Math.Max(seconds - pausedSeconds, 0.001f):F0} FPS playing and {pausedFrames / Math.Max(pausedSeconds, 0.001f):F0} paused, {downFrames / Math.Max(downSeconds, 0.001f):F0} down for {downSeconds:F0} s with {downHitches} >100 ms, stage {MapController.index + 1}, " +
                // Above ~2 at 30 FPS: slow frames are being paid for with extra physics steps, which makes them slower still.
                $"{(Time.fixedTime - lastFixedTime) / Time.fixedDeltaTime / frames:F1} physics steps per frame (step {Time.fixedDeltaTime * 1000f:F0} ms, limit {Time.maximumDeltaTime * 1000f:F0} ms).");

            Prime(now);
        }

        /// <summary>Frame time at a fraction of the sorted window; 0.99 is the 1% slowest edge.</summary>
        private static float Percentile(float fraction)
        {
            var index = (int)Math.Ceiling(fraction * count) - 1;
            return sorted[Math.Clamp(index, 0, count - 1)];
        }

        private static int Orbs() => Plugin.Services.GetRequiredService<IPickupManagerService>().TrackedPickupCount;

        private static void Prime(float now)
        {
            primed = true;
            lastReportTime = now;
            count = 0;
            next = 0;
            pausedFrames = 0;
            frames = 0;
            longest = 0f;
            seconds = 0f;
            pausedSeconds = 0f;
            downFrames = downHitches = 0;
            downSeconds = 0f;
            lastFixedTime = Time.fixedTime;
            lastGen2 = GC.CollectionCount(2);
        }

        internal static void Reset()
        {
            primed = false;
            lastReportTime = -999f;
        }
    }
}
