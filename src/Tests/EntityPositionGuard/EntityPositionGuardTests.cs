using System;
using System.Reflection;
using Game;
using HarmonyLib;
using OriCoop;
using UnityEngine;

static class EntityPositionGuardTests
{
    static int s_passed;
    static MethodInfo s_playerPosPrefix;
    static MethodInfo s_nearSeinPrefix;

    static void Check(bool cond, string message)
    {
        if (!cond) throw new Exception("FAIL: " + message);
        s_passed++;
        Console.WriteLine("PASS " + message);
    }

    static Entity MakeEntity(float x, float y, float z)
    {
        Transform t = new Transform();
        t.position = new Vector3(x, y, z);
        Entity e = new Entity();
        e.transform = t;
        e.Controller = new EntityController { transform = t };
        return e;
    }

    static SeinCharacter MakeSein(float x, float y, float z)
    {
        PlatformMovement pm = new PlatformMovement { Position = new Vector3(x, y, z) };
        PlatformBehaviour pb = new PlatformBehaviour { PlatformMovement = pm };
        SeinController sc = new SeinController { CanMove = true };
        return new SeinCharacter { PlatformBehaviour = pb, Controller = sc };
    }

    static bool InvokePlayerPosPrefix(Entity entity, out Vector3 result)
    {
        object[] args = new object[] { entity, Vector3.zero };
        bool runVanilla = (bool)s_playerPosPrefix.Invoke(null, args);
        result = (Vector3)args[1];
        return runVanilla;
    }

    static Vector3 EvalGuardedPlayerPosition(Entity entity)
    {
        Vector3 result;
        if (InvokePlayerPosPrefix(entity, out result))
            return entity.VanillaPlayerPosition;
        return result;
    }

    static bool InvokeNearSeinPrefix(out bool result)
    {
        object[] args = new object[] { false };
        bool runVanilla = (bool)s_nearSeinPrefix.Invoke(null, args);
        result = (bool)args[0];
        return runVanilla;
    }

    static bool EvalGuardedNearSein(EntityController controller)
    {
        bool result;
        if (InvokeNearSeinPrefix(out result))
            return controller.VanillaNearSein;
        return result;
    }

    static void AssertThrowsNullRef(Action action, string label)
    {
        bool threw = false;
        try { action(); }
        catch (NullReferenceException) { threw = true; }
        Check(threw, label + " throws NullReferenceException without guard");
    }

    static void TestHarmonyPatchMetadata()
    {
        Type guardType = typeof(EntityPositionGuard);
        Type posPatch = guardType.GetNestedType("PlayerPositionPatch", BindingFlags.NonPublic);
        Check(posPatch != null, "PlayerPositionPatch nested type exists");
        HarmonyPatch[] posAttrs = (HarmonyPatch[])posPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(posAttrs.Length == 1 && posAttrs[0].TargetType == typeof(Entity) && posAttrs[0].MethodName == "get_PlayerPosition",
            "PlayerPositionPatch targets Entity.get_PlayerPosition");
        s_playerPosPrefix = posPatch.GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_playerPosPrefix != null && s_playerPosPrefix.ReturnType == typeof(bool),
            "PlayerPositionPatch.Prefix has bool return");

        Type nearPatch = guardType.GetNestedType("NearSeinPatch", BindingFlags.NonPublic);
        Check(nearPatch != null, "NearSeinPatch nested type exists");
        HarmonyPatch[] nearAttrs = (HarmonyPatch[])nearPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(nearAttrs.Length == 1 && nearAttrs[0].TargetType == typeof(EntityController) && nearAttrs[0].MethodName == "get_NearSein",
            "NearSeinPatch targets EntityController.get_NearSein");
        s_nearSeinPrefix = nearPatch.GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_nearSeinPrefix != null && s_nearSeinPrefix.ReturnType == typeof(bool),
            "NearSeinPatch.Prefix has bool return");
    }

    static void TestValidSeinRunsVanilla()
    {
        Entity entity = MakeEntity(5f, 6f, 0f);
        Characters.Sein = MakeSein(12f, 34f, 0f);

        Vector3 prefixOut;
        bool runVanilla = InvokePlayerPosPrefix(entity, out prefixOut);
        Check(runVanilla, "valid Sein lets vanilla Entity.get_PlayerPosition run");

        Vector3 pos = EvalGuardedPlayerPosition(entity);
        Check(pos == new Vector3(12f, 34f, 0f), "valid Sein returns PlatformMovement.Position (12, 34, 0)");
    }

    static void TestNullChainRedToGreen()
    {
        Entity entity = MakeEntity(5f, 6f, 0f);

        // 1. Characters.Sein == null
        Characters.Sein = null;
        AssertThrowsNullRef(delegate { Vector3 _ = entity.VanillaPlayerPosition; }, "null Sein");
        Vector3 res;
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(5f, 6f, 0f),
            "null Sein skips vanilla and falls back to entity.Position");
        Check(EvalGuardedPlayerPosition(entity) == new Vector3(5f, 6f, 0f),
            "guarded PlayerPosition returns entity.Position when Sein is null");

        // 2. PlatformBehaviour == null
        Characters.Sein = MakeSein(12f, 34f, 0f);
        Characters.Sein.PlatformBehaviour = null;
        AssertThrowsNullRef(delegate { Vector3 _ = entity.VanillaPlayerPosition; }, "null PlatformBehaviour");
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(5f, 6f, 0f),
            "null PlatformBehaviour skips vanilla and falls back to entity.Position");

        // 3. PlatformMovement == null
        Characters.Sein = MakeSein(12f, 34f, 0f);
        Characters.Sein.PlatformBehaviour.PlatformMovement = null;
        AssertThrowsNullRef(delegate { Vector3 _ = entity.VanillaPlayerPosition; }, "null PlatformMovement");
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(5f, 6f, 0f),
            "null PlatformMovement skips vanilla and falls back to entity.Position");
    }

    static void TestDestroyedUnityObjectsAndNullInstance()
    {
        Entity entity = MakeEntity(8f, 9f, 0f);
        Vector3 res;

        // Destroyed Sein (C# reference non-null, Unity Object == null)
        Characters.Sein = MakeSein(12f, 34f, 0f);
        Characters.Sein.Destroyed = true;
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(8f, 9f, 0f),
            "destroyed Sein falls back to entity.Position");

        // Destroyed PlatformBehaviour
        Characters.Sein = MakeSein(12f, 34f, 0f);
        Characters.Sein.PlatformBehaviour.Destroyed = true;
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(8f, 9f, 0f),
            "destroyed PlatformBehaviour falls back to entity.Position");

        // Destroyed PlatformMovement
        Characters.Sein = MakeSein(12f, 34f, 0f);
        Characters.Sein.PlatformBehaviour.PlatformMovement.Destroyed = true;
        Check(!InvokePlayerPosPrefix(entity, out res) && res == new Vector3(8f, 9f, 0f),
            "destroyed PlatformMovement falls back to entity.Position");

        // Null / destroyed / transform-less Entity instance
        Characters.Sein = null;
        Check(!InvokePlayerPosPrefix(null, out res) && res == Vector3.zero,
            "null entity falls back to Vector3.zero");

        entity.Destroyed = true;
        Check(!InvokePlayerPosPrefix(entity, out res) && res == Vector3.zero,
            "destroyed entity falls back to Vector3.zero");

        Entity noTransform = new Entity();
        Check(!InvokePlayerPosPrefix(noTransform, out res) && res == Vector3.zero,
            "entity with null transform falls back to Vector3.zero");
    }

    static void TestNearSeinAndJumperTeardown()
    {
        Entity jumper = MakeEntity(10f, 20f, 0f);
        jumper.Controller.NearSeinFlag = true;
        const float chargeRange = 15f;

        // Valid Sein with CanMove = true -> PlayerInRange true
        Characters.Sein = MakeSein(12f, 20f, 0f);
        bool inRangeValid = (EvalGuardedPlayerPosition(jumper) - jumper.Position).magnitude < chargeRange
            && EvalGuardedNearSein(jumper.Controller);
        Check(inRangeValid, "valid Sein with NearSeinFlag=true and CanMove=true reports PlayerInRange=true");

        // Valid Sein with CanMove = false -> PlayerInRange false
        Characters.Sein.Controller.CanMove = false;
        Check(!EvalGuardedNearSein(jumper.Controller), "valid Sein with CanMove=false reports NearSein=false");

        // Wipe teardown: Characters.Sein becomes null while jumper.Controller.NearSeinFlag is still true.
        // Without NearSeinPatch, fallback PlayerPosition == jumper.Position (delta magnitude 0 < chargeRange)
        // would reach VanillaNearSein and throw NRE on Characters.Sein.Controller.CanMove.
        Characters.Sein = null;
        AssertThrowsNullRef(delegate { bool _ = jumper.Controller.VanillaNearSein; }, "null Sein with NearSeinFlag=true");

        bool inRangeTeardown = (EvalGuardedPlayerPosition(jumper) - jumper.Position).magnitude < chargeRange
            && EvalGuardedNearSein(jumper.Controller);
        Check(!inRangeTeardown, "wipe teardown with null Sein and NearSeinFlag=true returns PlayerInRange=false without throwing");

        // Partial teardown: Sein non-null, Controller null or destroyed
        Characters.Sein = MakeSein(12f, 20f, 0f);
        Characters.Sein.Controller = null;
        Check(!EvalGuardedNearSein(jumper.Controller), "null Sein.Controller returns NearSein=false without throwing");

        Characters.Sein = MakeSein(12f, 20f, 0f);
        Characters.Sein.Controller.Destroyed = true;
        Check(!EvalGuardedNearSein(jumper.Controller), "destroyed Sein.Controller returns NearSein=false without throwing");
    }

    static void Main()
    {
        TestHarmonyPatchMetadata();
        TestValidSeinRunsVanilla();
        TestNullChainRedToGreen();
        TestDestroyedUnityObjectsAndNullInstance();
        TestNearSeinAndJumperTeardown();
        Console.WriteLine("EntityPositionGuardTests: " + s_passed + " passed");
    }
}
