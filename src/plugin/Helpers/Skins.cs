using System;
using Assets.Scripts._Data;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>Skins travel by name. What a player wears is asked, not watched: they rarely touch it while in a lobby.</summary>
    internal static class Skins
    {
        /// <summary>In a run what is on screen, before it the game's own memory of the last choice. Empty when unknown.</summary>
        internal static string Mine(ECharacter character)
        {
            try
            {
                var worn = GameManager.Instance == null || GameManager.Instance.player == null || GameManager.Instance.player.playerRenderer == null
                    ? null
                    : GameManager.Instance.player.playerRenderer.skinData;
                if (worn != null)
                {
                    return worn.name;
                }

                var saved = SaveManager.Instance.config.preferences.characterSkins;
                var skin = DataManager.Instance.GetSkin(character, saved != null && saved.ContainsKey(character) ? saved[character] : 0);
                return skin == null ? "" : skin.name;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[skin] could not tell which one is worn: {ex.Message}");
                return "";
            }
        }

        /// <summary>What this player had chosen themselves before the crash: the game may not have got round to saving it.</summary>
        internal static void ChooseAgain(ECharacter character, string name)
        {
            var saved = SaveManager.Instance.config.preferences.characterSkins;
            for (var i = 0; saved != null && Find(character, name) != null && i < DataManager.Instance.GetSkins(character).Count; i++)
            {
                if (DataManager.Instance.GetSkin(character, i)?.name == name)
                {
                    saved[character] = i;
                    return;
                }
            }
        }

        internal static SkinData Find(ECharacter character, string name)
        {
            if (string.IsNullOrEmpty(name) || !DataManager.Instance.skinData.ContainsKey(character))
            {
                return null;
            }

            foreach (var skin in DataManager.Instance.GetSkins(character))
            {
                if (skin.name == name)
                {
                    return skin;
                }
            }

            return null;
        }

        /// <summary>The face, as in the character menu. A skin's own picture is only a round sample of its colours.</summary>
        internal static Texture Icon(ECharacter character) => OtherMods.Character(character).icon;
    }
}
