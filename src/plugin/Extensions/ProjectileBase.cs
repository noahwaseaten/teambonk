using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Extensions
{
    public static class ProjectileBaseExtensions
    {
        /// <summary>For some weapons only a part of the projectile moves.</summary>
        public static Transform MovingPart(this ProjectileBase projectile)
        {
            var cringeSword = projectile.GetComponent<ProjectileCringeSword>();
            if (cringeSword != null)
            {
                return cringeSword.movingProjectile.transform;
            }

            var heroSword = projectile.GetComponent<ProjectileHeroSword>();
            if (heroSword != null)
            {
                return heroSword.movingProjectile.transform;
            }

            var rocket = projectile.GetComponent<ProjectileRocket>();
            return rocket != null && rocket.rocket != null ? rocket.rocket.transform : projectile.transform;
        }

        public static Projectile ToModel(this Transform moving, uint projectileId) => new()
        {
            Id = projectileId,
            Position = Quantizer.Quantize(moving.position),
            FordwardVector = Quantizer.Quantize(PlainMaths.Forward(moving.rotation))
        };
    }
}
