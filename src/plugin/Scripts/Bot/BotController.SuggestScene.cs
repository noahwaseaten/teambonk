// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Actors.Enemies;
using Assets.Scripts.Actors.Enemies;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    public partial class BotController
    {
        /// <summary>TB_SUGGEST=1: in the lobby the guest suggests two options. The host turns the first on and says not now to the second.</summary>
        private static readonly bool suggestScene = System.Environment.GetEnvironmentVariable("TB_SUGGEST") == "1";

        /// <summary>TB_SHRINES=1: the host completes a shrine every few seconds, so everybody gets its reward again and again.</summary>
        private static readonly bool shrineScene = System.Environment.GetEnvironmentVariable("TB_SHRINES") == "1";

        private int suggestStep;
        private float suggestAt;
        private float nextShrine;

        /// <summary>True while it needs the lobby.</summary>
        private bool TickSuggest()
        {
            var panel = LobbyPanel.Current;
            if (!suggestScene || suggestStep > 20 || panel == null || panel.IsAway || !characterChosen || playerManagerService.GetAllPlayers().Count() < 2 || Time.unscaledTime < suggestAt)
            {
                return suggestScene && suggestStep <= 20 && panel != null && !panel.IsAway && characterChosen;
            }

            suggestAt = Time.unscaledTime + 1.5f;
            if (IsAutoHost)
            {
                var isShown = Suggestions.Open.Count > 0;
                switch (suggestStep)
                {
                    case 0 or 4 when !isShown: return true;
                    case 1 or 5: OwnShot.Take($"suggest-host-{suggestStep}"); break;
                    case 2: panel.TestPress("SuggestionYes"); break;
                    case 6: panel.SetOptions(true); break;
                    case 7: OwnShot.Take("suggest-host-options"); break;
                    case 8: panel.SetOptions(false); break;
                    case 9: panel.TestPress("SuggestionNo"); break;
                    case 10: suggestStep = 20; break;
                }
            }
            else
            {
                switch (suggestStep)
                {
                    case 0: panel.SetOptions(true); OwnShot.Take("suggest-window-opening"); break;
                    case 1: OwnShot.Take("suggest-guest-before"); break;
                    case 2: panel.TestPress("EndlessSuggest"); break;
                    case 3: OwnShot.Take("suggest-guest-asked"); break;
                    case 4: panel.SetOptions(false); break;
                    case 5 when Suggestions.Open.Count > 0: return true;
                    case 5: OwnShot.Take("suggest-guest-yes"); break;
                    case 6: panel.SetOptions(true); break;
                    case 7: panel.TestPress("Item tradingSuggest"); panel.TestPress("Never pauseSuggest"); break;
                    case 8: panel.TestPress("Never pauseSuggest"); break; // taken back
                    case 9 when Suggestions.Open.Count > 0: return true;
                    case 9: OwnShot.Take("suggest-guest-no"); break;
                    case 10: panel.SetOptions(false); suggestStep = 20; break;
                }
            }

            Plugin.Log.LogInfo($"[suggest] step {suggestStep}: {string.Join(", ", Suggestions.Open.Select(s => $"{s.Player} wants {s.Rule} {s.On}"))}");
            suggestStep++;
            return true;
        }

        private static readonly bool teleportScene = System.Environment.GetEnvironmentVariable("TB_BOSSTELE") == "1";
        private Enemy lostBoss;
        private float nextTeleport;
        private bool hasTeleported;

        /// <summary>TB_BOSSTELE=1: a boss loses its target every few seconds. Where does it come out?</summary>
        private void TickTeleports()
        {
            if (!teleportScene || Time.time < nextTeleport || Time.time - stageStartTime < 10f || stageStartTime < 0f)
            {
                return;
            }

            nextTeleport = Time.time + 5f;
            var me = GameManager.Instance.player.transform;
            if (lostBoss == null || lostBoss.IsDead())
            {
                lostBoss = Assets.Scripts.Managers.EnemyManager.Instance.SpawnBoss(EEnemy.Ent1, 0, EEnemyFlag.SummonerMiniboss, me.position + (me.forward * 18f), 1000f);
                return;
            }

            var at = lostBoss.transform.position;
            if (hasTeleported)
            {
                var near = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetAllSpawnedNetPlayers()
                    .Select(p => Vector3.Distance(p.Model.transform.position, at)).Append(Vector3.Distance(me.position, at)).Min();
                Plugin.Log.LogInfo(System.FormattableString.Invariant($"[boss-test] came out {near:F0} m from the nearest player, {at.y - me.position.y:F0} m above the host."));
            }

            hasTeleported = true;
            lostBoss.TeleportToPlayer();
        }

        private void TickShrines()
        {
            if (!shrineScene || Time.time < nextShrine)
            {
                return;
            }

            nextShrine = Time.time + 6f;
            var shrine = Il2CppFindHelper.FindAll<ChargeShrine>().FirstOrDefault(s => s != null && !s.completed);
            Plugin.Log.LogInfo($"[shrines] completing {(shrine == null ? "none, they are used up" : shrine.name)}");
            shrine?.Complete();
        }
    }
}
#endif
