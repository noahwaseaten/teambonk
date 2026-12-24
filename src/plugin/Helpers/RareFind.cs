using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Utility;
using TeamBonk.Scripts.Modal;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A rare item that a teammate just got, on their card: it spins in like the item out of a chest, with turning rays behind it and
    /// sparks, shines twice, and flies into their portrait.
    /// </summary>
    internal sealed class RareFind
    {
        private const float Size = 52f;
        private const float SpinSeconds = 0.55f;
        private const float FlashSeconds = 0.35f;
        private const float SparkSeconds = 0.8f;
        private const float LeaveAt = 5f;
        private const float LeaveSeconds = 0.35f;
        private const int Rays = 6; // each goes through the middle and shows on both sides
        private const int Sparks = 10;

        private readonly RectTransform root;
        private readonly RectTransform rays;
        private readonly RectTransform tile;
        private readonly RectTransform shine;
        private readonly RawImage flash;
        private readonly RawImage[] sparks = new RawImage[Sparks];
        private readonly Vector2 home;
        private readonly Vector2 portrait;
        private float age;

        internal bool IsOver { get; private set; }

        internal RareFind(RectTransform card, ItemData item, Vector2 middle, Vector2 portrait)
        {
            home = middle;
            this.portrait = portrait;
            var colour = MyColorUtility.GetRarityColorBackground(item.rarity);
            var bright = new Color(1f, 0.85f, 0.2f);

            root = Middle(card, "Find", 0f, Color.clear);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.anchoredPosition = home;

            rays = Middle(root, "Rays", 0f, Color.clear);
            for (var i = 0; i < Rays; i++)
            {
                var ray = Middle(rays, "Ray", 0f, new Color(bright.r, bright.g, bright.b, i % 2 == 0 ? 0.9f : 0.55f));
                ray.sizeDelta = new Vector2(i % 2 == 0 ? 9f : 6f, Size * (i % 2 == 0 ? 2.1f : 1.75f));
                ray.localRotation = Quaternion.Euler(0f, 0f, i * 180f / Rays);
            }

            for (var i = 0; i < Sparks; i++)
            {
                sparks[i] = Middle(root, "Spark", i % 3 == 0 ? 8f : 5f, bright).GetComponent<RawImage>();
            }

            tile = Middle(root, "Tile", Size + 6f, bright);
            tile.gameObject.AddComponent<RectMask2D>();
            Middle(tile, "Back", Size, colour);
            Middle(tile, "Picture", Size, Color.white).GetComponent<RawImage>().texture = item.GetIcon();
            shine = Middle(tile, "Shine", 0f, new Color(1f, 1f, 1f, 0.7f));
            shine.sizeDelta = new Vector2(10f, Size * 2f);
            shine.localRotation = Quaternion.Euler(0f, 0f, -25f);
            flash = Middle(tile, "Flash", Size + 6f, Color.white).GetComponent<RawImage>();
            Tick(0f);
        }

        private static RectTransform Middle(Transform parent, string name, float size, Color colour)
        {
            var box = MenuKit.Box(parent, name, 0f, 0f, size, size, colour);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            return box;
        }

        internal void Tick(float seconds)
        {
            age += seconds;
            if (age >= LeaveAt + LeaveSeconds)
            {
                IsOver = true;
                Remove();
                return;
            }

            // Two and a half turns that end facing forward, while it grows a little too big and settles.
            var spin = Mathf.Min(1f, age / SpinSeconds);
            var turn = (1f - spin) * (1f - spin) * 2.5f * 2f * Mathf.PI;
            var size = LobbyStage.Pop(spin);
            tile.localScale = new Vector3(size * Mathf.Cos(turn), size, 1f);
            flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - ((age - (SpinSeconds * 0.6f)) / FlashSeconds)));

            // The rays burst out when it lands, then stay behind it and breathe.
            var open = Mathf.Clamp01((age - (SpinSeconds * 0.5f)) / 0.3f);
            var burst = 1f + (0.6f * Mathf.Exp(-4f * Mathf.Max(0f, age - SpinSeconds)));
            rays.localScale = Vector3.one * (open * burst * (0.95f + (0.07f * Mathf.Sin(age * 5f))));
            rays.localRotation = Quaternion.Euler(0f, 0f, -40f * age);

            var flown = (age - (SpinSeconds * 0.7f)) / SparkSeconds;
            for (var i = 0; i < Sparks; i++)
            {
                var spark = sparks[i];
                var isFlying = flown is > 0f and < 1f;
                spark.enabled = isFlying;
                if (isFlying)
                {
                    var angle = (i + 0.3f) * 2f * Mathf.PI / Sparks;
                    var far = (Size * (i % 2 == 0 ? 1.5f : 1.1f)) * (1f - ((1f - flown) * (1f - flown)));
                    spark.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle) * far, (Mathf.Sin(angle) * far) - (45f * flown * flown));
                    spark.rectTransform.localScale = Vector3.one * (1f - (flown * flown));
                }
            }

            var pass = (age - 1.1f) % 2.1f; // twice before it leaves
            shine.anchoredPosition = new Vector2(Mathf.Lerp(-Size, Size, age < 1.1f ? 0f : pass / 0.45f), 0f);

            var leave = Mathf.Clamp01((age - LeaveAt) / LeaveSeconds);
            leave *= leave;
            root.anchoredPosition = Vector2.Lerp(home, portrait, leave);
            root.localScale = Vector3.one * (1f - (0.8f * leave));
        }

        internal void Remove()
        {
            if (root != null)
            {
                Object.Destroy(root.gameObject);
            }
        }
    }
}
