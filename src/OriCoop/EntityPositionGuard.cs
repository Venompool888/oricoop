using Game;
using HarmonyLib;
using UnityEngine;

namespace OriCoop
{
    // T-270 (#465): Vanilla Entity.get_PlayerPosition() directly dereferences
    // Characters.Sein.PlatformBehaviour.PlatformMovement.Position without null checks,
    // throwing NullReferenceException during team-wipe checkpoint teardown or scene unload
    // when Sein (or its movement components) is torn down before nearby enemies are destroyed.
    // Also guard EntityController.get_NearSein() (evaluated immediately after PositionToPlayerPosition
    // in callers such as JumperEnemy.PlayerInRange()) so returning the fallback position never
    // triggers a secondary NullReferenceException on Characters.Sein.Controller.CanMove.
    public static class EntityPositionGuard
    {
        internal static bool ResolvePlayerPosition(Entity entity, ref Vector3 result)
        {
            SeinCharacter sein = Characters.Sein;
            if (sein != null && sein.PlatformBehaviour != null && sein.PlatformBehaviour.PlatformMovement != null)
                return true;

            result = (entity != null && entity.transform != null) ? entity.Position : Vector3.zero;
            return false;
        }

        internal static bool ResolveNearSein(ref bool result)
        {
            SeinCharacter sein = Characters.Sein;
            if (sein != null && sein.Controller != null)
                return true;

            result = false;
            return false;
        }

        [HarmonyPatch(typeof(Entity), "get_PlayerPosition")]
        static class PlayerPositionPatch
        {
            static bool Prefix(Entity __instance, ref Vector3 __result)
            {
                return ResolvePlayerPosition(__instance, ref __result);
            }
        }

        [HarmonyPatch(typeof(EntityController), "get_NearSein")]
        static class NearSeinPatch
        {
            static bool Prefix(ref bool __result)
            {
                return ResolveNearSein(ref __result);
            }
        }
    }
}
