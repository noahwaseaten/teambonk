using System.Collections.Generic;
using System.Linq;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Modal
{
    /// <summary>
    /// The team in person: everyone in the lobby stands on the stage of the character selection, in the skin they wear, and a dark
    /// figure marks the free place. Our own character is the game's own model, so the character screen keeps working as it is.
    /// </summary>
    internal sealed class LobbyStage(MainMenu menu)
    {
        internal readonly record struct Person(uint Id, ECharacter Character, string Skin, float X);

        /// <summary>The figure for the free place.</summary>
        internal const uint Nobody = uint.MaxValue;

        /// <summary>The player of this copy, before and in the lobby.</summary>
        internal const uint Me = uint.MaxValue - 1;

        private const float PopSeconds = 0.35f;

        /// <summary>The layer of the menu's landscape.</summary>
        private const int Ground = 1 << 8;

        private sealed class Figure
        {
            public Transform Place;
            public PlayerRenderer Renderer;
            public ECharacter Character;
            public string Skin;
            public float X, Target, BornAt;
            public int Repairs;
        }

        private readonly Dictionary<uint, Figure> figures = [];
        private CharacterDisplay display;
        private Vector3 home;
        private Quaternion homeRotation;

        /// <summary>X is in the menu's units from the middle of the screen.</summary>
        internal void Show(IReadOnlyList<Person> people)
        {
            if (display == null)
            {
                display = Object.FindObjectOfType<CharacterDisplay>();
                if (display == null)
                {
                    return;
                }

                home = display.transform.position;
                // Facing the camera. Not the display's own rotation: after a run it can still be unturned here, and everyone stood backwards.
                homeRotation = Quaternion.Euler(0f, menu.menuCamera.characterSelectionTransform.eulerAngles.y + 180f, 0f);
#if DEBUG
                Say("first");
                CoroutineRunner.Instance.Run(SayLater());
#endif
            }

            foreach (var gone in figures.Keys.Where(id => people.All(p => p.Id != id)).ToList())
            {
                Remove(gone);
            }

            foreach (var person in people)
            {
                if (!figures.TryGetValue(person.Id, out var figure))
                {
                    figure = figures[person.Id] = new Figure { X = person.X, BornAt = Time.unscaledTime };
                    (figure.Place, figure.Renderer) = person.Id == Me ? (display.transform, null) : NewPlace();
                    figure.Character = (ECharacter)(-1);
                }

                figure.Target = person.X;
                if (person.Id != Me && (figure.Character != person.Character || figure.Skin != person.Skin))
                {
                    (figure.Character, figure.Skin) = (person.Character, person.Skin);
                    Dress(figure, person);
                }

                if (Time.unscaledTime > figure.BornAt + 1f && figure.Repairs < 3)
                {
                    CheckBody(figure, person);
                }
            }

            Tick();
        }

        /// <summary>After a run somebody saw only the shadow of their own figure, which the game dresses.</summary>
        private void CheckBody(Figure figure, Person person)
        {
            var isMine = person.Id == Me;
            var look = isMine ? display.playerRenderer : figure.Renderer;
            if (look == null)
            {
                return;
            }

            var body = look.rendererObject;
            var skin = look.renderer;
            var problem = body == null ? "no body"
                : !body.activeInHierarchy ? "switched off"
                : skin == null || !skin.enabled ? "not drawn"
                : skin.RuntimeGetSharedMaterials().Any(m => m == null) ? "no materials"
                : null;
            if (problem == null)
            {
                figure.Repairs = 0;
                return;
            }

            figure.Repairs++;
            figure.BornAt = Time.unscaledTime;
            var character = display.currentCharacter == null ? CharacterMenu.selectedCharacter : display.currentCharacter.eCharacter;
            Plugin.Log.LogWarning($"[figures] {(isMine ? $"Our own figure, {character}," : $"The figure of {person.Id}, {person.Character},")} is not there ({problem}): dressed again.");
            try
            {
                if (look.hatTransform == null)
                {
                    // The hat sits on the body and is gone with it. Without one the game cannot put on any other body.
                    var hat = new GameObject("Hat");
                    look.hatTransform = hat.transform;
                    look.hatFilter = hat.AddComponent<MeshFilter>();
                    look.hatRenderer = hat.AddComponent<MeshRenderer>();
                    hat.transform.SetParent(look.transform, false);
                }

                if (!isMine)
                {
                    Dress(figure, person);
                    return;
                }

                look.SetCharacter(OtherMods.Character(character), null, Vector3.zero);
                if (Skins.Find(character, Skins.Mine(character)) is { } worn)
                {
                    look.SetSkin(worn);
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[figures] That did not work: {ex.Message}");
            }
        }

        private (Transform, PlayerRenderer) NewPlace()
        {
            // Asleep until it has been emptied: the copy would follow our own choice of character.
            var holder = new GameObject("TeamBonkHolder");
            holder.SetActive(false);
            var copy = Object.Instantiate(display.gameObject, holder.transform, true);
            copy.name = "Teammate";
            var copied = copy.GetComponent<CharacterDisplay>();
            var renderer = copied.playerRenderer;
            Object.DestroyImmediate(copied);

            // The body that our own character is wearing right now came along in the copy. So did the one before it, if it was changed in
            // this frame: the game removes that only at the end of the frame. Back from a look at a locked character, it was that one's black
            // figure, and the teammate stood inside it.
            for (var i = renderer.transform.childCount - 1; i >= 0; i--)
            {
                var part = renderer.transform.GetChild(i);
                if (part.name.EndsWith("(Clone)")) // bodies are made from prefabs, the shadow belongs to the figure
                {
                    Object.DestroyImmediate(part.gameObject);
                }
            }

            copy.transform.SetParent(display.transform.parent, true);
            Object.Destroy(holder);
            return (copy.transform, renderer);
        }

        private void Dress(Figure figure, Person person)
        {
            var data = OtherMods.Character(person.Character);
            if (data == null || figure.Renderer == null)
            {
                return;
            }

            figure.Renderer.SetCharacter(data, null, Vector3.zero);
            if (person.Id == Nobody)
            {
                figure.Renderer.SetMaterial(display.lockedMaterial);
            }
            else if (Skins.Find(person.Character, person.Skin) is { } skin)
            {
                figure.Renderer.SetSkin(skin);
            }

            figure.BornAt = Time.unscaledTime;
        }

        /// <summary>Per frame: people make room for each other, and whoever is new or has changed pops up.</summary>
        internal void Tick()
        {
            if (display == null || figures.Count == 0)
            {
                return;
            }

            var eye = menu.menuCamera.characterSelectionTransform;
            var camera = menu.menuCamera.camera;
            var (eyePosition, right, forward) = (eye.position, eye.right, eye.forward);
            var depth = Vector3.Dot(home - eyePosition, forward);
            var halfWidth = depth * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * camera.aspect;
            var canvas = menu.tabCharacters.transform.parent.GetComponent<RectTransform>().rect.width;
            var perUnit = halfWidth / (canvas * 0.5f);
            var homeX = Vector3.Dot(home - eyePosition, right) / perUnit;
            var step = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);

            foreach (var figure in figures.Values)
            {
                if (figure.Place == null)
                {
                    continue;
                }

                figure.X = Mathf.Lerp(figure.X, figure.Target, step);
                var place = home + (right * ((figure.X - homeX) * perUnit));

                // The ground falls away to both sides, and people hung in the air there. They go back along the line of sight until they
                // stand on it, and grow by as much: on the screen everyone stays as big and as high as in the middle.
                var sight = place - eyePosition;
                var away = Physics.Raycast(eyePosition, sight, out var ground, sight.magnitude * 1.7f, Ground) ? ground.distance / sight.magnitude : 1f;
                place = eyePosition + (sight * away);
                figure.Place.position = place;

                // Everyone looks at the player, not past them.
                var towards = Vector3.SignedAngle(home - eyePosition, place - eyePosition, Vector3.up);
                figure.Place.rotation = Quaternion.AngleAxis(towards, Vector3.up) * homeRotation;

                var age = (Time.unscaledTime - figure.BornAt) / PopSeconds;
                figure.Place.localScale = Vector3.one * (away * (age >= 1f ? 1f : Pop(age)));
            }
        }

#if DEBUG
        private System.Collections.IEnumerator SayLater()
        {
            yield return new WaitForSecondsRealtime(4f);
            if (menu == null || menu.menuCamera == null || display == null)
            {
                yield break; // a run has begun
            }

            Say("after 4 s");
            if (System.Environment.GetEnvironmentVariable("TB_NOBODY") == "1")
            {
                foreach (var figure in figures.Values)
                {
                    Object.Destroy((figure.Renderer == null ? display.playerRenderer : figure.Renderer).rendererObject);
                }

                yield return new WaitForSecondsRealtime(3f);
                Say("after our body was taken away");
            }

            Bot.OwnShot.Take($"stage-{System.IO.Path.GetFileName(BepInEx.Paths.GameRootPath)}-{Time.frameCount}");
        }

        private void Say(string when)
        {
            var eye = menu.menuCamera.characterSelectionTransform;
            var body = display.playerRenderer.rendererObject;
            Plugin.Log.LogInfo($"[figures] {when}: home {homeRotation.eulerAngles.y:F0}, eye {eye.eulerAngles.y:F0}, display active {display.gameObject.activeInHierarchy}, "
                + $"body {body?.name} active {body?.activeInHierarchy} turned {(body == null ? 0f : body.transform.localEulerAngles.y):F0}.");
            foreach (var (id, figure) in figures)
            {
                var renderer = figure.Renderer == null ? display.playerRenderer : figure.Renderer;
                var parts = "";
                for (var i = 0; i < renderer.transform.childCount; i++)
                {
                    var child = renderer.transform.GetChild(i);
                    parts += $" {child.name}{(child.gameObject.activeInHierarchy ? "" : "(off)")} {child.eulerAngles.y:F0};";
                }

                Plugin.Log.LogInfo($"[figures]   {id} {figure.Character}: place {figure.Place.eulerAngles.y:F0}, renderer {renderer.transform.eulerAngles.y:F0},{parts}");
            }
        }
#endif

        /// <summary>From small to a little too big to right.</summary>
        internal static float Pop(float t) => 1f + (2.7f * Mathf.Pow(t - 1f, 3f)) + (1.7f * Mathf.Pow(t - 1f, 2f));

        private void Remove(uint id)
        {
            if (figures.Remove(id, out var figure) && figure.Place != null)
            {
                if (figure.Renderer == null)
                {
                    PutBack();
                }
                else
                {
                    Object.Destroy(figure.Place.gameObject);
                }
            }
        }

        private void PutBack()
        {
            if (display != null)
            {
                display.transform.SetPositionAndRotation(home, homeRotation);
                display.transform.localScale = Vector3.one;
            }
        }

        /// <summary>The stage belongs to the game's own screens again.</summary>
        internal void Clear()
        {
            foreach (var id in figures.Keys.ToList())
            {
                Remove(id);
            }
        }
    }
}
