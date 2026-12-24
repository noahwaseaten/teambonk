using System.Linq;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Interactables
{
    /// <summary>
    /// The fallen player's own character, see-through, that floats beside the stone and grows: as big as they are when they are back. Always
    /// all of it above the grass, because what is in the ground can be seen through it on a slope. It drifts around the stone to the side
    /// it is looked at from. In the material of the charge shrine's dome.
    /// </summary>
    internal sealed class GraveGhost
    {
        private const float FromStone = 2.8f;
        private const float DegreesPerSecond = 80f;
        private const float Smallest = 0.35f;
        private const float Hover = 0.5f;

        private readonly GameObject body;
        private readonly Material look;
        private readonly Vector3 grave;
        private readonly Vector3 size;
        private float ground;
        private readonly float feet;
        private Vector3 side;

        internal GraveGhost(ECharacter character, Vector3 grave, Color colour)
        {
            this.grave = grave;
            side = ToCamera();
            ground = GroundUnder(grave + (side * FromStone));

            look = new Material(ShrineParts.DomeLook);
            look.SetColor("_MainColor", Color.Lerp(colour, Color.white, 0.6f));
            body = Object.Instantiate(DataManager.Instance.GetCharacterData(character).prefab, new Vector3(grave.x, ground, grave.z), Quaternion.LookRotation(side));
            body.name = "TeamBonkGraveGhost";
            size = body.transform.localScale;
            foreach (var solid in Il2CppFindHelper.RuntimeGetComponentsInChildren<Collider>(body, true))
            {
                solid.enabled = false;
            }

            var bounds = new Bounds(body.transform.position, Vector3.zero);
            foreach (var renderer in Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(body, true))
            {
                var skin = renderer.GetComponent<SkinnedMeshRenderer>();
                var parts = skin != null && skin.sharedMesh != null ? skin.sharedMesh.subMeshCount : 1;
                Il2CppFindHelper.RuntimeSetSharedMaterials(renderer, Enumerable.Repeat(look, Mathf.Max(1, parts)).ToArray());
                renderer.gameObject.layer = 0; // not the player's: the game over screen shows everything on that one
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bounds.Encapsulate(renderer.bounds);
            }

            var height = bounds.max.y - ground;
            feet = bounds.min.y - ground;
#if DEBUG
            Plugin.Log.LogInfo($"[look] ghost of {character}: height {height:F2}, feet {feet:F2}.");
#endif
        }

        private float GroundUnder(Vector3 spot) =>
            Physics.Raycast(spot + (Vector3.up * 3f), Vector3.down, out var hit, 8f, GameManager.Instance.whatIsGround) ? hit.point.y : grave.y;

        private Vector3 ToCamera()
        {
            var to = GameManager.Instance.playerCamera.camera.transform.position - grave;
            to.y = 0f;
            return to.sqrMagnitude > 1f ? to.normalized : Vector3.back;
        }

        /// <param name="shown">How far they are back, 0 to 1.</param>
        internal void Tick(float shown, bool isHelped, float shake)
        {
            var sway = Mathf.Sin(Time.time * (isHelped ? 5f : 2f));
            side = Vector3.RotateTowards(side, ToCamera(), DegreesPerSecond * Mathf.Deg2Rad * Time.deltaTime, 0f);
            var share = Mathf.Lerp(Smallest, 1f, shown);
            var spot = grave + (side * FromStone);
            ground = Mathf.Lerp(ground, GroundUnder(spot), Time.deltaTime * 8f);
            body.transform.localScale = size * share;
            body.transform.position = new Vector3(spot.x, ground + Hover - (feet * share) + (0.12f * sway) + (0.25f * shake), spot.z);
            body.transform.rotation = Quaternion.LookRotation(side) * Quaternion.Euler(0f, 14f * sway, (isHelped ? 5f : 2f) * sway);
        }

        internal void Remove()
        {
            if (body != null)
            {
                Object.Destroy(body);
            }

            Object.Destroy(look);
        }
    }
}
