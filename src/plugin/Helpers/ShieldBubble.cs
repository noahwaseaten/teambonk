using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The bubble of the game's own Shield power-up around everybody whom <see cref="Protection"/> keeps from harm. The own one flickers
    /// before it ends. Teammates hear of it through the stats, because older versions pass over a key that they don't know.
    /// </summary>
    internal static class ShieldBubble
    {
        private const float GrowSeconds = 0.2f;
        private const float Room = 1.25f; // as many times as high as the player
        private const float FlickerSeconds = 1.2f;
        private const float FlickersPerSecond = 5f;

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IPlayerStatsSyncService stats = Plugin.Services.GetService<IPlayerStatsSyncService>();

        private static readonly Dictionary<uint, (MeshRenderer Ball, float Since)> bubbles = [];
        private static MeshRenderer model;
        private static bool wasProtected;
#if DEBUG
        private static readonly HashSet<(uint, float)> shot = [];
#endif

        internal static void Tick()
        {
            if (Protection.IsShown != wasProtected)
            {
                wasProtected = Protection.IsShown;
                stats.SendIfChanged(); // a moment of it can be over before the next regular time
            }

            foreach (var player in playerManagerService.GetAllPlayersAliveNonAlloc())
            {
                var isMine = playerManagerService.IsLocalConnectionId(player.ConnectionId);
                if (isMine ? Protection.IsShown : stats.GetRemoteStat(player.ConnectionId, PlayerStatsSyncService.ProtectedKey) > 0f)
                {
                    Show(player.ConnectionId, isMine);
                }
                else
                {
                    Remove(player.ConnectionId);
                }
            }
        }

        private static void Show(uint id, bool isMine)
        {
            if (!bubbles.TryGetValue(id, out var bubble) || bubble.Ball == null)
            {
                var ball = Make(isMine ? GameManager.Instance?.player?.playerRenderer : playerManagerService.GetNetPlayerByNetplayId(id)?.Model?.GetComponent<PlayerRenderer>());
                if (ball == null)
                {
                    return;
                }

                bubbles[id] = bubble = (ball, Time.unscaledTime);
            }

#if DEBUG
            if (Time.unscaledTime - bubble.Since > 1f && shot.Add((id, bubble.Since)))
            {
                Scripts.Bot.OwnShot.Take($"bubble-{(isMine ? "own" : "mate")}-{id}-{shot.Count}");
            }
#endif

            // Out a little too far and back, like the game's own things that pop up.
            var grown = Mathf.Clamp01((Time.unscaledTime - bubble.Since) / GrowSeconds);
            bubble.Ball.transform.parent.localScale = Vector3.one * (grown + (0.35f * Mathf.Sin(grown * Mathf.PI)));
            bubble.Ball.enabled = !isMine || Protection.SecondsLeft > FlickerSeconds || Time.time * FlickersPerSecond % 1f < 0.6f;
        }

        private static MeshRenderer Make(PlayerRenderer player)
        {
            if (model == null)
            {
                var parts = Il2CppFindHelper.RuntimeGetComponentsInChildren<MeshRenderer>(EffectManager.Instance.shieldPickup, true);
#if DEBUG
                foreach (var part in parts)
                {
                    Plugin.Log.LogInfo($"[bubble] the pickup's {part.gameObject.name}: mesh {part.GetComponent<MeshFilter>()?.sharedMesh?.name}, material {part.sharedMaterial?.name} {part.sharedMaterial?.shader.name}, scale {part.transform.lossyScale}.");
                }
#endif
                model = parts.FirstOrDefault(p => p.sharedMaterial != null && p.GetComponent<MeshFilter>()?.sharedMesh != null);
            }

            if (model == null || player == null || player.renderer == null)
            {
                return null;
            }

            var body = player.renderer.bounds;
            var holder = new GameObject("TeamBonkProtected").transform;
            holder.SetParent(player.transform, false);
            holder.position = body.center;

            var ball = new GameObject("Bubble");
            ball.transform.SetParent(holder, false);
            var mesh = model.GetComponent<MeshFilter>().sharedMesh;
            ball.AddComponent<MeshFilter>().sharedMesh = mesh;
            var across = Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y) * player.transform.lossyScale.y;
            ball.transform.localScale = Vector3.one * (body.size.y * Room / Mathf.Max(0.01f, across));
            var renderer = ball.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = model.sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
#if DEBUG
            Plugin.Log.LogInfo($"[bubble] around {player.transform.name}: body {body.size}, mesh {mesh.name} {mesh.bounds.size}, material {renderer.sharedMaterial.name}, shader {renderer.sharedMaterial.shader.name}.");
#endif
            return renderer;
        }

        private static void Remove(uint id)
        {
            if (bubbles.Remove(id, out var bubble) && bubble.Ball != null)
            {
                Object.Destroy(bubble.Ball.transform.parent.gameObject);
            }
        }

        internal static void Reset()
        {
            foreach (var id in bubbles.Keys.ToList())
            {
                Remove(id);
            }

            wasProtected = false;
        }
    }
}
