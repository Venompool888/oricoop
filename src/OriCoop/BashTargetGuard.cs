using HarmonyLib;
using UnityEngine;

namespace OriCoop
{
    // T-269 (#464): EntityTargetting.CanBeBashed() only checks Activated && CanBash && IsOnScreen,
    // and SeinBashAttack.CanBash only checks TargetAsComponent != null && activeInHierarchy.
    // During an enemy's death-flash / deferred-destroy / network-death window (Health <= 0,
    // IsDead(), suspended/dying, or RespawningPlaceholder.EntityIsDead), the corpse can still be
    // selected or latched onto by Bash. Filter out dead/dying/destroyed entity targets while
    // keeping living enemies, projectiles, lanterns, and other IBashAttackable targets Bashable.
    public static class BashTargetGuard
    {
        internal static bool HasDeadPlaceholder(Entity entity)
        {
            if (entity == null || RespawningPlaceholder.All == null)
                return false;

            for (int i = 0; i < RespawningPlaceholder.All.Count; i++)
            {
                RespawningPlaceholder placeholder = RespawningPlaceholder.All[i];
                if (placeholder != null && placeholder.CurrentEntity == entity && placeholder.EntityIsDead)
                    return true;
            }
            return false;
        }

        internal static bool IsBashableEntityTarget(EntityTargetting target)
        {
            if (target == null || !target.enabled)
                return false;
            if (target.gameObject == null || !target.gameObject.activeInHierarchy)
                return false;
            if (!target.Activated || !target.CanBash)
                return false;

            Entity entity = target.Entity;
            if (entity == null)
                return false;
            if (entity.gameObject == null || !entity.gameObject.activeInHierarchy)
                return false;
            if (entity.IsSuspended)
                return false;
            if (target.IsDead())
                return false;

            EntityDamageReciever receiver = entity.DamageReciever;
            if (receiver != null && (receiver.NoHealthLeft || receiver.Health <= 0f))
                return false;

            if (HasDeadPlaceholder(entity))
                return false;

            return true;
        }

        internal static bool IsValidBashTarget(object target)
        {
            if (target == null)
                return false;

            EntityTargetting entityTarget = target as EntityTargetting;
            if (!object.ReferenceEquals(entityTarget, null))
                return IsBashableEntityTarget(entityTarget);

            Component comp = target as Component;
            if (!object.ReferenceEquals(comp, null))
            {
                if (comp == null || !IsBehaviourEnabled(comp) || comp.gameObject == null || !comp.gameObject.activeInHierarchy)
                    return false;
            }

            IAttackable attackable = target as IAttackable;
            if (attackable != null)
                return attackable.CanBeBashed();

            return target is IBashAttackable;
        }

        static bool IsBehaviourEnabled(Component comp)
        {
            Behaviour behaviour = comp as Behaviour;
            return behaviour == null || behaviour.enabled;
        }

        [HarmonyPatch(typeof(EntityTargetting), "CanBeBashed")]
        static class EntityTargetCanBeBashedPatch
        {
            static void Postfix(EntityTargetting __instance, ref bool __result)
            {
                if (__result)
                    __result = IsBashableEntityTarget(__instance);
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "FindClosestAttackHandler")]
        static class FindClosestAttackHandlerPatch
        {
            static void Postfix(ref IBashAttackable __result)
            {
                if (__result != null && !IsValidBashTarget(__result))
                    __result = null;
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "get_CanBash")]
        static class CanBashPatch
        {
            static void Postfix(SeinBashAttack __instance, ref bool __result)
            {
                if (__result && (__instance == null || !IsValidBashTarget(__instance.Target)))
                    __result = false;
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "BeginBash")]
        static class BeginBashPatch
        {
            static bool Prefix(SeinBashAttack __instance)
            {
                if (__instance == null || !IsValidBashTarget(__instance.Target))
                {
                    if (__instance != null)
                        __instance.Target = null;
                    return false;
                }
                return true;
            }
        }
    }
}
