using System;
using OriCoop.Enemies;

// T-266: regression tests for DamageType.Projectile hit forwarding, un-deflected enemy/trap projectile
// filtering, and deflected cosmetic projectile handling.
static class EnemyDamageRoutingTests
{
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }

    public static void Register(Action<string, Action> run)
    {
        run("T-266: PlayerDamage includes Projectile and excludes non-player types", delegate
        {
            int[] playerTypes = {
                EnemyOwnership.DamageSpiritFlame,
                EnemyOwnership.DamageSpiritFlameSplatter,
                EnemyOwnership.DamageChargeFlame,
                EnemyOwnership.DamageBash,
                EnemyOwnership.DamageStomp,
                EnemyOwnership.DamageStompBlast,
                EnemyOwnership.DamageGrenade,
                EnemyOwnership.DamageLevelUp,
                EnemyOwnership.DamageProjectile,
            };
            foreach (int t in playerTypes)
                Check(EnemyOwnership.IsPlayerDamageType(t), "expected player damage type " + t);

            int[] nonPlayerTypes = { 0, 1, 3, 4, 6, 7, EnemyOwnership.DamageEnemy, 12, -1, 999 };
            foreach (int t in nonPlayerTypes)
                Check(!EnemyOwnership.IsPlayerDamageType(t), "expected non-player damage type " + t);
        });

        run("T-266: Bash-deflected projectile forwards to owner; un-deflected enemy/trap projectile does not", delegate
        {
            // P2 bashes turretEnemyProjectile(Clone) into P1-owned FloatingRockTurretEnemy (owner-only).
            Check(EnemyOwnership.ShouldForwardHit(EnemyOwnership.DamageProjectile, true, true),
                "deflected projectile hit must forward to enemy owner");

            // Un-bashed turret/trap projectile hitting an enemy on non-owner must not forward as player damage.
            Check(!EnemyOwnership.ShouldForwardHit(EnemyOwnership.DamageProjectile, true, false),
                "un-deflected projectile hit must not forward as player damage");

            // Synthetic DamageType.Projectile without a Projectile component (e.g. TestAttack / wire) forwards.
            Check(EnemyOwnership.ShouldForwardHit(EnemyOwnership.DamageProjectile, false, false),
                "non-projectile-sender DamageType.Projectile must forward");

            // Regular player attacks forward; DamageType.Enemy does not.
            Check(EnemyOwnership.ShouldForwardHit(EnemyOwnership.DamageSpiritFlame, false, false),
                "SpiritFlame forwards");
            Check(!EnemyOwnership.ShouldForwardHit(EnemyOwnership.DamageEnemy, false, false),
                "DamageType.Enemy does not forward");
        });

        run("T-266: only Bash, Grenade, ChargeFlame, and StompBlast mark a projectile deflected", delegate
        {
            Check(EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageBash), "Bash deflects");
            Check(EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageGrenade), "Grenade deflects");
            Check(EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageChargeFlame), "ChargeFlame deflects");
            Check(EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageStompBlast), "StompBlast deflects");
            Check(!EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageSpiritFlame), "SpiritFlame does not deflect");
            Check(!EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageProjectile), "Projectile does not deflect");
            Check(!EnemyOwnership.IsDeflectDamageType(EnemyOwnership.DamageEnemy), "Enemy does not deflect");
        });

        run("T-266: deflected cosmetic projectile can hit enemies while un-deflected cosmetic stays blocked", delegate
        {
            Check(EnemyOwnership.ShouldAllowCosmeticDamage(false, false, false, false, true),
                "non-cosmetic projectile hits enemies");
            Check(!EnemyOwnership.ShouldAllowCosmeticDamage(true, false, false, false, true),
                "un-deflected cosmetic projectile must not hit enemies on non-owner");
            Check(EnemyOwnership.ShouldAllowCosmeticDamage(true, true, false, false, true),
                "deflected cosmetic projectile must be allowed to hit enemies so Route forwards it");
            Check(!EnemyOwnership.ShouldAllowCosmeticDamage(true, true, false, false, false),
                "deflected cosmetic projectile does not bypass non-enemy non-player targets");
            Check(EnemyOwnership.ShouldAllowCosmeticDamage(true, false, true, false, false),
                "cosmetic projectile targeting local Ori keeps existing behaviour");
            Check(!EnemyOwnership.ShouldAllowCosmeticDamage(true, false, true, true, false),
                "cosmetic projectile targeting remote puppet stays blocked");
        });

        run("T-266: deflected tag with Id 0 does not enable ProjectileTouch for puppets", delegate
        {
            Check(!EnemyOwnership.ShouldForwardProjectileTouch(false, 0), "no identity");
            Check(!EnemyOwnership.ShouldForwardProjectileTouch(true, 0), "deflected-only identity (Id=0) stays local");
            Check(EnemyOwnership.ShouldForwardProjectileTouch(true, 42), "networked projectile identity forwards touch");
        });
    }
}
