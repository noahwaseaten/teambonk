using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using TeamBonk.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>A page of the pause menu, like its map and settings: the player's own items, one of which goes to a teammate.</summary>
    internal static class GivePage
    {
        private const float Width = 900f;
        private const float Margin = 40f;
        private const float HeaderHeight = 70f;
        private const float Top = 32f;
        private const float Tile = 76f;
        private const float Step = 82f;
        private const int PerRow = 10;

        private static GameObject page;

        /// <summary>A button of the pause menu to copy, or null.</summary>
        internal static GameObject Original(PauseUi pause) =>
            pause.main.RuntimeGetComponentsInChildren<ButtonTextWrapper>(true).FirstOrDefault(b => b.GetComponent<MyButtonNormal>() != null)?.gameObject;

        internal static void Open(PauseUi pause, TMP_FontAsset font, uint to)
        {
            Close();
            var original = Original(pause);
            var items = ItemGifts.Giveable();
            var receiver = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(to);
            if (receiver == null || items.Count == 0) // the pause menu shows how things were when it opened
            {
                return;
            }

            var rows = (items.Count + PerRow - 1) / PerRow;
            var gridHeight = rows * Step;
            var height = HeaderHeight + Top + gridHeight + 230f;

            page = MenuKit.Group(pause.main.transform.parent, "TeamBonkGive");
            page.transform.SetSiblingIndex(pause.main.transform.GetSiblingIndex() + 1); // below the corners around the selected button
            var frame = VotePanel.AddWindow(page.transform, $"Give {receiver.Name} an item", Width, height, Back);
            if (frame == null)
            {
                Close();
                return;
            }

            var tiles = new List<CustomButton>();
            var about = MenuKit.Label(font, frame, "Everyone can give one item per stage.", Margin, Top + gridHeight + 14f, Width - (2f * Margin), 84f, 24f, Color.white, TextAlignmentOptions.Center);
            ItemData chosen = null;
            CustomButton give = null;
            var mine = GameManager.Instance.player.inventory.itemInventory;
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var amount = mine.GetAmount(item.eItem);
                var rarity = MyColorUtility.GetRarityColorBackground(item.rarity);
                CustomButton tile = null;
                var inRow = Mathf.Min(PerRow, items.Count - (i / PerRow * PerRow));
                var left = (Width - (inRow * Step) + Step - Tile) / 2f;
                tile = MenuKit.Tile(original, frame, $"Item{i}", left + (i % PerRow * Step), Top + (i / PerRow * Step), Tile, Tile, () =>
                {
                    chosen = item;
                    about.text = $"<color=#F0FF00>{item.GetName()}</color>\n{item.GetDescription()}";
                    for (var other = 0; other < tiles.Count; other++)
                    {
                        Tint(tiles[other], MyColorUtility.GetRarityColorBackground(items[other].rarity), tiles[other] == tile);
                    }

                    give.SetInteractable(true);
                });
                Tint(tile, rarity, false);
                tiles.Add(tile);
                MenuKit.Box(tile.transform, "Picture", 8f, 8f, Tile - 16f, Tile - 16f, Color.white).GetComponent<RawImage>().texture = item.GetIcon();
                if (amount > 1)
                {
                    var number = MenuKit.Label(font, tile.transform, $"x{amount}", 0f, Tile - 34f, Tile - 7f, 24f, 20f, Color.white, TextAlignmentOptions.BottomRight);
                    number.outlineColor = Color.black;
                    number.outlineWidth = 0.25f;
                }
            }

            var buttonsAt = Top + gridHeight + 116f;
            give = MenuKit.CopyOf(original, frame, "GiveButton", "Give", (Width / 2f) + 125f, buttonsAt, 230f, () =>
            {
                if (chosen != null)
                {
                    ItemGifts.Give(to, chosen.eItem);
                }

                Back();
            }, 28f);
            VotePanel.SetBlue(give);
            give.SetInteractable(false);
            MenuKit.CopyOf(original, frame, "BackButton", "Back", (Width / 2f) - 125f, buttonsAt, 230f, Back, 28f);

            // After the buttons exist: Window lists them at once.
            page.AddComponent<Window>();
            pause.GoToWindow(page);
            ButtonManager.ForceHoverButton(tiles[0]);

            void Back()
            {
                TeamBuilds.Show(pause); // first, as the menu selects one of its buttons at once
                pause.GoToMain();
            }
        }

        private static void Tint(CustomButton tile, Color rarity, bool isChosen)
        {
            var normal = isChosen ? Color.Lerp(rarity, Color.white, 0.6f) : rarity;
            tile.SetColours(normal, Color.Lerp(normal, Color.white, 0.25f));
        }

#if DEBUG
        internal static void TestPress(string button) => page.RuntimeGetComponentsInChildren<CustomButton>(true).First(b => b.name == button).OnClick();
#endif

        internal static void Close()
        {
            if (page != null)
            {
                Object.Destroy(page);
            }
        }
    }
}
