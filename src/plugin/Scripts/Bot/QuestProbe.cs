// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Helpers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_QUESTPROBE=1: points at, clicks and claims one of the game's own quests and one team quest, and writes down all that changes and sounds.</summary>
    internal static class QuestProbe
    {
        internal static readonly bool IsOn = System.Environment.GetEnvironmentVariable("TB_QUESTPROBE") == "1";

        internal static IEnumerator Run(QuestsWindowNew window)
        {
            window.tabNavigation.ButtonPressed(0, true);
            yield return new WaitForSecondsRealtime(0.5f);
            foreach (var quest in window.questButtons)
            {
                if (!Assets.Scripts.Saves___Serialization.Progression.Unlocks.MyAchievements.IsUnlocked(quest.achievement))
                {
                    SaveManager.Instance.progression.CompleteAchievement(quest.achievement); // the test copy's own save
                    break;
                }
            }

            foreach (var (who, tab) in new[] { ("game", 0), ("team", window.tabNavigation.buttons.Length - 1) })
            {
                window.tabNavigation.ButtonPressed(tab, true);
                yield return new WaitForSecondsRealtime(1f);
                Transform row = null;
                var content = window.tabVertNavigation.buttonsParent.transform;
                for (var i = 0; i < content.childCount && row == null; i++)
                {
                    var child = content.GetChild(i);
                    row = child.gameObject.activeSelf && Look(child).Any(l => l.Key.EndsWith("ClaimOverlay on", System.StringComparison.OrdinalIgnoreCase) || (l.Key.Contains("laim") && l.Key.EndsWith(" on") && l.Value == "True")) ? child : null;
                }

                if (row == null)
                {
                    Plugin.Log.LogWarning($"[quest-probe] {who}: nothing to claim.");
                    continue;
                }

                foreach (var (key, value) in Look(row).OrderBy(l => l.Key))
                {
                    Plugin.Log.LogInfo($"[quest-probe] {who} at rest: {key} = {value}");
                }

                Hits(who, row);
                yield return Watch($"{who} hover", row, () => row.GetComponent<MyButton>().StartHover());
                yield return Watch($"{who} leave", row, () => row.GetComponent<MyButton>().StopHover());
                yield return Watch($"{who} select", row, () => EventSystem.current.SetSelectedGameObject(row.GetComponent<MyButton>().button.gameObject));
                OwnShot.Take($"quest-{who}-before");
                yield return new WaitForSecondsRealtime(1f);
                yield return Watch($"{who} click", row, () => Click(Middle(row)));
                OwnShot.Take($"quest-{who}-after");
                yield return new WaitForSecondsRealtime(1f);
                if (row != null && row.Find("ClaimOverlay") is { } claim && claim != null && claim.gameObject.activeSelf)
                {
                    yield return Watch($"{who} claim button", row, () => Click(Middle(claim.Find("ButtonNew2 (1)"))));
                    OwnShot.Take($"quest-{who}-claimed");
                    yield return new WaitForSecondsRealtime(1f);
                }

                if (row != null)
                {
                    yield return Watch($"{who} click again", row, () => Click(Middle(row)));
                }
            }
        }

        private static Vector2 Middle(Transform row)
        {
            return RectTransformUtility.WorldToScreenPoint(Eye(row), row.TransformPoint(row.GetComponent<RectTransform>().rect.center));
        }

        private static Camera Eye(Transform row)
        {
            var canvas = row.GetComponentInParent<Canvas>().rootCanvas;
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        private static GameObject Top(Vector2 at)
        {
            var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = at }, hits);
            return hits.Count == 0 ? null : hits[0].gameObject;
        }

        /// <summary>What a mouse meets from the left edge to the right one, and who would get its click.</summary>
        private static void Hits(string who, Transform row)
        {
            var rect = row.GetComponent<RectTransform>().rect;
            foreach (var y in new[] { 0.1f, 0.5f, 0.9f })
            {
                var line = "";
                for (var x = 0.02f; x < 1f; x += 0.12f)
                {
                    var hit = Top(RectTransformUtility.WorldToScreenPoint(Eye(row), row.TransformPoint(new Vector3(Mathf.Lerp(rect.xMin, rect.xMax, x), Mathf.Lerp(rect.yMin, rect.yMax, y)))));
                    var taker = hit == null ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                    line += $" {hit?.name}>{(taker == row.gameObject ? "ROW" : taker?.name)}";
                }

                Plugin.Log.LogInfo($"[quest-probe] {who} hitbox at {y}:{line}");
            }
        }

        private static void Click(Vector2 at)
        {
            var hit = Top(at);
            var taker = hit == null ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            Plugin.Log.LogInfo($"[quest-probe] clicking {hit?.name}, taken by {taker?.name}");
            if (taker != null)
            {
                taker.GetComponent<UnityEngine.UI.Button>()?.onClick.Invoke();
            }
        }

        private static string Path(Transform part, Transform row) => part == row ? "row" : $"{Path(part.parent, row)}/{part.name}#{part.GetSiblingIndex()}";

        private static Dictionary<string, string> Look(Transform row)
        {
            var all = new Dictionary<string, string>();
            var components = row.gameObject.RuntimeGetComponentsInChildren<MonoBehaviour>(true);
            foreach (var part in row.gameObject.RuntimeGetComponentsInChildren<RectTransform>(true))
            {
                var path = Path(part, row);
                all[$"{path} on"] = $"{part.gameObject.activeSelf}";
                all[$"{path} scale"] = $"{part.localScale.x:F3},{part.localScale.y:F3}";
                all[$"{path} size"] = $"{part.rect.width:F0}x{part.rect.height:F0}";
                if (part != row)
                {
                    all[$"{path} at"] = $"{part.anchoredPosition.x:F0},{part.anchoredPosition.y:F0}";
                }

                var parts = components.Where(c => c.transform == part);
                all[$"{path} parts"] = string.Join("+", parts.Select(c => c.ToString().Split((char)40).Last().TrimEnd((char)41)));
                var graphic = part.GetComponent<Graphic>();
                if (graphic != null)
                {
                    all[$"{path} colour"] = $"{graphic.color.r:F2},{graphic.color.g:F2},{graphic.color.b:F2},{graphic.color.a:F2} ray {graphic.raycastTarget}";
                }

                var text = part.GetComponent<TextMeshProUGUI>();
                if (text != null)
                {
                    all[$"{path} text"] = text.text;
                }
            }

            return all;
        }

        private static IEnumerator Watch(string what, Transform row, System.Action act)
        {
            static HashSet<string> Sounds() => Il2CppFindHelper.FindAll<AudioSource>().Where(s => s.isPlaying && !s.loop)
                .Select(s => $"{s.name}/{s.clip?.name} volume {s.volume:F2} pitch {s.pitch:F1}").ToHashSet();
            static HashSet<string> Things() => Il2CppFindHelper.FindAll<Canvas>().Select(c => c.name).Concat(Il2CppFindHelper.FindAll<ParticleSystem>().Select(p => $"particles {p.name}")).ToHashSet();

            var heard = Sounds();
            var there = Things();
            var before = Look(row);
            var silver = SaveManager.Instance.progression.silver;
            act();
            var from = Time.unscaledTime;
            for (var frame = 0; Time.unscaledTime < from + 1.2f; frame++)
            {
                if (row == null)
                {
                    Plugin.Log.LogInfo($"[quest-probe] {what} {Time.unscaledTime - from:F2}: the row is gone");
                    break;
                }

                foreach (var sound in Sounds().Where(heard.Add))
                {
                    Plugin.Log.LogInfo($"[quest-probe] {what} {Time.unscaledTime - from:F2}: SOUND {sound}");
                }

                foreach (var thing in Things().Where(there.Add))
                {
                    var burst = thing == "particles ClaimCoinsEffect" ? Il2CppFindHelper.FindAll<ParticleSystem>().First(p => p.name == "ClaimCoinsEffect") : null;
                    if (burst != null)
                    {
                        Plugin.Log.LogInfo($"[quest-probe] {what}: burst at {burst.transform.position}, row {row.position}, text {row.GetComponent<MyButtonQuest>()?.t_claimAmount.transform.position}, button {row.Find("ClaimOverlay/ButtonNew2 (1)")?.position}, overlay {row.Find("ClaimOverlay")?.position}");
                    }

                    Plugin.Log.LogInfo($"[quest-probe] {what} {Time.unscaledTime - from:F2}: NEW {thing}");
                }

                var now = Look(row);
                foreach (var (key, value) in now)
                {
                    if (!key.EndsWith("parts") && !key.Contains("Alert (2)") && (!before.TryGetValue(key, out var was) || was != value))
                    {
                        Plugin.Log.LogInfo($"[quest-probe] {what} {Time.unscaledTime - from:F2}: {key}: {before.GetValueOrDefault(key)} -> {value}");
                    }
                }

                before = now;
                yield return null;
            }

            Plugin.Log.LogInfo($"[quest-probe] {what}: silver {silver} -> {SaveManager.Instance.progression.silver}, selected {EventSystem.current.currentSelectedGameObject?.name}, row {(row == null ? "gone" : $"at {row.GetSiblingIndex()}")}");
        }
    }
}
#endif
