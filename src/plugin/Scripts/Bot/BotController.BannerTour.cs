using System.Linq;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_BANNERS=1: shows one banner of every kind, one after the other, over whatever is going on.</summary>
    public partial class BotController
    {
        private const float BannerSeconds = 1.6f;
        private static readonly bool bannerTour = System.Environment.GetEnvironmentVariable("TB_BANNERS") == "1";
        private int bannerAt;
        private float nextBannerTime;

        private void TickBannerTour()
        {
            if (!bannerTour || Time.unscaledTime < nextBannerTime)
            {
                return;
            }

            nextBannerTime = Time.unscaledTime + BannerSeconds;
            var team = playerManagerService.GetAllPlayers().Select(p => p.ConnectionId).ToArray();
            var other = team.Where(id => !playerManagerService.IsLocalConnectionId(id)).ToArray();
            Banner.Message[] all =
            [
                Banner.Choosing(other),
                Banner.Choosing(team),
                new() { Title = "Pick one!", Colour = MenuKit.Orange, Detail = "The first one is picked for you in 7", TimeLeft = 0.7f },
                new() { Title = "Level up!", Colour = MenuKit.Yellow, Detail = "You choose in 2", At = Banner.Place.Low },
                new() { Title = $"{Banner.Names(other)} is down!", Colour = MenuKit.Red, Detail = "Stand in the ring at their grave", Players = other },
                new() { Title = $"{Banner.Names(other)} is back!", Colour = MenuKit.Green, Players = other },
                new() { Title = "Skeleton King has appeared!", Colour = MenuKit.Red },
                new() { Title = "Ready to choose?", Key = "Space", Detail = "Let go of it, or just click" },
                new() { Title = "Your team is still fighting!", Colour = MenuKit.Orange, Detail = "Pauses once everyone is in the menu", Players = team, Dimmed = other, At = Banner.Place.Bottom },
                new() { Title = "Endless - Stage 3: Forest 3 of 3, big boss next", Colour = MenuKit.Yellow, Detail = "Find the portal to go on" },
            ];
            if (bannerAt < all.Length)
            {
                Banner.Show("tour" + bannerAt, all[bannerAt++], BannerSeconds);
            }
        }
    }
}
