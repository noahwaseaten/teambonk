using System;
using System.Linq;
using System.Text;
using TeamBonk.Common.Net;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>Why it did not work, and what to do about it.</summary>
    internal partial class LobbyPanel
    {
        private const float ProblemWidth = 920f;
        private const int MostModRows = 6;

        private TextMeshProUGUI problemTitle, problemText;
        private Transform problemBody;
        private GameObject problemMods;
        private CustomButton joinAnywayButton, tryAgainButton, problemUpdateButton, copyModsButton, problemBackButton;
        private SessionProblem shownProblem;

        private void BuildProblem()
        {
            problemBody = kit.Window(Dimmed(View.Problem), "Couldn't Join", 0f, 0f, ProblemWidth, 400f, () => session.Cancel(), out problemTitle);
            problemText = kit.Label(problemBody, "", 40f, 20f, ProblemWidth - 80f, 100f, 27f, Color.white, TextAlignmentOptions.Center);
            // The first one that shows is what a controller starts on.
            tryAgainButton = Add(kit.Button(problemBody, "TryAgainButton", "Try Again", 0f, 0f, () => { session.TryAgain(false); Refresh(); }, primary: true, fontSize: 28f, width: 230f));
            problemUpdateButton = Add(kit.Button(problemBody, "ProblemUpdateButton", "Update", 0f, 0f, UpdateCheck.Press, primary: true, fontSize: 28f, width: 230f));
            joinAnywayButton = Add(kit.Button(problemBody, "JoinAnywayButton", "Join Anyway", 0f, 0f, JoinAnyway, primary: true, fontSize: 28f, width: 230f));
            copyModsButton = Add(kit.Button(problemBody, "CopyModsButton", "Copy List", 0f, 0f, CopyMods, fontSize: 28f, width: 230f));
            problemBackButton = Add(kit.Button(problemBody, "ProblemBackButton", "Back", 0f, 0f, () => { session.Cancel(); Refresh(); }, fontSize: 28f, width: 230f));
        }

        private void JoinAnyway()
        {
            session.Problem?.Accept();
            session.TryAgain(true);
            Refresh();
        }

        private void RefreshProblem()
        {
            var problem = session.Problem;
            if (problem == null)
            {
                return;
            }

            if (problem.NeedsUpdate && UpdateCheck.State != UpdateCheck.Step.None)
            {
                MenuKit.SetLabel(problemUpdateButton, UpdateCheck.Note().Item2);
            }

            if (problem == shownProblem)
            {
                return;
            }

            shownProblem = problem;
            if (wantsBack && !problem.CanTryAgain)
            {
                OwnRunFile.Delete(); // there is no way back
            }

            wantsBack = false;
            Text(problemTitle, problem.Title);
            Text(problemText, problem.Text);
            if (problemMods != null)
            {
                Destroy(problemMods);
            }

            problemMods = MenuKit.Group(problemBody, "Mods");
            var y = 130f;
            foreach (var mod in problem.Mods.Take(problem.Mods.Count > MostModRows ? MostModRows - 1 : MostModRows))
            {
                ModRow(y, mod.Name, WhatToDo(mod), mod.Theirs == null ? MenuKit.Red : mod.Mine == null ? MenuKit.Green : MenuKit.Orange);
                y += 62f;
            }

            if (problem.Mods.Count > MostModRows)
            {
                ModRow(y, $"and {problem.Mods.Count - MostModRows + 1} more", "Copy List has all of them", Color.white);
                y += 62f;
            }

            y += problem.Mods.Count > 0 ? 26f : 0f;
            var buttonsShown = new (CustomButton Button, bool Shown)[]
            {
                (tryAgainButton, problem.CanTryAgain),
                (problemUpdateButton, problem.NeedsUpdate && UpdateCheck.State != UpdateCheck.Step.None),
                (joinAnywayButton, problem.CanJoinAnyway),
                (copyModsButton, problem.Mods.Count > 0),
                (problemBackButton, true),
            };
            var x = (ProblemWidth / 2f) - ((buttonsShown.Count(b => b.Shown) - 1) * 130f);
            foreach (var (button, shown) in buttonsShown)
            {
                Show(button, shown);
                if (shown)
                {
                    button.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, -y);
                    x += 260f;
                }
            }

            MenuKit.SetLabel(copyModsButton, "Copy List");
            problemBody.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(ProblemWidth, y + 175f);
        }

        [HideFromIl2Cpp]
        private void ModRow(float y, string name, string what, Color colour)
        {
            var card = kit.Card(problemMods.transform, "Mod", 40f, y, ProblemWidth - 80f, 54f);
            var left = kit.Label(card, name, 18f, 0f, 400f, 54f, 26f, Color.white, TextAlignmentOptions.Left);
            var right = kit.Label(card, what, 430f, 0f, 392f, 54f, 23f, colour, TextAlignmentOptions.Right);
            left.richText = right.richText = false; // the host's list
            OneLine(left);
            ShrinkToFit(left, 17f);
            OneLine(right);
            ShrinkToFit(right, 15f);
        }

        [HideFromIl2Cpp]
        private static string WhatToDo(ModDifference mod)
        {
            // Of what a mod adds, the version is only the kind and its number.
            var kind = mod.IsContent ? (mod.Theirs ?? mod.Mine).Split(' ')[0] : "";
            return mod.Mine == null ? mod.IsContent ? $"You don't have this {kind}" : $"Install {mod.Theirs}"
                : mod.Theirs == null ? mod.IsContent ? $"The host doesn't have this {kind}" : "The host doesn't have it"
                : mod.IsContent ? $"Not the same {kind}" : $"You have {mod.Mine}, the host {mod.Theirs}";
        }

        private void CopyMods()
        {
            var list = new StringBuilder("Different mods in TeamBonk:\n");
            foreach (var mod in session.Problem?.Mods ?? Array.Empty<ModDifference>())
            {
                list.Append("- ").Append(mod.Name).Append(": ").Append(WhatToDo(mod)).Append('\n');
            }

            Copy(list.ToString(), "");
            MenuKit.SetLabel(copyModsButton, "Copied");
        }
    }
}
