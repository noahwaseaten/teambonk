using System;
using UnityEngine;

namespace TeamBonk.Scripts.Button
{
    /// <summary>Uses a System.Action: Unity Actions are broken under BepInEx IL2CPP.</summary>
    public class CustomButton : MyButtonNormal
    {
        /// <summary>Of the whole button; 0 fits it to its label.</summary>
        internal float Width;

        /// <summary>Instead of a change of colour.</summary>
        internal Action<bool> Hovered;

        private Action onClickAction;

        public void SetOnClickAction(Action action)
        {
            onClickAction = action;
        }

        public override void OnClick()
        {
            if (!Modal.LobbyPanel.IsTyping)
            {
                onClickAction?.Invoke();
            }
        }

        public override void StartHover()
        {
            // Not base.StartHover(): a base call on an injected type comes straight back here.
            isHovering = true;
            if (Hovered != null)
            {
                Hovered(true);
                return;
            }

            SetColor(hoverColor);
        }

        public override void StopHover()
        {
            isHovering = false;
            if (Hovered != null)
            {
                Hovered(false);
                return;
            }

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
