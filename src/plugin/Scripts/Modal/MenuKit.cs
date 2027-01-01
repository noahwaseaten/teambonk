using TeamBonk.Helpers;
using TeamBonk.Scripts.Button;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// Windows, buttons and labels made from the menu's own objects, so co-op screens look like Character Selection and Map
    /// Selection. Everything is placed from the top left of its parent, in the menu's 1920x1080 units.
    /// </summary>
    internal sealed class MenuKit(MainMenu menu)
    {
        internal static readonly Color Yellow = new Color32(0xF0, 0xFF, 0x00, 0xFF); // the titles in the game's own cards
        internal static readonly Color Soft = new(1f, 1f, 1f, 0.75f);
        internal static readonly Color Green = new(0.35f, 0.95f, 0.4f);
        internal static readonly Color Red = new(1f, 0.35f, 0.3f);
        internal static readonly Color Orange = new(1f, 0.7f, 0.3f);
        internal static readonly Color Blue = new(0.24f, 0.64f, 0.98f);

        private const float HeaderHeight = 70f;

        private readonly Transform mapWindow = menu.tabMaps.transform.Find("Maps And Stats/W_Maps");
        private readonly Color blue = menu.mapSelectionUi.btnConfirm.GetComponent<MyButtonNormal>().background.color;
        private readonly Color grey = menu.btnUnlocks.GetComponent<MyButtonNormal>().defaultColor;
        private readonly Image plainFrame = menu.tabMaps.transform.Find("Maps And Stats/W_Stats").GetComponent<Image>();

        private readonly Image questBorder = menu.quickQuests.GetComponentInChildren<QuickQuestsWindow>(true)?.prefab.transform.Find("Image")?.GetComponent<Image>();

        internal Color MainColour => blue;

        internal static GameObject Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return go;
        }

        /// <summary>A window with the green title bar and the red X. Position is that of its centre on the screen.</summary>
        /// <returns>The area below the title bar.</returns>
        internal RectTransform Window(Transform parent, string title, float x, float y, float width, float height, Action onClose, out TextMeshProUGUI titleLabel)
        {
            // Under an inactive parent nothing in the copy wakes up before it has been emptied.
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var window = UnityEngine.Object.Instantiate(mapWindow.gameObject, holder.transform, false);
            window.name = title;
            UnityEngine.Object.DestroyImmediate(window.transform.Find("WindowLayers").gameObject);

            var back = Fill(window.transform, new Color32(0x28, 0x2E, 0x2A, 0xFF));
            back.transform.SetSiblingIndex(1); // above the shadow, below the border

            titleLabel = window.transform.Find("Header/Header/T_Title").GetComponent<TextMeshProUGUI>();
            var localize = titleLabel.GetComponent<LocalizeStringEvent>();
            if (localize != null)
            {
                UnityEngine.Object.DestroyImmediate(localize);
            }

            titleLabel.text = title;

            MakeCross(window.transform.Find("Header/Header/B_Back").gameObject, onClose);

            var rect = window.GetComponent<RectTransform>();
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            window.transform.SetParent(parent, false);
            UnityEngine.Object.Destroy(holder);

            return Body(window.transform, HeaderHeight);
        }

        /// <summary>The frame without a title bar that the game uses for details.</summary>
        internal RectTransform Panel(Transform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name);
            var image = go.AddComponent<Image>();
            image.sprite = plainFrame.sprite;
            image.type = plainFrame.type;
            image.pixelsPerUnitMultiplier = plainFrame.pixelsPerUnitMultiplier;
            image.color = plainFrame.color;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return Body(rect, 0f);
        }

        private static RectTransform Body(Transform window, float top)
        {
            var body = Group(window, "Body").GetComponent<RectTransform>();
            body.offsetMax = new Vector2(0f, -top);
            return body;
        }

        /// <summary>A flat colour over the whole parent.</summary>
        internal static RawImage Fill(Transform parent, Color color)
        {
            var image = Group(parent, "Fill").AddComponent<RawImage>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static readonly Color CardColour = new Color32(0x25, 0x24, 0x28, 0xE6);

        /// <summary>The thin bordered card that the main menu shows the next quests in.</summary>
        internal RectTransform Card(Transform parent, string name, float x, float y, float width, float height)
        {
            var card = Box(parent, name, x, y, width, height, CardColour);
            var source = questBorder;
            if (source != null)
            {
                var border = Group(card, "Border").AddComponent<Image>();
                border.sprite = source.sprite;
                border.type = source.type;
                border.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
                border.raycastTarget = false;
            }

            return card;
        }

        /// <summary>
        /// A box that keeps its place in every screen format: from the middle (0.5) or an edge (0 or 1) of the parent, x to the
        /// right and y up. Inside it, things are placed as usual.
        /// </summary>
        internal static RectTransform Pinned(Transform parent, string name, float anchorX, float anchorY, float x, float y, float width, float height, Color color)
        {
            var box = Box(parent, name, 0f, 0f, width, height, color);
            box.anchorMin = box.anchorMax = new Vector2(anchorX, anchorY);
            box.pivot = new Vector2(anchorX, 1f);
            box.anchoredPosition = new Vector2(x, y);
            return box;
        }

        internal static RectTransform Box(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var image = new GameObject(name).AddComponent<RawImage>();
            image.color = color;
            image.raycastTarget = false;
            Place(image.rectTransform, parent, x, y, width, height);
            return image.rectTransform;
        }

        /// <summary>What the player has to press for one of the game's actions, on what they are playing with.</summary>
        internal static string ButtonName(string action, string otherwise)
        {
            var kind = MyInputManager.IsUsingController() ? Rewired.ControllerType.Joystick : Rewired.ControllerType.Keyboard;
            var map = MyInputManager.GetPlayer().controllers.maps.GetFirstElementMapWithAction(kind, action, true);
            return map == null ? otherwise : map.elementIdentifierName;
        }

        internal static RectTransform KeyCap(TMP_FontAsset font, Transform parent, float x, float y, float size, out TextMeshProUGUI name)
        {
            var cap = Box(parent, "Cap", x, y, size, size, Color.white);
            name = Label(font, cap, "", 0f, 0f, size, size, size * 0.7f, Color.black, TextAlignmentOptions.Center);
            name.enableWordWrapping = false;
            return cap;
        }

        /// <summary>Returns how wide it is.</summary>
        internal static float SetKey(RectTransform cap, TextMeshProUGUI name, string key, float size)
        {
            name.text = key;
            var width = Mathf.Max(size, name.GetPreferredValues(key).x + 10f);
            cap.sizeDelta = name.rectTransform.sizeDelta = new Vector2(width, size);
            return width;
        }

        internal TextMeshProUGUI Label(Transform parent, string text, float x, float y, float width, float height, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
            => Label(menu.btnPlay.GetComponentInChildren<TextMeshProUGUI>().font, parent, text, x, y, width, height, size, color, align);

        /// <summary>Text straight on the scenery, like the line under the game's own title.</summary>
        internal TextMeshProUGUI Heading(Transform parent, string text, float x, float y, float width, float height, float size, TextAlignmentOptions align)
        {
            var label = Label(parent, text, x, y, width, height, size, new Color32(0xEE, 0xFF, 0x2C, 0xFF), align);
            label.enableWordWrapping = false;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.2f;
            return label;
        }

        internal static TextMeshProUGUI Label(TMP_FontAsset font, Transform parent, string text, float x, float y, float width, float height, float size,
            Color color, TextAlignmentOptions align)
        {
            var label = new GameObject("Label").AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.raycastTarget = false;
            label.text = text;
            Place(label.rectTransform, parent, x, y, width, height);
            return label;
        }

        /// <summary>The bordered square the game shows a character in.</summary>
        internal RawImage Portrait(Transform parent, float x, float y, float size)
        {
            var source = mapWindow.Find("WindowLayers/Content/ScrollRect/Maps/MapEntry/MapDisplay/Border").GetComponent<Image>();
            var box = Box(parent, "Portrait", x, y, size, size, new Color32(0x1C, 0x1C, 0x1C, 0xFF));

            var icon = Group(box, "Icon").AddComponent<RawImage>();
            icon.raycastTarget = false;
            icon.rectTransform.offsetMin = new Vector2(6f, 6f);
            icon.rectTransform.offsetMax = new Vector2(-6f, -6f);

            var border = Group(box, "Border").AddComponent<Image>();
            border.sprite = source.sprite;
            border.type = source.type;
            border.raycastTarget = false;
            return icon;
        }

        internal static void Place(RectTransform rect, Transform parent, float x, float y, float width, float height)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        // ---------------------------------------------------------------- buttons

        /// <summary>
        /// A copy of the blue CONFIRM, or the same in the grey of the main menu. The game sizes a button to its label, so
        /// <paramref name="x"/> is its centre.
        /// </summary>
        internal CustomButton Button(Transform parent, string name, string label, float x, float y, Action onClick, bool primary = false, float fontSize = 30f, float width = 0f)
        {
            var go = UnityEngine.Object.Instantiate(menu.mapSelectionUi.btnConfirm.gameObject);
            go.name = name;
            go.transform.SetParent(parent, false);

            var localize = go.GetComponentInChildren<LocalizeStringEvent>();
            if (localize != null)
            {
                UnityEngine.Object.Destroy(localize);
            }

            var wrapper = go.GetComponent<ButtonTextWrapper>();
            wrapper.t_text.fontSize = fontSize;
            wrapper.t_text.text = "";

            var button = MakeCustom(go, onClick);
            button.Width = width;
            SetBlue(button, primary);

            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            SetLabel(button, label);
            rect.anchoredPosition = new Vector2(x, -y);
            return button;
        }

        /// <summary>A button of any size without a label, to put things on. The one in blue is the one that is open.</summary>
        internal CustomButton Tile(Transform parent, string name, float x, float y, float width, float height, Action onClick, bool isBlue)
        {
            var tile = Tile(menu.mapSelectionUi.btnConfirm.gameObject, parent, name, x, y, width, height, onClick);
            SetBlue(tile, isBlue);
            return tile;
        }

        internal static CustomButton Tile(GameObject original, Transform parent, string name, float x, float y, float width, float height, Action onClick)
        {
            var button = Copy(original, name, onClick, out var holder);
            var wrapper = button.GetComponent<ButtonTextWrapper>();
            wrapper.t_text.gameObject.SetActive(false);
            UnityEngine.Object.DestroyImmediate(wrapper); // it fits the button to its label
            button.SetInteractable(true); // the original may be switched off
            Place(button.GetComponent<RectTransform>(), parent, x, y, width, height);
            UnityEngine.Object.Destroy(holder);
            return button;
        }

        /// <summary>The same with another label, for screens during a run. x is its centre.</summary>
        internal static CustomButton CopyOf(GameObject original, Transform parent, string name, string label, float x, float y, float width, Action onClick, float fontSize = 0f)
        {
            var button = Copy(original, name, onClick, out var holder);
            var text = button.GetComponent<ButtonTextWrapper>().t_text;
            text.text = "";
            text.fontSize = fontSize > 0f ? fontSize : text.fontSize;
            button.Width = width;
            button.SetInteractable(true); // the original may be switched off
            var rect = button.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            SetLabel(button, label);
            rect.anchoredPosition = new Vector2(x, -y);
            UnityEngine.Object.Destroy(holder);
            return button;
        }

        /// <summary>Under an inactive parent, so that nothing in it wakes up before it is finished.</summary>
        private static CustomButton Copy(GameObject original, string name, Action onClick, out GameObject holder)
        {
            holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var copy = UnityEngine.Object.Instantiate(original, holder.transform, false);
            copy.name = name;
            copy.SetActive(true);
            foreach (var localize in copy.RuntimeGetComponentsInChildren<LocalizeStringEvent>(true))
            {
                UnityEngine.Object.DestroyImmediate(localize);
            }

            return MakeCustom(copy, onClick);
        }

        /// <summary>A second button beside one of the game's, with a text of its own.</summary>
        internal static CustomButton CopyWithLabel(GameObject original, string name, Action onClick)
        {
            var button = Copy(original, name, onClick, out var holder);
            button.transform.SetParent(original.transform.parent, false);
            UnityEngine.Object.Destroy(holder);
            return button;
        }

        /// <summary>Blue for the main button of a screen and for everything that is on, grey for the rest. Darker under the pointer.</summary>
        internal void SetBlue(CustomButton button, bool isBlue)
        {
            var colour = isBlue ? blue : grey;
            button.SetColours(colour, new Color(colour.r * 0.8f, colour.g * 0.8f, colour.b * 0.8f, colour.a));
        }

        /// <summary>The red X of a title bar, on its own.</summary>
        internal CustomButton Cross(Transform parent, float x, float y, Action onClick)
        {
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var cross = UnityEngine.Object.Instantiate(mapWindow.Find("Header/Header/B_Back").gameObject, holder.transform, false);
            var button = MakeCross(cross, onClick);
            Place(cross.GetComponent<RectTransform>(), parent, x, y, 30f, 30f);
            UnityEngine.Object.Destroy(holder);
            return button;
        }

        private static CustomButton MakeCross(GameObject cross, Action onClick)
        {
            // The lobby handles Escape itself: it means something else on each screen.
            var escape = cross.GetComponent<BackEscape>();
            if (escape != null)
            {
                UnityEngine.Object.DestroyImmediate(escape);
            }

            return MakeCustom(cross, onClick);
        }

        /// <summary>Swaps in <c>CustomButton</c>: a managed <c>UnityAction</c> listener has no IL2CPP bridge.</summary>
        private static CustomButton MakeCustom(GameObject go, Action onClick)
        {
            // RemoveAllListeners misses persistent listeners, and PLAY's starts the game.
            var unityButton = go.GetComponentInChildren<UnityEngine.UI.Button>(true);
            if (unityButton != null)
            {
                unityButton.onClick = new();
            }

            var style = ButtonStyle.CaptureAndRemove(go);
            var button = go.AddComponent<CustomButton>();
            style.ApplyTo(button);
            button.SetOnClickAction(() =>
            {
                PlaySelectSfx();
                onClick();
            });
            return button;
        }

        /// <summary>Decompiled: <c>ButtonTextWrapper.Refresh</c> sizes the button from the label's sizeDelta, which TMP never widens.</summary>
        /// <param name="height">Of the label, to match a button of the game beside this one.</param>
        internal static void SetLabel(CustomButton button, string label, float height = 0f)
        {
            var wrapper = button.gameObject.GetComponent<ButtonTextWrapper>();
            if (wrapper == null || wrapper.t_text.text == label)
            {
                return;
            }

            wrapper.t_text.text = label;
            wrapper.t_text.rectTransform.sizeDelta = new Vector2(wrapper.t_text.GetPreferredValues(label).x, height > 0f ? height : wrapper.t_text.fontSize + 12f);
            wrapper.t_text.ForceMeshUpdate(false, false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(wrapper.t_text.rectTransform);
            wrapper.Refresh();

            var missing = button.Width - button.GetComponent<RectTransform>().rect.width;
            if (button.Width > 0f && missing > 0f)
            {
                wrapper.t_text.horizontalAlignment = HorizontalAlignmentOptions.Center;
                wrapper.t_text.rectTransform.sizeDelta += new Vector2(missing, 0f);
                wrapper.Refresh();
            }
        }

        /// <summary>The game's sound for a finished quest: for what the player should look up for.</summary>
        internal static void PlayNoticeSfx()
        {
            var sounds = Plugin.Instance.GetAchievementPopup()?.sfx?.sounds;
            if (sounds != null && sounds.Length > 0)
            {
                AudioManager.Instance.PlaySfx(sounds[0]);
            }
        }

        internal static void PlaySelectSfx()
        {
            var audio = AudioManager.Instance;
            if (audio != null && audio.uiSelect != null && audio.uiSelect.sounds.Count > 0)
            {
                audio.PlaySfx(audio.uiSelect.sounds[0]);
            }
        }
    }
}
