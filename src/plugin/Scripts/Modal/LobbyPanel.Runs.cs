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
        private const float RunsGap = 26f;
        private const float RunLeft = 30f + RunsListWidth + RunsGap;
        private const float DetailsLeft = RunLeft + TeamSummary.RowWidth + RunsGap;
        private const float RunsWidth = DetailsLeft + TeamDetails.Width + 30f;

        private CustomButton runsButton;
        private Transform runsBody;
        private GameObject runsContent, runDetails;
        private readonly List<CustomButton> runPlayers = [];

        private void BuildRuns() => runsBody = kit.Window(Dimmed(View.Runs), "Past Runs", 0f, 0f, RunsWidth, 940f, () => SetView(View.Home), out _);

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
            kit.Label(content, $"{NameOf(run)}  <color=#FFFFFF>{(int)run.Seconds / 60}:{(int)run.Seconds % 60:00}</color>", RunLeft + 4f, 24f, 800f, 44f, 34f, MenuKit.Yellow, TextAlignmentOptions.Left);
            kit.Label(content, run.Won ? "Won" : run.Stage > 0 ? "" : "Lost", DetailsLeft, 24f, TeamDetails.Width - 4f, 44f, 30f, run.Won ? MenuKit.Green : MenuKit.Soft, TextAlignmentOptions.Right);

            TeamSummary.UseFont(mainMenu.btnPlay.GetComponentInChildren<TextMeshProUGUI>().font);
            runPlayers.Clear();
            var colours = run.Team.Select(l => l.Stats.PlayerId).OrderBy(id => id).ToList();
            var total = Math.Max(1d, run.Team.Sum(l => l.Stats.Damage));
            var most = Math.Max(1d, run.Team.Max(l => l.Stats.Damage));
            for (var i = 0; i < run.Team.Count; i++)
            {
                var (slot, line) = (i, run.Team[i]);
                var row = kit.Tile(content, $"Player{i}", RunLeft, 86f + (i * (TeamSummary.RowHeight + 8f)), TeamSummary.RowWidth, TeamSummary.RowHeight, () => ShowPlayer(run, slot), false);
                TeamSummary.FillRow(row.transform, line, line.Stats.Damage / total, line.Stats.Damage / most, TeamSummary.Title(run.Team, line), PlayerColours.At(colours.IndexOf(line.Stats.PlayerId)));
                row.Hovered = isOn => // as on the end screen
                {
                    if (isOn)
                    {
                        ShowPlayer(run, slot);
                    }
                };
                runPlayers.Add(row);
            }

            ShowPlayer(run, 0);
        }

        /// <summary>The one the mouse was on last stays.</summary>
        [HideFromIl2Cpp]
        private void ShowPlayer(PastRuns.Run run, int index)
        {
            if (runDetails != null)
            {
                runDetails.SetActive(false);
                Destroy(runDetails);
            }

            for (var i = 0; i < runPlayers.Count; i++)
            {
                kit.SetBlue(runPlayers[i], i == index);
            }

            var line = run.Team[index];
            var place = run.Team.Select(l => l.Stats.PlayerId).OrderBy(id => id).ToList().IndexOf(line.Stats.PlayerId);
            var root = MenuKit.Box(runsContent.transform, "Details", DetailsLeft, 86f, TeamDetails.Width, TeamDetails.Height, Color.clear);
            runDetails = root.gameObject;
            TeamDetails.Fill(root, line, run.Team, run.Builds?.GetValueOrDefault(line.Stats.PlayerId), PlayerColours.At(place));
        }

        [HideFromIl2Cpp]
        private static string NameOf(PastRuns.Run run) => run.Stage > 0 ? $"Endless, stage {run.Stage}" : $"{run.Map}, tier {run.Tier}";

        private static string When(DateTime at) =>
            at.Date == DateTime.Today ? $"Today, {at:H:mm}"
            : at.Date == DateTime.Today.AddDays(-1) ? $"Yesterday, {at:H:mm}"
            : at.ToString("d MMM, H:mm", System.Globalization.CultureInfo.InvariantCulture);
    }
}
