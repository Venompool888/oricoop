using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Game;
using HarmonyLib;
using OriCoop;
using OriCoop.Rules;
using OriCoop.Seams;
using UnityEngine;

static class BashSuspendTests
{
    sealed class FakeBus : INetBus
    {
        public bool Enabled { get; set; }
        public bool Connected { get; set; }
        public bool IsHost { get { return true; } }
        public int Sender { get { return 2; } }
        public int HostSeat { get { return 1; } }
        public event Action SessionStarted;
        public event Action SessionEnded;
        public event Action<int> PlayerJoined;
        public event Action<int> PlayerLeft;
        public void On(byte type, Action<BinaryReader> handler) { }
        public void Send(byte type, bool reliable, Action<BinaryWriter> body) { }
        public void SendTo(int seat, byte type, bool reliable, Action<BinaryWriter> body) { }
        public void Forward(params byte[] types) { }
        public void Start() { if (SessionStarted != null) SessionStarted(); }
        public void End() { if (SessionEnded != null) SessionEnded(); }
        public void Join(int seat) { if (PlayerJoined != null) PlayerJoined(seat); }
        public void Leave(int seat) { if (PlayerLeft != null) PlayerLeft(seat); }
    }

    sealed class FakeSession : ISessionState
    {
        public bool Ready { get; set; }
        public bool LocalInGameplay { get; set; }
    }

    sealed class FakeLog : ILog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message) { }
    }

    sealed class FakeClock : IClock
    {
        public float Time { get; set; }
        public float RealTime { get { return Time; } }
        public int Frame { get; set; }
    }

    sealed class WorldFixture
    {
        public FakeBus Bus = new FakeBus();
        public FakeSession Session = new FakeSession();
        public SeinCharacter P1;
        public SeinCharacter RemoteP2;
        public SuspendableStub CameraSuspendable;
        public Entity BashedEnemy;
        public SuspendableStub BashedEnemyAnim;
        public EntityTargetting BashedEnemyTarget;
        public Entity OtherEnemy;
        public Projectile BashedProjectile;
        public Projectile OtherProjectile;
        public SpiritLantern Lantern;
        public SeinBashAttack P1Bash;
        public SeinBashAttack P2Bash;
    }

    static SeinCharacter CreateOri(string name, out SeinBashAttack bash)
    {
        GameObject go = new GameObject(name);
        SeinCharacter sein = go.AddComponent(new SeinCharacter());
        sein.Controller = go.AddComponent(new SeinController { Sein = sein });
        sein.PlatformBehaviour.PlatformMovement = go.AddComponent(new PlatformMovement());
        SuspensionManager.Register(sein.Controller);
        SuspensionManager.Register(sein.PlatformBehaviour.PlatformMovement);
        sein.Controller.Suspendables = new Component[] { sein.Controller, sein.PlatformBehaviour.PlatformMovement };
        bash = go.AddComponent(new SeinBashAttack { Sein = sein });
        return sein;
    }

    static WorldFixture Setup(bool online)
    {
        SuspensionManager.Reset();
        GameController.Instance.Reset();
        Players.Remotes.Clear();

        WorldFixture w = new WorldFixture();
        w.Bus.Enabled = online;
        w.Bus.Connected = online;
        w.Session.Ready = online;
        w.Session.LocalInGameplay = true;

        Services.Net = w.Bus;
        Services.Session = w.Session;
        Services.Log = new FakeLog();
        Services.Clock = new FakeClock();
        SessionRules.Init();

        w.P1 = CreateOri("P1", out w.P1Bash);
        Characters.Sein = w.P1;

        w.RemoteP2 = CreateOri("RemoteP2", out w.P2Bash);
        Players.Remotes.Add(new Puppet { Seat = 2, IsLocal = false, Sein = w.RemoteP2 });

        GameObject camGo = new GameObject("GameplayCamera");
        w.CameraSuspendable = camGo.AddComponent(new SuspendableStub());
        SuspensionManager.Register(w.CameraSuspendable);
        UI.Cameras.Current = new GameplayCamera { GameObject = camGo };

        GameObject enemyGo = new GameObject("BashedEnemy");
        w.BashedEnemy = enemyGo.AddComponent(new Entity());
        SuspensionManager.Register(w.BashedEnemy);
        GameObject enemyChild = enemyGo.AddChild("Anim");
        w.BashedEnemyAnim = enemyChild.AddComponent(new SuspendableStub());
        SuspensionManager.Register(w.BashedEnemyAnim);
        GameObject targetChild = enemyGo.AddChild("Targetting");
        w.BashedEnemyTarget = targetChild.AddComponent(new EntityTargetting { Entity = w.BashedEnemy });

        GameObject otherEnemyGo = new GameObject("OtherEnemy");
        w.OtherEnemy = otherEnemyGo.AddComponent(new Entity());
        SuspensionManager.Register(w.OtherEnemy);

        GameObject proj1Go = new GameObject("BashedProjectile");
        w.BashedProjectile = proj1Go.AddComponent(new Projectile());
        SuspensionManager.Register(w.BashedProjectile);

        GameObject proj2Go = new GameObject("OtherProjectile");
        w.OtherProjectile = proj2Go.AddComponent(new Projectile());
        SuspensionManager.Register(w.OtherProjectile);

        GameObject lanternGo = new GameObject("SpiritLantern");
        w.Lantern = lanternGo.AddComponent(new SpiritLantern());

        if (online) w.Bus.Start();
        return w;
    }

    static MethodInfo FindPatchTranspiler(Type targetType, string methodName)
    {
        foreach (Type nested in typeof(SessionRules).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            MethodInfo tm = nested.GetMethod("TargetMethods", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo transpiler = nested.GetMethod("Transpiler", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (transpiler == null) continue;
            if (tm != null)
            {
                var methods = tm.Invoke(null, null) as IEnumerable<MethodBase>;
                if (methods != null)
                    foreach (MethodBase m in methods)
                        if (m != null && m.DeclaringType == targetType && m.Name == methodName) return transpiler;
            }
            // Check HarmonyPatch attributes on class when TargetMethods isn't used.
            foreach (object attr in nested.GetCustomAttributes(typeof(HarmonyPatch), false))
            {
                HarmonyPatch hp = attr as HarmonyPatch;
                if (hp != null && hp.TargetType == targetType && hp.MethodName == methodName) return transpiler;
            }
            MethodInfo single = nested.GetMethod("TargetMethod", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (single != null)
            {
                MethodBase m = single.Invoke(null, null) as MethodBase;
                if (m != null && m.DeclaringType == targetType && m.Name == methodName) return transpiler;
            }
        }
        return null;
    }

    static List<CodeInstruction> RunTranspiler(MethodInfo transpiler, params MethodInfo[] calls)
    {
        List<CodeInstruction> input = new List<CodeInstruction>();
        foreach (MethodInfo m in calls) input.Add(new CodeInstruction(OpCodes.Callvirt, m));
        input.Add(new CodeInstruction(OpCodes.Ret));
        return new List<CodeInstruction>((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { input }));
    }

    static MethodInfo ReplacedMethod(List<CodeInstruction> output, MethodInfo originalCall)
    {
        foreach (CodeInstruction ci in output)
            if (ci.opcode == OpCodes.Call && ci.operand is MethodInfo && !ReferenceEquals(ci.operand, originalCall))
            {
                MethodInfo candidate = (MethodInfo)ci.operand;
                if (candidate.DeclaringType == typeof(SessionRules)) return candidate;
            }
        return originalCall;
    }

    static void ResolveBeginBash(MethodInfo transpiler, out MethodInfo suspendCall, out MethodInfo camResumeCall)
    {
        MethodInfo origSuspend = AccessTools.Method(typeof(GameController), "SuspendGameplay");
        MethodInfo origCamResume = AccessTools.Method(typeof(SuspensionManager), "Resume", new Type[] { typeof(HashSet<ISuspendable>) });
        if (transpiler == null) { suspendCall = origSuspend; camResumeCall = origCamResume; return; }
        List<CodeInstruction> outSuspend = RunTranspiler(transpiler, origSuspend, origCamResume);
        suspendCall = origSuspend;
        camResumeCall = origCamResume;
        // First SessionRules call replaces SuspendGameplay, second replaces SuspensionManager.Resume.
        List<MethodInfo> calls = new List<MethodInfo>();
        foreach (CodeInstruction ci in outSuspend)
            if (ci.opcode == OpCodes.Call && ci.operand is MethodInfo && ((MethodInfo)ci.operand).DeclaringType == typeof(SessionRules))
                calls.Add((MethodInfo)ci.operand);
        if (calls.Count >= 1) suspendCall = calls[0];
        if (calls.Count >= 2) camResumeCall = calls[1];
    }

    static MethodInfo ResolveSingleCall(MethodInfo transpiler, MethodInfo originalCall)
    {
        if (transpiler == null) return originalCall;
        return ReplacedMethod(RunTranspiler(transpiler, originalCall), originalCall);
    }

    static void SimulateBeginBash(SeinBashAttack bash, IBashAttackable target)
    {
        bash.Target = target;
        bash.IsBashing = true;
        MethodInfo transpiler = FindPatchTranspiler(typeof(SeinBashAttack), "BeginBash");
        MethodInfo suspendCall, camResumeCall;
        ResolveBeginBash(transpiler, out suspendCall, out camResumeCall);
        if (suspendCall.DeclaringType == typeof(SessionRules))
            suspendCall.Invoke(null, new object[] { GameController.Instance, bash });
        else
            GameController.Instance.SuspendGameplay();

        if (UI.Cameras.Current != null)
        {
            SuspensionManager.GetSuspendables(bash.m_bashSuspendables, UI.Cameras.Current.GameObject);
            if (camResumeCall.DeclaringType == typeof(SessionRules))
                camResumeCall.Invoke(null, new object[] { bash.m_bashSuspendables, bash });
            else
                SuspensionManager.Resume(bash.m_bashSuspendables);
            bash.m_bashSuspendables.Clear();
        }
    }

    static void SimulateJumpOffTarget(SeinBashAttack bash)
    {
        MethodInfo transpiler = FindPatchTranspiler(typeof(SeinBashAttack), "JumpOffTarget");
        MethodInfo resumeCall = ResolveSingleCall(transpiler, AccessTools.Method(typeof(GameController), "ResumeGameplay"));
        if (resumeCall.DeclaringType == typeof(SessionRules))
            resumeCall.Invoke(null, new object[] { GameController.Instance, bash });
        else
            GameController.Instance.ResumeGameplay();
    }

    static void SimulateExitBash(SeinBashAttack bash)
    {
        MethodInfo transpiler = FindPatchTranspiler(typeof(SeinBashAttack), "ExitBash");
        MethodInfo resumeCall = ResolveSingleCall(transpiler, AccessTools.Method(typeof(GameController), "ResumeGameplay"));
        if (resumeCall.DeclaringType == typeof(SessionRules))
            resumeCall.Invoke(null, new object[] { GameController.Instance, bash });
        else
            GameController.Instance.ResumeGameplay();
        bash.IsBashing = false;
    }

    static int s_cases, s_failed;
    static void Run(string name, Action test)
    {
        s_cases++;
        try { test(); Console.WriteLine("ok " + name); }
        catch (Exception e) { s_failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
    }

    static void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); }

    static int Main()
    {
        Run("SessionRules transpiles SeinBashAttack BeginBash, JumpOffTarget, and ExitBash", delegate {
            MethodInfo beginT = FindPatchTranspiler(typeof(SeinBashAttack), "BeginBash");
            MethodInfo jumpT = FindPatchTranspiler(typeof(SeinBashAttack), "JumpOffTarget");
            MethodInfo exitT = FindPatchTranspiler(typeof(SeinBashAttack), "ExitBash");
            Check(beginT != null, "missing transpiler for SeinBashAttack.BeginBash");
            Check(jumpT != null, "missing transpiler for SeinBashAttack.JumpOffTarget");
            Check(exitT != null, "missing transpiler for SeinBashAttack.ExitBash");

            MethodInfo susp, cam;
            ResolveBeginBash(beginT, out susp, out cam);
            MethodInfo resJump = ResolveSingleCall(jumpT, AccessTools.Method(typeof(GameController), "ResumeGameplay"));
            MethodInfo resExit = ResolveSingleCall(exitT, AccessTools.Method(typeof(GameController), "ResumeGameplay"));
            Check(susp.DeclaringType == typeof(SessionRules) && susp.Name == "BashSuspend", "BeginBash SuspendGameplay not redirected to SessionRules.BashSuspend");
            Check(cam.DeclaringType == typeof(SessionRules) && cam.Name == "BashResumeCamera", "BeginBash camera Resume not redirected to SessionRules.BashResumeCamera");
            Check(resJump.DeclaringType == typeof(SessionRules) && resJump.Name == "BashResume", "JumpOffTarget ResumeGameplay not redirected to SessionRules.BashResume");
            Check(resExit.DeclaringType == typeof(SessionRules) && resExit.Name == "BashResume", "ExitBash ResumeGameplay not redirected to SessionRules.BashResume");
        });

        Run("online Bash freezes only bashed enemy and does not suspend gameplay, teammate, or self-revive", delegate {
            WorldFixture w = Setup(true);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);

            Check(!GameController.Instance.GameplaySuspended, "GameplaySuspended became true during online Bash");
            Check(GameController.Instance.SuspendGameplayCalls == 0, "GameController.SuspendGameplay was called online");
            Check(SuspensionManager.SuspendExcludingCalls == 0, "SuspensionManager.SuspendExcluding was called online");
            Check(!w.RemoteP2.Controller.IsSuspended && !w.RemoteP2.PlatformBehaviour.PlatformMovement.IsSuspended,
                "remote teammate was suspended during P1 Bash");
            Check(!w.OtherEnemy.IsSuspended && !w.OtherProjectile.IsSuspended,
                "unrelated world objects were suspended during Bash");
            string selfHold = SoulLinkRules.SelfHoldState(true, false, false, GameController.Instance.GameplaySuspended, false, false, false, true);
            Check(selfHold == SoulLinkRules.HoldCounting, "downed teammate self-revive blocked with state=" + selfHold);
            Check(w.BashedEnemy.IsSuspended && w.BashedEnemyAnim.IsSuspended,
                "bashed enemy and its child suspendables were not frozen locally");

            SimulateJumpOffTarget(w.P1Bash);
            Check(!w.BashedEnemy.IsSuspended && !w.BashedEnemyAnim.IsSuspended,
                "bashed enemy remained suspended after JumpOffTarget (before AttackTarget)");
            SimulateExitBash(w.P1Bash);
            Check(GameController.Instance.ResumeGameplayCalls == 0, "GameController.ResumeGameplay was called after isolated Bash");
            Check(SuspensionManager.CountOf(w.BashedEnemy) == 0 && SuspensionManager.CountOf(w.BashedEnemyAnim) == 0,
                "suspend count did not return to 0 after ExitBash");
        });

        Run("online Bash abort via ExitBash (OnDisable/OnRestoreCheckpoint) resumes target cleanly", delegate {
            WorldFixture w = Setup(true);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            Check(w.BashedEnemy.IsSuspended, "target not suspended on BeginBash");
            SimulateExitBash(w.P1Bash);
            Check(!w.BashedEnemy.IsSuspended && !w.BashedEnemyAnim.IsSuspended, "aborted Bash left target suspended");
            Check(GameController.Instance.ResumeGameplayCalls == 0, "aborted isolated Bash called ResumeGameplay");
        });

        Run("online Bash on Projectile freezes only that projectile; SpiritLantern safely suspends nothing", delegate {
            WorldFixture w = Setup(true);
            SimulateBeginBash(w.P1Bash, w.BashedProjectile);
            Check(!GameController.Instance.GameplaySuspended, "GameplaySuspended became true for projectile Bash");
            Check(w.BashedProjectile.IsSuspended, "bashed projectile was not frozen");
            Check(!w.OtherProjectile.IsSuspended && !w.RemoteP2.Controller.IsSuspended, "other projectile or teammate frozen");
            SimulateJumpOffTarget(w.P1Bash);
            SimulateExitBash(w.P1Bash);
            Check(!w.BashedProjectile.IsSuspended, "bashed projectile stayed frozen after release");

            SimulateBeginBash(w.P1Bash, w.Lantern);
            Check(!GameController.Instance.GameplaySuspended && !w.RemoteP2.Controller.IsSuspended, "lantern Bash froze world");
            SimulateExitBash(w.P1Bash);
        });

        Run("online Bash does not un-suspend camera when partner pause is active", delegate {
            WorldFixture w = Setup(true);
            SuspensionManager.Suspend(w.CameraSuspendable);
            Check(w.CameraSuspendable.IsSuspended && SuspensionManager.CountOf(w.CameraSuspendable) == 1, "setup camera pause");
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            Check(w.CameraSuspendable.IsSuspended && SuspensionManager.CountOf(w.CameraSuspendable) == 1,
                "online Bash wrongly resumed camera while partner paused");
            SimulateExitBash(w.P1Bash);
            SuspensionManager.Resume(w.CameraSuspendable);
            Check(!w.CameraSuspendable.IsSuspended && SuspensionManager.CountOf(w.CameraSuspendable) == 0, "camera cleanup");
        });

        Run("overlapping online Bashes on same target ref-count cleanly and remote puppet Bash never freezes local P1", delegate {
            WorldFixture w = Setup(true);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            SimulateBeginBash(w.P2Bash, w.BashedEnemyTarget);
            Check(!GameController.Instance.GameplaySuspended, "remote puppet Bash set GameplaySuspended");
            Check(!w.P1.Controller.IsSuspended && !w.P1.PlatformBehaviour.PlatformMovement.IsSuspended, "remote puppet Bash froze local P1");
            Check(SuspensionManager.CountOf(w.BashedEnemy) == 2 && w.BashedEnemy.IsSuspended, "ref count should be 2");

            SimulateJumpOffTarget(w.P1Bash);
            SimulateExitBash(w.P1Bash);
            Check(SuspensionManager.CountOf(w.BashedEnemy) == 1 && w.BashedEnemy.IsSuspended, "first release unfroze target while second player still bashing");

            SimulateJumpOffTarget(w.P2Bash);
            SimulateExitBash(w.P2Bash);
            Check(SuspensionManager.CountOf(w.BashedEnemy) == 0 && !w.BashedEnemy.IsSuspended, "second release left target frozen");
        });

        Run("disconnect mid-Bash resumes isolated target without calling vanilla ResumeGameplay", delegate {
            WorldFixture w = Setup(true);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            Check(w.BashedEnemy.IsSuspended, "target not suspended");
            w.Bus.Connected = false; w.Bus.Enabled = false;
            w.Bus.End();
            SimulateJumpOffTarget(w.P1Bash);
            SimulateExitBash(w.P1Bash);
            Check(!w.BashedEnemy.IsSuspended, "target stayed suspended after disconnect + release");
            Check(GameController.Instance.ResumeGameplayCalls == 0, "isolated Bash called ResumeGameplay after disconnect");
        });

        Run("offline Bash held when session starts releases global GameplaySuspended and keeps only target frozen", delegate {
            WorldFixture w = Setup(false);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            Check(GameController.Instance.GameplaySuspended && w.OtherEnemy.IsSuspended, "offline Bash should suspend globally");

            w.Bus.Enabled = true; w.Bus.Connected = true; w.Session.Ready = true;
            w.Bus.Start();
            Check(!GameController.Instance.GameplaySuspended, "GameplaySuspended stayed true after session started");
            Check(!w.OtherEnemy.IsSuspended && !w.RemoteP2.Controller.IsSuspended, "world/teammate stayed frozen after session started");
            Check(w.BashedEnemy.IsSuspended && w.BashedEnemyAnim.IsSuspended, "bashed target unfrozen prematurely on session start");

            SimulateJumpOffTarget(w.P1Bash);
            SimulateExitBash(w.P1Bash);
            Check(!w.BashedEnemy.IsSuspended && !w.BashedEnemyAnim.IsSuspended, "target stayed frozen after release");
        });

        Run("offline / single-player Bash preserves vanilla SuspendGameplay and ResumeGameplay behavior", delegate {
            WorldFixture w = Setup(false);
            SimulateBeginBash(w.P1Bash, w.BashedEnemyTarget);
            Check(GameController.Instance.GameplaySuspended, "offline Bash did not set GameplaySuspended");
            Check(GameController.Instance.SuspendGameplayCalls == 1, "offline Bash did not call SuspendGameplay");
            Check(w.OtherEnemy.IsSuspended && w.BashedEnemy.IsSuspended, "offline Bash did not freeze world");
            Check(!w.CameraSuspendable.IsSuspended, "offline Bash should resume camera");

            SimulateJumpOffTarget(w.P1Bash);
            Check(!GameController.Instance.GameplaySuspended, "offline JumpOffTarget did not resume GameplaySuspended");
            Check(!w.OtherEnemy.IsSuspended && !w.BashedEnemy.IsSuspended, "offline JumpOffTarget left world frozen");
            SimulateExitBash(w.P1Bash);
            Check(!GameController.Instance.GameplaySuspended, "offline ExitBash corrupted GameplaySuspended");
        });

        Console.WriteLine("BASH SUSPEND " + (s_cases - s_failed) + "/" + s_cases + (s_failed == 0 ? " PASS" : " FAIL"));
        return s_failed == 0 ? 0 : 1;
    }
}
