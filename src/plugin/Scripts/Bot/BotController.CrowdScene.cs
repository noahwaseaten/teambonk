#if DEBUG
using System.Collections;
using System.Linq;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.NetPlayer;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_CROWDSCENE=1: pictures of the guest's screen as if six were playing: the cards on the left, then the end screen.</summary>
    public partial class BotController
    {
        internal static readonly bool IsCrowdScene = System.Environment.GetEnvironmentVariable("TB_CROWDSCENE") == "1";
        private bool crowdSceneStarted, crowdSceneRuns;

        private void TickCrowdScene()
        {
            if (IsCrowdScene && !crowdSceneStarted)
            {
                crowdSceneStarted = crowdSceneRuns = true;
                CoroutineRunner.Instance.Run(IsAutoHost ? BonkScene() : CrowdScene());
            }
        }

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private IEnumerator CrowdScene()
        {
            static WaitForSecondsRealtime Wait(float seconds) => new(seconds);

            yield return BonkScene();
            var health = GameManager.Instance.player.inventory.playerHealth;
            health.Heal(health.maxHp * 0.6f, true);
            Plugin.Log.LogInfo($"[crowd] own overheal {(int)health.overheal} of {(int)health.maxOverheal}, max health {health.maxHp}");
            NetPlayerCard.TestOver = 0.4f;
            yield return Wait(1f);
            OwnShot.Take("overheal");
            yield return Wait(0.4f);
            NetPlayerCard.TestOver = null;
            Afk.Leave();
            yield return Wait(1.5f);
            OwnShot.Take("afk");
            yield return Wait(0.4f);
            Afk.Reset();
            Afk.TestType();
            yield return Wait(0.3f);
            OwnShot.Take("afk-typing");
            yield return Wait(0.4f);
            Afk.Reset();
            var cards = Plugin.Instance.NetPlayersDisplayer;
            var real = playerManagerService.GetAllPlayersExceptLocal().First();
            string[] names = ["Theo", "A very long name", "Mia", "Sam"];
            for (var i = 0; i < names.Length; i++)
            {
                cards.AddPlayer(new Player { ConnectionId = 50u + (uint)i, Name = names[i], Character = (uint)i + 1, Inventory = real.Inventory });
                cards.TestVitals(50u + (uint)i, 100 - (i * 15), 100);
                if (i == 1)
                {
                    yield return Wait(1f);
                    OwnShot.Take("cards-3"); // the biggest team that keeps the full cards
                    yield return Wait(0.4f); // it is taken at the end of the frame
                }
            }

            yield return Wait(1.5f);
            OwnShot.Take("cards-5");
            yield return Wait(0.4f); // it is taken at the end of the frame
            cards.TestVitals(51u, 20, 100);
            yield return Wait(1.5f);
            OwnShot.Take("cards-5-low");
            yield return Wait(0.4f); // it is taken at the end of the frame
            cards.TestVitals(51u, 45, 100); // still big: not safe yet
            cards.TestVitals(52u, 0, 100);
            cards.ShowFind(53u, Assets.Scripts.Inventory__Items__Pickups.Items.EItem.SoulHarvester);
            yield return Wait(1.5f);
            OwnShot.Take("cards-5-down");
            yield return Wait(0.4f); // it is taken at the end of the frame
            cards.TestVitals(51u, 90, 100);
            cards.TestVitals(52u, 90, 100);
            yield return Wait(1.5f);
            OwnShot.Take("cards-5-again");
            yield return Wait(0.4f); // it is taken at the end of the frame
            cards.TestVitals(50u, 1, 100);
            cards.TestVitals(51u, 1, 100);
            cards.TestVitals(52u, 0, 100);
            cards.TestVitals(53u, 0, 100);
            yield return Wait(1.5f);
            OwnShot.Take("cards-5-all");
            yield return Wait(0.4f); // it is taken at the end of the frame

            Services.EventManager.OnGameOver(new Common.Messages.GameOver());
            DeathStatsUi screen = null;
            for (var i = 0; i < 60 && screen == null; i++)
            {
                yield return Wait(0.5f);
                screen = FindObjectOfType<DeathStatsUi>();
                if (i == 12 && screen == null)
                {
                    FindObjectOfType<DeathScreen>()?.ShowStats(); // its Confirm button
                }
            }

            yield return Wait(4f);
            OwnShot.Take("end");
            yield return Wait(0.4f); // it is taken at the end of the frame
            var row = screen.transform.root.gameObject.RuntimeGetComponentsInChildren<ToolTipObject>(true).FirstOrDefault(t => t.name == "Player");
            Plugin.Log.LogInfo($"[crowd] tooltip on a row: {row != null}, the game's window for it: {ToolTip.Instance != null}");
            if (row != null)
            {
                for (var i = 0; i < 15; i++) // the rows are built anew with every new number of the others
                {
                    row = screen.transform.root.gameObject.RuntimeGetComponentsInChildren<ToolTipObject>(false).FirstOrDefault(t => t.name == "Player");
                    row.hovering = true;
                    yield return Wait(0.1f);
                }

                OwnShot.Take("end-hover");
                yield return Wait(0.4f); // it is taken at the end of the frame
                yield return Wait(1f);
                if (row != null)
                {
                    row.hovering = false;
                }

                yield return Wait(0.5f);
                OwnShot.Take("end-hover-gone");
                yield return Wait(0.4f); // it is taken at the end of the frame
            }

            Plugin.Log.LogInfo("[crowd] done");
            crowdSceneRuns = false;
        }
    }
}
#endif
