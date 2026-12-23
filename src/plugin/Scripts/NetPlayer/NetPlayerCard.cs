using Assets.Scripts._Data.Tomes;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.NetPlayer
{
    public class NetPlayerCard : MonoBehaviour
    {
        private GameObject cardContainer;
        private RawImage Icon { get; set; }
        private GameObject iconBorder;
        private Image borderImage;
        private ECharacter Character { get; set; }
        public Player Player { get; private set; }
        private PlayerInventory Inventory { get; set; }
        public Color PlayerColor { get; private set; }

        private DisplayBar healthBar;
        private DisplayBar shieldBar;
        private CustomInventoryHud customInventoryHud;
        private TextMeshProUGUI playerNameText;
        private TextMeshProUGUI latencyText;

        private float previousHp = 0f;
        private float previousShield = 0f;
        private float currentCardHeight = 0f;

        private const float HEALTH_BAR_WIDTH_RATIO = 3.5f;
        private const float INVENTORY_ICON_SIZE_RATIO = 0.5f; // two rows beside the portrait
        private const float ICON_SIZE_RATIO = 0.40f;
        private const float HEALTH_BAR_HEIGHT_RATIO = 0.15f;
        private const float NAME_TEXT_HEIGHT_RATIO = 0.15f;
        private const float LATENCY_TEXT_HEIGHT_RATIO = 0.15f;
        private const float SPACING = 0.02f;
        private const float BORDER_THICKNESS = 3f;
        private const float BAR_LATENCY_GAP_RATIO = 0.04f;
        private const int BadLatency = 150;

        // The seam: latency comes from whichever transport is carrying the session.
        private INetTransport udpClientService;

        protected void Awake()
        {
            udpClientService = Plugin.Services.GetService<INetTransport>();
        }

        public void Initialize(Player player, RawImage iconTemplate, Transform parent, float cardHeight)
        {
            Player = player;
            Character = (ECharacter)player.Character;
            PlayerColor = PlayerColours.Of(player.ConnectionId);
            currentCardHeight = cardHeight;

            float iconSize = GetIconSize(cardHeight);
            float healthBarWidth = GetHealthBarWidth(cardHeight);
            float healthBarHeight = GetHealthBarHeight(cardHeight);
            float spacing = GetSpacing(cardHeight);
            float nameTextHeight = GetNameTextHeight(cardHeight);
            float latencyTextHeight = GetLatencyTextHeight(cardHeight);
            float inventoryIconSize = GetInventoryIconSize(cardHeight);

            cardContainer = new GameObject($"PlayerCard_{Player.ConnectionId}_{Character}");
            cardContainer.transform.SetParent(parent, false);
            var containerRect = cardContainer.AddComponent<RectTransform>();

            iconBorder = new GameObject("IconBorder");
            iconBorder.transform.SetParent(cardContainer.transform, false);
            var borderRect = iconBorder.AddComponent<RectTransform>();
            borderRect.anchorMin = new Vector2(0, 1f);
            borderRect.anchorMax = new Vector2(0, 1f);
            borderRect.pivot = new Vector2(0, 1f);
            borderRect.anchoredPosition = new Vector2(0, -nameTextHeight - spacing);
            borderRect.sizeDelta = new Vector2(iconSize, iconSize);

            borderImage = iconBorder.AddComponent<Image>();
            borderImage.color = PlayerColor;

            Icon = Object.Instantiate(iconTemplate, iconBorder.transform);
            Icon.name = $"Icon_{Player.ConnectionId}_{Character}";
            Icon.texture = Skins.Icon((ECharacter)Player.Character);
            var iconRect = Icon.GetComponent<RectTransform>();
            if (iconRect != null)
            {
                iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = Vector2.zero;
                iconRect.sizeDelta = new Vector2(iconSize - BORDER_THICKNESS * 2, iconSize - BORDER_THICKNESS * 2);
            }

            var nameTextObj = new GameObject("PlayerNameText");
            nameTextObj.transform.SetParent(cardContainer.transform, false);
            var nameTextRect = nameTextObj.AddComponent<RectTransform>();
            nameTextRect.anchorMin = new Vector2(0, 1f);
            nameTextRect.anchorMax = new Vector2(0, 1f);
            nameTextRect.pivot = new Vector2(0, 1f);
            nameTextRect.anchoredPosition = Vector2.zero;
            nameTextRect.sizeDelta = new Vector2(iconSize, nameTextHeight);

            playerNameText = nameTextObj.AddComponent<TextMeshProUGUI>();
            playerNameText.text = player.Name;
            playerNameText.alignment = TextAlignmentOptions.Left;
            playerNameText.fontSize = nameTextHeight * 0.8f;
            playerNameText.enableAutoSizing = false;
            playerNameText.color = PlayerColor;
            playerNameText.richText = false; // players choose their names
            playerNameText.fontStyle = FontStyles.Bold;
            playerNameText.overflowMode = TextOverflowModes.Overflow;
            playerNameText.enableWordWrapping = false;

            var healthBarObj = new GameObject("HealthBar");
            healthBarObj.transform.SetParent(cardContainer.transform, false);
            healthBar = healthBarObj.AddComponent<DisplayBar>();
            healthBar.Initialize(
                cardContainer.transform,
                new Vector2(0, -iconSize - spacing - nameTextHeight - spacing),
                iconSize,
                healthBarHeight,
                new Color(1f, 0f, 0f, 1f)
            );

            var shieldBarObj = new GameObject("XpBar");
            shieldBarObj.transform.SetParent(cardContainer.transform, false);
            shieldBar = shieldBarObj.AddComponent<DisplayBar>();
            shieldBar.Initialize(
                cardContainer.transform,
                new Vector2(iconSize + spacing, -iconSize - spacing - nameTextHeight - spacing),
                iconSize,
                healthBarHeight,
                new Color(0f, 1f, 1f, 1f)
            );

            var latencyTextObj = new GameObject("LatencyText");
            latencyTextObj.transform.SetParent(cardContainer.transform, false);

            var latencyRect = latencyTextObj.AddComponent<RectTransform>();

            latencyText = latencyTextObj.AddComponent<TextMeshProUGUI>();
            latencyText.text = "0ms";
            latencyText.fontSize = latencyTextHeight * 0.8f;
            latencyText.alignment = TextAlignmentOptions.Left;
            latencyText.enableAutoSizing = false;
            latencyText.color = Color.green;
            latencyText.overflowMode = TextOverflowModes.Overflow;
            latencyText.enableWordWrapping = false;

            latencyRect.sizeDelta = new Vector2(
                currentCardHeight * 0.25f,
                latencyTextHeight
            );

            var weaponParentObj = new GameObject("WeaponParent");
            weaponParentObj.transform.SetParent(cardContainer.transform, false);
            var weaponParentRect = weaponParentObj.AddComponent<RectTransform>();
            weaponParentRect.anchorMin = new Vector2(0, 1f);
            weaponParentRect.anchorMax = new Vector2(0, 1f);
            weaponParentRect.pivot = new Vector2(0, 1f);
            weaponParentRect.anchoredPosition = new Vector2(iconSize + spacing, -nameTextHeight - spacing);
            weaponParentRect.sizeDelta = new Vector2(healthBarWidth, inventoryIconSize);

            var tomeParentObj = new GameObject("TomeParent");
            tomeParentObj.transform.SetParent(cardContainer.transform, false);
            var tomeParentRect = tomeParentObj.AddComponent<RectTransform>();
            tomeParentRect.anchorMin = new Vector2(0, 1f);
            tomeParentRect.anchorMax = new Vector2(0, 1f);
            tomeParentRect.pivot = new Vector2(0, 1f);
            tomeParentRect.anchoredPosition = new Vector2(iconSize + spacing, -nameTextHeight - spacing - inventoryIconSize);
            tomeParentRect.sizeDelta = new Vector2(healthBarWidth, inventoryIconSize);

            var originalInventoryHud = Il2CppFindHelper.FindAllGameObjects()
                .FirstOrDefault(go => go.GetComponent<InventoryHud>() != null)?.GetComponent<InventoryHud>();
            var itemPrefab = originalInventoryHud != null && originalInventoryHud.itemContainerPrefab != null ? originalInventoryHud.itemContainerPrefab
                : UiManager.Instance?.pause?.inventory?.itemContainerPrefab; // early in a stage the other is not there yet

            if (itemPrefab != null)
            {
                var inventoryHudObj = new GameObject("CustomInventoryHud");
                inventoryHudObj.transform.SetParent(cardContainer.transform, false);
                customInventoryHud = inventoryHudObj.AddComponent<CustomInventoryHud>();
                customInventoryHud.SetOwner(player.ConnectionId);
                customInventoryHud.Initialize(
                    weaponParentObj.transform,
                    tomeParentObj.transform,
                    itemPrefab,
                    inventoryIconSize
                );

                foreach (var item in player.Inventory.WeaponInfos)
                {
                    customInventoryHud.AddWeapon(DataManager.Instance.GetWeapon((EWeapon)item.EWeapon));
                }

                foreach (var item in player.Inventory.TomeInfos)
                {
                    customInventoryHud.AddTome(DataManager.Instance.GetTome((ETome)item.ETome));
                }
            }
            else
            {
                Plugin.Log.LogWarning("Could not find original InventoryHud or itemContainerPrefab");
            }

            float totalHeight = iconSize + spacing + nameTextHeight + spacing + healthBarHeight;
            containerRect.sizeDelta = new Vector2(iconSize + spacing + healthBarWidth, totalHeight);

            UpdateLatencyPosition();
        }

        public void SetPlayeInventory(PlayerInventory inventory)
        {
            Inventory = inventory;
            UpdateDisplayBars(true);
        }

        public void Resize(float cardHeight)
        {
            if (cardContainer == null) return;

            currentCardHeight = cardHeight;

            float iconSize = GetIconSize(cardHeight);
            float healthBarWidth = GetHealthBarWidth(cardHeight);
            float healthBarHeight = GetHealthBarHeight(cardHeight);
            float spacing = GetSpacing(cardHeight);
            float nameTextHeight = GetNameTextHeight(cardHeight);
            float latencyTextHeight = GetLatencyTextHeight(cardHeight);
            float inventoryIconSize = GetInventoryIconSize(cardHeight);

            if (iconBorder != null)
            {
                var borderRect = iconBorder.GetComponent<RectTransform>();
                borderRect.anchoredPosition = new Vector2(0, -nameTextHeight - spacing);
                borderRect.sizeDelta = new Vector2(iconSize, iconSize);
            }

            var iconRect = Icon.GetComponent<RectTransform>();
            iconRect.sizeDelta = new Vector2(iconSize - BORDER_THICKNESS * 2, iconSize - BORDER_THICKNESS * 2);

            if (playerNameText != null)
            {
                var nameRect = playerNameText.GetComponent<RectTransform>();
                nameRect.anchoredPosition = Vector2.zero;
                nameRect.sizeDelta = new Vector2(iconSize, nameTextHeight);
                playerNameText.fontSize = nameTextHeight * 0.8f;
            }

            if (latencyText != null)
            {
                var latencyRect = latencyText.GetComponent<RectTransform>();
                latencyRect.anchoredPosition = new Vector2(
                    iconSize + spacing,
                    -iconSize - spacing
                );

                latencyRect.sizeDelta = new Vector2(currentCardHeight * 0.25f, latencyTextHeight);

                latencyText.fontSize = latencyTextHeight * 0.8f;
            }

            if (healthBar != null)
            {
                var healthBarRect = healthBar.GetRectTransform();
                if (healthBarRect != null)
                {
                    healthBarRect.anchoredPosition = new Vector2(0, -iconSize - spacing - nameTextHeight - spacing);
                }
                healthBar.Resize(iconSize, healthBarHeight);
            }

            if (shieldBar != null)
            {
                var shieldBarRect = shieldBar.GetRectTransform();
                if (shieldBarRect != null)
                {
                    shieldBarRect.anchoredPosition = new Vector2(iconSize + spacing, -iconSize - spacing - nameTextHeight - spacing);
                }
                shieldBar.Resize(iconSize, healthBarHeight);
            }

            if (customInventoryHud != null)
            {
                customInventoryHud.Resize(inventoryIconSize);

                var weaponParent = cardContainer.transform.Find("WeaponParent");
                if (weaponParent != null)
                {
                    var weaponRect = weaponParent.GetComponent<RectTransform>();
                    weaponRect.anchoredPosition = new Vector2(iconSize + spacing, -nameTextHeight - spacing);
                    weaponRect.sizeDelta = new Vector2(healthBarWidth, inventoryIconSize);
                }

                var tomeParent = cardContainer.transform.Find("TomeParent");
                if (tomeParent != null)
                {
                    var tomeRect = tomeParent.GetComponent<RectTransform>();
                    tomeRect.anchoredPosition = new Vector2(iconSize + spacing, -nameTextHeight - spacing - inventoryIconSize);
                    tomeRect.sizeDelta = new Vector2(healthBarWidth, inventoryIconSize);
                }
            }

            float totalHeight = iconSize + spacing + nameTextHeight + spacing + healthBarHeight;
            var containerRect = cardContainer.GetComponent<RectTransform>();
            containerRect.sizeDelta = new Vector2(iconSize + spacing + healthBarWidth, totalHeight);

            UpdateLatencyPosition();
        }

        public void UpdateDisplayBars(bool isImmediate)
        {
            if (Inventory == null || healthBar == null) return;

            int currentHP = Inventory.playerHealth.hp;
            int maxHP = Inventory.playerHealth.maxHp;

            float currentShield = Inventory.playerHealth.shield;
            float maxShield = Inventory.playerHealth.maxShield;
            shieldBar.GetRectTransform().gameObject.SetActive(maxShield > 0f); // most builds have none

            if (isImmediate)
            {
                previousHp = currentHP;
                previousShield = currentShield;
                healthBar.UpdateBarImmediate(currentHP, maxHP);
                shieldBar.UpdateBarImmediate(currentShield, maxShield);
            }
            else
            {
                healthBar.UpdateBar(currentHP, maxHP);
                shieldBar.UpdateBar(currentShield, maxShield);
            }
        }

        public void UpdateWeaponLevel(EWeapon eWeapon, int newLevel)
        {
            if (customInventoryHud != null)
            {
                customInventoryHud.UpdateWeaponLevel(eWeapon, newLevel);
            }
        }

        public void UpdateTomeLevel(ETome eTome, int newLevel)
        {
            if (customInventoryHud != null)
            {
                customInventoryHud.UpdateTomeLevel(eTome, newLevel);
            }
        }

        private void Update()
        {
            if (customInventoryHud != null)
            {
                customInventoryHud.ShowTaken();
            }

            UpdateDisplayBars(false);
            UpdateLatency();

            ShowState();

            if (Inventory == null) return;

            if (previousHp < Inventory.playerHealth.hp)
            {
                healthBar.PulseColor(Color.green, 0.3f);
                healthBar.Shake(1f, 0.1f);
            }

            if (previousHp > Inventory.playerHealth.hp)
            {
                healthBar.PulseColor(Color.black, 0.5f);
                healthBar.Shake(5f, 0.5f);
            }

            if (previousShield < Inventory.playerHealth.shield)
            {
                shieldBar.Shake(1f, 0.2f);
            }

            previousHp = Inventory.playerHealth.hp;
            previousShield = Inventory.playerHealth.shield;
        }

        private const float LowHealth = 0.3f;

        private string shownName = "";

        /// <summary>Why this teammate is not fighting, or that they need help, behind their name.</summary>
        private void ShowState()
        {
            var id = Player.ConnectionId;
            var health = Inventory?.playerHealth;
            var isLinkLost = udpClientService?.IsSuspended(id) == true;
            var isDown = health != null && health.hp <= 0;
            var (state, color) = isLinkLost ? ("RECONNECTING", MenuKit.Orange)
                : isDown ? (Interactables.InteractableReviver.Of(id) is { } grave && grave != null ? $"DOWN {grave.Percent}%" : "DOWN", new Color(1f, 0.35f, 0.3f))
                : TeamBreak.Of(id) == Busy.Menu ? ("IN MENU", Color.white)
                : TeamBreak.Of(id) == Busy.Shop ? ("SHOPPING", Color.white)
                : TeamBreak.Of(id) == Busy.Choosing ? ("CHOOSING", Color.white)
                : TeamBreak.Of(id) == Busy.Away ? ("AWAY", MenuKit.Orange)
                : health != null && health.hp < health.maxHp * LowHealth ? ("LOW HEALTH", new Color(1f, 0.35f, 0.3f))
                : ("", PlayerColor);

            if (borderImage != null)
            {
                borderImage.color = isDown ? Color.Lerp(PlayerColor, Color.red, Mathf.PingPong(Time.unscaledTime * 2f, 1f)) : PlayerColor;
            }

            var text = state.Length == 0 ? Player.Name : $"{Player.Name} - {state}";
            if (playerNameText == null || text == shownName)
            {
                return;
            }

            shownName = playerNameText.text = text;
            playerNameText.color = color;
            if (Icon != null)
            {
                Icon.color = isDown || isLinkLost ? new Color(0.3f, 0.3f, 0.3f, 1f) : Color.white;
            }
        }

        private void UpdateLatency()
        {
            if (latencyText == null || udpClientService == null) return;

            int latency = udpClientService.GetLatency(Player.ConnectionId);

            // Only worth the space when it explains why this teammate jerks about.
            var isBad = latency >= BadLatency;
            latencyText.gameObject.SetActive(isBad);
            if (isBad)
            {
                latencyText.text = $"{latency}ms";
                latencyText.color = latency < 2 * BadLatency ? Color.yellow : Color.red;
            }
        }

        public RectTransform GetRectTransform()
        {
            return cardContainer.GetComponent<RectTransform>();
        }

        public float GetActualHeight()
        {
            if (cardContainer == null) return 0f;
            var rect = cardContainer.GetComponent<RectTransform>();
            return rect != null ? rect.sizeDelta.y : 0f;
        }

        public void Destroy()
        {
            if (healthBar != null)
            {
                healthBar.Destroy();
            }

            if (shieldBar != null)
            {
                shieldBar.Destroy();
            }

            if (customInventoryHud != null)
            {
                customInventoryHud.Destroy();
            }

            if (iconBorder != null)
            {
                Object.Destroy(iconBorder);
            }

            if (cardContainer != null)
            {
                Object.Destroy(cardContainer);
            }

            // All cards sit on one object. Left on it, those of every earlier stage kept running.
            Object.Destroy(this);
        }

        public void hide()
        {
            if (cardContainer != null)
            {
                cardContainer.SetActive(false);
            }
        }

        public void show()
        {
            if (cardContainer != null)
            {
                cardContainer.SetActive(true);
            }
        }

        private void UpdateLatencyPosition()
        {
            if (shieldBar == null || latencyText == null)
                return;

            RectTransform shieldRect = shieldBar.GetRectTransform();
            RectTransform latencyRect = latencyText.GetComponent<RectTransform>();

            if (shieldRect == null || latencyRect == null)
                return;

            latencyRect.anchorMin = shieldRect.anchorMin;
            latencyRect.anchorMax = shieldRect.anchorMax;
            latencyRect.pivot = shieldRect.pivot;

            float gap = GetBarLatencyGap(currentCardHeight);

            latencyRect.anchoredPosition =
                shieldRect.anchoredPosition +
                new Vector2(shieldRect.sizeDelta.x + gap, 0f);
        }

        private float GetIconSize(float cardHeight)
        {
            return cardHeight * ICON_SIZE_RATIO;
        }

        private float GetInventoryIconSize(float cardHeight)
        {
            float iconSize = GetIconSize(cardHeight);
            return iconSize * INVENTORY_ICON_SIZE_RATIO;
        }

        private float GetHealthBarHeight(float cardHeight)
        {
            return cardHeight * HEALTH_BAR_HEIGHT_RATIO;
        }

        private float GetHealthBarWidth(float cardHeight)
        {
            float iconSize = GetIconSize(cardHeight);
            return iconSize * HEALTH_BAR_WIDTH_RATIO;
        }

        private float GetNameTextHeight(float cardHeight)
        {
            return cardHeight * NAME_TEXT_HEIGHT_RATIO;
        }

        private float GetSpacing(float cardHeight)
        {
            return cardHeight * SPACING;
        }

        private float GetLatencyTextHeight(float cardHeight)
        {
            return cardHeight * LATENCY_TEXT_HEIGHT_RATIO;
        }

        private float GetBarLatencyGap(float cardHeight)
        {
            return cardHeight * BAR_LATENCY_GAP_RATIO;
        }
    }
}
