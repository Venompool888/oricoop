using System;
using System.Collections.Generic;
using Game;
using OriCoop;
using OriCoop.Seams;
using UnityEngine;

static class SpiritWellGuardTests
{
    sealed class FakeLog : ILog
    {
        public readonly List<string> Messages = new List<string>();
        public void Info(string message) { Messages.Add(message); }
        public void Warn(string message) { Messages.Add(message); }
        public void Error(string message) { Messages.Add(message); }
    }

    static SeinCharacter CreateOri(string name, Vector3 pos, out SeinSoulFlame flame)
    {
        GameObject go = new GameObject(name);
        go.transform.position = pos;
        SeinCharacter sein = go.AddComponent(new SeinCharacter());
        flame = go.AddComponent(new SeinSoulFlame());
        flame.SetSein(sein);
        return sein;
    }

    static SavePedestal CreatePedestal(string name, Vector3 pos, SceneRoot parentScene = null)
    {
        GameObject go = new GameObject(name);
        go.transform.position = pos;
        if (parentScene != null) go.transform.parent = parentScene.transform;
        SavePedestal p = go.AddComponent(new SavePedestal());
        SavePedestal.All.Add(p);
        return p;
    }

    static FakeLog ResetWorld(Vector3 p1Pos, out SeinCharacter p1, out SeinSoulFlame flame)
    {
        SavePedestal.All.Clear();
        SpiritWellGuard.AnyLocalPlayerNear = null;
        SpiritWellGuard.StuckResets = 0;
        FakeLog log = new FakeLog();
        Services.Log = log;

        p1 = CreateOri("P1", p1Pos, out flame);
        Characters.Sein = p1;

        GameObject oriGo = new GameObject("Ori");
        oriGo.transform.position = p1Pos;
        Characters.Ori = oriGo.AddComponent(new Ori());
        return log;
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
        Run("active in-range Spirit Well still blocks Soul Link and reports IsInside", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(10f, 0f, 0f), out p1, out flame);
            SavePedestal well = CreatePedestal("upperGladesSwampSaveZoneB_well", new Vector3(11f, 0f, 0f));
            well.Radius = 2f;
            well.Highlight();

            Check(well.IsInside, "active in-range well should report IsInside=true");
            Check(well.CurrentState == SavePedestal.State.Highlighted, "active in-range well should remain Highlighted");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.SavePedestal,
                "active in-range well must block Soul Link with SavePedestal");
        });

        Run("disabled/unloaded Spirit Well resets CurrentState and stops blocking Soul Link", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            FakeLog log = ResetWorld(new Vector3(10f, 0f, 0f), out p1, out flame);
            GameObject sceneGo = new GameObject("upperGladesSwampSaveZoneB");
            SceneRoot scene = sceneGo.AddComponent(new SceneRoot());
            SavePedestal well = CreatePedestal("swampWell", new Vector3(10f, 0f, 0f), scene);
            well.HintBox = new GameObject("hint").AddComponent(new MessageBox());
            well.Highlight();
            Check(p1.Abilities.SpiritFlame.LockShootingSpiritFlame, "setup: spirit flame locked");

            // Simulate teleporting far away and SceneRoot.DisableScene() unloading the well's scene.
            p1.Position = new Vector3(500f, -80f, 0f);
            scene.DisableScene();

            Check(well.CurrentState == SavePedestal.State.Normal, "DisableScene left well Highlighted");
            Check(!well.IsInside, "disabled well still reported IsInside=true");
            Check(!well.UsedFlag, "disabled well left m_used=true");
            Check(well.HintBox.HideCalls == 1, "disabled well did not hide hint");
            Check(!p1.Abilities.SpiritFlame.LockShootingSpiritFlame, "disabled well left savePedestal spirit flame lock stuck");
            Check(Characters.Ori.CurrentState == Ori.State.Hovering && Characters.Ori.EnableHoverWobbling,
                "disabled well left Ori stuck on well");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "disabled well falsely blocked Soul Link elsewhere on map: " + flame.IsSafeToCastSoulFlame);
            Check(SpiritWellGuard.StuckResets == 1 && log.Messages.Count == 1, "reset was not logged");
        });

        Run("SaveAndUnload clears Highlighted pedestal before gameObject destruction", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(0f, 0f, 0f), out p1, out flame);
            GameObject sceneGo = new GameObject("swampScene");
            SceneRoot scene = sceneGo.AddComponent(new SceneRoot());
            SavePedestal well = CreatePedestal("swampWell", new Vector3(0f, 0f, 0f), scene);
            well.Highlight();

            p1.Position = new Vector3(200f, 0f, 0f);
            scene.SaveAndUnload();

            Check(scene.UnloadCalls == 1, "SaveAndUnload did not run");
            Check(well.CurrentState == SavePedestal.State.Normal, "SaveAndUnload left well Highlighted");
            Check(!well.IsInside, "unloaded well reported IsInside=true");
            Check(well.UnhighlightCalls == 0, "inactive/unloading scene should not run OriExitAction via Unhighlight");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "unloaded well blocked Soul Link");
        });

        Run("pedestal deactivated directly without SceneRoot still clears on IsInside / IsSafeToCastSoulFlame", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(0f, 0f, 0f), out p1, out flame);
            SavePedestal well = CreatePedestal("directDisableWell", new Vector3(0f, 0f, 0f));
            well.Highlight();

            well.gameObject.SetActive(false);

            Check(!well.IsInside, "inactive well reported IsInside=true");
            Check(well.CurrentState == SavePedestal.State.Normal, "inactive well CurrentState not reset");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "inactive well blocked Soul Link");
        });

        Run("active out-of-range Spirit Well clears stuck Highlighted state and unhighlights cleanly", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(0f, 0f, 0f), out p1, out flame);
            SavePedestal well = CreatePedestal("activeWell", new Vector3(0f, 0f, 0f));
            well.Radius = 2f;
            well.Highlight();

            // Player moved outside Radius while FixedUpdate hasn't cleared Highlighted (e.g. IsPlayingAnimation or same-frame teleport).
            p1.Position = new Vector3(2.05f, 0f, 0f);

            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "out-of-range well blocked Soul Link");
            Check(well.CurrentState == SavePedestal.State.Normal, "out-of-range well stayed Highlighted");
            Check(well.UnhighlightCalls == 1, "active out-of-range well should run Unhighlight");
            Check(!p1.Abilities.SpiritFlame.LockShootingSpiritFlame, "spirit flame lock not removed");
        });

        Run("boundary distance: exactly at Radius stays inside; just outside clears", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(0f, 0f, 0f), out p1, out flame);
            SavePedestal well = CreatePedestal("boundaryWell", new Vector3(0f, 0f, 0f));
            well.Radius = 2f;
            well.Highlight();

            p1.Position = new Vector3(2f, 0f, 0f);
            Check(well.IsInside && flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.SavePedestal,
                "player at exact Radius should remain inside well");

            p1.Position = new Vector3(2.01f, 0f, 0f);
            Check(!well.IsInside && flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "player beyond Radius should not be blocked");
        });

        Run("local co-op: P2 inside active well does not block P1 outside, and P1 check does not unhighlight P2", delegate {
            SeinCharacter p1; SeinSoulFlame p1Flame;
            ResetWorld(new Vector3(50f, 0f, 0f), out p1, out p1Flame);
            SeinSoulFlame p2Flame;
            SeinCharacter p2 = CreateOri("P2", new Vector3(0f, 0f, 0f), out p2Flame);
            SpiritWellGuard.AnyLocalPlayerNear = delegate(Vector3 pos, float radius)
            {
                return Vector3.Distance(pos, p1.Position) <= radius || Vector3.Distance(pos, p2.Position) <= radius;
            };

            SavePedestal well = CreatePedestal("coopWell", new Vector3(0f, 0f, 0f));
            well.Radius = 2f;
            well.Highlight();

            Check(p1Flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "P1 outside well was blocked because P2 stood in well");
            Check(well.CurrentState == SavePedestal.State.Highlighted,
                "checking P1 unhighlighted the well while P2 stood inside it");
            Check(p2Flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.SavePedestal,
                "P2 inside well should still be blocked");
        });

        Run("clearing an unloaded well does not strip savePedestal lock while player stands in another active well", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(100f, 0f, 0f), out p1, out flame);
            GameObject oldSceneGo = new GameObject("oldScene");
            SceneRoot oldScene = oldSceneGo.AddComponent(new SceneRoot());
            SavePedestal oldWell = CreatePedestal("oldWell", new Vector3(0f, 0f, 0f), oldScene);
            oldWell.CurrentState = SavePedestal.State.Highlighted;

            SavePedestal newWell = CreatePedestal("newWell", new Vector3(100f, 0f, 0f));
            newWell.Highlight();

            oldScene.DisableScene();

            Check(oldWell.CurrentState == SavePedestal.State.Normal, "old well should clear");
            Check(newWell.CurrentState == SavePedestal.State.Highlighted, "new well should remain Highlighted");
            Check(p1.Abilities.SpiritFlame.LockShootingSpiritFlame, "new well's savePedestal lock was stripped");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.SavePedestal,
                "active new well should still block Soul Link");
        });

        Run("destroyed SavePedestal left in SavePedestal.All is safely ignored and pruned", delegate {
            SeinCharacter p1; SeinSoulFlame flame;
            ResetWorld(new Vector3(0f, 0f, 0f), out p1, out flame);
            SavePedestal destroyed = CreatePedestal("destroyedWell", new Vector3(0f, 0f, 0f));
            destroyed.CurrentState = SavePedestal.State.Highlighted;
            destroyed.Destroyed = true;

            Check(!destroyed.IsInside, "destroyed well reported IsInside=true");
            Check(flame.IsSafeToCastSoulFlame == SeinSoulFlame.SoulFlamePlacementSafety.Safe,
                "destroyed well blocked Soul Link");
            Check(SavePedestal.All.Count == 0, "destroyed well was not pruned from SavePedestal.All");
        });

        Console.WriteLine("SOULLINK " + (s_cases - s_failed) + "/" + s_cases + (s_failed == 0 ? " PASS" : " FAIL"));
        return s_failed == 0 ? 0 : 1;
    }
}
