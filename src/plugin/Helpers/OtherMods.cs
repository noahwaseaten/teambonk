using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts._Data;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.ConstantAttacks;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Attacks;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using TeamBonk.Common.Net;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>What else is installed, and what it adds to the game.</summary>
    internal static class OtherMods
    {
        /// <summary>They change nothing but the own screen or keys, or are only there for other mods. Nobody is asked about them.</summary>
        private static readonly HashSet<string> OwnScreenOnly = new(StringComparer.OrdinalIgnoreCase)
        {
            "com.wafuruns.megabonkbetterminimap", "svindler_MegabonkMinimap", "Antiparty_SpawnLogger", "StatHUD", "ShadowFix",
            "com.maskoliver.showenemyhp", "com.megabonk.enemyhealthbarmod", "com.maskoliver.usefulinfoui", "com.maskoliver.suit",
            "mike9k1.megabonk.ingameachievements", "mike9k1.megabonk.personalleaderboard", "MegabonkShowBossArrow",
            "BedlessSleeper_Shrine_Counter", "BedlessSleeper_Silver_Pot_Icon", "BedlessSleeper_MoreKeybinds", "com.twinzet.intuitivekeys",
            "com.megabonk.detailedrunstats", "tahaaydn_megabonkDpsMeter", "com.user.nospaceselect", "ZeusesNeckMeat_UnlocksSearch",
            "com.Wohou.chaoslogsmod", "megabonk.modmenu", "com.ImLegless.LoggerUI", "com.custom.translationfix", "pizzaman.cleantext",
            "arabic.megabonk", "kh1o_LetMeZoom", "questtracker.megabonk", "PluginReloader", "com.kss.bonkerslib",
        };

        /// <summary>Another co-op mod, if there is one: both would patch the same things. They are listed at <see cref="Plugin"/>.</summary>
        internal static string CoopMod() =>
            typeof(Plugin).GetCustomAttributes<BepInDependency>()
                .Select(d => IL2CPPChainloader.Instance.Plugins.GetValueOrDefault(d.DependencyGUID)?.Metadata.Name)
                .FirstOrDefault(name => name != null);

        internal static List<ModEntry> Installed()
        {
            var mods = new List<ModEntry> { new("Megabonk", Application.version, false) };
            foreach (var (id, plugin) in IL2CPPChainloader.Instance.Plugins)
            {
                if (id != MyPluginInfo.PLUGIN_GUID && !OwnScreenOnly.Contains(id))
                {
                    mods.Add(new(plugin.Metadata.Name, plugin.Metadata.Version.ToString(), false));
                }
            }

            var data = DataManager.Instance;
            if (data == null)
            {
                return mods;
            }

            foreach (var id in data.characterData.Keys)
            {
                Added(id, "character", data.characterData[id]);
            }

            foreach (var id in data.weapons.Keys)
            {
                if (Added(id, "weapon", data.weapons[id]))
                {
                    weapons[data.weapons[id].name] = id;
                }
            }

            foreach (var id in data.tomeData.Keys)
            {
                Added(id, "tome", data.tomeData[id]);
            }

            foreach (var id in data.itemData.Keys)
            {
                if (Added(id, "item", data.itemData[id]))
                {
                    // A guest's hits with items are only reported to the host when their source is known to be one.
                    Patches.Enemies.EnemyPatch.AllowedDamageSource.Add(id.ToString());
                    Patches.Enemies.EnemyPatch.AllowedDamageSource.Add(data.itemData[id].name);
                    items[data.itemData[id].name] = id;
                }
            }

            foreach (var id in data.enemyData.Keys)
            {
                Added(id, "enemy", data.enemyData[id]);
            }

            Plugin.Log.LogInfo($"[mods] {string.Join(", ", mods.Select(m => $"{m.Name} {m.Version}"))}");
            return mods;

            bool Added<T>(T id, string kind, UnityEngine.Object what) where T : struct, Enum
            {
                if (what == null || Enum.IsDefined(id))
                {
                    return false;
                }

                mods.Add(new(string.IsNullOrWhiteSpace(what.name) ? id.ToString() : what.name, $"{kind} {id}", true));
                return true;
            }
        }

        /// <summary>The same mods on both sides see to it that it is there. If it is not after all, a Fox is better than nobody.</summary>
        internal static CharacterData Character(ECharacter character)
        {
            var all = DataManager.Instance.characterData;
            return all[all.ContainsKey(character) ? character : ECharacter.Fox];
        }

        private static readonly Dictionary<string, EWeapon> weapons = [];
        private static readonly Dictionary<string, EItem> items = [];

        /// <summary>The weapon that a hit came from. The game writes its own by their ids; those of a mod have only a name.</summary>
        internal static bool TryWeapon(string source, out EWeapon weapon) => Enum.TryParse(source, true, out weapon) || weapons.TryGetValue(source, out weapon);

        internal static bool TryItem(string source, out EItem item) => Enum.TryParse(source, true, out item) || items.TryGetValue(source, out item);

        private static readonly Dictionary<EWeapon, EWeapon> kinds = [];

        /// <summary>The game's own weapon that one from a mod works like, by the scripts on it. <see cref="EWeapon.None"/>: a plain projectile.</summary>
        internal static EWeapon KindOf(WeaponData weapon)
        {
            var id = weapon.eWeapon;
            if (Enum.IsDefined(id))
            {
                return id;
            }

            if (!kinds.TryGetValue(id, out var kind))
            {
                kinds[id] = kind = weapon.attack == null ? EWeapon.None : KindOf(weapon.attack);
                Plugin.Log.LogInfo($"[mods] {weapon.name} works like {kind}.");
            }

            return kind;
        }

        private static EWeapon KindOf(GameObject attack)
        {
            if (Has<CombatAura>(attack)) return EWeapon.Aura;
            if (Has<AegisAttack>(attack)) return EWeapon.Aegis;
            if (Has<ChunkersAttack>(attack)) return EWeapon.Chunkers;
            if (Has<ProjectileDragonsBreath>(attack)) return EWeapon.DragonsBreath;
            if (Has<IceAura>(attack)) return EWeapon.Frostwalker;
            if (Has<LaserBeamAttack>(attack)) return EWeapon.SpaceNoodle;

            var weapon = attack.GetComponent<WeaponAttack>();
            var projectile = weapon == null ? null : weapon.prefabProjectile;
            if (projectile == null) return EWeapon.None;
            if (Has<ProjectileLightningBolt>(projectile)) return EWeapon.LightningStaff;
            if (Has<ProjectileShotgun>(projectile)) return EWeapon.Shotgun;
            if (Has<ProjectileAxe>(projectile)) return EWeapon.Axe;
            if (Has<ProjectileBlackHole>(projectile)) return EWeapon.BlackHole;
            if (Has<ProjectileCringeSword>(projectile)) return EWeapon.CorruptSword;
            if (Has<ProjectileFirefield>(projectile)) return EWeapon.Flamewalker;
            if (Has<ProjectileHeroSword>(projectile)) return EWeapon.HeroSword;
            if (Has<ProjectileRocket>(projectile)) return EWeapon.Rockets;
            if (Has<ProjectileDexecutioner>(projectile)) return EWeapon.Dexecutioner;
            if (Has<ProjectileBanana>(projectile)) return EWeapon.Bananarang;
            if (Has<ProjectileScythe>(projectile)) return EWeapon.Scythe;
            if (Has<ProjectileSniper>(projectile)) return EWeapon.Sniper;
            return Has<ProjectileBasic>(projectile) && weapon.prefabMuzzle != null ? EWeapon.Revolver : EWeapon.None;
        }

        private static bool Has<T>(GameObject on) where T : Component => on.GetComponent<T>() != null;
    }
}
