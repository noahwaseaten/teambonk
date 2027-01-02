using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Objects.Pooling;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Configuration;
using TeamBonk.Extensions;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The Team Bonk: everybody's kills fill one circle. When it is full one of the team starts it, the others have five seconds to join,
    /// also those who are down, and then a hammer comes down on each of them. Who joined while down is back up, and everybody who joined
    /// is healed and gets a Rage. All XP flies to the team, and for a few seconds every enemy takes more damage from everyone. The game goes on meanwhile. The host counts and hits; every machine shows it. The numbers are in <see cref="BonkMeter"/>.
    /// </summary>
    internal static class BigBonk
    {
        /// <summary>In the damage list of the end screen.</summary>
        internal const string Source = "Team Bonk";

        internal const string BannerId = "bonk";
        private const string WeakBannerId = "bonk-weak";
        private const float CircleSize = 92f;
        private const float HoldSeconds = 0.5f;
        private const float WindUpSeconds = 0.45f;
        private const float SlamSeconds = 0.1f;
        private const float RestSeconds = 0.45f;
        private const float WaveMetresPerSecond = 60f;
        private const float FlashSeconds = 0.35f;
        private const float Knockback = 25f;
        private const float FreezeSeconds = 3f;
        private const int MostHitsPerFrame = 20;

        private static readonly IPlayerManagerService players = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ISynchronizationService session = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ILobbySettingsService lobbySettings = Plugin.Services.GetService<ILobbySettingsService>();
        private static readonly IPlayerStatsSyncService stats = Plugin.Services.GetService<IPlayerStatsSyncService>();
        private static readonly IEnemyManagerService enemies = Plugin.Services.GetService<IEnemyManagerService>();
        private static readonly INetTransport transport = Plugin.Services.GetService<INetTransport>();

        private static readonly BonkMeter meter = new();
        private static BonkState call;
        private static bool isHitting, wasReady, isToldLater, hasTold, hasReminded;
        private static float weakFor;
        private static float heldFor = -1f;

        private static RectTransform circle;
        private static Image ring;
        private static RectTransform cap;
        private static TextMeshProUGUI key;
        private static float findCircleAt;

        /// <summary>For the team quests.</summary>
        internal static int Landed { get; private set; }
        internal static bool HadEveryone { get; private set; }

        /// <summary>In steps, because every change is sent.</summary>
        internal static float OwnCharge => IsHost ? Mathf.Floor(meter.Charge * 50f) / 50f : 0f;

        private static bool IsHost => session.IsServerMode() == true;
        private static bool IsOn => session.HasNetplaySessionStarted() && !players.IsAlone && lobbySettings.TeamBonk;
        private static uint Me => players.GetLocalPlayer().ConnectionId;

        private static float heardCharge;
        private static int heardInFrame = -1;

        private static float Charge
        {
            get
            {
                if (IsHost)
                {
                    return meter.Charge;
                }

                if (Time.frameCount - heardInFrame is < 0 or > 5) // it comes in steps, and asking goes through the whole team
                {
                    heardInFrame = Time.frameCount;
                    heardCharge = players.GetAllPlayersExceptLocal().Select(p => stats.GetRemoteStat(p.ConnectionId, PlayerStatsSyncService.BonkKey) ?? 0f).DefaultIfEmpty(0f).Max();
                }

                return heardCharge;
            }
        }

        /// <summary>Host only: what every hit on an enemy is multiplied with.</summary>
        internal static float DamageFactor => weakFor > 0f && !isHitting ? BonkMeter.WeakFactor : 1f;

        /// <summary>A teammate started it, and it takes only seconds: nothing else is said meanwhile.</summary>
        internal static bool IsCalling => call != null && !MyTime.paused;

        internal static Texture Icon => DataManager.Instance.GetItem(EItem.Bonker).GetIcon();

        /// <summary>Host only.</summary>
        internal static void OnKill(Enemy enemy)
        {
            if (!isHitting && call == null)
            {
                meter.OnKill(enemy.IsElite() || enemy.IsBoss());
            }
        }

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            if (!IsOn || GameManager.Instance == null || GameManager.Instance.player == null)
            {
                Hide();
                return;
            }

            if (IsHost && !MyTime.paused)
            {
                TickHost();
            }

            if (call != null && !MyTime.paused)
            {
                call.SecondsLeft -= IsHost ? 0f : Time.unscaledDeltaTime;
                if (call.SecondsLeft < -3f) // the host went silent
                {
                    StopCall();
                }
                else
                {
                    ShowCall();
                }
            }

            if (weakFor > 0f && !MyTime.paused)
            {
                weakFor -= Time.deltaTime;
                ShowWeak();
            }

            var isReady = Charge >= 1f && call == null && !isHitting;
            isToldLater = isReady && !hasTold && (isToldLater || !wasReady);
            if (isToldLater && Banner.Shown == null) // whatever else is being said comes first. Once per run, then the circle says enough
            {
                hasTold = true;
                MenuKit.PlaySelectSfx();
                Banner.ShowNews(new Banner.Message
                {
                    Title = "Team Bonk is ready", Colour = MenuKit.Yellow, Picture = Icon, Key = KeyName, Detail = "Save it for a boss, or for when somebody is down",
                }, 4f);
            }

            wasReady = isReady;
            var canPress = call == null ? isReady : !call.Joined.Contains(Me);
            ShowCircle(isReady);
            if (canPress && IsPressed())
            {
                MenuKit.PlaySelectSfx();
                var press = new BonkPressed { OwnerId = Me };
                if (IsHost)
                {
                    OnPressed(press);
                }
                else
                {
                    transport.SendToHost(press, NetDelivery.ReliableOrdered);
                }
            }
        }

        private static void TickHost()
        {
            var was = meter.IsReady;
            meter.Tick(Time.deltaTime, players.GetAllPlayers().Count());
            if (meter.IsReady && !was)
            {
                stats.SendIfChanged(); // for all at once
            }

            if (call == null)
            {
                return;
            }

            call.SecondsLeft -= Time.unscaledDeltaTime;
            call.HasEveryone = Here().All(call.Joined.Contains);
            if (call.SecondsLeft <= 0f || call.HasEveryone)
            {
                Land();
            }
        }

        /// <summary>Everybody who could join. Who is down can still swing.</summary>
        private static IEnumerable<uint> Here() => players.GetAllPlayers().Select(p => p.ConnectionId).Where(id => !transport.IsSuspended(id) && !TeamBreak.IsAway(id));

        /// <summary>Host only.</summary>
        internal static void OnPressed(BonkPressed press)
        {
            if (!IsOn || isHitting || players.GetPlayer(press.OwnerId) == null || (call == null ? !meter.IsReady : call.Joined.Contains(press.OwnerId)))
            {
                return;
            }

            call ??= new BonkState { SecondsLeft = BonkMeter.CallSeconds };
            call.Joined = [.. call.Joined, press.OwnerId];
            transport.SendToAllClients(call, NetDelivery.ReliableOrdered);
            if (call.Joined.Length == 1 && press.OwnerId != Me)
            {
                MenuKit.PlayNoticeSfx();
            }

            Plugin.Log.LogInfo($"[bonk] {press.OwnerId} {(call.Joined.Length == 1 ? "starts it" : "joins")}.");
        }

        private static void Land()
        {
            var landing = call;
            var places = landing.Joined.Select(id => (Id: id, At: PlaceOf(id))).Where(p => p.At != null).ToList();
            meter.Empty();
            landing.Joined = places.Select(p => p.Id).ToArray();
            landing.Places = places.Select(p => p.At.Value.ToNumericsVector3()).ToArray();
            if (places.Count == 0) // all of them left in these four seconds
            {
                landing.SecondsLeft = -10f; // the others give up too
            }

            transport.SendToAllClients(landing, NetDelivery.ReliableOrdered);
            stats.SendIfChanged();
            OnState(landing);
        }

        /// <summary>Whoever is down strikes at their grave.</summary>
        private static Vector3? PlaceOf(uint id)
        {
            var grave = InteractableReviver.Of(id);
            var body = grave != null ? grave.transform : players.IsLocalConnectionId(id) ? GameManager.Instance.player.transform : players.GetNetPlayerByNetplayId(id)?.Model?.transform;
            return body == null ? null : body.position;
        }

        /// <summary>On every machine.</summary>
        internal static void OnState(BonkState state)
        {
            if (GameManager.Instance == null || state.Joined == null)
            {
                return;
            }

            if (state.Places is not { Length: > 0 } || state.Places.Length != state.Joined.Length)
            {
                if (call == null && !state.Joined.Contains(Me))
                {
                    MenuKit.PlayNoticeSfx(); // a teammate started it
                }

                call = state;
                return;
            }

            StopCall();
            Landed++;
            HadEveryone |= state.HasEveryone;
            CoroutineRunner.Instance.Run(Strike(state));
        }

        private static IEnumerator Strike(BonkState state)
        {
            isHitting = true;
            var places = state.Places.Select(p => p.ToUnityVector3()).ToArray();
            var hammers = places.Select(at => new Hammer(at)).ToList();
            RectTransform flash = null;
            Plugin.Log.LogInfo($"[bonk] {places.Length} joined.");
            try
            {
                for (var t = 0f; t < WindUpSeconds + SlamSeconds; t += MyTime.paused ? 0f : Time.unscaledDeltaTime)
                {
                    hammers.ForEach(h => h.Tick(t));
                    yield return null;
                }

                var radius = BonkMeter.Radius(places.Length);
                weakFor = BonkMeter.WeakSeconds;
                foreach (var at in places)
                {
                    Bang(at);
                    CoroutineRunner.Instance.Run(Waves(at, radius));
                }

                if (IsHost && session.HasNetplaySessionStarted())
                {
                    CoroutineRunner.Instance.Run(Hit(state.Joined, places, radius));
                    PickupManager.Instance.PickupAllXp();
                    foreach (var id in state.Joined)
                    {
                        InteractableReviver.BringBack(id);
                    }
                }

                flash = MenuKit.Box(UiManager.Instance.encounterWindows.transform.parent, "TeamBonkFlash", 0f, 0f, 0f, 0f, Color.clear);
                flash.SetAsFirstSibling();
                (flash.anchorMin, flash.anchorMax, flash.sizeDelta, flash.anchoredPosition) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var light = flash.GetComponent<RawImage>();
                for (var t = 0f; t < RestSeconds; t += Time.unscaledDeltaTime)
                {
                    hammers.ForEach(h => h.Tick(WindUpSeconds + SlamSeconds + t));
                    var left = 1f - Mathf.Clamp01(t / FlashSeconds);
                    light.color = new Color(1f, 0.97f, 0.85f, 0.35f * left * left);
                    yield return null;
                }

                if (session.HasNetplaySessionStarted())
                {
                    session.Enrage(state.Joined); // now, so that those who were down are up again on every machine
                    var me = GameManager.Instance.player;
                    if (state.Joined.Any(players.IsLocalConnectionId) && !me.IsDead())
                    {
                        me.inventory.playerHealth.Heal(me.inventory.playerHealth.maxHp, false);
                    }
                }
            }
            finally
            {
                if (flash != null)
                {
                    UnityEngine.Object.Destroy(flash.gameObject);
                }

                hammers.ForEach(h => h.Remove());
                isHitting = false;
            }
        }

        /// <summary>The game's explosion, three times and each time wider. Each one shakes the camera.</summary>
        private static IEnumerator Waves(Vector3 at, float radius)
        {
            foreach (var share in new[] { 0.4f, 0.7f, 1f })
            {
                if (GameManager.Instance == null || EffectManager.Instance == null)
                {
                    yield break; // the stage ended
                }

                var wave = UnityEngine.Object.Instantiate(EffectManager.Instance.lanternExplosion, at, Quaternion.identity);
                wave.GetComponent<LanternExplosion>()?.SetRadius(radius * share);
                wave.SetActive(true);
                UnityEngine.Object.Destroy(wave, 5f);
                yield return new WaitForSeconds(0.13f);
            }
        }

        /// <summary>The game's own bonk.</summary>
        private static void Bang(Vector3 at)
        {
            try
            {
                var bonk = UnityEngine.Object.Instantiate(PoolManager.Instance.bonkFx, at + Vector3.up, Quaternion.identity);
                bonk.transform.localScale *= 5f;
                bonk.SetActive(true);
                UnityEngine.Object.Destroy(bonk, 5f);
                EffectManager.Instance.PopupText("BONK!", MyColorUtility.bonkColor, at + (Vector3.up * 4f), 14);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[bonk] no effect: {ex}"); // the hit matters more
            }
        }

        /// <summary>Host only: outwards like the wave, and not all in one frame.</summary>
        private static IEnumerator Hit(uint[] who, Vector3[] places, float radius)
        {
            var targets = new List<(uint Id, float Metres, uint By)>();
            foreach (var (id, enemy) in enemies.GetAllRegisteredEnemies())
            {
                if (enemy == null || enemy.IsDead())
                {
                    continue;
                }

                var at = enemy.transform.position;
                var nearest = Enumerable.Range(0, places.Length).OrderBy(i => (places[i] - at).sqrMagnitude).First();
                var metres = Vector3.Distance(places[nearest], at);
                if (metres <= radius)
                {
                    targets.Add((id, metres, who[nearest]));
                }
            }

            targets.Sort((a, b) => a.Metres.CompareTo(b.Metres));
            var (next, reached) = (0, 0f);
            while (next < targets.Count && session.HasNetplaySessionStarted())
            {
                if (!MyTime.paused) // nothing takes damage then
                {
                    reached += WaveMetresPerSecond * Time.deltaTime;
                    for (var n = 0; n < MostHitsPerFrame && next < targets.Count && targets[next].Metres <= reached; n++, next++)
                    {
                        var (id, _, by) = targets[next];
                        var enemy = enemies.GetEnemyById(id);
                        if (enemy != null && !enemy.IsDead())
                        {
                            var (isElite, isBoss) = (enemy.IsElite(), (enemy.enemyFlag & EEnemyFlag.AnyBoss) != 0);
                            isHitting = true; // what it kills does not fill the next one
                            session.HitEnemy(id, by, Source, (enemy.maxHp * BonkMeter.Share(places.Length, isElite, isBoss)) + 1f, Knockback);
                            if (!enemy.IsDead() && !enemy.IsFinalBoss()) // that one's fight runs on a clock of its own
                            {
                                enemy.AddDebuff(EDebuff.Freeze, new DamageContainer(0f, Source), FreezeSeconds);
                            }

                            isHitting = false;
                        }
                    }
                }

                yield return null;
            }

            Plugin.Log.LogInfo($"[bonk] {places.Length} joined: {next} enemies hit within {radius:F0} m.");
        }

        private static bool IsPressed()
        {
#if DEBUG
            if (TestPress)
            {
                TestPress = false;
                return true;
            }
#endif
            if (Input.GetKeyDown(ModConfig.TeamBonkKey.Value) && (TeamVote.IsPlaying() || Ping.IsWatching()))
            {
                return true;
            }

            // A controller has no button to spare: the interact button, held with nothing in reach.
            var isFree = TeamVote.UsesInteract && !TeamVote.IsOpen && !ChoicePrompt.IsShown && (TeamVote.IsButtonFree() || Ping.IsWatching());
            if (!isFree || !MyInputManager.GetButton(MyInputManager.Interact))
            {
                heldFor = isFree ? 0f : -1f; // the press that opened a chest is none for this
                return false;
            }

            if (heldFor < 0f)
            {
                return false;
            }

            var before = heldFor;
            heldFor += Time.unscaledDeltaTime;
            return before < HoldSeconds && heldFor >= HoldSeconds;
        }

        private static string KeyName => MyInputManager.IsUsingController() ? $"Hold {MenuKit.ButtonName(MyInputManager.Interact, "A")}" : ModConfig.TeamBonkKey.Value.ToString();

        private static void ShowWeak()
        {
            if (weakFor <= 0f)
            {
                Banner.Clear(WeakBannerId);
            }
            else if (!isHitting && call == null && (Banner.Shown is null or WeakBannerId))
            {
                Banner.Show(WeakBannerId, new Banner.Message
                {
                    Title = $"Enemies take {(BonkMeter.WeakFactor - 1f) * 100f:F0}% more damage", Colour = MenuKit.Yellow, Picture = Icon,
                    TimeLeft = weakFor / BonkMeter.WeakSeconds, At = Banner.Place.Low,
                });
            }
        }

        private static void ShowCall()
        {
            var everyone = Here().OrderBy(id => id).ToArray();
            var hasJoined = call.Joined.Contains(Me);
            if (!hasJoined && !hasReminded && call.SecondsLeft < BonkMeter.CallSeconds / 2f)
            {
                hasReminded = true;
                MenuKit.PlayNoticeSfx();
            }

            Banner.Show(BannerId, new Banner.Message
            {
                Title = hasJoined ? "Team Bonk!" : $"{Banner.Names(call.Joined[..1])} started a Team Bonk!",
                Colour = MenuKit.Yellow,
                Key = hasJoined ? null : KeyName,
                Detail = hasJoined ? $"{call.Joined.Length} of {everyone.Length} joined" : "Join in",
                Players = everyone,
                Dimmed = everyone.Where(id => !call.Joined.Contains(id)).ToArray(),
                TimeLeft = call.SecondsLeft / BonkMeter.CallSeconds,
                At = hasJoined || !TeamVote.IsPlaying() ? Banner.Place.Low : Banner.Place.Middle, // not over what somebody is choosing from
                Size = hasJoined ? 1f : 1.5f,
                Pulses = !hasJoined,
            });
        }

        // ---------------------------------------------------------------- the circle in the corner

        private static void ShowCircle(bool isReady)
        {
            if (circle == null && !MakeCircle())
            {
                return;
            }

            circle.gameObject.SetActive(true);
            var share = call != null ? 1f : isHitting ? 0f : Charge;
            ring.fillAmount = Mathf.MoveTowards(ring.fillAmount, share, Time.unscaledDeltaTime * (share < ring.fillAmount ? 4f : 0.5f));
            ring.color = isReady || call != null ? MenuKit.Yellow : Color.white;
            circle.localScale = Vector3.one * (isReady ? 1.2f + (0.08f * Mathf.Sin(Time.unscaledTime * 5f)) : 1f);
            cap.gameObject.SetActive(isReady);
            if (isReady && key.text != KeyName)
            {
                var width = MenuKit.SetKey(cap, key, KeyName, 26f);
                cap.anchoredPosition = new Vector2(-width / 2f, -(CircleSize / 2f) + 4f);
            }
        }

        private static bool MakeCircle()
        {
            if (Time.unscaledTime < findCircleAt || UiManager.Instance == null)
            {
                return false;
            }

            findCircleAt = Time.unscaledTime + 2f; // the search goes through the whole map
            ShrineParts.Find();
            circle = new GameObject("TeamBonkBonk").AddComponent<RectTransform>();
            circle.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
            circle.SetAsFirstSibling(); // under windows
            circle.anchorMin = circle.anchorMax = new Vector2(1f, 0f);
            circle.anchoredPosition = new Vector2(-85f, 95f);
            ring = ShrineParts.AddCircle(circle, CircleSize);
            if (ring == null)
            {
                UnityEngine.Object.Destroy(circle.gameObject);
                circle = null;
                return false;
            }

            var size = CircleSize * 0.6f;
            var picture = MenuKit.Box(circle, "Picture", 0f, 0f, size, size, Color.white);
            picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0.5f, 0.5f);
            picture.anchoredPosition = Vector2.zero;
            picture.GetComponent<RawImage>().texture = Icon;
            cap = MenuKit.KeyCap(TMP_Settings.defaultFontAsset, circle, 0f, 0f, 26f, out key);
            cap.anchorMin = cap.anchorMax = new Vector2(0.5f, 0.5f);
            return true;
        }

        /// <summary>The run is over, or nobody else is left.</summary>
        internal static void Hide()
        {
            StopCall();
            if (circle != null)
            {
                circle.gameObject.SetActive(false);
            }
        }

        /// <summary>The next stage: what has been collected stays.</summary>
        internal static void StopCall()
        {
            call = null;
            hasReminded = false;
            weakFor = 0f;
            Banner.Clear(BannerId);
            Banner.Clear(WeakBannerId);
        }

        /// <summary>The next run.</summary>
        internal static void Reset()
        {
            Hide();
            meter.Empty();
            Landed = 0;
            HadEveryone = isHitting = wasReady = isToldLater = hasTold = false;
        }

#if DEBUG
        internal static bool TestPress;

        internal static bool TestIsReady => IsOn && Charge >= 1f && call == null && !isHitting;

        internal static void TestFill() => meter.Fill();
#endif

        /// <summary>The picture of the game's Big Bonk, swung over a player: back first, then down, and it stays there for a moment.</summary>
        private sealed class Hammer
        {
            private const float Metres = 10f;
            private const float RaisedDegrees = 75f;
            private const float DownDegrees = -65f;

            private readonly Vector3 target;
            private readonly RectTransform rect;
            private readonly RawImage picture;

            internal Hammer(Vector3 at)
            {
                target = at + Vector3.up;
                rect = MenuKit.Box(UiManager.Instance.encounterWindows.transform.parent, "TeamBonkHammer", 0f, 0f, 100f, 100f, Color.white);
                rect.SetAsFirstSibling();
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = Vector2.zero; // the end of the handle: the picture has it at the bottom left
                picture = rect.GetComponent<RawImage>();
                picture.texture = Icon;
                Tick(0f);
            }

            internal void Tick(float t)
            {
                if (rect == null)
                {
                    return; // the stage ended
                }

                var camera = GameManager.Instance.playerCamera.camera;
                var screen = camera.WorldToScreenPoint(target);
                picture.enabled = screen.z > 0.5f;
                var pixels = Metres * camera.pixelHeight / (2f * Mathf.Max(3f, screen.z) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f));
                var back = Mathf.Clamp01(t / WindUpSeconds);
                var down = Mathf.Clamp01((t - WindUpSeconds) / SlamSeconds);
                var degrees = Mathf.Lerp(Mathf.Lerp(20f, RaisedDegrees, 1f - ((1f - back) * (1f - back))), DownDegrees, down * down);
                rect.localRotation = Quaternion.Euler(0f, 0f, degrees);

                // So that the head, a little inside the top right corner, ends up on the target.
                var arm = pixels * 1.1f;
                var end = (45f + DownDegrees) * Mathf.Deg2Rad;
                rect.position = new Vector3(screen.x - (arm * Mathf.Cos(end)), screen.y - (arm * Mathf.Sin(end)), 0f);
                var rest = Mathf.Clamp01((t - WindUpSeconds - SlamSeconds) / RestSeconds);
                rect.localScale = Vector3.one * (pixels / 100f / rect.parent.lossyScale.y * Mathf.Lerp(0.4f, 1f, back * 3f));
                picture.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((rest - 0.5f) * 2f));
            }

            internal void Remove()
            {
                if (rect != null)
                {
                    UnityEngine.Object.Destroy(rect.gameObject);
                }
            }
        }
    }
}
