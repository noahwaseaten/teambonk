using Assets.Scripts.Managers;
using HarmonyLib;
using TeamBonk.Common;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Gated on "initialized", not "started": the session is already <c>LoadingNextLevel</c> here.
    /// No ownership check: every peer runs its own stage load and nothing is sent.
    /// </summary>
    [HarmonyPatch(typeof(MapController))]
    internal static class EndlessStageLoadPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        /// <summary><c>StartNewMap</c> (0x1804222F0) calls <c>LoadNextStage</c> for the first stage.</summary>
        private static bool startingRun;

        private static bool InEndless
            => !startingRun && synchronizationService.HasNetplaySessionInitialized() && endlessRunService.Active;

        [HarmonyPrefix]
        [HarmonyPatch(nameof(MapController.StartNewMap))]
        public static void StartNewMap_Prefix() => startingRun = true;

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(MapController.StartNewMap))]
        public static void StartNewMap_Finalizer() => startingRun = false;

        // Prefix-false only when the service ran the other load method in this one's place.
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MapController.LoadNextStage))]
        public static bool LoadNextStage_Prefix()
        {
            if (startingRun)
            {
                Helpers.RunReturn.BeforeFirstStage();
            }

            return !InEndless || endlessRunService.OnStageLoadRequested(finalStageRequested: false);
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(MapController.LoadFinalStage))]
        public static bool LoadFinalStage_Prefix()
            => !InEndless || endlessRunService.OnStageLoadRequested(finalStageRequested: true);
    }

    /// <summary>The game's title card names the tier, a second number that has nothing to do with the stage of an Endless run.</summary>
    [HarmonyPatch(typeof(MapTitle))]
    internal static class EndlessTitlePatches
    {
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        private const string GoalName = "TeamBonkGoal";

        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapTitle.SetMapText))]
        [HarmonyPatch(nameof(MapTitle.SetGraveyardText))]
        public static void SetText_Postfix(MapTitle __instance)
        {
            var isEndless = endlessRunService.Active;
            if (isEndless && __instance.t_tier != null)
            {
                __instance.t_tier.text = EndlessRooms.Name(endlessRunService.Transitions);
            }

            // What to do here, in place of the joke under the map's name. The game types that one letter by letter, so it gets a label of its own.
            var joke = __instance.t_description;
            if (joke == null)
            {
                return;
            }

            var goal = joke.transform.parent.Find(GoalName);
            if (goal == null && isEndless)
            {
                goal = UnityEngine.Object.Instantiate(joke.gameObject, joke.transform.parent, false).transform;
                goal.name = GoalName;
                goal.SetSiblingIndex(joke.transform.GetSiblingIndex());
            }

            joke.enabled = !isEndless; // the game switches the object itself on again
            if (goal != null)
            {
                goal.gameObject.SetActive(isEndless);
                goal.GetComponent<TMPro.TextMeshProUGUI>().text = isEndless ? EndlessRooms.Goal(endlessRunService.CurrentRoom) : "";
            }
        }
    }

    /// <summary>The box with the map's name in the pause menu and on the end screen.</summary>
    [HarmonyPatch(typeof(RunConfigUi))]
    internal static class EndlessRunConfigPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(RunConfigUi.Start))]
        public static void Start_Postfix(RunConfigUi __instance)
        {
            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            if (endless.Active && __instance.t_mapTier != null)
            {
                __instance.t_mapTier.text = $"Endless, {EndlessRooms.Name(endless.Transitions).ToLowerInvariant()}";
            }
        }
    }

    /// <summary>Where the host picks the map: with Endless on it is only where the run begins.</summary>
    [HarmonyPatch(typeof(MapStatsWindow))]
    internal static class EndlessMapChoicePatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapStatsWindow.Refresh))]
        public static void Refresh_Postfix(MapStatsWindow __instance)
        {
            var session = Plugin.Services.GetRequiredService<NetTransportService>().Session;
            var map = __instance.mapSelectionUi == null ? null : __instance.mapSelectionUi.runConfig?.mapData;
            if (session == null || map == null || __instance.t_mapSpecs == null || !Plugin.Services.GetRequiredService<ILobbySettingsService>().EndlessEnabled)
            {
                return;
            }

            __instance.t_mapSpecs.text = $"<color=#F0FF00>Endless</color>\n{EndlessRooms.Way(map.eMap)}\n\n{__instance.t_mapSpecs.text}";
        }
    }

    /// <summary>OB-46: every regular room gets a portal after its boss (<c>CanSpawnPortal</c> 0x1804C5540).</summary>
    [HarmonyPatch(typeof(InteractableBossSpawner))]
    internal static class EndlessPortalPatches
    {
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        /// <summary>The game alone would leave no portal here. Asked right before it says that the boss is dead.</summary>
        internal static bool IsLastOfTier { get; private set; }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(InteractableBossSpawner.CanSpawnPortal))]
        public static void CanSpawnPortal_Postfix(ref bool __result)
        {
            IsLastOfTier = !__result;
            if (endlessRunService.Active && !MapController.isFinalBossStage)
            {
                __result = true;
            }
        }
    }

    /// <summary>Prefix-false: the final-boss portal (<c>Interact</c>, 0x1804CCA20) would end the run.</summary>
    [HarmonyPatch(typeof(InteractablePortalFinal))]
    internal static class EndlessFinalPortalPatches
    {
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        [HarmonyPrefix]
        [HarmonyPatch(nameof(InteractablePortalFinal.Interact))]
        public static bool Interact_Prefix(InteractablePortalFinal __instance, ref bool __result)
        {
            if (!endlessRunService.NextRoomKnown)
            {
                return true;
            }

            if (__instance.done)
            {
                __result = false;
                return false;
            }

            __instance.done = true;
            MapController.LoadNextStage();
            __result = true;
            return false;
        }
    }
    /// <summary>No ownership check: each peer handles its own arrival.</summary>
    [HarmonyPatch]
    internal static class EndlessGraveyardArrivalPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SpawnPlayerPortal), nameof(SpawnPlayerPortal.StartPortal))]
        public static void StartPortal_Prefix(SpawnPlayerPortal __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized() || !endlessRunService.TakeGraveyardArrival(out var room))
            {
                return;
            }

            EndlessGraveyard.Prepare(__instance, room);
        }

        // Per frame: one property read until an arrival is pending.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.Update))]
        public static void Update_Postfix(GameManager __instance)
        {
            if (!endlessRunService.Active || !__instance.IsPlaying() || !endlessRunService.TakeGraveyardActivation(out var room))
            {
                return;
            }

            EndlessGraveyard.Activate(room);
        }

        /// <summary>Prefix-false before the Ghost King fight: Update must not run ahead of <c>Activate</c>.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(GraveyardBossRoom), "Update")]
        public static bool BossRoomUpdate_Prefix(GraveyardBossRoom __instance)
        {
            if (!endlessRunService.Active || endlessRunService.CurrentRoom != EndlessRoom.GhostKing || __instance.isFightingBoss)
            {
                return true;
            }

            return __instance.isBossDefeated;
        }
    }

    /// <summary>Exits are already synced, so this runs on every peer without an ownership check.</summary>
    [HarmonyPatch]
    internal static class EndlessGraveyardExitPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        private static bool In(EndlessRoom room)
            => endlessRunService.NextRoomKnown && endlessRunService.CurrentRoom == room && synchronizationService.HasNetplaySessionInitialized();

        /// <summary>They have left already, so whatever this machine thinks of the door: staying behind would split the team.</summary>
        private static bool IsFromTeammate => !Plugin.CAN_SEND_MESSAGES;

        /// <summary>The host knows best whether a boss is dead.</summary>
        private static bool IsFromHost => IsFromTeammate && synchronizationService.IsServerMode() == false;

        private static void LeaveRoom()
        {
            synchronizationService.TransitionToState(GameEvent.PortalOpened);
            MapController.LoadNextStage();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(InteractableCryptLeave), nameof(InteractableCryptLeave.Interact))]
        public static bool CryptLeave_Prefix(InteractableCryptLeave __instance, ref bool __result)
        {
            if (!In(EndlessRoom.Crypt1) && !In(EndlessRoom.Crypt2))
            {
                return true;
            }

            __result = !__instance.hasInteracted && (IsFromTeammate || __instance.CanInteract());
            if (__result)
            {
                __instance.hasInteracted = true;
                LeaveRoom();
            }

            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(InteractableCrypt), nameof(InteractableCrypt.Interact))]
        public static bool KeyDoor_Prefix(InteractableCrypt __instance, ref bool __result)
        {
            // Closed: the game's own message about the missing keys.
            if (!In(EndlessRoom.Graveyard) || (!IsFromTeammate && !__instance.IsOpen()))
            {
                return true;
            }

            __result = !__instance.isDone && (IsFromTeammate || __instance.CanInteract());
            if (__result)
            {
                __instance.isDone = true;
                LeaveRoom();
            }

            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(InteractableGhostBossLeave), nameof(InteractableGhostBossLeave.Interact))]
        public static bool GhostBossLeave_Prefix(InteractableGhostBossLeave __instance, ref bool __result)
        {
            if (!In(EndlessRoom.GhostKing))
            {
                return true;
            }

            __result = !__instance.hasInteracted && (IsFromHost || (__instance.isBossDead && __instance.CanInteract()));
            if (__result)
            {
                __instance.hasInteracted = true;
                LeaveRoom();
            }

            return false;
        }
    }
    /// <summary>
    /// <c>GameManager.Start</c> (0x180504200) raises <c>A_RunStarted</c> when <c>IsFirstStage()</c> (0x1804219B0),
    /// resetting run stats and chest prices. <b>UNVERIFIED, not run in-game.</b>
    /// </summary>
    [HarmonyPatch]
    internal static class EndlessRunContinuityPatches
    {
        private static readonly IEndlessRunService endlessRunService = Plugin.Services.GetService<IEndlessRunService>();

        private static bool continuingRun;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameManager), "Start")]
        public static void Start_Prefix()
            => continuingRun = endlessRunService.Active && endlessRunService.Transitions > 0;

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(GameManager), "Start")]
        public static void Start_Finalizer() => continuingRun = false;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapController), nameof(MapController.IsFirstStage))]
        public static void IsFirstStage_Postfix(ref bool __result)
        {
            if (Helpers.RunReturn.IsLoading)
            {
                __result = true; // to this game it is: nothing of a run has been set up yet
            }
            else if (continuingRun)
            {
                __result = false;
            }
        }
    }
}
