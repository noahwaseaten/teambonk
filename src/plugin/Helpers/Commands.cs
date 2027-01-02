using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Configuration;
using TeamBonk.Extensions;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>What the commands of <see cref="CommandList"/> do. They are typed in <see cref="Afk"/>.</summary>
    internal static class Commands
    {
        private const float LookSeconds = 0.5f;
        private const float StuckAgainSeconds = 15f;

        private static readonly StepsBack steps = new();
        private static float nextLook;
        private static float stuckAgainAt;

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            if (Time.unscaledTime < nextLook || GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return;
            }

            nextLook = Time.unscaledTime + LookSeconds;
            var player = GameManager.Instance.player;
            if (!player.IsDead() && player.playerMovement != null)
            {
                steps.Stand(player.transform.position.ToNumericsVector3(), player.playerMovement.grounded);
            }
        }

        internal static void Reset() => steps.Clear();

        internal static void Run(CommandList.Command command)
        {
            Plugin.Log.LogInfo($"[command] /{command.Name}");
            switch (command.Name)
            {
                case "afk":
                    Afk.Leave();
                    break;
                case "stuck":
                    Unstick();
                    break;
                case "ping":
                    SayPing();
                    break;
                case "code":
                    CopyCode();
                    break;
                case "fade":
                    ModConfig.FadeTeammateAttacks.Value = !ModConfig.FadeTeammateAttacks.Value;
                    ModConfig.Save();
                    TeammateLook.Switched();
                    Say("Teammates' attacks", ModConfig.FadeTeammateAttacks.Value ? "Faded" : "Not faded");
                    break;
                case "cards":
                    ModConfig.SmallCards.Value = !ModConfig.SmallCards.Value;
                    ModConfig.Save();
                    if (Plugin.Instance.NetPlayersDisplayer != null)
                    {
                        Plugin.Instance.NetPlayersDisplayer.RescaleAndRepositionAllCards();
                    }

                    break;
                case "report":
                    SendReport();
                    break;
            }
        }

        private static void Unstick()
        {
            var player = GameManager.Instance.player;
            var wait = stuckAgainAt - Time.unscaledTime;
            if (player.IsDead() || Assets.Scripts.Utility.MyTime.paused)
            {
                Say("Not right now", player.IsDead() ? "You're down" : "The game is paused", isBad: true);
                return;
            }

            if (wait > 0f)
            {
                Say("Not yet", $"Try again in {Mathf.CeilToInt(wait)}", isBad: true);
                return;
            }

            if (steps.Take(player.transform.position.ToNumericsVector3()) is not { } back)
            {
                Say("Can't move you", "You haven't stood anywhere else here", isBad: true);
                return;
            }

            stuckAgainAt = Time.unscaledTime + StuckAgainSeconds;
            var place = back.ToUnityVector3() + (Vector3.up * 0.5f);
            player.transform.position = place;
            var body = player.playerMovement == null ? null : player.playerMovement.rb;
            if (body != null)
            {
                body.position = place; // or the next physics step puts the player back
                body.velocity = Vector3.zero;
            }
        }

        private static void SayPing()
        {
            var players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            var known = players.GetAllPlayersExceptLocal().Select(p => (p.Name, Ms: transport.GetLatency(p.ConnectionId))).Where(p => p.Ms >= 0).ToList(); // a guest only has the host
            Say("Ping", known.Count == 0 ? "Not known yet" : string.Join(", ", known.Select(p => $"{p.Name} {p.Ms} ms")));
        }

        private static void CopyCode()
        {
            var code = Plugin.Services.GetRequiredService<NetTransportService>().Invite;
            if (string.IsNullOrEmpty(code))
            {
                Say("You don't have the code", "The host can copy it with /code", isBad: true);
                return;
            }

            try
            {
                GUIUtility.systemCopyBuffer = code;
                Say("Code copied", "For teammates who were in this run");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogInfo($"[command] The clipboard is busy: {ex.GetType().Name}");
                Say("Couldn't copy it", "Try again", isBad: true);
            }
        }

        private static void SendReport()
        {
            try
            {
                Say(Report.Copy() ? "Log copied" : "Log saved", "Paste it into the page that just opened");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[report] not made: {ex}");
                Say("That didn't work", "The log is in the BepInEx folder", isBad: true);
            }
        }

        private static void Say(string title, string detail, bool isBad = false) => Banner.ShowNews(new Banner.Message
        {
            Title = title,
            Colour = isBad ? MenuKit.Red : Color.white,
            Detail = detail,
            At = Banner.Place.Low,
        }, 3f);
    }
}
