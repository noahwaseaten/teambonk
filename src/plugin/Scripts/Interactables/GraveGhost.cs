using System.Linq;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Interactables
{
    /// <summary>
    /// The fallen player's own character, see-through, that climbs out of the ground beside the stone: how far it is out is how far they
    /// are back. It drifts around the stone to the side it is looked at from. In the material of the charge shrine's dome.
    /// </summary>
    internal sealed class GraveGhost
    {
        private const float FromStone = 2.8f;
        private const float DegreesPerSecond = 80f;

        private readonly GameObject body;
        private readonly Material look;
        private readonly Vector3 grave;
        private readonly float ground;
        private readonly float height;
        private readonly float feet;
        private Vector3 side;

        internal GraveGhost(ECharacter character, Vector3 grave, Color colour)
        {
            this.grave = grave;
            side = ToCamera();
            ground = Physics.Raycast(grave + (Vector3.up * 3f), Vector3.down, out var hit, 8f, GameManager.Instance.whatIsGround) ? hit.point.y : grave.y;

            look = new Material(ShrineParts.DomeLook);
            look.SetColor("_MainColor", Color.Lerp(colour, Color.white, 0.6f));
            body = Object.Instantiate(DataManager.Instance.GetCharacterData(character).prefab, new Vector3(grave.x, ground, grave.z), Quaternion.LookRotation(side));
            body.name = "TeamBonkGraveGhost";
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
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bounds.Encapsulate(renderer.bounds);
            }

            height = Mathf.Clamp(bounds.max.y - ground, 1f, 6f);
            feet = bounds.min.y - ground;
#if DEBUG
            Plugin.Log.LogInfo($"[look] ghost of {character}: height {height:F2}, feet {feet:F2}.");
#endif
        }

        private Vector3 ToCamera()
        {
            var to = GameManager.Instance.playerCamera.camera.transform.position - grave;
            to.y = 0f;
            return to.sqrMagnitude > 1f ? to.normalized : Vector3.back;
        }

        /// <param name="shown">0: only the head is out. 1: standing on the grass.</param>
        internal void Tick(float shown, bool isHelped, float shake)
        {
            var sway = Mathf.Sin(Time.time * (isHelped ? 5f : 2f));
            side = Vector3.RotateTowards(side, ToCamera(), DegreesPerSecond * Mathf.Deg2Rad * Time.deltaTime, 0f);
            var up = (height * 0.72f * (shown - 1f)) - feet + (0.08f * sway) + (0.25f * shake);
            body.transform.position = new Vector3(grave.x, ground + up, grave.z) + (side * FromStone);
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
