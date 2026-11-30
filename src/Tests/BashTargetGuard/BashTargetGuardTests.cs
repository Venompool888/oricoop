using System;
using System.Reflection;
using HarmonyLib;
using OriCoop;
using UnityEngine;

static class BashTargetGuardTests
{
    static int s_passed;
    static MethodInfo s_entityCanBeBashedPostfix;
    static MethodInfo s_findClosestPostfix;
    static MethodInfo s_canBashPostfix;
    static MethodInfo s_beginBashPrefix;

    static void Check(bool cond, string message)
    {
        if (!cond) throw new Exception("FAIL: " + message);
        s_passed++;
        Console.WriteLine("PASS " + message);
    }

    static Transform MakeTransform(GameObject go, float x, float y)
    {
        Transform t = new Transform();
        t.gameObject = go;
        t.position = new Vector3(x, y, 0f);
        return t;
    }

    static EntityTargetting MakeEnemyTarget(float health, float x, float y, out Enemy enemy)
    {
        GameObject go = new GameObject();
        Transform t = MakeTransform(go, x, y);

        enemy = new Enemy();
        enemy.gameObject = go;
        enemy.transform = t;

        EntityDamageReciever dr = new EntityDamageReciever();
        dr.gameObject = go;
        dr.transform = t;
        dr.MaxHealth = Math.Max(health, 10f);
        dr.Health = health;
        enemy.DamageReciever = dr;

        EntityTargetting targetting = new EntityTargetting();
        targetting.gameObject = go;
        targetting.transform = t;
        targetting.Entity = enemy;
        enemy.Targetting = targetting;
        return targetting;
    }

    static SpiritLantern MakeLantern(float x, float y, bool activated)
    {
        GameObject go = new GameObject();
        SpiritLantern lantern = new SpiritLantern();
        lantern.gameObject = go;
        lantern.transform = MakeTransform(go, x, y);
        lantern.Activated = activated;
        return lantern;
    }

    static Projectile MakeProjectile(float x, float y, bool bashable)
    {
        GameObject go = new GameObject();
        Projectile proj = new Projectile();
        proj.gameObject = go;
        proj.transform = MakeTransform(go, x, y);
        proj.CanProjectileBeBashed = bashable;
        return proj;
    }

    static SpiritGrenade MakeSpiritGrenade(float x, float y)
    {
        GameObject go = new GameObject();
        SpiritGrenade grenade = new SpiritGrenade();
        grenade.gameObject = go;
        grenade.transform = MakeTransform(go, x, y);
        return grenade;
    }

    static bool InvokeEntityCanBeBashed(EntityTargetting target)
    {
        bool result = target.VanillaCanBeBashed();
        object[] args = new object[] { target, result };
        s_entityCanBeBashedPostfix.Invoke(null, args);
        return (bool)args[1];
    }

    static IBashAttackable InvokeFindClosestGuarded(SeinBashAttack bash)
    {
        for (int i = 0; i < Targets.Attackables.Count; i++)
        {
            EntityTargetting et = Targets.Attackables[i] as EntityTargetting;
            if (et != null) et.GuardFilter = InvokeEntityCanBeBashed;
        }
        IBashAttackable result = bash.VanillaFindClosestAttackHandler();
        object[] args = new object[] { result };
        s_findClosestPostfix.Invoke(null, args);
        return (IBashAttackable)args[0];
    }

    static bool InvokeCanBashGuarded(SeinBashAttack bash)
    {
        bool result = bash.VanillaCanBash;
        object[] args = new object[] { bash, result };
        s_canBashPostfix.Invoke(null, args);
        return (bool)args[1];
    }

    static bool InvokeBeginBashGuarded(SeinBashAttack bash)
    {
        object[] args = new object[] { bash };
        bool runVanilla = (bool)s_beginBashPrefix.Invoke(null, args);
        if (runVanilla) bash.BeginBash();
        return runVanilla;
    }

    static void ResetGlobals()
    {
        Targets.Attackables.Clear();
        RespawningPlaceholder.All.Clear();
    }

    static void TestHarmonyPatchMetadata()
    {
        Type guardType = typeof(BashTargetGuard);

        Type etPatch = guardType.GetNestedType("EntityTargetCanBeBashedPatch", BindingFlags.NonPublic);
        Check(etPatch != null, "EntityTargetCanBeBashedPatch nested type exists");
        HarmonyPatch[] etAttrs = (HarmonyPatch[])etPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(etAttrs.Length == 1 && etAttrs[0].TargetType == typeof(EntityTargetting) && etAttrs[0].MethodName == "CanBeBashed",
            "EntityTargetCanBeBashedPatch targets EntityTargetting.CanBeBashed");
        s_entityCanBeBashedPostfix = etPatch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_entityCanBeBashedPostfix != null, "EntityTargetCanBeBashedPatch.Postfix exists");

        Type findPatch = guardType.GetNestedType("FindClosestAttackHandlerPatch", BindingFlags.NonPublic);
        Check(findPatch != null, "FindClosestAttackHandlerPatch nested type exists");
        HarmonyPatch[] findAttrs = (HarmonyPatch[])findPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(findAttrs.Length == 1 && findAttrs[0].TargetType == typeof(SeinBashAttack) && findAttrs[0].MethodName == "FindClosestAttackHandler",
            "FindClosestAttackHandlerPatch targets SeinBashAttack.FindClosestAttackHandler");
        s_findClosestPostfix = findPatch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_findClosestPostfix != null, "FindClosestAttackHandlerPatch.Postfix exists");

        Type canBashPatch = guardType.GetNestedType("CanBashPatch", BindingFlags.NonPublic);
        Check(canBashPatch != null, "CanBashPatch nested type exists");
        HarmonyPatch[] canBashAttrs = (HarmonyPatch[])canBashPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(canBashAttrs.Length == 1 && canBashAttrs[0].TargetType == typeof(SeinBashAttack) && canBashAttrs[0].MethodName == "get_CanBash",
            "CanBashPatch targets SeinBashAttack.get_CanBash");
        s_canBashPostfix = canBashPatch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_canBashPostfix != null, "CanBashPatch.Postfix exists");

        Type beginPatch = guardType.GetNestedType("BeginBashPatch", BindingFlags.NonPublic);
        Check(beginPatch != null, "BeginBashPatch nested type exists");
        HarmonyPatch[] beginAttrs = (HarmonyPatch[])beginPatch.GetCustomAttributes(typeof(HarmonyPatch), false);
        Check(beginAttrs.Length == 1 && beginAttrs[0].TargetType == typeof(SeinBashAttack) && beginAttrs[0].MethodName == "BeginBash",
            "BeginBashPatch targets SeinBashAttack.BeginBash");
        s_beginBashPrefix = beginPatch.GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
        Check(s_beginBashPrefix != null && s_beginBashPrefix.ReturnType == typeof(bool), "BeginBashPatch.Prefix returns bool");
    }

    static void TestDeadAndDyingEnemiesRedToGreen()
    {
        ResetGlobals();

        // 1. 0-HP corpse still active in death-flash / deferred-destroy window
        Enemy zeroHpEnemy;
        EntityTargetting zeroHp = MakeEnemyTarget(0f, 1f, 0f, out zeroHpEnemy);
        Check(zeroHp.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows 0-HP enemy in death-flash window");
        Check(!InvokeEntityCanBeBashed(zeroHp), "GREEN: BashTargetGuard excludes 0-HP enemy");

        // 2. Negative HP corpse
        Enemy negHpEnemy;
        EntityTargetting negHp = MakeEnemyTarget(-5f, 1f, 0f, out negHpEnemy);
        Check(negHp.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows negative-HP enemy");
        Check(!InvokeEntityCanBeBashed(negHp), "GREEN: BashTargetGuard excludes negative-HP enemy");

        // 3. Health boundary: 0.01f is alive and Bashable
        Enemy sliverEnemy;
        EntityTargetting sliver = MakeEnemyTarget(0.01f, 1f, 0f, out sliverEnemy);
        Check(InvokeEntityCanBeBashed(sliver), "boundary: 0.01 HP living enemy remains Bashable");

        // 4. Suspended entity
        Enemy suspEnemy;
        EntityTargetting susp = MakeEnemyTarget(10f, 1f, 0f, out suspEnemy);
        suspEnemy.IsSuspended = true;
        Check(susp.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows suspended enemy");
        Check(!InvokeEntityCanBeBashed(susp), "GREEN: BashTargetGuard excludes suspended enemy");

        // 5. Entity inactive while EntityTargetting gameObject is still active
        Enemy inactiveEntityEnemy;
        GameObject separateTargetGo = new GameObject();
        EntityTargetting inactiveEntityTarget = MakeEnemyTarget(10f, 1f, 0f, out inactiveEntityEnemy);
        inactiveEntityTarget.gameObject = separateTargetGo;
        inactiveEntityEnemy.gameObject.activeInHierarchy = false;
        Check(inactiveEntityTarget.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows target with inactive Entity");
        Check(!InvokeEntityCanBeBashed(inactiveEntityTarget), "GREEN: BashTargetGuard excludes target with inactive Entity");

        // 6. Null or destroyed Entity on EntityTargetting
        Enemy nullTargetEnemy;
        EntityTargetting nullTarget = MakeEnemyTarget(10f, 1f, 0f, out nullTargetEnemy);
        nullTarget.Entity = null;
        Check(nullTarget.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows null Entity");
        Check(!InvokeEntityCanBeBashed(nullTarget), "GREEN: BashTargetGuard excludes null Entity");

        Enemy destroyedEnemy;
        EntityTargetting destroyedTarget = MakeEnemyTarget(10f, 1f, 0f, out destroyedEnemy);
        destroyedEnemy.Destroyed = true;
        Check(!InvokeEntityCanBeBashed(destroyedTarget), "GREEN: BashTargetGuard excludes destroyed Entity");

        // 7. RespawningPlaceholder marked EntityIsDead while CurrentEntity still points to entity
        Enemy placeholderDeadEnemy;
        EntityTargetting placeholderDeadTarget = MakeEnemyTarget(10f, 1f, 0f, out placeholderDeadEnemy);
        RespawningPlaceholder ph = new RespawningPlaceholder();
        ph.CurrentEntity = placeholderDeadEnemy;
        ph.EntityIsDead = true;
        RespawningPlaceholder.All.Add(ph);
        Check(placeholderDeadTarget.VanillaCanBeBashed(), "RED: vanilla CanBeBashed allows entity whose RespawningPlaceholder.EntityIsDead is true");
        Check(!InvokeEntityCanBeBashed(placeholderDeadTarget), "GREEN: BashTargetGuard excludes entity with dead RespawningPlaceholder");

        // 8. Disabled EntityTargetting component
        Enemy disabledCompEnemy;
        EntityTargetting disabledComp = MakeEnemyTarget(10f, 1f, 0f, out disabledCompEnemy);
        disabledComp.enabled = false;
        Check(!InvokeEntityCanBeBashed(disabledComp), "GREEN: BashTargetGuard excludes disabled EntityTargetting");
    }

    static void TestStaleCachedTargetOnCanBashAndBeginBash()
    {
        ResetGlobals();

        Enemy enemy;
        EntityTargetting target = MakeEnemyTarget(10f, 1.5f, 0f, out enemy);
        SeinBashAttack bash = new SeinBashAttack();
        bash.Target = target;

        Check(InvokeCanBashGuarded(bash), "living target allows SeinBashAttack.CanBash");

        // Enemy dies after HandleFindingTarget() cached Target on previous frame
        enemy.DamageReciever.Health = 0f;
        Check(bash.VanillaCanBash, "RED: vanilla SeinBashAttack.CanBash still returns true on stale 0-HP Target");
        Check(!InvokeCanBashGuarded(bash), "GREEN: guarded SeinBashAttack.CanBash returns false on stale 0-HP Target");

        bool ran = InvokeBeginBashGuarded(bash);
        Check(!ran && !bash.BeginBashEntered && bash.Target == null,
            "GREEN: BeginBash prefix blocks dead target and clears stale Target");

        // Living enemy succeeds BeginBash
        Enemy living;
        EntityTargetting livingTarget = MakeEnemyTarget(5f, 1.5f, 0f, out living);
        bash.Target = livingTarget;
        bash.BeginBashEntered = false;
        bool ranLiving = InvokeBeginBashGuarded(bash);
        Check(ranLiving && bash.BeginBashEntered, "living enemy passes BeginBash prefix");
    }

    static void TestFallbackToLivingTargetsAndNonEnemyBashables()
    {
        ResetGlobals();

        // Dead enemy closer (1m, priority 100) than living lantern (2.5m, priority 50)
        Enemy deadEnemy;
        EntityTargetting deadTarget = MakeEnemyTarget(0f, 1f, 0f, out deadEnemy);
        SpiritLantern lantern = MakeLantern(2.5f, 0f, true);
        Targets.Attackables.Add(deadTarget);
        Targets.Attackables.Add(lantern);

        SeinBashAttack bash = new SeinBashAttack();
        IBashAttackable vanillaPick = bash.VanillaFindClosestAttackHandler();
        Check(object.ReferenceEquals(vanillaPick, deadTarget),
            "RED: vanilla FindClosestAttackHandler locks onto closer dead enemy instead of living lantern");

        IBashAttackable guardedPick = InvokeFindClosestGuarded(bash);
        Check(object.ReferenceEquals(guardedPick, lantern),
            "GREEN: guarded FindClosestAttackHandler skips dead enemy and selects living SpiritLantern");

        // Dead lantern (deactivated) is skipped, living projectile is selected
        Targets.Attackables.Clear();
        SpiritLantern offLantern = MakeLantern(1.5f, 0f, false);
        Projectile proj = MakeProjectile(3f, 0f, true);
        Targets.Attackables.Add(offLantern);
        Targets.Attackables.Add(proj);
        IBashAttackable projPick = InvokeFindClosestGuarded(bash);
        Check(object.ReferenceEquals(projPick, proj),
            "living Projectile remains Bashable when deactivated lantern is skipped");

        // Non-bashable / destroyed projectile is rejected
        proj.CanProjectileBeBashed = false;
        Check(!BashTargetGuard.IsValidBashTarget(proj), "non-bashable Projectile is rejected");
        proj.CanProjectileBeBashed = true;
        proj.Destroyed = true;
        Check(!BashTargetGuard.IsValidBashTarget(proj), "destroyed Projectile is rejected");

        // SpiritGrenade remains Bashable despite vanilla's inverted IsDead() == activeSelf
        SpiritGrenade grenade = MakeSpiritGrenade(1.2f, 0f);
        Check(grenade.IsDead(), "precondition: vanilla SpiritGrenade.IsDead() returns activeSelf == true");
        Check(BashTargetGuard.IsValidBashTarget(grenade), "living SpiritGrenade remains Bashable");

        // FindClosestAttackHandler Postfix safety net clears an invalid __result directly
        IBashAttackable directCleared = deadTarget;
        object[] postArgs = new object[] { directCleared };
        s_findClosestPostfix.Invoke(null, postArgs);
        Check(postArgs[0] == null, "FindClosestAttackHandler Postfix clears dead target if returned");
    }

    static void TestLivingSwarmSplitPieceWithDeadParentPlaceholder()
    {
        ResetGlobals();

        // Parent Swarm died -> placeholder.EntityIsDead = true, CurrentEntity = null.
        // Child SwarmEnemy piece has Health > 0 and Owner pointing to that placeholder.
        RespawningPlaceholder swarmPlaceholder = new RespawningPlaceholder();
        swarmPlaceholder.EntityIsDead = true;
        swarmPlaceholder.CurrentEntity = null;
        RespawningPlaceholder.All.Add(swarmPlaceholder);

        GameObject childGo = new GameObject();
        Transform childT = MakeTransform(childGo, 1f, 0f);
        SwarmEnemy child = new SwarmEnemy();
        child.gameObject = childGo;
        child.transform = childT;
        child.Owner = swarmPlaceholder;
        child.DamageReciever = new EntityDamageReciever { gameObject = childGo, transform = childT, MaxHealth = 5f, Health = 5f };

        EntityTargetting childTarget = new EntityTargetting();
        childTarget.gameObject = childGo;
        childTarget.transform = childT;
        childTarget.Entity = child;
        child.Targetting = childTarget;

        Check(InvokeEntityCanBeBashed(childTarget),
            "living Swarm split piece stays Bashable even when parent SwarmEnemyPlaceholder.EntityIsDead is true");

        // Once the split piece itself reaches 0 HP, it is excluded
        child.DamageReciever.Health = 0f;
        Check(!InvokeEntityCanBeBashed(childTarget),
            "dead 0-HP Swarm split piece is excluded");
    }

    static void Main()
    {
        TestHarmonyPatchMetadata();
        TestDeadAndDyingEnemiesRedToGreen();
        TestStaleCachedTargetOnCanBashAndBeginBash();
        TestFallbackToLivingTargetsAndNonEnemyBashables();
        TestLivingSwarmSplitPieceWithDeadParentPlaceholder();
        Console.WriteLine("BashTargetGuardTests: " + s_passed + " passed");
    }
}
