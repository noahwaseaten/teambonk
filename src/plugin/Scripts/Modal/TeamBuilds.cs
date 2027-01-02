using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts._Data;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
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
        private const float Margin = 15f;
        private const float FaceSize = 46f;
        private const float GearTop = 68f;
        private const float GearSize = 34f;
        private const float ItemSize = 29f;
        private const float ItemRow = 33f;
        private const float MostHeight = 930f;
        private const float GiveWidth = 78f;
        private const int GearPerRow = 8;
        private const int ItemsPerRow = 10;
        private const int MostItems = 2 * ItemsPerRow;

        private static GameObject panel;

        /// <summary>As things stand when the menu opens.</summary>
        internal static void Show(PauseUi pause)
        {
            GivePage.Close();
            if (panel != null)
            {
                if (pause.mainWindow.savedBtn != null && pause.mainWindow.savedBtn.transform.IsChildOf(panel.transform))
                {
                    pause.mainWindow.savedBtn = pause.mainWindow.startBtn; // it would select a button that is gone
                }

                UnityEngine.Object.DestroyImmediate(panel);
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
            var session = Plugin.Services.GetRequiredService<NetTransportService>().Session;
            var y = 0f;
            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            if (endless.Active)
            {
                var stage = VotePanel.AddFrame(panel.transform, "Endless", 0f, y, Width, 72f);
                y += 78f;
                var text = MenuKit.Label(font, stage, $"<size=22><color=#F0FF00>Endless, {EndlessRooms.Name(endless.Transitions).ToLowerInvariant()}</color></size>\n{EndlessRooms.Goal(endless.CurrentRoom)}",
                    Margin, 12f, Width - (2f * Margin), 48f, 16f, Color.white, TextAlignmentOptions.Left);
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
                var gear = Gear(inventory);
                var items = Items(inventory);
                var shown = items.Take(items.Count > MostItems ? MostItems - 1 : MostItems).ToList();
                var itemRows = (Math.Min(items.Count, MostItems) + ItemsPerRow - 1) / ItemsPerRow;
                var height = GearTop + GearSize + (itemRows * ItemRow) + Margin;
                var row = VotePanel.AddFrame(panel.transform, "Player", 0f, y, Width, height);
                y += height + 6f;

                var face = MenuKit.Box(row, "Face", Margin, 13f, FaceSize, FaceSize, Color.white);
                face.GetComponent<RawImage>().texture = Skins.Icon((ECharacter)player.Character);
                var border = VotePanel.AddPortraitFrame(face);
                if (border != null)
                {
                    border.color = colour;
                }

                var nameLeft = Margin + FaceSize + 10f;
                var giveWidth = ItemGifts.IsOn ? GiveWidth + 6f : 0f;
                var name = MenuKit.Label(font, row, player.Name, nameLeft, 13f, Width - nameLeft - Margin - giveWidth, FaceSize, 24f, colour, TextAlignmentOptions.Left);
                name.richText = false; // players choose their names
                name.enableWordWrapping = false;
                name.overflowMode = TextOverflowModes.Ellipsis;

                if (ItemGifts.IsOn && GivePage.Original(pause) is { } original)
                {
                    var to = player.ConnectionId;
                    var give = MenuKit.Tile(original, row, "GiveItem", Width - Margin - GiveWidth, 16f, GiveWidth, 40f, () => GivePage.Open(pause, font, to));
                    var canGive = ItemGifts.CanGiveTo(to) && ItemGifts.Giveable().Count > 0;
                    MenuKit.Label(font, give.transform, "Give", 0f, 0f, GiveWidth, 35f, 20f, canGive ? Color.white : new Color(1f, 1f, 1f, 0.25f), TextAlignmentOptions.Center);
                    give.SetInteractable(canGive);
                }

                if (session.IsHost)
                {
                    var id = player.ConnectionId;
                    var armed = false;
                    VotePanel.AddCross(row, "RemovePlayer", Width - 22f, -8f, () =>
                    {
                        if (!armed) // twice, as in the lobby, so that a slip does not throw a friend out
                        {
                            armed = true;
                            name.text = "Press X again";
                            return;
                        }

                        session.Kick(id, "The host removed you from this lobby.");
                        Show(pause);
                    });
                }

                for (var i = 0; i < gear.Count && i < GearPerRow; i++)
                {
                    Icon(row, gear[i].Item1, Margin + (i * (GearSize + 3f)), GearTop, GearSize, gear[i].Item2, font);
                }

                for (var i = 0; i < shown.Count; i++)
                {
                    var (x, top) = Slot(i);
                    MenuKit.Box(row, "Rarity", x, top, ItemSize, ItemSize, MyColorUtility.GetRarityColorBackground(shown[i].Item.rarity));
                    Icon(row, shown[i].Item, x, top, ItemSize, shown[i].Amount > 1 ? $"x{shown[i].Amount}" : "", font);
                }

                if (items.Count > shown.Count)
                {
                    var (x, top) = Slot(shown.Count);
                    var more = MenuKit.Label(font, row, $"+{items.Count - shown.Count}", x, top, ItemSize, ItemSize, 16f, MenuKit.Soft, TextAlignmentOptions.Center);
                    Explain(more, string.Join("\n", items.Skip(shown.Count).Select(i => i.Item.GetName() + (i.Amount > 1 ? $" x{i.Amount}" : ""))));
                }
            }

            panel.transform.localScale = Vector3.one * Mathf.Min(1f, MostHeight / Mathf.Max(1f, y)); // a full team with full bags
            pause.mainWindow.FindAllButtonsInWindow();

            static (float X, float Y) Slot(int i) => (Margin + (i % ItemsPerRow * (ItemSize + 1f)), GearTop + GearSize + 6f + (i / ItemsPerRow * ItemRow));
        }

        /// <summary>Weapons, then tomes.</summary>
        internal static List<(UnlockableBase Thing, string Level)> Gear(PlayerInventory inventory)
        {
            var gear = new List<(UnlockableBase, string)>();
            foreach (var weapon in inventory.weaponInventory.weapons.Keys)
            {
                gear.Add((DataManager.Instance.GetWeapon(weapon), $"{inventory.weaponInventory.weapons[weapon].level}"));
            }

            foreach (var tome in inventory.tomeInventory.tomeLevels.Keys)
            {
                gear.Add((DataManager.Instance.GetTome(tome), $"{inventory.tomeInventory.tomeLevels[tome]}"));
            }

            return gear;
        }

        /// <summary>The rarest first, of those the most collected: that is what the build is about.</summary>
        internal static List<(ItemData Item, int Amount)> Items(PlayerInventory inventory)
        {
            var items = new List<(ItemData Item, int Amount)>();
            foreach (var item in inventory.itemInventory.items.Keys)
            {
                var data = DataManager.Instance.GetItem(item);
                if (data != null)
                {
                    items.Add((data, inventory.itemInventory.items[item].amount));
                }
            }

            return [.. items.OrderByDescending(i => i.Item.rarity).ThenByDescending(i => i.Amount)];
        }

        /// <summary>The game's own tooltip, as on the player's own items.</summary>
        private static void Explain(Graphic part, string text)
        {
            part.raycastTarget = true;
            part.gameObject.AddComponent<ToolTipObject>().text = text;
        }

        internal static void Icon(Transform row, UnlockableBase thing, float x, float y, float size, string number, TMP_FontAsset font)
        {
            var texture = thing == null ? null : thing.GetIcon();
            if (texture == null)
            {
                return;
            }

            var picture = MenuKit.Box(row, "Icon", x, y, size, size, Color.white).GetComponent<RawImage>();
            picture.texture = texture;
            Explain(picture, $"<color=#F0FF00>{thing.GetName()}</color>\n{thing.GetDescription()}");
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
