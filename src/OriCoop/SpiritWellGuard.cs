using System;
using System.Reflection;
using Game;
using HarmonyLib;
using OriCoop.Seams;
using UnityEngine;

namespace OriCoop
{
    // T-271 (#466): SavePedestal has no OnDisable(), and FixedUpdate() only clears CurrentState == Highlighted
    // when active and !IsPlayingAnimation && DistanceToSein > Radius. Leaving or unloading a Spirit Well
    // (SceneRoot.DisableScene / SaveAndUnload, or teleporting out of range) leaves CurrentState == Highlighted
    // in SavePedestal.All, causing SeinSoulFlame.IsSafeToCastSoulFlame to block Soul Link everywhere on the map.
    public static class SpiritWellGuard
    {
        public static Func<Vector3, float, bool> AnyLocalPlayerNear;
        public static int StuckResets;

        static readonly FieldInfo s_usedField = AccessTools.Field(typeof(SavePedestal), "m_used");
        static readonly FieldInfo s_hintField = AccessTools.Field(typeof(SavePedestal), "m_hint");
        static SeinCharacter s_querySein;

        static bool IsPedestalActive(SavePedestal pedestal)
        {
            return pedestal != null && pedestal.enabled && pedestal.gameObject != null && pedestal.gameObject.activeInHierarchy;
        }

        static bool IsSeinNear(SavePedestal pedestal, SeinCharacter sein)
        {
            if (pedestal == null || sein == null) return false;
            return Vector3.Distance(pedestal.transform.position, sein.Position) <= pedestal.Radius;
        }

        static bool IsAnyLocalPlayerNear(SavePedestal pedestal)
        {
            if (pedestal == null) return false;
            Func<Vector3, float, bool> probe = AnyLocalPlayerNear;
            if (probe != null) return probe(pedestal.transform.position, pedestal.Radius);
            return IsSeinNear(pedestal, Characters.Sein);
        }

        static bool HasOtherActiveHighlightedPedestal(SavePedestal excluding)
        {
            if (SavePedestal.All == null) return false;
            for (int i = 0; i < SavePedestal.All.Count; i++)
            {
                SavePedestal other = SavePedestal.All[i];
                if (object.ReferenceEquals(other, excluding) || !IsPedestalActive(other)) continue;
                if (other.CurrentState == SavePedestal.State.Highlighted && IsAnyLocalPlayerNear(other)) return true;
            }
            return false;
        }

        internal static void ResetStuckPedestal(SavePedestal pedestal, bool forceInactive = false)
        {
            if (object.ReferenceEquals(pedestal, null)) return;
            if (pedestal.CurrentState != SavePedestal.State.Highlighted) return;

            bool active = !forceInactive && IsPedestalActive(pedestal);
            bool hasOther = HasOtherActiveHighlightedPedestal(pedestal);
            if (active && !hasOther && Characters.Ori != null && Characters.Sein != null && Characters.Sein.Abilities != null)
            {
                pedestal.CurrentState = SavePedestal.State.Normal;
                pedestal.Unhighlight();
                StuckResets++;
                LogReset(pedestal, "out_of_range");
                return;
            }

            pedestal.CurrentState = SavePedestal.State.Normal;
            if (s_usedField != null) s_usedField.SetValue(pedestal, false);
            if (s_hintField != null && pedestal != null)
            {
                MessageBox hint = s_hintField.GetValue(pedestal) as MessageBox;
                if (hint != null) hint.HideMessageScreen();
            }
            if (!hasOther)
            {
                if (Characters.Sein != null && Characters.Sein.Abilities != null && Characters.Sein.Abilities.SpiritFlame != null)
                    Characters.Sein.Abilities.SpiritFlame.RemoveLock("savePedestal");
                if (Characters.Ori != null)
                {
                    Characters.Ori.EnableHoverWobbling = true;
                    if (!Characters.Ori.InsideMapstone && !Characters.Ori.InsideDoor
                        && Characters.Ori.CurrentState == Ori.State.MoveToPosition
                        && pedestal != null && Vector3.Distance(Characters.Ori.Position, pedestal.transform.position) <= pedestal.Radius + 5f)
                        Characters.Ori.ChangeState(Ori.State.Hovering);
                }
            }
            StuckResets++;
            LogReset(pedestal, forceInactive || !active ? "inactive" : "no_ori");
        }

        static void LogReset(SavePedestal pedestal, string why)
        {
            if (Services.Log == null) return;
            string name = pedestal != null && pedestal.gameObject != null ? pedestal.gameObject.name : "destroyed";
            Services.Log.Info("spirit well guard: cleared stuck highlight (" + why + ") on " + name);
        }

        public static void SanitizeAllPedestals()
        {
            if (SavePedestal.All == null) return;
            for (int i = SavePedestal.All.Count - 1; i >= 0; i--)
            {
                SavePedestal pedestal = SavePedestal.All[i];
                if (pedestal == null) { SavePedestal.All.RemoveAt(i); continue; }
                if (pedestal.CurrentState != SavePedestal.State.Highlighted) continue;
                if (!IsPedestalActive(pedestal) || !IsAnyLocalPlayerNear(pedestal))
                    ResetStuckPedestal(pedestal);
            }
        }

        static void ClearPedestalsInScene(SceneRoot root)
        {
            if (SavePedestal.All == null) return;
            for (int i = SavePedestal.All.Count - 1; i >= 0; i--)
            {
                SavePedestal pedestal = SavePedestal.All[i];
                if (pedestal == null) { SavePedestal.All.RemoveAt(i); continue; }
                if (pedestal.CurrentState != SavePedestal.State.Highlighted) continue;
                bool inScene = root != null && pedestal.transform.IsChildOf(root.transform);
                if (inScene || !IsPedestalActive(pedestal) || !IsAnyLocalPlayerNear(pedestal))
                    ResetStuckPedestal(pedestal, inScene);
            }
        }

        [HarmonyPatch(typeof(SavePedestal), "get_IsInside")]
        static class IsInsidePatch
        {
            static void Postfix(SavePedestal __instance, ref bool __result)
            {
                if (!__result) return;
                if (!IsPedestalActive(__instance))
                {
                    ResetStuckPedestal(__instance);
                    if (__instance == null && SavePedestal.All != null) SavePedestal.All.Remove(__instance);
                    __result = false;
                    return;
                }
                SeinCharacter query = s_querySein != null ? s_querySein : Characters.Sein;
                if (query != null && IsSeinNear(__instance, query))
                    return;
                __result = false;
                if (!IsAnyLocalPlayerNear(__instance))
                    ResetStuckPedestal(__instance);
            }
        }

        [HarmonyPatch(typeof(SeinSoulFlame), "get_IsSafeToCastSoulFlame")]
        static class SafeToCastPatch
        {
            static void Prefix(SeinCharacter ___m_sein, out SeinCharacter __state)
            {
                __state = s_querySein;
                s_querySein = ___m_sein;
                SanitizeAllPedestals();
            }

            static void Finalizer(SeinCharacter __state)
            {
                s_querySein = __state;
            }
        }

        [HarmonyPatch(typeof(SceneRoot), "DisableScene")]
        static class SceneDisablePatch
        {
            static void Postfix(SceneRoot __instance) { ClearPedestalsInScene(__instance); }
        }

        [HarmonyPatch(typeof(SceneRoot), "SaveAndUnload")]
        static class SceneUnloadPatch
        {
            static void Prefix(SceneRoot __instance) { ClearPedestalsInScene(__instance); }
        }
    }
}
