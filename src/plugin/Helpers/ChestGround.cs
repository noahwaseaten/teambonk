using System.Collections;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>A dropped chest that ended up under the ground is put back on it.</summary>
    internal static class ChestGround
    {
        /// <summary>In game time. They land within a second; on a slope they may go on for a while.</summary>
        private const int Checks = 20;
        private const float Interval = 0.5f;

        /// <summary>Less than this is a chest that stands a little deep in uneven ground.</summary>
        private const float Sunk = 0.5f;

        internal static void Watch(GameObject chest, Vector3 droppedAt) => CoroutineRunner.Instance.Run(Keep(chest, droppedAt));

        private static IEnumerator Keep(GameObject chest, Vector3 droppedAt)
        {
            var wasLost = false;
            for (var i = 0; i < Checks; i++)
            {
                yield return new WaitForSeconds(Interval);
                if (chest == null || GameManager.Instance == null)
                {
                    yield break; // somebody took it
                }

                // Ground is solid from above only: from inside it, a ray down finds nothing, or a floor far below.
                int ground = GameManager.Instance.whatIsGround;
                var at = chest.transform.position;
                if (Physics.Raycast(at + (Vector3.up * 0.3f), Vector3.down, 1.5f, ground))
                {
                    wasLost = false; // it stands, perhaps under a bridge
                    continue;
                }

                var isOnGround = Physics.Raycast(at + (Vector3.up * 2f), Vector3.down, out var here, 4f, ground);
                if (isOnGround ? here.point.y - at.y < Sunk : at.y > droppedAt.y - Sunk && i < Checks / 2)
                {
                    wasLost = false; // still in the air
                    continue;
                }

                if (!wasLost)
                {
                    wasLost = true; // or it is just falling past a ledge
                    continue;
                }

                wasLost = false;
                if (!isOnGround
                    && !Physics.Raycast(droppedAt + (Vector3.up * 3f), Vector3.down, out here, 60f, ground)
                    && !Physics.Raycast(droppedAt + (Vector3.up * 150f), Vector3.down, out here, 400f, ground))
                {
                    continue;
                }

                if (here.point.y - at.y < Sunk)
                {
                    continue; // it hangs in the air, where it can be reached
                }

                var body = chest.GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.isKinematic = true; // or it sinks again
                }

                chest.transform.position = here.point;
                Plugin.Log.LogInfo($"[chest] One was under the ground at ({at.x:F1}, {at.y:F1}, {at.z:F1}), put back at height {here.point.y:F1}. Dropped at ({droppedAt.x:F1}, {droppedAt.y:F1}, {droppedAt.z:F1}), falls by itself: {body != null}.");
            }
        }
    }
}
