// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using HarmonyLib;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Bot;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches.Bot
{
    /// <summary><c>PlayerInput.MovementInput</c> is the only gameplay caller of <c>GetAxis</c> (VA 0x1804D4C30).</summary>
    [HarmonyPatch(typeof(MyInputManager))]
    internal static class BotInputPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        // Cached: reading an IL2CPP static string marshals, and GetAxis runs several times a frame.
        private static string moveHorizontal;
        private static string moveVertical;
        private static string interact;

        /// <summary>Installed only with BotMode on (trampoline cost; a failure would abort PatchAll). Needs a restart.</summary>
        [HarmonyPrepare]
        public static bool Prepare() => ModConfig.BotMode.Value;

        private static bool IsSteering()
        {
            if (!ModConfig.BotMode.Value || !synchronizationService.HasNetplaySessionStarted())
            {
                return false;
            }

            var bot = BotController.Instance;
            return bot != null
                && (bot.State == BotController.BotState.Following
                    || bot.State == BotController.BotState.Detouring
                    || bot.State == BotController.BotState.Reviving);
        }

        // Prefix-false on purpose: the bot answers the two movement axes itself.
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetAxis))]
        public static bool GetAxis_Prefix(string action, ref float __result)
        {
            if (!IsSteering())
            {
                return true;
            }

            moveHorizontal ??= MyInputManager.MoveHorizontal;
            moveVertical ??= MyInputManager.MoveVertical;

            if (action == moveHorizontal)
            {
                __result = BotInput.Move.x;
                return false;
            }

            if (action == moveVertical)
            {
                __result = BotInput.Move.y;
                return false;
            }

            return true;
        }

        // Prefix-false on purpose: the bot holds interact itself.
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetButton))]
        public static bool GetButton_Prefix(string action, ref bool __result)
        {
            if (BotInput.IsHeld(action, down: false))
            {
                __result = true;
                return false;
            }

            interact ??= MyInputManager.Interact;
            if (BotInput.Jump && IsSteering() && action == MyInputManager.Jump)
            {
                __result = true;
                return false;
            }

            if (!IsSteering() || action != interact || !BotInput.HoldsForVote(down: false))
            {
                return true;
            }

            __result = true;
            return false;
        }

        /// <summary>Decompiled: interact is read once a frame, so one latched press is one interact.</summary>
        // Prefix-false on purpose: the bot presses interact itself.
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetButtonDown))]
        public static bool GetButtonDown_Prefix(string action, ref bool __result)
        {
            if (BotInput.IsHeld(action, down: true))
            {
                __result = true;
                return false;
            }

            if (!IsSteering())
            {
                return true;
            }

            interact ??= MyInputManager.Interact;
            if (action == interact && BotInput.HoldsForVote(down: true))
            {
                __result = true;
                return false;
            }

            if (action != interact || !BotInput.ConsumeInteract(BotController.Instance.CurrentInteractableId()))
            {
                return true;
            }

            __result = true;
            return false;
        }
    }
}
#endif
