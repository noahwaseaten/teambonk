using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Unlocks;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Helpers
{
    /// <summary>What this player's save can put on offer in a run: unlocked, bought, and not switched off.</summary>
    internal static class TeamUnlocks
    {
        internal static UnlockSet Mine()
        {
            var mine = new UnlockSet();
            var data = DataManager.Instance;
            foreach (var weapon in data.unsortedWeapons)
            {
                if (IsMine(weapon)) mine.Weapons.Add((int)weapon.eWeapon);
            }

            foreach (var tome in data.unsortedTomes)
            {
                if (IsMine(tome)) mine.Tomes.Add((int)tome.eTome);
            }

            foreach (var item in data.unsortedItems)
            {
                if (IsMine(item)) mine.Items.Add((int)item.eItem);
            }

            return mine;
        }

        private static bool IsMine(UnlockableBase unlockable) => MyAchievements.IsAvailable(unlockable) && MyAchievements.IsActivated(unlockable);
    }
}
