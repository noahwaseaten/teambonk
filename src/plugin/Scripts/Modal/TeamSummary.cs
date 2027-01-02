using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using TeamBonk.Helpers;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>The team's results on the end screen: the first rows of the list that shows finished quests, which follow below.</summary>
    internal static class TeamSummary
    {
        internal const float RowWidth = 506f;
        internal const float RowHeight = 108f; // six rows fit without scrolling
        private const float PictureWidth = 82f;

        private static Transform list;
        private static TextMeshProUGUI title;
        private static readonly List<GameObject> rows = [];
        private static readonly List<GameObject> questEntries = [];

        // The game's own pieces: the border of a damage row, and the framed character of the summary.
        private static TMP_FontAsset font;
        internal static TMP_FontAsset Font => font;

        /// <summary>For the list of past runs, where there is no end screen to take one from.</summary>
        internal static void UseFont(TMP_FontAsset ofMenu) => font = ofMenu;

        private static Image frame;
        internal static Color FrameColour => frame == null ? Color.white : frame.color;
        private static RectTransform portrait;
        private static string pictureName = "";

        internal static void Show(DeathStatsUi screen)
        {
            var windows = screen.transform;
            while (windows != null && windows.Find("W_Quests") == null)
            {
                windows = windows.parent;
            }

            list = windows == null ? null : windows.Find("W_Quests/WindowLayers/Content/ScrollRect/ContentEntries");
            if (list == null)
            {
                Plugin.Log.LogWarning("[summary] The end screen looks different; no team table.");
                return;
            }

            rows.Clear();
            questEntries.Clear();
            title = windows.Find("W_Quests/Header/Header/T_Title").GetComponent<TextMeshProUGUI>();
            var localize = title.GetComponent<LocalizeStringEvent>();
            if (localize != null)
            {
                UnityEngine.Object.DestroyImmediate(localize);
            }

            font = screen.t_stats.font;
            pictureName = screen.i_character.name;
            portrait = screen.i_character.rectTransform;
            while (!screen.t_characterName.transform.IsChildOf(portrait))
            {
                portrait = portrait.parent.GetComponent<RectTransform>();
            }

            var damage = windows.gameObject.RuntimeGetComponentsInChildren<GameOverDamageSourcesUi>(true).FirstOrDefault();
            frame = damage == null ? null
                : damage.damageSourcePrefab.RuntimeGetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
            var summary = screen.t_stats.transform;
            while (summary != null && summary.parent != windows)
            {
                summary = summary.parent;
            }

            TeamDetails.Begin(summary == null ? null : summary.GetComponent<RectTransform>());
            if (summary != null)
            {
                Rematch.AddButton(summary);
            }

            Refresh();
        }

        /// <summary>Also when a teammate's last numbers arrive.</summary>
        internal static void Refresh()
        {
            if (list == null)
            {
                return;
            }

            foreach (var row in rows)
            {
                row.SetActive(false); // out of the layout at once; destroyed at the end of the frame
                UnityEngine.Object.Destroy(row);
            }

            rows.Clear();
            TeamDetails.Reset();
            title.text = "Team & Quests"; // the game adds finished quests below, one by one

            var ranking = TeamStats.Ranking;
            PastRuns.Save(ranking);
            var total = Math.Max(1d, ranking.Sum(l => l.Stats.Damage));
            var most = Math.Max(1d, ranking.Max(l => l.Stats.Damage));
            foreach (var line in ranking)
            {
                Row(line, line.Stats.Damage / total, line.Stats.Damage / most, Title(ranking, line));
            }

            ShowQuests();
        }

        /// <summary>Team quests of this run, as the game shows its own there. Each comes in only once.</summary>
        private static void ShowQuests()
        {
            foreach (var quest in QuestBook.FinishedThisRun.Skip(questEntries.Count))
            {
                var ui = list.root.gameObject.RuntimeGetComponentsInChildren<QuestsCompletedUi>(true).FirstOrDefault();
                if (ui == null)
                {
                    return;
                }

                var entry = UnityEngine.Object.Instantiate(ui.prefab, list, false).GetComponent<QuestsCompletedEntry>();
                questEntries.Add(entry.gameObject);
                entry.gameObject.SetActive(true);
                entry.icon.texture = QuestBook.IconOf(quest);
                entry.t_name.text = "Team quest";
                entry.t_description.text = quest.Text;
                entry.t_unlock.text = QuestBook.PaysSilver ? $"<sprite name=silver> {quest.Silver}" : "";
                entry.uiAnimation.CrossFadeAndScaleIn(0.3f, default); // invisible until then
            }

            for (var i = 0; i < questEntries.Count; i++)
            {
                questEntries[i].transform.SetSiblingIndex(rows.Count + i);
            }
        }

        /// <summary>One thing to be proud of per player at most, and only where somebody really stands out.</summary>
        internal static string Title(IReadOnlyList<TeamStats.Line> all, TeamStats.Line line)
        {
            bool Best(Func<TeamStats.Line, double> of) => all.Count > 1 && of(line) > 0d && all.All(o => o == line || of(o) < of(line));

            return Best(l => l.Stats.Damage) ? "Most damage"
                : Best(l => l.Stats.BossDamage) ? "Boss hunter"
                : Best(l => l.Stats.Revives) ? "Lifesaver"
                : Best(l => l.Stats.DamageTaken) ? "Tank"
                : Best(l => l.Stats.Kills) ? "Most kills"
                : Best(l => l.Stats.BiggestHit) ? "Biggest hit"
                : Best(l => l.Stats.Crits) ? "Most crits"
                : line.Stats.Downs == 0 && all.Any(l => l.Stats.Downs > 0) ? "Never down"
                : "";
        }

        private static void Row(TeamStats.Line line, double share, double length, string honour)
        {
            var row = MenuKit.Box(list, "Player", 0f, 0f, RowWidth, RowHeight, Color.clear);
            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = RowHeight;
            size.minWidth = size.preferredWidth = RowWidth;
            row.SetSiblingIndex(rows.Count);
            rows.Add(row.gameObject);

            if (frame != null)
            {
                var background = MenuKit.Group(row, "Frame").AddComponent<Image>();
                background.sprite = frame.sprite;
                background.type = frame.type;
                background.pixelsPerUnitMultiplier = frame.pixelsPerUnitMultiplier;
                background.color = frame.color;
                background.raycastTarget = false;
            }

            FillRow(row, line, share, length, honour, PlayerColours.Of(line.Stats.PlayerId));
            TeamDetails.Add(row, line);
        }

        /// <summary>Damage, kills and what this player stood out for. <see cref="TeamDetails"/> has the rest.</summary>
        internal static void FillRow(Transform row, TeamStats.Line line, double share, double length, string honour, Color colour)
        {
            const float left = 106f;
            const float barWidth = RowWidth - left - 14f;
            var stats = line.Stats;
            Portrait(row, line, 12f, -11f, PictureWidth);

            Label(row, NameOf(line), left, 6f, barWidth, 30f, 26f, colour, TextAlignmentOptions.Left).richText = false; // players choose their names

            MenuKit.Box(row, "Bar", left, 38f, barWidth, 26f, Color.black);
            MenuKit.Box(row, "Damage", left, 38f, (float)(barWidth * length), 26f, colour * new Color(0.55f, 0.55f, 0.55f)); // darker: white numbers stand on it
            Label(row, $"{stats.Damage:N0} damage", left + 8f, 38f, 290f, 26f, 21f, Color.white, TextAlignmentOptions.Left);
            Label(row, $"{share:P0}", left, 38f, barWidth - 8f, 26f, 21f, Color.white, TextAlignmentOptions.Right);

            Label(row, $"Kills <color=#F0FF00>{stats.Kills:N0}</color>", left, 68f, 190f, 30f, 24f, Color.white, TextAlignmentOptions.Left);
            Label(row, honour, left + 194f, 68f, barWidth - 194f, 30f, 24f, MenuKit.Orange, TextAlignmentOptions.Right);
        }

        internal static string NameOf(TeamStats.Line line) => line.IsMe ? $"{line.Name} (you)" : line.Name;

        /// <summary>Everything beside the damage.</summary>
        internal static (string Name, string Value)[] Cells(PlayerRunStats stats) =>
        [
            ("Kills", $"{stats.Kills:N0}"), ("Elites", $"{stats.Elites:N0}"), ("Bosses", $"{stats.Bosses:N0}"),
            ("Boss dmg", Short(stats.BossDamage)), ("Top hit", Short(stats.BiggestHit)), ("Crits", Short(stats.Crits)),
            ("Dmg taken", stats.DamageTaken > 0d ? Short(stats.DamageTaken) : "-"), ("Revives", $"{stats.Revives}"), ("Downs", $"{stats.Downs}"), ("Best", stats.BestDamage > 0d ? NameOf(stats.BestSource) : "-"),
        ];

        /// <summary>Late in a run numbers get long: 1,234 but 56.7k and 8.9M.</summary>
        private static string Short(double value) => value switch
        {
            < 10_000d => $"{value:N0}",
            < 999_950d => $"{value / 1_000d:0.#}k",
            < 999_950_000d => $"{value / 1_000_000d:0.#}M",
            _ => $"{value / 1_000_000_000d:0.#}B",
        };

        /// <summary>A copy of the framed picture with the name plate from the middle window.</summary>
        internal static void Portrait(Transform row, TeamStats.Line line, float x, float y, float width)
        {
            var data = OtherMods.Character((ECharacter)line.Character);
            if (data == null)
            {
                return;
            }

            if (portrait == null) // in the lobby
            {
                var face = MenuKit.Box(row, "Face", x, -y, width, width, Color.white);
                face.GetComponent<RawImage>().texture = Skins.Icon((ECharacter)line.Character);
                VotePanel.AddPortraitFrame(face);
                return;
            }

            var copy = UnityEngine.Object.Instantiate(portrait.gameObject, row, false).GetComponent<RectTransform>();
            copy.anchorMin = copy.anchorMax = copy.pivot = new Vector2(0f, 1f);
            copy.anchoredPosition = new Vector2(x, y);
            copy.localScale = Vector3.one * (width / Mathf.Max(1f, portrait.rect.width));
            var picture = copy.gameObject.RuntimeGetComponentsInChildren<RawImage>(true).FirstOrDefault(i => i.name == pictureName);
            var plate = copy.gameObject.RuntimeGetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault();
            if (picture != null)
            {
                picture.texture = Skins.Icon((ECharacter)line.Character);
            }

            if (plate != null)
            {
                plate.text = data.GetName();
            }
        }

        internal static TextMeshProUGUI Label(Transform parent, string text, float x, float y, float width, float height, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var label = MenuKit.Label(font, parent, text, x, y, width, height, size, color, align);
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true; // long names shrink before they are cut off
            label.fontSizeMin = 12f;
            label.fontSizeMax = size;
            return label;
        }

        internal static Texture IconOf(string source) => source == BigBonk.Source ? BigBonk.Icon
            : OtherMods.TryWeapon(source, out var weapon) && DataManager.Instance.weapons.ContainsKey(weapon) ? DataManager.Instance.GetWeapon(weapon)?.GetIcon()
            : OtherMods.TryItem(source, out var item) && DataManager.Instance.itemData.ContainsKey(item) ? DataManager.Instance.GetItem(item)?.GetIcon() : null;

        /// <summary>As this player's game calls it; effects such as burning have no name of their own.</summary>
        internal static string NameOf(string source)
        {
            if (OtherMods.TryWeapon(source, out var weapon) && DataManager.Instance.weapons.ContainsKey(weapon) && DataManager.Instance.GetWeapon(weapon) is { } weaponData)
            {
                return weaponData.GetName();
            }

            return OtherMods.TryItem(source, out var item) && DataManager.Instance.itemData.ContainsKey(item) && DataManager.Instance.GetItem(item) is { } itemData ? itemData.GetName()
                : source is "Unkown" or "Unknown" or "" ? "Other" : source; // the game's own spelling
        }
    }
}
