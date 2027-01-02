using System.Linq;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.NetPlayer
{
    /// <summary>
    /// A teammate at the left edge: their portrait, weapons and tomes, and the health bar everybody knows from the own corner. While they
    /// are down that same bar shows how far they are back. Drawn in one size and made smaller as a whole for bigger teams; from five
    /// players on everything stands beside the face, with weapons and tomes in one small line.
    /// </summary>
    public class NetPlayerCard : MonoBehaviour
    {
        /// <summary>The height that a card was made for, for <see cref="Resize"/>.</summary>
        private const float FullHeight = 250f;
        private const float NameHeight = 34f;
        private const float FaceSize = 96f;
        private const float FaceEdge = 5f;
        private const float IconSize = 46f;
        private const float BarWidth = 200f;
        private const float BarTop = NameHeight + FaceSize + 6f;
        private const float BarHeight = 24f;
        private const float Width = 380f;
        private const float Height = BarTop + BarHeight + 8f;
        private const float SlimLeft = FaceSize + 10f;
        private const float SlimBarTop = 34f;
        private const float SlimGearTop = 65f;
        private const float SlimGear = 0.67f; // of the full icons

        private const int BadLatency = 150;
        private const float LowHealth = 0.3f;
        private const float SafeHealth = 0.5f;

        private static readonly Color HealthRed = new(1f, 0f, 0f);
        private static readonly Color Alarm = new(1f, 0.35f, 0.3f);
        private static readonly Color ShieldBlue = new(0.25f, 0.85f, 1f);
        private static readonly Color Asleep = new(0.3f, 0.3f, 0.3f);

        /// <summary>That of the player's own bar.</summary>
        private static Color OverhealColour => overhealColour ??= FindOverhealColour();
        private static Color? overhealColour;

        private static Color FindOverhealColour()
        {
            var bar = Object.FindObjectOfType<HealthUI>(true)?.overhealBar;
            var raw = bar == null ? null : bar.RuntimeGetComponentsInChildren<RawImage>(true).FirstOrDefault();
            var image = bar == null ? null : bar.RuntimeGetComponentsInChildren<Image>(true).FirstOrDefault();
            return raw != null ? raw.color : image != null ? image.color : new Color(1f, 0.85f, 0.2f);
        }

        private RectTransform root;
        private RawImage face;
        private MaskableGraphic frame;
        private DisplayBar health;
        private DisplayBar shield;
        private CustomInventoryHud items;
        private TextMeshProUGUI nameText;
        private TextMeshProUGUI stateText;

        private PlayerInventory inventory;
        private INetTransport transport;
        private bool isHidden;
        private int lastHealth = -1;
        private float lastShield;
        private bool? hadShield;
        private bool? wasAsleep;
        private bool? wasBeating;
        private bool isLow;
        private bool isSlim;
        private const float LongestName = 230f;
        private float nameWidth;
        private RectTransform back, weapons, tomes;
        private string shownState;
        private RareFind find;

        public Player Player { get; private set; }

        /// <summary>Down or nearly. Ends well above where it starts, or the card would jump with every hit.</summary>
        internal bool NeedsHelp { get; private set; }

        internal void Initialize(Player player, Transform parent)
        {
            Player = player;
            transport = Plugin.Services.GetService<INetTransport>();
            var colour = PlayerColours.Of(player.ConnectionId);

            root = MenuKit.Box(parent, $"PlayerCard_{player.ConnectionId}", 0f, 0f, Width, Height, Color.clear);
            nameText = Label(0f, colour, 26f);
            nameText.text = player.Name;
            nameWidth = Mathf.Min(nameText.GetPreferredValues(player.Name).x, LongestName); // what happens to them stands behind it
            nameText.rectTransform.sizeDelta = new Vector2(nameWidth + 2f, NameHeight - 4f);
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            stateText = Label(nameWidth + 12f, Color.white, 21f);

            back = MenuKit.Box(root, "Portrait", 0f, NameHeight, FaceSize, FaceSize, new Color32(0x1C, 0x1C, 0x1C, 0xFF));
            face = MenuKit.Box(back, "Face", FaceEdge, FaceEdge, FaceSize - (2f * FaceEdge), FaceSize - (2f * FaceEdge), Color.white).GetComponent<RawImage>();
            face.texture = Skins.Icon((ECharacter)player.Character);
            frame = VotePanel.AddPortraitFrame(back);
            if (frame == null)
            {
                frame = back.GetComponent<RawImage>();
            }

            health = new DisplayBar(root, 0f, BarTop, BarWidth, BarHeight, hasText: true);
            shield = new DisplayBar(root, 0f, BarTop + BarHeight, BarWidth, 8f, hasText: false);
            AddItems();
        }

        /// <summary>Everything beside the face instead of below it.</summary>
        internal void SetSlim(bool slim)
        {
            if (slim == isSlim)
            {
                return;
            }

            isSlim = slim;
            var left = slim ? SlimLeft : 0f;
            nameText.rectTransform.anchoredPosition = new Vector2(left, 0f);
            stateText.rectTransform.anchoredPosition = new Vector2(left + nameWidth + 12f, 0f);
            back.anchoredPosition = new Vector2(0f, slim ? 0f : -NameHeight);
            var top = slim ? SlimBarTop : BarTop;
            health.MoveTo(left, top);
            shield.MoveTo(left, top + BarHeight);
            if (items != null)
            {
                weapons.localScale = tomes.localScale = Vector3.one * (slim ? SlimGear : 1f);
                PlaceGear();
            }
        }

        private void PlaceGear()
        {
            weapons.anchoredPosition = isSlim ? new Vector2(SlimLeft, -SlimGearTop) : new Vector2(FaceSize + 8f, -NameHeight);
            tomes.anchoredPosition = isSlim
                ? new Vector2(SlimLeft + (weapons.childCount * (IconSize + 5f) * SlimGear) + 8f, -SlimGearTop)
                : new Vector2(FaceSize + 8f, -NameHeight - (FaceSize / 2f));
        }

        private TextMeshProUGUI Label(float x, Color colour, float size)
        {
            var label = WorldMark.Text(root, 0f, size);
            label.color = colour;
            label.alignment = TextAlignmentOptions.BottomLeft;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(Width, NameHeight - 4f);
            return label;
        }

        private void AddItems()
        {
            var original = Object.FindObjectOfType<InventoryHud>();
            var prefab = original != null && original.itemContainerPrefab != null ? original.itemContainerPrefab
                : UiManager.Instance?.pause?.inventory?.itemContainerPrefab; // early in a stage the other is not there yet
            if (prefab == null)
            {
                Plugin.Log.LogWarning("Could not find original InventoryHud or itemContainerPrefab");
                return;
            }

            items = root.gameObject.AddComponent<CustomInventoryHud>();
            items.SetOwner(Player.ConnectionId);
            items.Initialize(weapons = Row("Weapons", 0f), tomes = Row("Tomes", FaceSize / 2f), prefab, IconSize);
            foreach (var weapon in Player.Inventory.WeaponInfos)
            {
                items.AddWeapon(DataManager.Instance.GetWeapon((EWeapon)weapon.EWeapon));
            }

            foreach (var tome in Player.Inventory.TomeInfos)
            {
                items.AddTome(DataManager.Instance.GetTome((ETome)tome.ETome));
            }

            RectTransform Row(string name, float y) => MenuKit.Box(root, name, FaceSize + 8f, NameHeight + y, Width - FaceSize - 8f, IconSize, Color.clear);
        }

        internal void SetInventory(PlayerInventory of)
        {
            inventory = of;
            ShowHealth(atOnce: true);
        }

        /// <summary>Something rare this teammate just got, next to their health bar for a moment.</summary>
        internal void ShowFind(ItemData item)
        {
            if (root == null || item == null)
            {
                return;
            }

            find?.Remove();
            var (left, top, face) = isSlim ? (SlimLeft, SlimBarTop, 0f) : (0f, BarTop, NameHeight);
            find = new RareFind(root, item, new Vector2(left + BarWidth + 44f, -top - (BarHeight / 2f)), new Vector2(FaceSize / 2f, -face - (FaceSize / 2f)));
        }

        /// <summary>Its time runs only while the card is there to be seen.</summary>
        private void TickFind()
        {
            if (find == null)
            {
                return;
            }

            find.Tick(Time.unscaledDeltaTime);
            if (find.IsOver)
            {
                find = null;
            }
        }

        internal void Resize(float height) => SetScale(height / FullHeight);

        internal float Scale => root.localScale.y;

        internal void SetScale(float scale) => root.localScale = Vector3.one * scale;

        internal void UpdateWeaponLevel(EWeapon weapon, int level)
        {
            if (items == null)
            {
                return;
            }

            var before = weapons.childCount;
            items.UpdateWeaponLevel(weapon, level);
            if (weapons.childCount != before)
            {
                PlaceGear(); // the tomes come after them
            }
        }

        internal void UpdateTomeLevel(ETome tome, int level) => items?.UpdateTomeLevel(tome, level);

        private void Update()
        {
            if (isHidden || root == null)
            {
                return;
            }

            items?.ShowTaken();
            TickFind();
            ShowHealth(atOnce: false);
            ShowState();
            health.Animate();
            if (hadShield == true)
            {
                shield.Animate();
            }
        }

        private void ShowHealth(bool atOnce)
        {
            if (inventory == null)
            {
                return;
            }

            var vitals = inventory.playerHealth;
            var (hp, max) = (vitals.hp, vitals.maxHp);
#if DEBUG
            (hp, max) = TestVitals ?? (hp, max);
#endif
            var over = hp <= 0 ? 0f : Plugin.Services.GetRequiredService<IPlayerStatsSyncService>().GetRemoteStat(Player.ConnectionId, PlayerStatsSyncService.OverhealKey) ?? 0f;
#if DEBUG
            over = TestOver ?? over;
#endif
            health.SetOver(over, over > 0f ? OverhealColour : Color.clear);
            isLow = hp > 0 && hp < max * LowHealth;
            NeedsHelp = hp < max * (NeedsHelp ? SafeHealth : LowHealth);
            if (hp <= 0)
            {
                var grave = InteractableReviver.Of(Player.ConnectionId);
                var isHelped = grave != null && grave.Helpers > 0;
                health.Set(grave == null ? 0f : grave.Shown, grave == null ? 0 : grave.Percent, -1, isHelped ? MenuKit.Green : Color.white, atOnce);
            }
            else
            {
                health.Set((float)hp / Mathf.Max(1, max), hp + Mathf.RoundToInt(over * max), max, HealthRed, atOnce);
                if (lastHealth > 0 && hp != lastHealth)
                {
                    var isHurt = hp < lastHealth;
                    health.Flash(isHurt ? Color.black : Color.green, isHurt ? 0.5f : 0.3f, isHurt ? 4f : 0f);
                }
            }

            lastHealth = hp;

            var (now, most) = (vitals.shield, vitals.maxShield);
            var hasShield = most > 0f && hp > 0;
            if (hasShield != hadShield)
            {
                hadShield = hasShield; // most builds have none
                shield.SetShown(hasShield);
            }

            if (hasShield)
            {
                shield.Set(now / most, 0, 0, ShieldBlue, atOnce);
                if (now < lastShield)
                {
                    shield.Flash(Color.white, 0.3f, 2f);
                }
            }

            lastShield = now;
        }

        /// <summary>Why this teammate is not fighting, behind their name. That they need help shows in the frame, which beats in red.</summary>
        private void ShowState()
        {
            var id = Player.ConnectionId;
            var isLinkLost = transport?.IsSuspended(id) == true;
            var isDown = inventory != null && lastHealth <= 0;
            var latency = transport?.GetLatency(id) ?? 0;
            var (state, colour) = isLinkLost ? ("Reconnecting...", MenuKit.Orange)
                : isDown ? ("Down", Alarm)
                : TeamBreak.Of(id) switch
                {
                    Busy.Menu => ("In the menu", Color.white),
                    Busy.Shop => ("Shopping", Color.white),
                    Busy.Choosing or Busy.Picking => ("Choosing", Color.white),
                    Busy.Away => ("AFK", MenuKit.Orange),
                    // Only worth the space when it explains why this teammate jerks about.
                    _ => latency >= BadLatency ? ("Lagging", latency < 2 * BadLatency ? MenuKit.Orange : Alarm) : ("", Color.white),
                };
            if (state != shownState || latency >= BadLatency) // lagging comes in two colours
            {
                stateText.text = shownState = state;
                stateText.color = colour;
            }

            var isBeating = isDown || isLow;
            if (isBeating || wasBeating != false)
            {
                wasBeating = isBeating;
                var own = PlayerColours.Of(id);
                frame.color = isBeating ? Color.Lerp(own, Color.red, Mathf.PingPong(Time.unscaledTime * 2f, 1f)) : own;
            }

            var isAsleep = isDown || isLinkLost;
            if (isAsleep != wasAsleep)
            {
                wasAsleep = isAsleep;
                face.color = isAsleep ? Asleep : Color.white;
            }
        }

#if DEBUG
        internal (int Hp, int Max)? TestVitals;
        internal static float? TestOver;
#endif

        internal RectTransform GetRectTransform() => root;

        internal float GetActualHeight() => root == null ? 0f : (isSlim ? FaceSize : Height) * root.localScale.y;

        internal void SetHidden(bool hidden)
        {
            isHidden = hidden;
            if (root != null)
            {
                root.gameObject.SetActive(!hidden);
            }
        }

        internal void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root.gameObject);
            }

            // All cards sit on one object. Left on it, those of every earlier stage kept running.
            Object.Destroy(this);
        }
    }
}
