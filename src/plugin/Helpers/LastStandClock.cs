using System;
using Assets.Scripts.Utility;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The clock of a last stand, in the ring of the minimap: a slice for the time that is left, a hand that jumps on with every second
    /// and the number on top. It gets dark, darker with every tick, and the music sounds far away.
    /// </summary>
    internal sealed class LastStandClock
    {
        internal const float Size = 192f; // three units for each of its pixels

        private const int CellsAcross = 10;
        private const int CellsDown = 8;
        private const int Hands = 72;
        private const float RingShare = 1.21f; // the picture of the ring is wider than its hole
        private const float NumberSize = 96f;
        private const float DropSeconds = 0.35f;
        private const float DropFrom = 330f;
        private const float JumpSeconds = 0.16f;
        private const float StampSeconds = 0.22f;
        private const float ComeSeconds = 0.35f;
        private const float GoSeconds = 0.7f;
        private const float JoltDegrees = 5f;
        private const float SecondThump = 0.18f; // in the recording the heart follows the clock by this much
        private const float FarAwayHz = 500f;
        /// <summary>The host tells the time a few times a second; further off than this is not just a late message.</summary>
        private const float TooFarOff = 0.6f;

        private readonly RectTransform root;
        private readonly RawImage dial;
        private readonly RawImage slice;
        private readonly TextMeshProUGUI number;
        private readonly RawImage night;
        private readonly RawImage edges;
        private readonly Vector2 place;
        private float left;
        private float startedAt;
        private int second = -1;
        private float tickedAt = -10f;
        private bool isRunning;

        internal static float Top(float middle) => middle - (Size / 2f);

        /// <param name="y">How far below the top of the screen its middle is.</param>
        internal LastStandClock(Transform screen, Transform parent, float y, TextMeshProUGUI number)
        {
            this.number = number;
            root = new GameObject("TeamBonkClock").AddComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = Vector2.one * Size;
            root.anchoredPosition = place = new Vector2(0f, -y);
            dial = Layer(Pictures.Clock, Size);
            slice = Layer(Pictures.Clock, Size);
            Layer(RingOfMinimap(), Size * RingShare);

            var rect = number.rectTransform;
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            number.fontSize = NumberSize;
            number.alignment = TextAlignmentOptions.MidlineGeoAligned; // by its look: a 1 is as wide as an 8 to the font

            var lowHealth = UnityEngine.Object.FindObjectOfType<LowHpUi>(true);
            if (lowHealth != null && lowHealth.vignette != null)
            {
                edges = Cover(screen, lowHealth.vignette.texture);
            }

            night = Cover(screen, null);
            night.canvasRenderer.SetAlpha(0f);
            edges?.canvasRenderer.SetAlpha(0f);
            Show(false);
        }

        private RawImage Layer(Texture picture, float size)
        {
            var box = MenuKit.Box(root, "Layer", 0f, 0f, size, size, Color.white);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            var image = box.GetComponent<RawImage>();
            image.texture = picture;
            image.enabled = picture != null; // without one it is a white square
            return image;
        }

        private static Texture RingOfMinimap()
        {
            var minimap = UnityEngine.Object.FindObjectOfType<MinimapUi>(true);
            var border = minimap == null ? null : minimap.border;
            if (border == null)
            {
                return null;
            }

            var raw = border.GetComponent<RawImage>();
            var image = border.GetComponent<Image>();
            return raw != null ? raw.texture : image != null && image.sprite != null ? image.sprite.texture : null;
        }

        private static RawImage Cover(Transform screen, Texture texture)
        {
            var cover = new GameObject("TeamBonkNight").AddComponent<RawImage>();
            cover.texture = texture;
            cover.raycastTarget = false;
            var rect = cover.rectTransform;
            rect.SetParent(screen, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            return cover;
        }

        /// <summary>From 0 to 1 and back: how hard the clock just struck. The camera goes a little closer with it.</summary>
        internal static float Punch { get; private set; }

        internal void Remove()
        {
            Stop();
            foreach (var cover in new[] { night, edges })
            {
                if (cover != null)
                {
                    UnityEngine.Object.Destroy(cover.gameObject, GoSeconds); // it lifts, also when the rest is gone at once
                }
            }
        }

        internal void Stop()
        {
            if (isRunning)
            {
                LastStandSound.Stop();
                Show(false);
            }
        }

        /// <summary>Every frame of a last stand.</summary>
        internal void Tick()
        {
            var now = Time.unscaledTime;
            var total = Mathf.Max(1, Mathf.RoundToInt(InteractableReviver.LastStandTotal));
            var told = InteractableReviver.LastStandLeft;
            if (!isRunning)
            {
                left = told;
                startedAt = now;
                Banner.ClearNews(); // "stand in the ring at their grave": nobody can any more
                Show(true);
            }

            left -= MyTime.paused ? 0f : Time.unscaledDeltaTime;
            left = Mathf.Abs(told - left) > TooFarOff ? told : Mathf.Lerp(left, told, Time.unscaledDeltaTime * 2f);
            var shown = Mathf.Clamp(Mathf.CeilToInt(left), 1, total);
            var gone = total - shown;
            if (second < 0 || shown < second)
            {
                second = shown;
                tickedAt = now;
                LastStandSound.Play(gone, Mathf.Lerp(0.75f, 1f, (float)gone / total));
                number.text = shown.ToString();
                SetCell(dial, Hands + (total == 9 ? 1 : 0));
            }

            var since = now - tickedAt;
            var kick = Mathf.Max(Mathf.Exp(-since * 7f), since < SecondThump ? 0f : 0.55f * Mathf.Exp(-(since - SecondThump) * 7f));
            var late = 1f - Mathf.Clamp01(left / total);
            Punch = kick;

            // One mark on, a little too far and back, like the hand of a station clock.
            var jump = gone == 0 ? 0f : Overshoot(since / JumpSeconds);
            SetCell(slice, Mathf.Clamp(Mathf.RoundToInt((float)Hands / total * (Mathf.Max(0, gone - 1) + jump)), 0, Hands - 1));

            var stamp = 1f - Mathf.Clamp01(since / StampSeconds);
            number.transform.localScale = Vector3.one * (1f + (0.4f * stamp * stamp));
            root.anchoredPosition = place + (Vector2.up * (DropFrom * (1f - Overshoot((now - startedAt) / DropSeconds))));
            root.localScale = Vector3.one * (1f + (0.06f * kick));
            root.localRotation = Quaternion.Euler(0f, 0f, (gone % 2 == 0 ? 1f : -1f) * JoltDegrees * late * kick);

            night.color = new Color(0.02f, 0f, 0.01f, Mathf.Lerp(0.35f, 0.55f, late));
            if (edges != null)
            {
                edges.color = Color.Lerp(new Color(0.1f, 0f, 0.01f, Mathf.Lerp(0.5f, 0.8f, late)), new Color(0.5f, 0.02f, 0.02f, 0.85f), kick * Mathf.Lerp(0.5f, 1f, late));
                edges.transform.localScale = Vector3.one * (Mathf.Lerp(1.5f, 1.2f, late) - (0.05f * kick));
            }

            var music = MusicController.Instance;
            if (music != null && music.lowpassFilter != null)
            {
                music.lowpassFilter.cutoffFrequency = FarAwayHz; // the game brings it back by itself
            }
        }

        /// <summary>From 0 to 1, a little too far on the way.</summary>
        internal static float Overshoot(float share)
        {
            var step = Mathf.Clamp01(share) - 1f;
            return 1f + (2.7f * step * step * step) + (1.7f * step * step);
        }

        private static void SetCell(RawImage image, int cell) => image.uvRect = new Rect(
            (float)(cell % CellsAcross) / CellsAcross,
            1f - ((float)((cell / CellsAcross) + 1) / CellsDown),
            1f / CellsAcross,
            1f / CellsDown);

        private void Show(bool isShown)
        {
            isRunning = isShown;
            second = -1;
            Punch = 0f;
            root.gameObject.SetActive(isShown);
            foreach (var cover in new[] { night, edges })
            {
                cover?.CrossFadeAlpha(isShown ? 1f : 0f, isShown ? ComeSeconds : GoSeconds, true);
            }
        }
    }

    /// <summary>
    /// A grandfather clock, a heart and a drum: ten seconds of "Ticking Clock (Created for a trailer to create tension)" by Paul368,
    /// freesound.org/s/264065, public domain (CC0). Cut into single seconds, so that each falls on a second of the game.
    /// </summary>
    internal static unsafe class LastStandSound
    {
        private const int Beats = 10;
        private const int Rate = 32000;
        private const int HeaderBytes = 44;

        private struct Span
        {
            public void* Begin;
            public int Length;
        }

        private static AudioClip[] clips;
        private static AudioSource source;
        private static bool failed;

        internal static void Play(int beat, float volume)
        {
            if (failed)
            {
                return;
            }

            try
            {
                clips ??= Load();
                if (source == null)
                {
                    // A copy of the one for the game's own effects, for its volume and mixer.
                    var copy = UnityEngine.Object.Instantiate(AudioManager.Instance.customSfx.gameObject);
                    source = copy.GetComponent<AudioSource>();
                    source.spatialBlend = 0f;
                    source.pitch = 1f;
                    source.volume = 1f; // it was a random one
#if DEBUG
                    Plugin.Log.LogInfo($"[clock] volume {source.volume}, listener {AudioListener.volume}, mixer {source.outputAudioMixerGroup?.name}, sfx {SaveManager.Instance.config.cfAudioSettings.game_sfx}.");
#endif
                }

                source.PlayOneShot(clips[beat % Beats], volume);
#if DEBUG
                Plugin.Log.LogInfo($"[clock] beat {beat} at {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.");
#endif
            }
            catch (Exception ex)
            {
                failed = true;
                Plugin.Log.LogWarning($"[clock] no sound for the last stand: {ex}");
            }
        }

        internal static void Stop()
        {
            if (source != null)
            {
                source.Stop();
            }
        }

        private static AudioClip[] Load()
        {
            using var stream = typeof(LastStandSound).Assembly.GetManifestResourceStream("laststand.wav");
            using var reader = new System.IO.BinaryReader(stream);
            reader.ReadBytes(HeaderBytes);
            var samples = new float[(int)(stream.Length - HeaderBytes) / sizeof(short) / Beats];

            // AudioClip.Create and SetData are not in the game; what they would have called is.
            var construct = (delegate* unmanaged<nint>)EngineCall("Construct_Internal_Injected");
            var create = (delegate* unmanaged<nint, Span*, int, int, int, byte, void>)EngineCall("CreateUserSound_Injected");
            var setData = (delegate* unmanaged<nint, Span*, int, byte>)EngineCall("SetData_Injected");
            if (construct == null || create == null || setData == null || UnityNull.EnginePointerOffset <= 0)
            {
                throw new NotSupportedException("the engine offers no way to fill a clip");
            }

            var loaded = new AudioClip[Beats];
            for (var beat = 0; beat < Beats; beat++)
            {
                for (var i = 0; i < samples.Length; i++)
                {
                    samples[i] = reader.ReadInt16() / 32768f;
                }

                var clip = Il2CppInterop.Runtime.Runtime.Il2CppObjectPool.Get<AudioClip>(Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_get_target(construct()));
                clip.hideFlags = HideFlags.HideAndDontSave;
                var engineClip = *(nint*)(clip.NativePointer() + UnityNull.EnginePointerOffset);
                fixed (char* name = "TeamBonkClock")
                fixed (float* data = samples)
                {
                    var text = new Span { Begin = name, Length = "TeamBonkClock".Length };
                    create(engineClip, &text, samples.Length, 1, Rate, 0);
                    var span = new Span { Begin = data, Length = samples.Length };
                    if (setData(engineClip, &span, 0) == 0)
                    {
                        throw new InvalidOperationException("the engine did not take the sound");
                    }
                }

                loaded[beat] = clip;
            }

            return loaded;
        }

        private static nint EngineCall(string name) => Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall($"UnityEngine.AudioClip::{name}");
    }
}
