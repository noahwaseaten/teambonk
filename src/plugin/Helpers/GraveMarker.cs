using TeamBonk.Scripts.Interactables;
using TeamBonk.Scripts.Modal;
using TMPro;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Where a teammate is down: their face in the circle that fills as they come back, name and distance under it. Red and beating
    /// while nobody helps, green while somebody does.
    /// </summary>
    internal sealed class GraveMarker
    {
        private const float BottomMargin = 170f;
        private const float HintMetres = 40f;

        private static readonly Color Alarm = new(1f, 0.3f, 0.25f);

        private readonly WorldMark mark;
        private readonly TextMeshProUGUI percent;
        private readonly TextMeshProUGUI detail;

        internal GraveMarker(Texture face, string name, Color colour)
        {
            mark = new WorldMark("TeamBonkGraveMarker", 92f, face);
            percent = mark.Line(-24f, 24f, Color.white);
            mark.Line(-62f, 24f, colour, name);
            detail = mark.Line(-88f, 20f, Color.white);
            detail.alignment = TextAlignmentOptions.Top; // a second line goes under the first
        }

        internal void Hide() => mark.SetShown(false);

        internal void Remove() => mark.Remove();

        internal void Show(Vector3 over, Vector3 me, InteractableReviver grave)
        {
            if (mark.Root == null)
            {
                return;
            }

            var beat = Mathf.PingPong(Time.unscaledTime * 2f, 1f);
            var isHelped = grave != null && grave.Helpers > 0;
            var colour = isHelped ? MenuKit.Green : Color.Lerp(Alarm, Color.white, beat * 0.4f);
            mark.SetShown(true);
            mark.Show(over, colour, grave == null ? 0f : grave.Shown, BottomMargin);
            mark.Root.localScale = Vector3.one * (isHelped ? 1f : 1f + (0.07f * beat));

            WorldMark.Set(percent, grave == null ? "" : $"{grave.Percent}%");
            percent.color = colour;

            var metres = Vector3.Distance(me, grave == null ? over : grave.transform.position);
            WorldMark.Set(detail, $"{metres:F0} m" + (grave == null || metres > HintMetres ? ""
                : grave.IsInRing(me) ? $"\nPulling them out!{grave.BonusText}"
                : "\nStand in the ring"));
        }
    }
}
