using System;
using System.IO;
using Game;
using OriCoop;
using OriCoop.Seams;
using UnityEngine;

static class GateCooldownAndPromptTests
{
    static int s_passed;

    static void Check(bool cond, string message)
    {
        if (!cond) throw new Exception("FAIL: " + message);
        s_passed++;
        Console.WriteLine("PASS " + message);
    }

    static FakeBus s_prevBus;

    static FakeBus SetupBus(bool isHost, int localSeat)
    {
        if (s_prevBus != null) s_prevBus.EndSession();
        FakeBus bus = new FakeBus { Enabled = true, Connected = true, IsHost = isHost };
        s_prevBus = bus;
        Services.Net = bus;
        NetPlay.Enabled = true;
        Players.LocalSeat = localSeat;
        Players.LocalSeats = new int[] { localSeat };
        Players.Oris.Clear();
        Players.Remotes.Clear();
        NetPlay.RemotePositions.Clear();
        P2Context.P1 = P2Context.P2 = null;
        P2Context.Inside = false;
        Plugin.Log.Lines.Clear();
        Resources.All.Clear();
        GameObject.All.Clear();
        GameText.Instances.Clear();
        GlowRing.Instances.Clear();
        P2Hud.Destroy();
        Core.Scenes.Manager.ActiveScenes.Clear();
        Core.Scenes.Manager.ActiveScenes.Add(new SceneManagerScene { SceneRoot = new GameObject("Scene").AddComponent<SceneRoot>() });
        ForcedSync.Adopted = ForcedSync.Fires = ForcedSync.Blocked = 0;
        Time.realtimeSinceStartup = 100f;
        ForcedSync.Init();
        return bus;
    }

    static Trigger MakeGateTrigger(string key, float x, float y, bool stay)
    {
        GameObject go = new GameObject(key);
        go.transform.position = new Vector3(x, y, 0f);
        Trigger t = stay ? (Trigger)go.AddComponent<PlayerCollisionStayTrigger>() : go.AddComponent<PlayerCollisionTrigger>();
        StorySync.Keys[t] = key;
        Resources.All.Add(t);
        return t;
    }

    static int CountLogs(string needle)
    {
        int n = 0;
        foreach (string line in Plugin.Log.Lines) if (line.Contains(needle)) n++;
        return n;
    }

    static bool RectsOverlap(float ax0, float ay0, float ax1, float ay1, float bx0, float by0, float bx1, float by1)
    {
        return ax0 <= bx1 && bx0 <= ax1 && ay0 <= by1 && by0 <= ay1;
    }

    static bool NameplateVisible(string name)
    {
        GameObject go = GameObject.Find(name);
        return go != null && go.activeInHierarchy;
    }

    // Approximate rendered screen rect for a P2Hud TextMesh/GameText nameplate placed at worldPos + (0, 1.3, 0).
    static bool NameplateOverlapsActivePrompts(Vector3 oriPos)
    {
        Camera cam = UI.Cameras.Current.Camera;
        Vector3 vp = cam.WorldToViewportPoint(new Vector3(oriPos.x, oriPos.y + 1.3f, oriPos.z));
        // P2Hud places LowerCenter at vp with height 0.035 and typical width ~0.12
        float nx0 = vp.x - 0.06f, nx1 = vp.x + 0.06f;
        float ny0 = vp.y, ny1 = vp.y + 0.035f;

        string[] promptNames = { "OriCoop_GateWait", "OriCoop_GateForce", "OriCoop_GateLeave" };
        foreach (string pName in promptNames)
        {
            GameText gt;
            if (!GameText.Instances.TryGetValue(pName, out gt) || !gt.OnScreen(false)) continue;
            // GameText centers at (ViewportX, ViewportY) with height ScreenFraction (~0.06) and width ~0.24
            float px0 = gt.ViewportX - 0.12f, px1 = gt.ViewportX + 0.12f;
            float py0 = gt.ViewportY - gt.ScreenFraction * 0.5f, py1 = gt.ViewportY + gt.ScreenFraction * 0.5f;
            if (RectsOverlap(nx0, ny0, nx1, ny1, px0, py0, px1, py1)) return true;
        }
        return false;
    }

    static void TestCooldownAdoptNoSpam()
    {
        // Guest (seat 2) stands inside seeHeartSetup, leaves without a pre-entry spot (waitForExit cooldown),
        // host fires & releases, then host stands in gate (Count=1). Guest must NOT spam Adopt while cooling down.
        FakeBus bus = SetupBus(false, 2);
        SeinCharacter p2 = new SeinCharacter { Position = new Vector3(10f, 0f, 0f) };
        SeinCharacter p1 = new SeinCharacter { Position = new Vector3(10f, 0f, 0f) };
        Players.Oris[2] = p2;
        Players.Remotes.Add(new Puppet { Seat = 1, Sein = p1 });
        NetPlay.SetDeviceSeat(1, 1); NetPlay.SetDeviceSeat(2, 2);
        P2Context.P1 = p2;

        string gateKey = "seeHeartSetup";
        Trigger trigger = MakeGateTrigger(gateKey, 10f, 0f, false);

        // 1. P2 enters the trigger and locks inside (no pre-entry outside sample -> before == null).
        Characters.Current = p2;
        ForcedSync.TestRemember(trigger);
        bus.Deliver(1, 84, w => { w.Write(gateKey); w.Write((byte)1); w.Write((byte)2); w.Write((byte)1); });
        ForcedSync.Tick();
        Check(ForcedSync.IsLocked(p2), "cooldown test setup: P2 is locked inside gate");

        // 2. P2 presses Leave (B / SoulFlame). Since before==null, waitForExit is armed (CoolingDown == true until leaving bounds).
        Core.Input.SoulFlame.IsPressed = true;
        ForcedSync.FilterInput(2, p2, new InputState());
        Core.Input.SoulFlame.IsPressed = false;
        ForcedSync.Tick();
        Check(!ForcedSync.IsLocked(p2), "cooldown test setup: P2 unlocked after pressing Leave");

        // 3. Host fires and then releases the fire (refused/no story), clearing RecentlyFired while P2 is still standing inside.
        bus.Deliver(1, 86, w => { w.Write(gateKey); w.Write(10f); w.Write(0f); w.Write(0f); });
        bus.Deliver(1, 97, w => { w.Write(gateKey); });
        Time.realtimeSinceStartup += 0.2f;
        // Host now stands in the gate (count = 1/2).
        bus.Deliver(1, 84, w => { w.Write(gateKey); w.Write((byte)1); w.Write((byte)2); w.Write((byte)2); });

        int adoptedBefore = ForcedSync.Adopted;
        int joinLogsBefore = CountLogs("gate joined by standing in it");

        // 4. Simulate 150 frames (~2.5s, spanning across WaitGrace=2.0s and LeaveCooldown=0.5s) with P2 still inside LeaveBounds.
        for (int frame = 0; frame < 150; frame++)
        {
            Time.realtimeSinceStartup += 0.017f;
            ForcedSync.Tick();
        }

        int joinLogsDuringCooldown = CountLogs("gate joined by standing in it") - joinLogsBefore;
        Check(ForcedSync.Adopted == adoptedBefore && joinLogsDuringCooldown == 0,
            "cooling-down seat inside gate does not spam Adopt (adoptedDelta="
            + (ForcedSync.Adopted - adoptedBefore) + ", logs=" + joinLogsDuringCooldown + ")");
        Check(!ForcedSync.IsLocked(p2), "cooling-down seat stays unlocked while inside LeaveBounds");

        // 5. Also verify StayTrigger Remember() while cooling down with count==0 (past EmptyUntil grace) does not re-arm Waiting/PillarsShown.
        bus.Deliver(1, 84, w => { w.Write(gateKey); w.Write((byte)0); w.Write((byte)2); w.Write((byte)3); });
        Time.realtimeSinceStartup += 2.5f;
        ForcedSync.TestRemember(trigger);
        ForcedSync.Tick();
        Check(!ForcedSync.PillarsShown, "cooling-down seat touching StayTrigger does not re-show pillars when count is 0");

        // 6. Now P2 actually walks outside LeaveBounds, then steps back inside while host is waiting (count=1/2).
        p2.Position = new Vector3(20f, 0f, 0f);
        Time.realtimeSinceStartup += 0.1f;
        ForcedSync.Tick(); // ExitedBounds() fires here
        bus.Deliver(1, 84, w => { w.Write(gateKey); w.Write((byte)1); w.Write((byte)2); w.Write((byte)2); });
        p2.Position = new Vector3(10f, 0f, 0f);
        Time.realtimeSinceStartup += 0.1f;
        ForcedSync.Tick();

        Check(ForcedSync.Adopted == adoptedBefore + 1, "after exiting bounds and returning, Adopt succeeds once");
        Check(ForcedSync.IsLocked(p2), "after exiting bounds and returning, P2 locks into gate normally");

        // Running more frames does NOT spam Adopt again.
        for (int frame = 0; frame < 20; frame++)
        {
            Time.realtimeSinceStartup += 0.017f;
            ForcedSync.Tick();
        }
        Check(ForcedSync.Adopted == adoptedBefore + 1, "staying locked after Adopt does not re-trigger Adopt");
    }

    static void TestCooldownTimeWindowAdopt()
    {
        // Case B: Player leaves gate A WITH a valid pre-entry spot (LeaveCooldown = 0.5s, waitForExit = false)
        // and within 0.5s stands inside gate B (where gateB.Local == false, Count == 1).
        FakeBus bus = SetupBus(false, 2);
        SeinCharacter p2 = new SeinCharacter { Position = new Vector3(5f, 0f, 0f) };
        Players.Oris[2] = p2;
        NetPlay.SetDeviceSeat(1, 1); NetPlay.SetDeviceSeat(2, 2);

        string gateA = "doorASetup", gateB = "doorBSetup";
        Trigger triggerA = MakeGateTrigger(gateA, 10f, 0f, true);
        MakeGateTrigger(gateB, 5f, 0f, false);

        // Sample outside position at x=5 so BeforeEntry returns x=5, then walk inside gate A at x=10.
        ForcedSync.Tick();
        p2.Position = new Vector3(10f, 0f, 0f);
        Characters.Current = p2;
        ForcedSync.TestRemember(triggerA);
        bus.Deliver(1, 84, w => { w.Write(gateA); w.Write((byte)1); w.Write((byte)2); w.Write((byte)1); });
        ForcedSync.Tick();
        Check(ForcedSync.IsLocked(p2), "time-cooldown setup: P2 locked inside gate A");

        // Press Leave -> teleported back to x=5 and LeaveCooldown (0.5s) starts.
        Core.Input.SoulFlame.IsPressed = true;
        ForcedSync.FilterInput(2, p2, new InputState());
        Core.Input.SoulFlame.IsPressed = false;
        ForcedSync.Tick();
        Check(!ForcedSync.IsLocked(p2), "time-cooldown setup: P2 unlocked on Leave");

        // Host waits in gate B at x=5 (where P2 just landed) while LeaveCooldown (0.5s) is active.
        bus.Deliver(1, 84, w => { w.Write(gateB); w.Write((byte)1); w.Write((byte)2); w.Write((byte)2); });
        int adoptedBefore = ForcedSync.Adopted;
        for (int i = 0; i < 10; i++)
        {
            Time.realtimeSinceStartup += 0.03f; // total 0.30s < 0.50s
            ForcedSync.Tick();
        }
        Check(ForcedSync.Adopted == adoptedBefore && !ForcedSync.IsLocked(p2),
            "during 0.5s LeaveCooldown, Adopt does not pull player into gate B");

        // After 0.5s expires, Adopt joins gate B once cleanly.
        Time.realtimeSinceStartup += 0.25f; // total 0.55s > 0.50s
        ForcedSync.Tick();
        Check(ForcedSync.Adopted == adoptedBefore + 1 && ForcedSync.IsLocked(p2),
            "after 0.5s LeaveCooldown expires, standing inside joins gate B once");
    }

    static void TestNameplateDoesNotOverlapGatePrompt()
    {
        FakeBus bus = SetupBus(true, 1);
        SeinCharacter p1 = new SeinCharacter { Position = new Vector3(10f, 0f, 0f) };
        SeinCharacter p2 = new SeinCharacter { Position = new Vector3(18f, 0f, 0f) }; // far right (vp.x = 0.80)
        Players.Oris[1] = p1;
        Players.Remotes.Add(new Puppet { Seat = 2, Sein = p2 });
        NetPlay.SetDeviceSeat(1, 1); NetPlay.SetDeviceSeat(2, 2);
        NetPlay.RemotePositions[2] = p2.Position;
        P2Context.P1 = p1;
        P2Context.P2 = p2;

        string gateKey = "seeHeartSetupPrompt";
        Trigger trigger = MakeGateTrigger(gateKey, 10f, 0f, false);

        // Scenario A (part3_2919 / part5_5046): P1 stands inside gate waiting for P2; P2 is far to the right.
        Characters.Current = p1;
        ForcedSync.TestRemember(trigger);
        ForcedSync.Tick();
        P2Hud.UpdatePrimary();
        P2Hud.Update(Players.Remotes[0]);

        Check(ForcedSync.WaitPromptOnScreen(), "prompt test: gate wait prompt is shown");
        Check(ForcedSync.ForcePromptOnScreen() && ForcedSync.LeavePromptOnScreen(), "prompt test: force and leave prompts are shown");

        bool p1Visible = NameplateVisible("OriCoop_P1Hud");
        bool p1Overlaps = NameplateOverlapsActivePrompts(p1.Position);
        Check(!p1Visible || !p1Overlaps,
            "P1 nameplate must not be visible while overlapping centered gate prompt (visible="
            + p1Visible + ", overlaps=" + p1Overlaps + ")");

        Check(!GlowRing.Instances.ContainsKey("OriCoop_SeatRing_P1") && GameObject.Find("OriCoop_SeatRing_P1") == null,
            "no P1 seat foot ring is created even when nameplate yields to gate prompt");

        bool p2VisibleFar = NameplateVisible("OriCoop_P2Hud");
        Check(p2VisibleFar && !NameplateOverlapsActivePrompts(p2.Position),
            "far-away P2 nameplate stays visible when it does not overlap gate prompt");

        // Scenario B (part4_3935b): P2 jumps/stands right beside P1 inside the prompt box.
        p2.Position = new Vector3(10.5f, 0.8f, 0f);
        NetPlay.RemotePositions[2] = p2.Position;
        ForcedSync.Tick();
        P2Hud.UpdatePrimary();
        P2Hud.Update(Players.Remotes[0]);

        bool p2VisibleNear = NameplateVisible("OriCoop_P2Hud");
        bool p2OverlapsNear = NameplateOverlapsActivePrompts(p2.Position);
        Check(!p2VisibleNear || !p2OverlapsNear,
            "nearby/jumping P2 nameplate must not overlap gate prompt (visible="
            + p2VisibleNear + ", overlaps=" + p2OverlapsNear + ")");

        // Scenario C: Gate closes/hides -> both nameplates return immediately.
        p1.Position = new Vector3(0f, 0f, 0f);
        p2.Position = new Vector3(2f, 0f, 0f);
        Core.Input.SoulFlame.IsPressed = true;
        ForcedSync.FilterInput(1, p1, new InputState());
        Core.Input.SoulFlame.IsPressed = false;
        Time.realtimeSinceStartup += 3f;
        ForcedSync.Tick();
        ForcedSync.Tick();
        P2Hud.UpdatePrimary();
        P2Hud.Update(Players.Remotes[0]);

        Check(!ForcedSync.WaitPromptOnScreen(), "prompt test: gate prompt hidden after leaving");
        Check(NameplateVisible("OriCoop_P1Hud") && NameplateVisible("OriCoop_P2Hud"),
            "both P1 and P2 nameplates reappear once gate prompt is gone");

        // Scenario D (part4_3935b): Guest waits inside gate (host is near gate, unlocked -> only s_bottom shown, no force/leave keys).
        // P1 jumps into s_bottom's vertical band -> P1 nameplate hides; P2 stands clear horizontally -> P2 stays visible.
        p1.Position = new Vector3(11.6f, 1.3f, 0f); // within PromptMargin=3 of gate at x=10, jumps into prompt Y
        p2.Position = new Vector3(18f, 0f, 0f);
        NetPlay.RemotePositions[2] = p2.Position;
        bus.Deliver(2, 83, w => { w.Write(gateKey); w.Write((byte)2); w.Write(true); });
        ForcedSync.Tick();
        P2Hud.UpdatePrimary();
        P2Hud.Update(Players.Remotes[0]);
        Check(ForcedSync.WaitPromptOnScreen() && !ForcedSync.ForcePromptOnScreen(),
            "unlocked nearby prompt shows wait text only");
        bool p1VisUnlocked = NameplateVisible("OriCoop_P1Hud");
        bool p1OverUnlocked = NameplateOverlapsActivePrompts(p1.Position);
        Check(!p1VisUnlocked || !p1OverUnlocked,
            "unlocked gate wait prompt also suppresses overlapping nameplate (visible="
            + p1VisUnlocked + ", overlaps=" + p1OverUnlocked + ")");
        Check(NameplateVisible("OriCoop_P2Hud") && !NameplateOverlapsActivePrompts(p2.Position),
            "non-overlapping P2 nameplate stays visible during unlocked wait prompt");

        P2Hud.Destroy();
    }

    static bool AnySeatRingCreated()
    {
        foreach (string key in GlowRing.Instances.Keys)
            if (key.IndexOf("OriCoop_SeatRing", StringComparison.Ordinal) >= 0) return true;
        foreach (GameObject go in GameObject.All)
            if (go != null && go.name != null && go.name.IndexOf("OriCoop_SeatRing", StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    static void TestNoSeatFootRingsCreated()
    {
        SetupBus(true, 1);
        SeinCharacter p1 = new SeinCharacter { Position = new Vector3(10f, 0f, 0f) };
        SeinCharacter p2 = new SeinCharacter { Position = new Vector3(12f, 0f, 0f) };
        SeinCharacter p3 = new SeinCharacter { Position = new Vector3(14f, 0f, 0f) };
        SeinCharacter p4 = new SeinCharacter { Position = new Vector3(16f, 0f, 0f) };
        Players.Oris[1] = p1;
        Players.Remotes.Add(new Puppet { Seat = 2, Sein = p2 });
        Players.Remotes.Add(new Puppet { Seat = 3, Sein = p3 });
        Players.Remotes.Add(new Puppet { Seat = 4, Sein = p4 });
        P2Context.P1 = p1;
        P2Context.P2 = p2;

        // Exercise both UpdatePrimary (local P1) and Update (Puppet + SeinCharacter overloads) across seats 1..4.
        P2Hud.UpdatePrimary();
        P2Hud.Update(p2);
        foreach (Puppet puppet in Players.Remotes) P2Hud.Update(puppet);

        Check(NameplateVisible("OriCoop_P1Hud") && NameplateVisible("OriCoop_P2Hud")
            && NameplateVisible("OriCoop_P3Hud") && NameplateVisible("OriCoop_P4Hud"),
            "T-276: overhead nameplates remain visible for seats 1..4");
        Check(P2Hud.Visible && P2Hud.Text.Contains("P2"),
            "T-276: P2Hud.Visible and P2Hud.Text remain intact");
        Check(!AnySeatRingCreated(),
            "T-276: zero OriCoop_SeatRing objects created for seats 1..4 on Update/UpdatePrimary");

        // Visibility / TestHide toggle and Destroy paths also leave zero seat foot rings.
        P2Hud.TestHide = true;
        P2Hud.UpdatePrimary();
        foreach (Puppet puppet in Players.Remotes) P2Hud.Update(puppet);
        Check(!P2Hud.Visible && !AnySeatRingCreated(),
            "T-276: TestHide hides nameplates and creates zero seat foot rings");

        P2Hud.TestHide = false;
        P2Hud.UpdatePrimary();
        foreach (Puppet puppet in Players.Remotes) P2Hud.Update(puppet);
        Check(P2Hud.Visible && !AnySeatRingCreated(),
            "T-276: resuming from TestHide restores nameplates with zero seat foot rings");

        P2Hud.Destroy(Players.Remotes[1]);
        P2Hud.Destroy();
        Check(!P2Hud.Visible && !AnySeatRingCreated(),
            "T-276: P2Hud.Destroy cleans up without creating seat foot rings");
    }

    static int Main()
    {
        int failed = 0;
        Action[] tests = {
            TestCooldownAdoptNoSpam,
            TestCooldownTimeWindowAdopt,
            TestNameplateDoesNotOverlapGatePrompt,
            TestNoSeatFootRingsCreated,
        };
        foreach (Action test in tests)
        {
            try { test(); }
            catch (Exception e) { failed++; Console.WriteLine(e.Message); }
        }
        Console.WriteLine("GateCooldownAndPrompt: " + s_passed + " checks passed, " + failed + " suites failed");
        return failed == 0 ? 0 : 1;
    }
}
