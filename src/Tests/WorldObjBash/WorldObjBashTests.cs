using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using OriCoop;
using OriCoop.Seams;
using OriCoop.World;
using UnityEngine;

static class WorldObjBashTests
{
    sealed class Packet { public byte Type; public bool Reliable; public byte[] Data; }

    sealed class FakeBus : INetBus
    {
        public bool Enabled { get; set; }
        public bool Connected { get; set; }
        public bool IsHost { get; set; }
        public int Sender { get; set; }
        public int HostSeat { get { return 1; } }
        public readonly Action<BinaryReader>[] Handlers = new Action<BinaryReader>[256];
        public readonly HashSet<byte> Forwarded = new HashSet<byte>();
        public readonly List<Packet> Sent = new List<Packet>();
        public event Action SessionStarted;
        public event Action SessionEnded;
        public event Action<int> PlayerJoined;
        public event Action<int> PlayerLeft;

        public void On(byte type, Action<BinaryReader> handler) { Handlers[type] = handler; }
        public void Forward(params byte[] types) { foreach (byte t in types) Forwarded.Add(t); }
        public void Send(byte type, bool reliable, Action<BinaryWriter> body)
        {
            MemoryStream ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            body(w); w.Flush();
            Sent.Add(new Packet { Type = type, Reliable = reliable, Data = ms.ToArray() });
        }
        public void SendTo(int seat, byte type, bool reliable, Action<BinaryWriter> body) { }
        public void Deliver(int senderSeat, byte type, byte[] data)
        {
            Action<BinaryReader> h = Handlers[type];
            if (h == null) return;
            int prev = Sender; Sender = senderSeat;
            try { h(new BinaryReader(new MemoryStream(data))); }
            finally { Sender = prev; }
        }
        public void Start() { if (SessionStarted != null) SessionStarted(); }
        public void End() { if (SessionEnded != null) SessionEnded(); }
        public void Join(int seat) { if (PlayerJoined != null) PlayerJoined(seat); }
        public void Leave(int seat) { if (PlayerLeft != null) PlayerLeft(seat); }
    }

    sealed class FakeLog : ILog
    {
        public void Info(string m) { }
        public void Warn(string m) { Console.WriteLine("WARN: " + m); }
        public void Error(string m) { Console.WriteLine("ERR: " + m); }
    }

    sealed class FakeSession : ISessionState
    {
        public bool Ready { get { return true; } }
        public bool LocalInGameplay { get { return true; } }
    }

    sealed class FakeClock : IClock
    {
        public float Time { get { return UnityEngine.Time.time; } }
        public float RealTime { get { return UnityEngine.Time.realtimeSinceStartup; } }
        public int Frame { get { return UnityEngine.Time.frameCount; } }
    }

    static FakeBus ResetEnv(bool isHost)
    {
        UnityEngine.Object.AllObjects.Clear();
        UnityEngine.Time.time = 10f;
        UnityEngine.Time.realtimeSinceStartup = 10f;
        UnityEngine.Time.frameCount = 1;
        Players.Remotes.Clear();
        Players.LocalSeats.Clear();
        Players.LocalSeats.Add(isHost ? 1 : 2);
        SessionRules.SetLocalSeat(isHost ? 1 : 2);
        Players.RemoteContext = false;
        EnemySync.PuppetDamageOverride = false;
        CoopTrace.Events.Clear();
        Revive.DownedSet.Clear();
        Game.UI.Cameras.Current = new GameplayCamera();

        FakeBus bus = new FakeBus { Enabled = true, Connected = true, IsHost = isHost, Sender = isHost ? 2 : 1 };
        Services.Net = bus;
        Services.Log = new FakeLog();
        Services.Session = new FakeSession();
        Services.Clock = new FakeClock();
        NetPlay.LocalInGameplayValue = true;

        GameObject p1Go = new GameObject("P1");
        SeinCharacter p1 = p1Go.AddComponent<SeinCharacter>();
        p1.Position = new Vector3(10f, 5f, 0f);
        p1.Abilities.Bash = p1Go.AddComponent<SeinBashAttack>();
        p1.Abilities.Bash.Sein = p1;
        GameObject bashPrefab = new GameObject("BashAttackGamePrefab");
        bashPrefab.AddComponent<BashAttackGame>();
        p1.Abilities.Bash.BashAttackGamePrefab = bashPrefab;
        P2Context.P1 = p1;
        Game.Characters.Sein = p1;

        GameObject p2Go = new GameObject("P2");
        SeinCharacter p2 = p2Go.AddComponent<SeinCharacter>();
        p2.Position = new Vector3(12f, 5f, 0f);
        p2.Abilities.Bash = p2Go.AddComponent<SeinBashAttack>();
        p2.Abilities.Bash.Sein = p2;
        p2.Abilities.Bash.BashAttackGamePrefab = bashPrefab;
        Players.Remotes.Add(new Puppet { Seat = isHost ? 2 : 1, IsLocal = false, Sein = p2 });

        typeof(WorldObjSync).GetField("s_registered", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        typeof(WorldObjSync).GetMethod("EnsureRegistered", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        typeof(WorldObjSync).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        typeof(PartnerFx).GetField("s_registered", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        PartnerFx.EnsureRegistered();
        typeof(PartnerFx).GetMethod("ClearAllBashState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        return bus;
    }

    static bool InvokePrefix(Type owner, string nestedName, params object[] args)
    {
        Type nested = owner.GetNestedType(nestedName, BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo m = nested.GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        return (bool)m.Invoke(null, args);
    }

    static object InvokeNested(Type owner, string nestedName, string methodName, params object[] args)
    {
        Type nested = owner.GetNestedType(nestedName, BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo m = nested.GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        return m.Invoke(null, args);
    }

    static void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); }

    static int s_cases, s_failed;
    static void Run(string name, Action body)
    {
        s_cases++;
        try { body(); Console.WriteLine("ok " + name); }
        catch (Exception e) { s_failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
    }

    static void TestWorldDamageClassification()
    {
        Check(WorldObjSync.IsPlayerWorldDamageType(DamageType.Projectile), "DamageType.Projectile is allowed for world destructibles");
        Check(WorldObjSync.DecideWorldDamage(DamageType.Projectile, true, true, false, 5f) == WorldObjSync.WorldDamageAction.Send,
            "deflected projectile by local player sends KDamage");
        Check(WorldObjSync.DecideWorldDamage(DamageType.Projectile, true, false, false, 5f) == WorldObjSync.WorldDamageAction.Ignore,
            "un-deflected projectile does not double-send KDamage");
        Check(WorldObjSync.DecideWorldDamage(DamageType.Projectile, true, true, true, 5f) == WorldObjSync.WorldDamageAction.Suppress,
            "puppet or remote-deflected projectile hit is suppressed");
        Check(WorldObjSync.DecideWorldDamage(DamageType.ChargeFlame, false, false, false, 0f) == WorldObjSync.WorldDamageAction.Ignore,
            "zero damage is ignored");
        Check(WorldObjSync.DecideWorldDamage(DamageType.Enemy, false, false, false, 10f) == WorldObjSync.WorldDamageAction.Ignore,
            "enemy contact damage is ignored");
    }

    static void TestDestructiblesEntityNullAndPlainDamageReciever()
    {
        FakeBus bus = ResetEnv(true);
        // 1. EntityDamageReciever with Entity == null (e.g. bombableSolidWall) hit by bashed projectile
        GameObject wallGo = new GameObject("bombableSolidWall");
        EntityDamageReciever edr = wallGo.AddComponent<EntityDamageReciever>();
        edr.MoonGuid = new MoonGuid { A = 1001 };
        edr.Health = 5f;
        GameObject projGo = new GameObject("pinkPlantSpawnerProjectile(Clone)");
        Projectile proj = projGo.AddComponent<Projectile>();
        proj.HasBeenBashedByOri = true;
        Damage bashProjDmg = new Damage(5f, new Vector2(1f, 0f), Vector3.zero, DamageType.Projectile, projGo);

        int sent0 = bus.Sent.Count;
        bool allow = InvokePrefix(typeof(WorldObjSync), "WorldEntityDamage", new object[] { edr, bashProjDmg });
        Check(allow, "local EntityDamageReciever with Entity==null should run locally");
        Check(bus.Sent.Count > sent0 && bus.Sent[sent0].Type == 75, "EntityDamageReciever(Entity==null) + DamageType.Projectile must send WorldObjEvent 75");

        // 2. Plain DamageReciever (not EntityDamageReciever) hit by ChargeFlame, then applied on partner via ReadEvent
        GameObject plainGo = new GameObject("bombableBridge");
        DamageReciever plainDr = plainGo.AddComponent<DamageReciever>();
        plainDr.MoonGuid = new MoonGuid { A = 1002 };
        plainDr.Health = 10f;
        Damage chargeDmg = new Damage(10f, new Vector2(0f, 1f), new Vector3(1f, 2f, 0f), DamageType.ChargeFlame, P2Context.P1.gameObject);

        int beforePlain = bus.Sent.Count;
        allow = InvokePrefix(typeof(WorldObjSync), "WorldDamageReciever", new object[] { plainDr, chargeDmg });
        Check(allow, "local plain DamageReciever hit should run locally");
        Check(bus.Sent.Count > beforePlain && bus.Sent[beforePlain].Type == 75, "plain DamageReciever must send WorldObjEvent 75");

        // Verify remote delivery applies damage to plainDr on another peer
        byte[] packet = bus.Sent[beforePlain].Data;
        ResetEnv(false);
        GameObject remotePlainGo = new GameObject("bombableBridge");
        DamageReciever remotePlainDr = remotePlainGo.AddComponent<DamageReciever>();
        remotePlainDr.MoonGuid = new MoonGuid { A = 1002 };
        remotePlainDr.Health = 10f;
        ((FakeBus)Services.Net).Deliver(1, 75, packet);
        Check(remotePlainDr.HitsReceived == 1 && remotePlainDr.Health <= 0f && !remotePlainGo.activeSelf,
            "partner plain DamageReciever must receive KDamage and break immediately");

        // 3. BreakingWall (non-DamageReciever destructible) sends & applies KDamage
        FakeBus hostBus = ResetEnv(true);
        GameObject bwGo = new GameObject("breakableFloorWall");
        BreakingWall bw = bwGo.AddComponent<BreakingWall>();
        bw.Health = 10f;
        int beforeBw = hostBus.Sent.Count;
        allow = InvokePrefix(typeof(WorldObjSync), "WorldBreakingWallDamage", new object[] { bw, new Damage(10f, Vector2.zero, Vector3.zero, DamageType.Stomp, P2Context.P1.gameObject) });
        Check(allow && hostBus.Sent.Count > beforeBw, "BreakingWall must send WorldObjEvent 75");
        byte[] bwPacket = hostBus.Sent[beforeBw].Data;

        FakeBus guestBus = ResetEnv(false);
        GameObject remoteBwGo = new GameObject("breakableFloorWall");
        BreakingWall remoteBw = remoteBwGo.AddComponent<BreakingWall>();
        remoteBw.Health = 10f;
        guestBus.Deliver(1, 75, bwPacket);
        Check(remoteBw.HitsReceived == 1 && remoteBw.Health <= 0f, "partner BreakingWall must receive KDamage and break");
    }

    static void TestInactiveKShotDoesNotSuppressGuestOwnTimer()
    {
        FakeBus bus = ResetEnv(true);
        GameObject shooterGo = new GameObject("projectileSpawner");
        TimedTrigger tt = shooterGo.AddComponent<TimedTrigger>();
        tt.MoonGuid = new MoonGuid { A = 2001 };
        ActionSequence seq = shooterGo.AddComponent<ActionSequence>();
        tt.Action = seq;
        ProjectileSpawner sp = shooterGo.AddComponent<ProjectileSpawner>();
        sp.WaitForProjectileToBeDestroyed = true;

        int sent0 = bus.Sent.Count;
        InvokePrefix(typeof(WorldObjSync), "ShooterShot", new object[] { seq });
        Check(bus.Sent.Count > sent0, "host followed shooter sends KShot");
        byte[] shotPacket = bus.Sent[sent0].Data;

        // Guest with inactive shooter receives KShot -> must NOT stamp s_hostShotAt
        FakeBus guestBus = ResetEnv(false);
        GameObject gGo = new GameObject("projectileSpawner");
        TimedTrigger gTt = gGo.AddComponent<TimedTrigger>();
        gTt.MoonGuid = new MoonGuid { A = 2001 };
        ActionSequence gSeq = gGo.AddComponent<ActionSequence>();
        gTt.Action = gSeq;
        ProjectileSpawner gSp = gGo.AddComponent<ProjectileSpawner>();
        gSp.WaitForProjectileToBeDestroyed = true;
        gGo.SetActive(false);

        int followed0 = WorldObjSync.ShotsFollowed;
        guestBus.Deliver(1, 75, shotPacket);
        Check(WorldObjSync.ShotsFollowed == followed0, "inactive shooter does not increment ShotsFollowed");

        // Now shooter becomes active; guest's own shot must NOT be dropped because no active host shot ran
        gGo.SetActive(true);
        int dropped0 = WorldObjSync.ShotsDropped;
        bool ownRuns = InvokePrefix(typeof(WorldObjSync), "ShooterShot", new object[] { gSeq });
        Check(ownRuns && WorldObjSync.ShotsDropped == dropped0,
            "inactive KShot must not suppress guest's own timer shot");

        // Once an active KShot arrives (with a fresh seq from host), subsequent guest timer tick drops own shot cleanly
        bus = ResetEnv(true);
        GameObject h2 = new GameObject("projectileSpawner");
        TimedTrigger htt2 = h2.AddComponent<TimedTrigger>(); htt2.MoonGuid = new MoonGuid { A = 2001 };
        ActionSequence hseq2 = h2.AddComponent<ActionSequence>(); htt2.Action = hseq2;
        h2.AddComponent<ProjectileSpawner>().WaitForProjectileToBeDestroyed = true;
        InvokePrefix(typeof(WorldObjSync), "ShooterShot", new object[] { hseq2 });
        byte[] shot2 = bus.Sent[0].Data;

        guestBus = ResetEnv(false);
        GameObject g2 = new GameObject("projectileSpawner");
        TimedTrigger gtt2 = g2.AddComponent<TimedTrigger>(); gtt2.MoonGuid = new MoonGuid { A = 2001 };
        ActionSequence gseq2 = g2.AddComponent<ActionSequence>(); gtt2.Action = gseq2;
        g2.AddComponent<ProjectileSpawner>().WaitForProjectileToBeDestroyed = true;
        guestBus.Deliver(1, 75, shot2);
        Check(WorldObjSync.ShotsFollowed == 1 && gseq2.PerformCount == 1, "active KShot performs and increments ShotsFollowed");
        bool secondOwn = InvokePrefix(typeof(WorldObjSync), "ShooterShot", new object[] { gseq2 });
        Check(!secondOwn && WorldObjSync.ShotsDropped == 1, "subsequent guest timer tick is dropped as own duplicate");
    }

    static void TestBashWireRoundTripAndValidation()
    {
        foreach (PartnerFx.BashFxKind kind in new[] {
            PartnerFx.BashFxKind.AimStart, PartnerFx.BashFxKind.AimUpdate,
            PartnerFx.BashFxKind.AimEnd, PartnerFx.BashFxKind.AimAbort })
        {
            var pkt = new PartnerFx.BashAimPacket { Seat = 2, Kind = kind, X = 511.5f, Y = 405.25f, Z = 0.2f, Angle = -135.5f, IsProjectile = true };
            MemoryStream ms = new MemoryStream(); BinaryWriter w = new BinaryWriter(ms);
            PartnerFx.BashWire.WriteAim(w, pkt); w.Flush();
            byte[] bytes = ms.ToArray();
            BinaryReader r = new BinaryReader(new MemoryStream(bytes));
            byte seat = r.ReadByte();
            PartnerFx.BashFxKind k = (PartnerFx.BashFxKind)r.ReadByte();
            PartnerFx.BashAimPacket copy = PartnerFx.BashWire.ReadAim(r, seat, k);
            Check(copy.Seat == 2 && copy.Kind == kind && copy.X == pkt.X && copy.Y == pkt.Y && copy.Angle == pkt.Angle && copy.IsProjectile,
                "BashAim round trip " + kind);
        }

        // Deflect round-trip + (Clone) stripping
        var d = new PartnerFx.BashDeflectPacket
        {
            Seat = 3, X = 10f, Y = 20f, Z = 0f, Vx = -15f, Vy = 12f, Gravity = 0f, Lifetime = 8f,
            Prefab = "pinkPlantSpawnerProjectile(Clone)"
        };
        MemoryStream dms = new MemoryStream(); BinaryWriter dw = new BinaryWriter(dms);
        PartnerFx.BashWire.WriteDeflect(dw, d); dw.Flush();
        BinaryReader dr = new BinaryReader(new MemoryStream(dms.ToArray()));
        byte dseat = dr.ReadByte();
        Check((PartnerFx.BashFxKind)dr.ReadByte() == PartnerFx.BashFxKind.Deflect, "deflect kind byte");
        PartnerFx.BashDeflectPacket dcopy = PartnerFx.BashWire.ReadDeflect(dr, dseat);
        Check(dcopy.Seat == 3 && dcopy.Vx == -15f && dcopy.Vy == 12f && dcopy.Prefab == "pinkPlantSpawnerProjectile", "BashDeflect round trip");

        // Reject invalid inputs (NaN, out-of-range speed, bad lifetime)
        bool threw = false;
        try
        {
            MemoryStream bad = new MemoryStream(); BinaryWriter bw = new BinaryWriter(bad);
            PartnerFx.BashWire.WriteDeflect(bw, new PartnerFx.BashDeflectPacket { Seat = 2, Vx = 999f, Vy = 0f, Lifetime = 1f, Prefab = "x" });
            bw.Flush();
            BinaryReader br = new BinaryReader(new MemoryStream(bad.ToArray()));
            br.ReadByte(); br.ReadByte();
            PartnerFx.BashWire.ReadDeflect(br, 2);
        }
        catch (InvalidDataException) { threw = true; }
        Check(threw, "excessive deflect speed rejected");

        Check(PartnerFx.BashWire.IsNear(140f, 0f, 0f, 100f, 0f, 0f), "distance limit accepted");
        Check(!PartnerFx.BashWire.IsNear(140.1f, 0f, 0f, 100f, 0f, 0f), "far coordinate rejected");
    }

    static void TestBashAimThrottleAndRemoteVisualLifecycle()
    {
        var throttle = new PartnerFx.BashAimThrottle { Active = true };
        throttle.Record(1.0f, 0f, 10f, 20f, 0f);
        Check(!throttle.ShouldSendUpdate(1.01f, 45f, 10f, 20f, 0f), "updates inside MinInterval suppressed");
        Check(throttle.ShouldSendUpdate(1.03f, 2.0f, 10f, 20f, 0f), "angle change >= 1.5 deg sends update");
        Check(!throttle.ShouldSendUpdate(1.06f, 2.2f, 10f, 20f, 0f), "tiny change before HeartbeatInterval suppressed");
        Check(throttle.ShouldSendUpdate(1.085f, 2.2f, 10f, 20f, 0f), "heartbeat interval sends update");

        // End-to-end: P2 on guest aims and deflects a projectile -> P1 on host sees remote aim arrow + redirected projectile
        FakeBus p2Bus = ResetEnv(false);
        SeinCharacter guestOwn = P2Context.P1;
        GameObject targetProjGo = new GameObject("pinkPlantSpawnerProjectile(Clone)");
        targetProjGo.transform.position = new Vector3(11f, 6f, 0f);
        Projectile targetProj = targetProjGo.AddComponent<Projectile>();
        targetProj.Direction = new Vector3(0f, -1f, 0f); targetProj.Speed = 10f;
        guestOwn.Abilities.Bash.Target = targetProj;

        // Remote puppet Bash on guest must be suppressed
        SeinCharacter remoteP1OnGuest = Players.OriOf(1);
        Check(!InvokePrefix(typeof(PartnerFx), "BashBeginWatch", new object[] { remoteP1OnGuest.Abilities.Bash }),
            "remote puppet BeginBash suppressed online");

        // Cancelled BeginBash (e.g. BashTargetGuard Prefix returning false) or !IsBashing must NOT send AimStart
        guestOwn.Abilities.Bash.IsBashing = false;
        InvokeNested(typeof(PartnerFx), "BashBeginWatch", "Postfix", new object[] { guestOwn.Abilities.Bash, false });
        Check(p2Bus.Sent.Count == 0, "cancelled BeginBash (__runOriginal=false) must not send AimStart");
        InvokeNested(typeof(PartnerFx), "BashBeginWatch", "Postfix", new object[] { guestOwn.Abilities.Bash, true });
        Check(p2Bus.Sent.Count == 0, "BeginBash with !IsBashing must not send AimStart");

        // Local P2 BeginBash -> UpdateBashingState -> JumpOffTarget -> AttackTarget(Projectile) -> ExitBash
        guestOwn.Abilities.Bash.IsBashing = true;
        InvokeNested(typeof(PartnerFx), "BashBeginWatch", "Postfix", new object[] { guestOwn.Abilities.Bash, true });
        Check(p2Bus.Sent.Count == 1 && p2Bus.Sent[0].Type == PartnerFx.MsgBashFx && p2Bus.Sent[0].Reliable, "AimStart sent reliably");

        UnityEngine.Time.realtimeSinceStartup += 0.04f;
        typeof(SeinBashAttack).GetField("m_bashAngle", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(guestOwn.Abilities.Bash, 45f);
        InvokeNested(typeof(PartnerFx), "BashUpdateWatch", "Postfix", new object[] { guestOwn.Abilities.Bash });
        Check(p2Bus.Sent.Count == 2 && !p2Bus.Sent[1].Reliable, "AimUpdate sent unreliably");

        InvokeNested(typeof(PartnerFx), "BashJumpWatch", "Postfix", new object[] { guestOwn.Abilities.Bash, 45f });
        Check(p2Bus.Sent.Count == 3 && p2Bus.Sent[2].Reliable, "AimEnd sent reliably");

        object[] attackState = new object[] { 0 };
        InvokeNested(typeof(PartnerFx), "BashAttackWatch", "Prefix", new object[] { guestOwn.Abilities.Bash, attackState[0] });
        // Simulate AttackTarget dealing DamageType.Bash to Projectile
        object deflectState = Activator.CreateInstance(typeof(PartnerFx).GetNestedType("DeflectBefore", BindingFlags.NonPublic));
        Damage bashDmg = new Damage(5f, new Vector2(-1f, 1f), guestOwn.Position, DamageType.Bash, guestOwn.gameObject);
        object[] pArgs = new object[] { targetProj, bashDmg, deflectState };
        typeof(PartnerFx).GetNestedType("ProjectileDeflectWatch", BindingFlags.NonPublic).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, pArgs);
        targetProj.OnRecieveDamage(bashDmg);
        typeof(PartnerFx).GetNestedType("ProjectileDeflectWatch", BindingFlags.NonPublic).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, pArgs);
        InvokeNested(typeof(PartnerFx), "BashAttackWatch", "Finalizer", new object[] { null, 0 });
        Check(p2Bus.Sent.Count == 4 && p2Bus.Sent[3].Reliable, "BashDeflect sent reliably");

        // ExitBash after JumpOffTarget must NOT send duplicate AimAbort
        InvokeNested(typeof(PartnerFx), "BashExitWatch", "Postfix", new object[] { guestOwn.Abilities.Bash });
        Check(p2Bus.Sent.Count == 4, "ExitBash after JumpOffTarget sends no extra abort");

        List<Packet> sentFromP2 = new List<Packet>(p2Bus.Sent);

        // Now deliver P2's packets to P1 (host)
        FakeBus p1Bus = ResetEnv(true);
        Check(p1Bus.Forwarded.Contains(PartnerFx.MsgBashFx), "host forwards MsgBashFx to other guests");
        GameObject hostLocalProjGo = new GameObject("pinkPlantSpawnerProjectile(Clone)");
        hostLocalProjGo.transform.position = new Vector3(11.3f, 6.1f, 0f);
        Projectile hostLocalProj = hostLocalProjGo.AddComponent<Projectile>();
        hostLocalProj.Direction = new Vector3(0f, -1f, 0f); hostLocalProj.Speed = 10f;
        DamageDealer hostDealer = hostLocalProjGo.AddComponent<DamageDealer>();

        p1Bus.Deliver(2, PartnerFx.MsgBashFx, sentFromP2[0].Data);
        Check(PartnerFx.HasRemoteBashAim(2), "host shows remote P2 Bash aim arrow on AimStart");

        p1Bus.Deliver(2, PartnerFx.MsgBashFx, sentFromP2[1].Data);
        p1Bus.Deliver(2, PartnerFx.MsgBashFx, sentFromP2[2].Data);
        Check(!PartnerFx.HasRemoteBashAim(2), "host begins disappearing P2 Bash aim arrow on AimEnd");

        p1Bus.Deliver(2, PartnerFx.MsgBashFx, sentFromP2[3].Data);
        Check(PartnerFx.BashDeflectsApplied == 1 && hostLocalProj.HasBeenBashedByOri,
            "host redirects existing projectile along P2 deflected trajectory");
        Check(hostLocalProj.Direction.x < -0.5f && hostLocalProj.Direction.y > 0.5f,
            "redirected projectile has P2's new velocity direction");
        Check(!hostDealer.Activated && PartnerFx.IsRemoteDeflectedProjectile(hostLocalProjGo),
            "redirected projectile is marked remote-deflected with DamageDealer deactivated");

        // WorldObjSync must suppress any hit from this remote-deflected projectile
        GameObject hostWallGo = new GameObject("bombableSolidWall");
        DamageReciever hostWallDr = hostWallGo.AddComponent<DamageReciever>();
        hostWallDr.MoonGuid = new MoonGuid { A = 1001 };
        int sup0 = WorldObjSync.PuppetSuppressed;
        bool wallAllow = InvokePrefix(typeof(WorldObjSync), "WorldDamageReciever",
            new object[] { hostWallDr, new Damage(5f, Vector2.zero, Vector3.zero, DamageType.Projectile, hostLocalProjGo) });
        Check(!wallAllow && WorldObjSync.PuppetSuppressed == sup0 + 1,
            "WorldObjSync suppresses remote-deflected projectile from double-hitting destructible");

        // Pool reuse restores DamageDealer.Activated and clears IsRemoteDeflectedProjectile
        InvokeNested(typeof(PartnerFx), "RemoteProjectilePoolReset", "Prefix", new object[] { hostLocalProj });
        hostLocalProj.OnPoolSpawned();
        Check(hostDealer.Activated && !PartnerFx.IsRemoteDeflectedProjectile(hostLocalProjGo),
            "OnPoolSpawned restores DamageDealer and clears remote-deflected tag");
    }

    static void TestRemoteDeflectSpawnFallbackAndExitAbort()
    {
        // Guest begins Bash then exits WITHOUT JumpOffTarget -> AimStart + AimAbort
        FakeBus p2Bus = ResetEnv(false);
        SeinCharacter guestOwn = P2Context.P1;
        guestOwn.Abilities.Bash.IsBashing = true;
        InvokeNested(typeof(PartnerFx), "BashBeginWatch", "Postfix", new object[] { guestOwn.Abilities.Bash, true });
        guestOwn.Abilities.Bash.IsBashing = false;
        InvokeNested(typeof(PartnerFx), "BashExitWatch", "Postfix", new object[] { guestOwn.Abilities.Bash });
        Check(p2Bus.Sent.Count == 2, "BeginBash + ExitBash without JumpOffTarget sends AimStart and AimAbort");

        // Build a BashDeflect packet whose prefab exists only as a non-(Clone) template, with no active nearby Projectile
        byte[] startData = p2Bus.Sent[0].Data;
        byte[] abortData = p2Bus.Sent[1].Data;
        MemoryStream ms = new MemoryStream(); BinaryWriter bw = new BinaryWriter(ms);
        PartnerFx.BashWire.WriteDeflect(bw, new PartnerFx.BashDeflectPacket
        {
            Seat = 2, X = 12.5f, Y = 5.5f, Z = 0f, Vx = 14f, Vy = 8f, Gravity = 2f, Lifetime = 4f,
            Prefab = "spawnerFallbackProjectile"
        });
        bw.Flush();
        byte[] deflectData = ms.ToArray();

        FakeBus p1Bus = ResetEnv(true);
        GameObject templateGo = new GameObject("spawnerFallbackProjectile");
        templateGo.SetActive(false);
        Projectile templateProj = templateGo.AddComponent<Projectile>();
        templateProj.EnableCollisionGracePeriod = true;
        templateProj.CollisionGracePeriod = 0.35f;
        templateGo.AddComponent<DamageDealer>();

        p1Bus.Deliver(2, PartnerFx.MsgBashFx, startData);
        Check(PartnerFx.HasRemoteBashAim(2), "host displays aim arrow on AimStart before AimAbort");
        p1Bus.Deliver(2, PartnerFx.MsgBashFx, abortData);
        Check(!PartnerFx.HasRemoteBashAim(2), "AimAbort marks remote Bash visual disappearing");

        int spawned0 = PartnerFx.BashDeflectsSpawned;
        p1Bus.Deliver(2, PartnerFx.MsgBashFx, deflectData);
        Check(PartnerFx.BashDeflectsSpawned == spawned0 + 1, "ApplyRemoteDeflect spawns prefab clone when no local projectile matches");

        Projectile spawned = null;
        foreach (Projectile p in UnityEngine.Object.FindObjectsOfType<Projectile>())
            if (p != templateProj && p.HasBeenBashedByOri) { spawned = p; break; }
        Check(spawned != null && spawned.SpeedVector.x > 13f && spawned.Gravity == 2f, "spawned fallback projectile has deflected velocity and gravity");
        Check(PartnerFx.IsRemoteDeflectedProjectile(spawned.gameObject) && !spawned.GetComponent<DamageDealer>().Activated,
            "spawned fallback projectile is tagged remote-deflected with DamageDealer disabled");
    }

    static int Main()
    {
        Run("WorldObjSync classifies DamageType.Projectile and deflected/puppet rules", TestWorldDamageClassification);
        Run("WorldObjSync syncs EntityDamageReciever(Entity==null), plain DamageReciever, and BreakingWall", TestDestructiblesEntityNullAndPlainDamageReciever);
        Run("WorldObjSync inactive KShot does not suppress guest own timer; active KShot follows host", TestInactiveKShotDoesNotSuppressGuestOwnTimer);
        Run("PartnerFx BashWire encodes/decodes Aim and Deflect and rejects invalid packets", TestBashWireRoundTripAndValidation);
        Run("PartnerFx BashAimThrottle + remote Bash aim arrow and deflected projectile lifecycle", TestBashAimThrottleAndRemoteVisualLifecycle);
        Run("PartnerFx AimAbort and ApplyRemoteDeflect prefab-spawn fallback", TestRemoteDeflectSpawnFallbackAndExitAbort);
        Console.WriteLine("WORLDOBJ BASH " + (s_cases - s_failed) + "/" + s_cases + (s_failed == 0 ? " PASS" : " FAIL"));
        return s_failed == 0 ? 0 : 1;
    }
}
