using System;
using System.Collections;
using Assets.Scripts.Managers;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TMPro;
using UnityEngine;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>Another co-op mod is installed. TeamBonk then changes nothing in the game, and says so once in the main menu.</summary>
    internal static class CoopConflict
    {
        private static string other;
        private static bool shown;

        internal static void Start(string name)
        {
            other = name;
            Plugin.Log.LogWarning($"[mods] TeamBonk is off: {name} is installed too. Only one co-op mod can run at a time.");
            ClassInjector.RegisterTypeInIl2Cpp<CustomButton>();
            ClassInjector.RegisterTypeInIl2Cpp<CoroutineRunner>();
            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
#if DEBUG
            harmony.PatchAll(typeof(TestSaves)); // or a test copy would open the player's real saves
#endif
            harmony.Patch(
                AccessTools.Method(typeof(MainMenu), nameof(MainMenu.Start)),
                postfix: new HarmonyMethod(typeof(CoopConflict), nameof(OnMainMenu)) { priority = Priority.First });
        }

        private static void OnMainMenu(MainMenu __instance)
        {
            if (!shown)
            {
                shown = true;
                CoroutineRunner.Instance.Run(Show(__instance));
            }
        }

        private static IEnumerator Show(MainMenu menu)
        {
            for (var frames = 0; frames < 10; frames++)
            {
                yield return null; // the menu's own first frames, as before the lobby
            }

            if (menu == null)
            {
                yield break;
            }

            try
            {
                Build(menu);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[mods] Could not show the notice in the menu: {ex}");
            }
#if DEBUG
            yield return new WaitForSecondsRealtime(3f);
            Bot.OwnShot.Take("conflict");
#endif
        }

        private static void Build(MainMenu menu)
        {
            var kit = new MenuKit(menu);
            var root = MenuKit.Group(menu.tabCharacters.transform.parent, "TeamBonkNotice");
            MenuKit.Fill(root.transform, new Color(0f, 0f, 0f, 0.55f)).raycastTarget = true; // the menu below stays out of reach
            var group = menu.tabMenu.GetComponent<CanvasGroup>() ?? menu.tabMenu.AddComponent<CanvasGroup>();
            group.interactable = false;

            void Close()
            {
                group.interactable = true;
                UnityEngine.Object.Destroy(root);
            }

            var body = kit.Window(root.transform, "TeamBonk is off", 0f, 0f, 860f, 400f, Close, out _);
            var text = kit.Label(body, $"{other} is installed too.\nTwo co-op mods can't run together.\n\nTo play with TeamBonk, turn {other} off in your mod manager and restart the game.",
                40f, 25f, 780f, 170f, 27f, Color.white, TextAlignmentOptions.Center);
            text.richText = false;
            var ok = kit.Button(body, "NoticeOkButton", "OK", 430f, 215f, Close, primary: true, fontSize: 32f, width: 220f);
            root.AddComponent<Window>();
            ButtonManager.ForceHoverButton(ok);
            Plugin.Log.LogInfo("[mods] Told the player in the menu.");
        }
    }
}
