using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// What everyone else is building, in the pause menu between its buttons and the player's own numbers: weapons, tomes and all items.
    /// During the fight the panels on the left only have room for weapons and tomes.
    /// </summary>
    internal static class TeamBuilds
    {
        private const float Width = 330f;
        private const float RowHeight = 156f;
        private const float GearSize = 36f;
        private const float ItemSize = 30f;
        private const int GearPerRow = 8;
        private const int ItemsPerRow = 10;
        private const int MostItems = 2 * ItemsPerRow;

        private static GameObject panel;

        /// <summary>As things stand when the menu opens.</summary>
        internal static void Show(PauseUi pause)
        {
            if (panel != null)
            {
                UnityEngine.Object.Destroy(panel);
            }

            var font = pause.RuntimeGetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault()?.font;
            if (font == null || pause.main == null)
            {
                return;
            }

            panel = MenuKit.Box(pause.main.transform, "TeamBonkBuilds", 0f, 0f, Width, 10f, Color.clear).gameObject;
            panel.AddComponent<LayoutElement>().ignoreLayout = true;
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(205f, 410f);

            var players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var y = 0f;
            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            if (endless.Active)
            {
                var stage = MenuKit.Box(panel.transform, "Endless", 0f, y, Width, 56f, new Color(0f, 0f, 0f, 0.55f));
                y += 64f;
                var text = MenuKit.Label(font, stage, $"{EndlessRooms.Describe(endless.CurrentRoom, endless.Transitions)}\n{EndlessRooms.Goal(endless.CurrentRoom)}",
                    12f, 4f, Width - 24f, 48f, 16f, Color.white, TextAlignmentOptions.Left);
                text.enableWordWrapping = false;
            }

            foreach (var player in players.GetAllPlayersExceptLocal().OrderBy(p => p.ConnectionId))
            {
                var inventory = players.FindPlayerInventory(player.ConnectionId);
                if (inventory == null)
                {
                    continue;
                }

                var colour = PlayerColours.Of(player.ConnectionId);
                var row = MenuKit.Box(panel.transform, "Player", 0f, y, Width, RowHeight, new Color(0f, 0f, 0f, 0.55f));
                y += RowHeight + 8f;
                MenuKit.Box(row, "Colour", 0f, 0f, 4f, RowHeight, colour);
                Icon(row, Skins.Icon((ECharacter)player.Character), 12f, 6f, 30f, "", font);
                var name = MenuKit.Label(font, row, player.Name, 50f, 6f, Width - 60f, 30f, 22f, colour, TextAlignmentOptions.Left);
                name.richText = false; // players choose their names
                name.enableWordWrapping = false;
                name.overflowMode = TextOverflowModes.Ellipsis;

                var gear = new List<(Texture, string)>();
                foreach (var weapon in inventory.weaponInventory.weapons.Keys)
                {
                    gear.Add((DataManager.Instance.GetWeapon(weapon)?.GetIcon(), $"{inventory.weaponInventory.weapons[weapon].level}"));
                }

                foreach (var tome in inventory.tomeInventory.tomeLevels.Keys)
                {
                    gear.Add((DataManager.Instance.GetTome(tome)?.GetIcon(), $"{inventory.tomeInventory.tomeLevels[tome]}"));
                }

                for (var i = 0; i < gear.Count && i < GearPerRow; i++)
                {
                    Icon(row, gear[i].Item1, 12f + (i * (GearSize + 3f)), 42f, GearSize, gear[i].Item2, font);
                }

                var items = new List<(Texture, int, EItemRarity)>();
                foreach (var item in inventory.itemInventory.items.Keys)
                {
                    var data = DataManager.Instance.GetItem(item);
                    if (data != null)
                    {
                        items.Add((data.GetIcon(), inventory.itemInventory.items[item].amount, data.rarity));
                    }
                }

                // The rarest first, of those the most collected: that is what the build is about.
                var shown = items.OrderByDescending(i => i.Item3).ThenByDescending(i => i.Item2).Take(items.Count > MostItems ? MostItems - 1 : MostItems).ToList();
                for (var i = 0; i < shown.Count; i++)
                {
                    var (x, top) = Slot(i);
                    MenuKit.Box(row, "Rarity", x, top, ItemSize, ItemSize, MyColorUtility.GetRarityColorBackground(shown[i].Item3));
                    Icon(row, shown[i].Item1, x, top, ItemSize, shown[i].Item2 > 1 ? $"x{shown[i].Item2}" : "", font);
                }

                if (items.Count > shown.Count)
                {
                    var (x, top) = Slot(shown.Count);
                    MenuKit.Label(font, row, $"+{items.Count - shown.Count}", x, top, ItemSize, ItemSize, 16f, MenuKit.Soft, TextAlignmentOptions.Center);
                }
            }

            static (float X, float Y) Slot(int i) => (12f + (i % ItemsPerRow * (ItemSize + 1f)), 86f + (i / ItemsPerRow * (ItemSize + 4f)));
        }

        private static void Icon(Transform row, Texture picture, float x, float y, float size, string number, TMP_FontAsset font)
        {
            if (picture == null)
            {
                return;
            }

            MenuKit.Box(row, "Icon", x, y, size, size, Color.white).GetComponent<RawImage>().texture = picture;
            if (number.Length > 0)
            {
                var label = MenuKit.Label(font, row, number, x, y + size - 14f, size, 16f, 15f, Color.white, TextAlignmentOptions.BottomRight);
                label.enableWordWrapping = false;
                label.outlineColor = Color.black;
                label.outlineWidth = 0.25f;
            }
        }
    }
}
