using System;
using UnityEngine;

namespace TeamBonk.Scripts.Button
{
    /// <summary>Uses a System.Action: Unity Actions are broken under BepInEx IL2CPP.</summary>
    public class CustomButton : MyButtonNormal
    {
        /// <summary>Of the whole button; 0 fits it to its label.</summary>
        internal float Width;

        private Action onClickAction;
        private Action onStartHover;
        private Action onEndHover;

        public void SetOnClickAction(Action action)
        {
            onClickAction = action;
        }

        public void OverrideStartHoverAction(Action action)
        {
            onStartHover = action;
        }

        public void OverrideEndHoverAction(Action action)
        {
            onEndHover = action;
        }

        public override void OnClick()
        {
            onClickAction?.Invoke();
        }

        public override void StartHover()
        {
            if (onStartHover != null)
            {
                onStartHover();
                return;
            }

            // Not base.StartHover(): a base call on an injected type comes straight back here.
            isHovering = true;
            SetColor(hoverColor);
        }

        public override void StopHover()
        {
            if (onEndHover != null)
            {
                onEndHover();
                return;
            }

            isHovering = false;
            SetColor(defaultColor);
        }

        internal void SetColours(Color normal, Color hover)
        {
            if (colorInited && defaultColor == normal && hoverColor == hover)
            {
                return;
            }

            // The first SetColor replaces both colours by the one the copied button had: grey buttons stayed blue once hovered.
            colorInited = true;
            SetColor(isHovering ? hover : normal);
            defaultColor = normal;
            hoverColor = hover;
        }
    }
}
