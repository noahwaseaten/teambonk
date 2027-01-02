using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Scripts.NetPlayer
{
    public class NetPlayersDisplayer : MonoBehaviour
    {
        private List<NetPlayerCard> playerCards;
        private IPlayerManagerService playerManagerService;

        private const int MAX_PLAYERS = 5;
        private const float MIN_CARD_HEIGHT = 150f;
        private const float MAX_CARD_HEIGHT = 250f;
        private const float MAX_CARD_SPACING = 15f;
        private const float MIN_CARD_SPACING = 5f;
        private const float LEFT_MARGIN = 10f;
        private const float START_Y_OFFSET = 60f; // from the middle of the screen, below the quests
        private const float AVAILABLE_HEIGHT = 500f;
        private static int SlimFrom => Configuration.ModConfig.SmallCards.Value ? 1 : 4; // teammates, so five players
        private const float SLIM_SCALE = 0.8f;
        private const float HELP_SCALE = 1f;
        private const float GROW_SPEED = 1.5f;

        private void Awake()
        {
            playerCards = new List<NetPlayerCard>();
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        }

        private bool isHidden;

        /// <summary>The cards share the left edge with the inventory panel of every reward window.</summary>
        private void LateUpdate()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            var hide = windows != null && windows.encounterInProgress;
            if (hide != isHidden)
            {
                isHidden = hide;
                foreach (var card in playerCards)
                {
                    card.SetHidden(hide);
                }
            }

            if (!hide && playerCards.Count >= SlimFrom)
            {
                GrowForHelp();
            }
        }

        /// <summary>Among five small cards, the one that matters grows and the others make room.</summary>
        private void GrowForHelp()
        {
            var moved = false;
            foreach (var card in playerCards)
            {
                if (card.GetRectTransform() == null)
                {
                    continue; // gone with the stage
                }

                var wanted = card.NeedsHelp ? HELP_SCALE : SLIM_SCALE;
                if (card.Scale != wanted)
                {
                    card.SetScale(Mathf.MoveTowards(card.Scale, wanted, Time.unscaledDeltaTime * GROW_SPEED));
                    moved = true;
                }
            }

            if (moved)
            {
                PlaceAllCards();
            }
        }

        public void ResetCards()
        {
            ClearAllPlayers();
        }

        internal void ShowFind(uint playerId, EItem item)
        {
            var data = DataManager.Instance.GetItem(item);
            if (data != null && data.rarity == EItemRarity.Legendary)
            {
                playerCards.FirstOrDefault(card => card.Player.ConnectionId == playerId)?.ShowFind(data);
            }
        }

        public void RemovePlayer(uint playerId)
        {
            var toRemove = playerCards.FirstOrDefault(card => card.Player.ConnectionId == playerId);

            if (toRemove == null)
            {
                return; // the cards went with the stage
            }

            toRemove.Destroy();
            playerCards.Remove(toRemove);
            RescaleAndRepositionAllCards();
        }

        public void AddPlayer(Player player)
        {
            RemovePlayer(player.ConnectionId); // somebody who came back had two

            if (playerCards.Count >= MAX_PLAYERS)
            {
                Plugin.Log.LogWarning($"Cannot add more players. Maximum of {MAX_PLAYERS} reached.");
                return;
            }

            float cardHeight = CalculateCardHeight(playerCards.Count + 1);

            var playerCard = this.gameObject.AddComponent<NetPlayerCard>();

            playerCard.Initialize(player, UiManager.Instance.encounterWindows.transform);

            var inventory = playerManagerService.FindPlayerInventory(player.ConnectionId);
            if (inventory != null)
            {
                playerCard.SetInventory(inventory);
            }

            var rectTransform = playerCard.GetRectTransform();
            if (rectTransform != null)
            {
                rectTransform.anchorMin = new Vector2(0, 0.5f);
                rectTransform.anchorMax = new Vector2(0, 0.5f);
                rectTransform.pivot = new Vector2(0, 1f); // they grow downwards

                float yOffset = CalculateYOffset(playerCards.Count, cardHeight);
                rectTransform.anchoredPosition = new Vector2(LEFT_MARGIN, yOffset);
            }

            playerCards.Add(playerCard);
            if (isHidden)
            {
                playerCard.SetHidden(true);
            }

            RescaleAndRepositionAllCards();

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player.ConnectionId);
            if (netPlayer != null)
            {
                netPlayer.UpdateMinimapIconColor();
            }
        }

        public void OnUpdate(PlayerUpdate playerUpdate)
        {
            UpdatePlayerInventory(playerUpdate.ConnectionId, playerUpdate.Inventory);
        }

        private void UpdatePlayerInventory(uint playerId, InventoryInfo inventoryInfo)
        {
            foreach (var playerCard in playerCards)
            {
                if (playerCard.Player.ConnectionId == playerId)
                {
                    foreach (var weapon in inventoryInfo.WeaponInfos)
                    {
                        playerCard.UpdateWeaponLevel((EWeapon)weapon.EWeapon, (int)weapon.Level);
                    }

                    foreach (var tome in inventoryInfo.TomeInfos)
                    {
                        playerCard.UpdateTomeLevel((ETome)tome.ETome, (int)tome.Level);
                    }
                }
            }
        }

        private void ClearAllPlayers()
        {
            for (int i = 0; i < playerCards.Count; i++)
            {
                if (playerCards[i] != null)
                {
                    playerCards[i].Destroy();
                }
            }

            playerCards.Clear();

            Plugin.Log.LogInfo("Cleared all player cards");
        }

        private float CalculateCardSpacing(int playerCount)
        {
            if (playerCount <= 2)
                return MAX_CARD_SPACING;
            if (playerCount >= 6)
                return MIN_CARD_SPACING;

            float t = (playerCount - 2) / 4.0f;
            return Mathf.Lerp(MAX_CARD_SPACING, MIN_CARD_SPACING, t);
        }

        private float CalculateCardHeight(int playerCount)
        {
            if (playerCount <= 0) return MAX_CARD_HEIGHT;

            float spacing = CalculateCardSpacing(playerCount);
            float totalSpacing = (playerCount - 1) * spacing;

            float availableForCards = AVAILABLE_HEIGHT - totalSpacing;

            float cardHeight = availableForCards / playerCount;

            cardHeight = Mathf.Clamp(cardHeight, MIN_CARD_HEIGHT, MAX_CARD_HEIGHT);

            return cardHeight;
        }

        private float CalculateYOffset(int cardIndex, float cardHeight)
        {
            float totalOffset = START_Y_OFFSET;

            float spacing = CalculateCardSpacing(playerCards.Count);

            for (int i = 0; i < cardIndex; i++)
            {
                float actualCardHeight;
                if (i < playerCards.Count)
                {
                    actualCardHeight = playerCards[i].GetActualHeight();
                }
                else
                {
                    actualCardHeight = cardHeight * 1.11f;
                }

                totalOffset -= (actualCardHeight + spacing);
            }

            return totalOffset;
        }

        internal void RescaleAndRepositionAllCards()
        {
            if (playerCards.Count == 0) return;

            float cardHeight = CalculateCardHeight(playerCards.Count);
            var isSlim = playerCards.Count >= SlimFrom;
            foreach (var card in playerCards)
            {
                card.SetSlim(isSlim);
                if (isSlim)
                {
                    card.SetScale(card.NeedsHelp ? HELP_SCALE : SLIM_SCALE);
                }
                else
                {
                    card.Resize(cardHeight);
                }
            }

            PlaceAllCards();
        }

        private void PlaceAllCards()
        {
            for (int i = 0; i < playerCards.Count; i++)
            {
                var cardRect = playerCards[i].GetRectTransform();
                if (cardRect != null)
                {
                    float yOffset = CalculateYOffset(i, 0f);
                    cardRect.anchoredPosition = new Vector2(LEFT_MARGIN, yOffset);
                }
            }
        }

#if DEBUG
        internal void TestVitals(uint player, int hp, int max)
        {
            var card = playerCards.First(c => c.Player.ConnectionId == player);
            card.TestVitals = (hp, max);
            card.SetInventory(GameManager.Instance.player.inventory);
        }
#endif

        private void OnDestroy()
        {
            ClearAllPlayers();
        }
    }
}
