using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;

namespace TeamBonk.Helpers
{
    /// <summary>"Item trading" in the lobby's options: everyone can hand one item to a teammate on every stage.</summary>
    internal static class ItemGifts
    {
        /// <summary>By giver, the stage of their last gift. A stage is known by its GameManager: every one brings its own.</summary>
        private static readonly Dictionary<uint, int> given = [];

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();

        internal static bool IsOn => Plugin.Services.GetRequiredService<ILobbySettingsService>().ItemTrading;

        internal static bool HasGiven => HasGivenHere(Players.GetLocalPlayer().ConnectionId);

        private static bool HasGivenHere(uint player) => given.TryGetValue(player, out var stage) && stage == GameManager.Instance.GetInstanceID();

        internal static void Reset() => given.Clear();

        /// <summary>What the local player owns and could hand over: things from chests, not keys and other things a quest needs.</summary>
        internal static List<ItemData> Giveable()
        {
            var mine = GameManager.Instance.player.inventory.itemInventory;
            var all = new List<ItemData>();
            foreach (var item in mine.items.Keys)
            {
                var data = DataManager.Instance.GetItem(item);
                if (data != null && data.inItemPool && mine.GetAmount(item) > 0)
                {
                    all.Add(data);
                }
            }

            return all.OrderByDescending(d => d.rarity).ThenBy(d => d.GetName()).ToList();
        }

        internal static bool CanGiveTo(uint player) => IsOn && !HasGiven && !GameManager.Instance.player.IsDead()
            && Players.GetPlayer(player) is { } them && them.Hp > 0 && Players.FindPlayerInventory(player) != null;

        internal static void Give(uint to, EItem item)
        {
            var mine = GameManager.Instance.player.inventory.itemInventory;
            if (!CanGiveTo(to) || mine.GetAmount(item) < 1)
            {
                return;
            }

            var me = Players.GetLocalPlayer().ConnectionId;
            given[me] = GameManager.Instance.GetInstanceID();
            var gift = new ItemGiven { OwnerId = me, ToId = to, EItem = (int)item };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (transport.IsHost() == true)
            {
                transport.SendToAllClients(gift, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(gift, NetDelivery.ReliableOrdered);
            }

            mine.RemoveItem(item, true); // after the gift: the host looks whether we have it
            Plugin.Log.LogInfo($"[gift] Gave {item} away, {mine.GetAmount(item)} left.");
        }

        /// <summary>False for a gift that nobody may have. The host passes on only the others.</summary>
        internal static bool Receive(ItemGiven gift)
        {
            if (GameManager.Instance?.player == null)
            {
                return false;
            }

            var item = (EItem)gift.EItem;
            var data = DataManager.Instance.itemData.ContainsKey(item) ? DataManager.Instance.GetItem(item) : null;
            var isHost = Plugin.Services.GetRequiredService<INetTransport>().IsHost() == true;
            if (!IsOn || data == null || !data.inItemPool || gift.OwnerId == gift.ToId || Players.GetPlayer(gift.ToId) == null || HasGivenHere(gift.OwnerId)
                || (isHost && !(Players.FindPlayerInventory(gift.OwnerId)?.itemInventory.GetAmount(item) > 0)))
            {
                Plugin.Log.LogWarning($"[gift] Refused item {gift.EItem} of player {gift.OwnerId}.");
                return false;
            }

            given[gift.OwnerId] = GameManager.Instance.GetInstanceID();
            if (gift.ToId != Players.GetLocalPlayer().ConnectionId)
            {
                return true;
            }

            var mine = GameManager.Instance.player.inventory.itemInventory;
            mine.AddItem(item);
            Plugin.Log.LogInfo($"[gift] Got {item}, {mine.GetAmount(item)} now.");
            Banner.ShowNews(new Banner.Message { Title = data.GetName(), Colour = MenuKit.Green, Detail = $"From {Players.GetPlayer(gift.OwnerId)?.Name}", Picture = data.GetIcon() }, 3f);
            return true;
        }
    }
}
