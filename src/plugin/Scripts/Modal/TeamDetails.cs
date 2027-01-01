using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Helpers;
using TeamBonk.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// Everything about one player, over the summary in the middle of the end screen: for the row the mouse is on, or the one picked
    /// with a click, Q and E or the stick. The confirm button below stays free.
    /// </summary>
    internal static class TeamDetails
    {
        private const float Left = 16f;
        private const float Top = 74f;
        internal const float Width = 664f;
        internal const float Height = 662f;
        private const float FaceWidth = 118f;
        private const float DamageRow = 31f;
        private const float GearSize = 50f;
        private const float ItemSize = 43f;
        private const int ItemsPerRow = 14;

        private static readonly Color Back = new Color32(0x28, 0x30, 0x29, 0xFF); // measured: on the screen it is the colour of the window behind it
        private static readonly List<(RectTransform Row, TeamStats.Line Line)> rows = [];

        private static RectTransform window;
        private static GameObject panel;
        private static uint? shown, picked;
        private static int heldDirection;
        private static int session;

        internal static void Begin(RectTransform summary)
        {
            (window, panel, shown, picked) = (summary, null, null, null);
            rows.Clear();
            CoroutineRunner.Instance.Run(Watch(++session));
        }

        /// <summary>The rows were built anew, with newer numbers.</summary>
        internal static void Reset()
        {
            rows.Clear();
            Hide();
        }

        internal static void Add(RectTransform row, TeamStats.Line line)
        {
            rows.Add((row, line));
            Mark(row, line.Stats.PlayerId == shown);
        }

#if DEBUG
        internal static Vector2? TestMouse;

        internal static Vector2 TestCentre(int row) => RectTransformUtility.WorldToScreenPoint(null, rows[row].Row.TransformPoint(rows[row].Row.rect.center));

        internal static int TestRows => rows.Count;
#endif

        private static Vector2 Mouse =>
#if DEBUG
            TestMouse ??
#endif
            (Vector2)Input.mousePosition;

        /// <summary>Looked up, not waited for: in real games the event system never told these rows that the mouse is on them.</summary>
        private static bool IsUnderMouse(RectTransform row)
        {
            var canvas = row.GetComponentInParent<Canvas>();
            var camera = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
            return row.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(row, Mouse, camera)
                && RectTransformUtility.RectangleContainsScreenPoint(row.parent.parent.GetComponent<RectTransform>(), Mouse, camera); // scrolled away
        }

        /// <summary>The row whose player is shown, in the colour of a value in the summary.</summary>
        private static void Mark(RectTransform row, bool isShown)
        {
            var frame = row == null ? null : row.Find("Frame");
            if (frame != null)
            {
                frame.GetComponent<Image>().color = isShown ? MenuKit.Yellow : TeamSummary.FrameColour;
            }
        }

        private static IEnumerator Watch(int of)
        {
            while (of == session && window != null)
            {
                try
                {
                    Tick();
                    Rematch.HideRestart(); // the game can show it later than our button
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[summary] No details: {ex}");
                    Hide();
                    yield break;
                }

                yield return null;
            }
        }

        private static void Tick()
        {
            var axis = MyInputManager.IsUsingController() ? MyInputManager.GetAxis(MyInputManager.MoveHorizontal) : 0f;
            var direction = axis > 0.5f || Input.GetKey(KeyCode.E) ? 1 : axis < -0.5f || Input.GetKey(KeyCode.Q) ? -1 : 0;
            if (direction != 0 && heldDirection == 0 && rows.Count > 0)
            {
                // One more than there are players: the place with nobody shows the game's own summary again.
                var at = rows.FindIndex(r => r.Line.Stats.PlayerId == picked) + 1;
                at = (at + direction + rows.Count + 1) % (rows.Count + 1);
                picked = at == 0 ? null : rows[at - 1].Line.Stats.PlayerId;
            }

            heldDirection = direction;
            var under = rows.FirstOrDefault(r => r.Row != null && IsUnderMouse(r.Row)).Line;
            if (under != null && Input.GetMouseButtonDown(0))
            {
                picked = picked == under.Stats.PlayerId ? null : under.Stats.PlayerId;
            }

            var line = under ?? rows.FirstOrDefault(r => r.Line.Stats.PlayerId == picked).Line;
            if (line?.Stats.PlayerId == shown)
            {
                return;
            }

            Hide();
            if (line != null)
            {
                shown = line.Stats.PlayerId;
                Show(line);
            }

            foreach (var (row, player) in rows)
            {
                Mark(row, player == line);
            }
        }

        internal static void Hide()
        {
            shown = null;
            if (panel != null)
            {
                panel.SetActive(false);
                UnityEngine.Object.Destroy(panel);
            }

            panel = null;
        }

        private static void Show(TeamStats.Line line)
        {
            var root = MenuKit.Box(window, "TeamBonkDetails", Left, Top, Width, Height, Back);
            panel = root.gameObject;
            var build = PastRuns.BuildOf(line);
            Plugin.Log.LogInfo($"[summary] Details of {line.Stats.PlayerId}: {TeamStats.DamageOf(line.Stats.PlayerId)?.Sources?.Length ?? 0} damage source(s), build {build != null}.");
            Fill(root, line, rows.Select(r => r.Line).ToList(), build, PlayerColours.Of(line.Stats.PlayerId));
        }

        /// <param name="build">Null for old runs.</param>
        internal static void Fill(RectTransform root, TeamStats.Line line, IReadOnlyList<TeamStats.Line> team, PastRuns.Build build, Color colour)
        {
            var stats = line.Stats;
            var dark = colour * new Color(0.55f, 0.55f, 0.55f);
            TeamSummary.Portrait(root, line, 0f, 0f, FaceWidth);
            var x = FaceWidth + 18f;
            Text(root, TeamSummary.NameOf(line), x, 0f, Width - x, 42f, 36f, colour, TextAlignmentOptions.Left);
            var share = stats.Damage / Math.Max(1d, team.Sum(l => l.Stats.Damage));
            Text(root, $"<color=#F0FF00>{stats.Damage:N0}</color> damage, {share:P0} of the team's", x, 44f, Width - x, 32f, 25f, Color.white, TextAlignmentOptions.Left);
            Text(root, TeamSummary.Title(team, line), x, 78f, Width - x, 32f, 25f, MenuKit.Orange, TextAlignmentOptions.Left);

            var y = 136f;
            var cells = TeamSummary.Cells(stats).Where(c => c.Name != "Best").ToArray();
            const int perRow = 5;
            const float cell = Width / perRow;
            for (var i = 0; i < cells.Length; i++)
            {
                var (cellX, cellY) = (i % perRow * cell, y + (i / perRow * 58f));
                Text(root, cells[i].Value, cellX, cellY, cell - 8f, 30f, 27f, MenuKit.Yellow, TextAlignmentOptions.Left);
                Text(root, cells[i].Name, cellX, cellY + 28f, cell - 8f, 26f, 22f, Color.white, TextAlignmentOptions.Left);
            }

            y += 126f;
            y = Damage(root, y, stats, build?.Damage, dark);
            Things(root, y, build?.Things ?? []);
        }

        private static float Damage(RectTransform root, float y, Common.Messages.GameNetworkMessages.PlayerRunStats stats, Common.Messages.GameNetworkMessages.PlayerDamage sent, Color dark)
        {
            // Nobody sent the list before 3.0.
            var list = sent != null
                ? sent.Sources.Select((source, i) => (Source: source, Damage: sent.Damage[i], Level: sent.Levels[i])).ToList()
                : stats.BestDamage > 0d ? [(stats.BestSource, stats.BestDamage, 0)] : [];
            var most = list.Count == 0 ? 1d : Math.Max(1d, list.Max(s => s.Damage));
            foreach (var (source, damage, level) in list.Take(6))
            {
                const float left = 36f;
                var texture = TeamSummary.IconOf(source);
                if (texture != null)
                {
                    MenuKit.Box(root, "Icon", 0f, y, 28f, 28f, Color.white).GetComponent<RawImage>().texture = texture;
                }

                MenuKit.Box(root, "Bar", left, y, Width - left, 28f, Color.black);
                MenuKit.Box(root, "Damage", left, y, (float)((Width - left) * damage / most), 28f, dark);
                Text(root, level > 0 ? $"{TeamSummary.NameOf(source)}  LVL {level}" : TeamSummary.NameOf(source), left + 10f, y, 400f, 28f, 22f, Color.white, TextAlignmentOptions.Left);
                Text(root, $"{damage:N0}", left, y, Width - left - 10f, 28f, 22f, Color.white, TextAlignmentOptions.Right);
                y += DamageRow;
            }

            return y + 10f;
        }

        private static void Things(RectTransform root, float y, List<PastRuns.Thing> things)
        {
            var known = things.Select(t => (Thing: PastRuns.Find(t), t.Kind, t.Id, t.Count)).Where(t => t.Thing != null).ToList();
            var gear = known.Where(t => t.Kind != PastRuns.Kind.Item).ToList();
            var size = Mathf.Min(GearSize, (Width / Mathf.Max(1, gear.Count)) - 6f);
            for (var i = 0; i < gear.Count; i++)
            {
                TeamBuilds.Icon(root, gear[i].Thing, i * (size + 6f), y, size, $"{gear[i].Count}", TeamSummary.Font);
            }

            y += gear.Count > 0 ? size + 10f : 0f;
            var items = known.Where(t => t.Kind == PastRuns.Kind.Item).Select(t => (Item: DataManager.Instance.GetItem((EItem)t.Id), t.Count)).ToList();
            var room = Math.Max(1, (int)((Height - y) / (ItemSize + 4f))) * ItemsPerRow;
            var fits = items.Count > room ? room - 1 : items.Count;
            for (var i = 0; i < fits; i++)
            {
                var (x, top) = Slot(i);
                MenuKit.Box(root, "Rarity", x, top, ItemSize, ItemSize, MyColorUtility.GetRarityColorBackground(items[i].Item.rarity));
                TeamBuilds.Icon(root, items[i].Item, x, top, ItemSize, items[i].Count > 1 ? $"x{items[i].Count}" : "", TeamSummary.Font);
            }

            if (items.Count > fits)
            {
                var (x, top) = Slot(fits);
                Text(root, $"+{items.Count - fits}", x, top, ItemSize, ItemSize, 20f, Color.white, TextAlignmentOptions.Center);
            }

            (float X, float Y) Slot(int i) => (i % ItemsPerRow * (ItemSize + 4f), y + (i / ItemsPerRow * (ItemSize + 4f)));
        }

        private static void Text(Transform parent, string text, float x, float y, float width, float height, float size, Color colour, TextAlignmentOptions align) =>
            TeamSummary.Label(parent, text, x, y, width, height, size, colour, align);
    }
}
