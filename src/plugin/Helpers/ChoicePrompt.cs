using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.UI.InGame.Rewards;
using Assets.Scripts.Utility;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Rewards that wait until their player wants them: a small card over the row of items with the next one and how many there are, and the
    /// interact button that opens it. Whoever is down has the same on their own screen (DownedPanel).
    /// </summary>
    internal static class ChoicePrompt
    {
        private const float Top = 220f;
        private const float Size = 1.35f;
        private const float PopSeconds = 0.4f;
        private const float BlinkSeconds = 4f;

        private static DownedPanel.Card card;
        private static RectTransform area;
        private static int count;

        /// <summary>Null next to a chest or a shrine: there the button is for that.</summary>
        private static string shownKey;
        private static float poppedAt = -10f;
        private static bool wasFree;

        /// <summary>What opens them. Who is down has other uses for E and the mouse, and nothing to jump for.</summary>
        internal static string ActionFor(bool isDown) => isDown && !MyInputManager.IsUsingController() ? MyInputManager.Jump : MyInputManager.Interact;

        /// <summary>The interact button is taken.</summary>
        internal static bool IsShown { get; private set; }

        /// <summary>Every frame of a run; true when the player asks for their rewards.</summary>
        /// <param name="queue">Null while they do not wait for that.</param>
        internal static bool Tick(Il2CppSystem.Collections.Generic.Queue<EEncounter> queue, bool isDown)
        {
            var waiting = queue?.Count ?? 0;
            var ui = UiManager.Instance;
            IsShown = waiting > 0 && !MyTime.paused && !ui.encounterWindows.encounterInProgress && !ui.pause.IsPaused()
                && (isDown ? InteractableReviver.LastStandLeft <= 0f : GameManager.Instance.player.playerInput.CanInput());

            // Both this frame and the last, as in TeamVote: the press that opened a chest was for the chest.
            var isFree = IsShown && !(TeamVote.UsesInteract && TeamVote.IsOpen) && (isDown || TeamVote.IsButtonFree());
            Draw(queue, waiting, IsShown && !isDown, isFree ? MenuKit.ButtonName(MyInputManager.Interact, "Interact") : null);
            var isPressed = isFree && wasFree && MyInputManager.GetButtonDown(ActionFor(isDown));
#if DEBUG
            isPressed |= isFree && Configuration.ModConfig.BotMode.Value && Configuration.ModConfig.PlayerName.Value != SlowBot && Time.unscaledTime > poppedAt + (isDown ? 1f : TestSeconds);
#endif
            wasFree = isFree;
            return isPressed;
        }

#if DEBUG
        /// <summary>The third test copy, when it should leave while the others wait for it.</summary>
        internal static readonly string SlowBot = System.Environment.GetEnvironmentVariable("TB_SLOWBOT");

        /// <summary>TB_PICKAFTER=seconds: how long a bot leaves its rewards.</summary>
        private static readonly float TestSeconds = float.TryParse(System.Environment.GetEnvironmentVariable("TB_PICKAFTER"), out var seconds) ? seconds : 3f;
#endif

        private static string NameOf(EEncounter reward) => reward switch
        {
            EEncounter.Levelup => "level-up",
            EEncounter.ChestNormal or EEncounter.ChestFree or EEncounter.ChestEvil or EEncounter.ChestFreeCrypt or EEncounter.ChestGhost => "chest",
            _ => "shrine reward",
        };

        /// <summary>"Level up! Pick an upgrade", or "3 level-ups to pick".</summary>
        /// <param name="canPick">False where they have to wait for the team.</param>
        internal static (Texture Icon, string Text) Describe(Il2CppSystem.Collections.Generic.Queue<EEncounter> queue, bool canPick)
        {
            var data = DataManager.Instance;
            var kind = NameOf(queue.Peek());
            var (icon, one, ask) = kind switch
            {
                "level-up" => (data.tomeData.ContainsKey(ETome.Xp) ? data.GetTome(ETome.Xp).icon : null, "Level up!", "Level up! Pick an upgrade"),
                "chest" => (data.itemData.ContainsKey(EItem.Key) ? data.GetItem(EItem.Key).icon : null, "Chest", "Open your chest"),
                _ => (data.itemData.ContainsKey(EItem.HolyBook) ? data.GetItem(EItem.HolyBook).icon : null, "Shrine", "Pick your shrine reward"),
            };
            if (queue.Count == 1)
            {
                return (icon, canPick ? ask : one);
            }

            foreach (var other in queue.ToArray())
            {
                kind = NameOf(other) == kind ? kind : "reward";
            }

            return (icon, $"{queue.Count} {kind}s{(!canPick ? "" : kind == "chest" ? " to open" : " to pick")}");
        }

        private static void Draw(Il2CppSystem.Collections.Generic.Queue<EEncounter> queue, int waiting, bool isShown, string key)
        {
            var now = Time.unscaledTime;
            var isNew = waiting > count;
            var isSame = waiting == count && key == shownKey;
            shownKey = key;
            count = waiting;
            if (isNew)
            {
                poppedAt = now;
                if (isShown)
                {
                    MenuKit.PlaySelectSfx();
                }
            }

            if (area == null)
            {
                if (!isShown)
                {
                    return;
                }

                area = DownedPanel.Area(UiManager.Instance.encounterWindows.transform, 0f, Top);
                area.localScale = Vector3.one * Size;
                card = new DownedPanel.Card(area, 0f);
                isSame = false;
            }

            if (area.gameObject.activeSelf != isShown)
            {
                area.gameObject.SetActive(isShown);
                isSame = false; // the device may have changed meanwhile, and with it the button
            }

            if (!isShown)
            {
                return;
            }

            if (!isSame)
            {
                var (icon, text) = Describe(queue, canPick: true);
                card.Set(key, Color.white, icon, text, MenuKit.Yellow);
            }

            card.Pop(1f - Mathf.Clamp01((now - poppedAt) / PopSeconds));
            card.Press(now < poppedAt + BlinkSeconds && Mathf.Repeat(now, 0.5f) > 0.4f);
        }
    }
}
