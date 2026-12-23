using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data;
using Assets.Scripts.Managers;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>The last runs, with what the end screen said about everyone.</summary>
    internal partial class LobbyPanel
    {
        private const float RunsListWidth = 360f;
        private const float RunRowWidth = 1040f;

        private CustomButton runsButton;
        private Transform runsBody;
        private GameObject runsContent;

        private void BuildRuns() => runsBody = kit.Window(Dimmed(View.Runs), "Past Runs", 0f, 0f, 1500f, 940f, () => SetView(View.Home), out _);

        private void OpenRuns()
        {
            ShowRun(0);
            SetView(View.Runs);
        }

        private void ShowRun(int index)
        {
            if (runsContent != null)
            {
                runsContent.SetActive(false); // its buttons must be gone when the window lists them
                Destroy(runsContent);
            }

            runsContent = MenuKit.Group(runsBody, "Content");
            var content = runsContent.transform;
            var runs = PastRuns.All;
            for (var i = 0; i < runs.Count; i++)
            {
                var slot = i;
                var entry = kit.Tile(content, $"Run{i}", 30f, 24f + (i * 82f), RunsListWidth, 74f, () => ShowRun(slot), i == index);
                kit.Label(entry.transform, NameOf(runs[i]), 18f, 8f, RunsListWidth - 120f, 32f, 26f, Color.white).enableWordWrapping = false;
                kit.Label(entry.transform, When(runs[i].At), 18f, 39f, RunsListWidth - 120f, 26f, 20f, MenuKit.Soft).enableWordWrapping = false;
                if (runs[i].Won)
                {
                    kit.Label(entry.transform, "Won", RunsListWidth - 100f, 0f, 82f, 70f, 24f, MenuKit.Green, TextAlignmentOptions.Right);
                }

                if (i == index)
                {
                    ButtonManager.ForceHoverButton(entry);
                }
            }

            var run = runs[index];
            var right = MenuKit.Box(content, "Run", 30f + RunsListWidth + 35f, 24f, RunRowWidth, 830f, Color.clear);
            kit.Label(right, $"{NameOf(run)}  <color=#FFFFFF>{(int)run.Seconds / 60}:{(int)run.Seconds % 60:00}</color>", 4f, 0f, 700f, 44f, 34f, MenuKit.Yellow, TextAlignmentOptions.Left);
            kit.Label(right, run.Won ? "Won" : run.Stage > 0 ? "" : "Lost", 700f, 0f, RunRowWidth - 704f, 44f, 30f, run.Won ? MenuKit.Green : MenuKit.Soft, TextAlignmentOptions.Right);

            var colours = run.Team.Select(l => l.Stats.PlayerId).OrderBy(id => id).ToList();
            var total = Math.Max(1d, run.Team.Sum(l => l.Stats.Damage));
            var most = Math.Max(1d, run.Team.Max(l => l.Stats.Damage));
            for (var i = 0; i < run.Team.Count; i++)
            {
                var line = run.Team[i];
                PlayerRow(right, 56f + (i * 128f), line, PlayerColours.At(colours.IndexOf(line.Stats.PlayerId)), line.Stats.Damage / total, line.Stats.Damage / most, TeamSummary.Title(run.Team, line));
            }
        }

        [HideFromIl2Cpp]
        private void PlayerRow(Transform parent, float y, TeamStats.Line line, Color colour, double share, double length, string honour)
        {
            const float left = 122f;
            const float barWidth = RunRowWidth - left - 20f;
            var card = kit.Card(parent, "Player", 0f, y, RunRowWidth, 120f);
            kit.Portrait(card, 14f, 14f, 92f).texture = Skins.Icon((ECharacter)line.Character);
            var name = kit.Label(card, line.Name, left, 8f, 500f, 32f, 27f, colour, TextAlignmentOptions.Left);
            name.richText = false; // players choose their names
            OneLine(name);
            kit.Label(card, honour, RunRowWidth - 320f, 8f, 300f, 32f, 23f, MenuKit.Orange, TextAlignmentOptions.Right);

            MenuKit.Box(card, "Bar", left, 42f, barWidth, 24f, Color.black);
            MenuKit.Box(card, "Damage", left, 42f, (float)(barWidth * length), 24f, colour * new Color(0.55f, 0.55f, 0.55f)); // darker: white numbers stand on it
            kit.Label(card, $"{line.Stats.Damage:N0} damage", left + 10f, 42f, 400f, 24f, 20f, Color.white, TextAlignmentOptions.Left);
            kit.Label(card, $"{share:P0}", left, 42f, barWidth - 10f, 24f, 20f, Color.white, TextAlignmentOptions.Right);

            var cells = TeamSummary.Cells(line.Stats);
            for (var i = 0; i < cells.Length; i++)
            {
                var cell = kit.Label(card, $"{cells[i].Name} <color=#F0FF00>{cells[i].Value}</color>", left + (i % 5 * 180f), 70f + (i / 5 * 22f), 176f, 22f, 19f, Color.white, TextAlignmentOptions.Left);
                ShrinkToFit(cell, 13f);
            }
        }

        [HideFromIl2Cpp]
        private static string NameOf(PastRuns.Run run) => run.Stage > 0 ? $"Endless, stage {run.Stage}" : $"{run.Map}, tier {run.Tier}";

        private static string When(DateTime at) =>
            at.Date == DateTime.Today ? $"Today, {at:H:mm}"
            : at.Date == DateTime.Today.AddDays(-1) ? $"Yesterday, {at:H:mm}"
            : at.ToString("d MMM, H:mm", System.Globalization.CultureInfo.InvariantCulture);
    }
}
