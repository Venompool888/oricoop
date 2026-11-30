using System;
using System.Collections.Generic;
using System.Reflection;
using Game;
using OriCoop;
using OriCoop.Seams;
using OriCoop.Story;
using UnityEngine;

static partial class StoryTests
{
    sealed class TestSession : ISessionState
    {
        public bool Ready { get; set; }
        public bool LocalInGameplay { get; set; }
    }

    sealed class QuietLog : ILog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message) { }
    }

    static SeinCharacter MakePlayer(string goName, Vector3 pos)
    {
        GameObject go = new GameObject(goName);
        go.transform.position = pos;
        return go.AddComponent(new SeinCharacter());
    }

    static void ResetTestWorld(Bus bus, Clock clock, TestSession session)
    {
        Resources.All.Clear();
        Services.Net = bus;
        Services.Clock = clock;
        Services.Log = new QuietLog();
        Services.Session = session;
        Core.Scenes.Manager = new ScenesManager();
        InstantLoadScenesController.Instance = new InstantLoadScenesController();
        GoToSceneController.Instance = new GoToSceneController();
        GameController.Instance = new GameController();
        UI.Cameras.Current = new GameplayCamera();
        UI.Cameras.Current.Controller.PuppetController = new CameraPuppetController();
        UI.SeinUI = new SeinUIData { ShowUI = true };
        UI.Fader = new FaderB();
        Letterbox.ShowLetterboxes = false;
        Time.realtimeSinceStartup = 10f;
        Time.frameCount = 1;
        EnemySync.KeptScenes = 0;
        EnemySync.ReleaseCalls = 0;
        OnlineCamera.Reset();
        OnlineCamera.HandBacks = 0;
        OnlineCamera.TakeOvers = 0;
        OnlineCamera.Suspended = false;
        OnlineCamera.Settings.Enabled = true;
        StorySync.Init();
        StorySync.Reset();
    }

    static void KuroMirrorCases()
    {
        // T-264 #1: OnlineCamera hands back cam.Target to local.Transform when CameraPuppetController is active.
        Check("T-264: OnlineCamera hands back target when camera puppet becomes active", delegate {
            Network net = new Network();
            Bus hostBus = net.Add(1);
            Clock clock = new Clock { RealTime = 10f };
            TestSession session = new TestSession { Ready = true, LocalInGameplay = true };
            ResetTestWorld(hostBus, clock, session);

            SeinCharacter local = MakePlayer("seinCharacter", new Vector3(527f, 954f, 0f));
            Characters.Sein = local;
            Transform camTarget = new GameObject("OriCoop_CameraTarget").transform;
            Transform cinematic = new GameObject("cameraPuppet").transform;
            cinematic.position = new Vector3(535f, 991f, 0f);
            UI.Cameras.Current.Target = local.Transform;

            List<Puppet> remotes = new List<Puppet>();
            OnlineCamera.Apply(camTarget, local, remotes);
            Equal(true, OnlineCamera.Active);
            Equal(camTarget, UI.Cameras.Current.Target);

            // Boundary: Tween <= 0.01f or null CinematicPuppet keeps OnlineCamera active.
            CameraPuppetController puppet = UI.Cameras.Current.Controller.PuppetController;
            puppet.CinematicPuppet = cinematic;
            puppet.Tween = 0.01f;
            OnlineCamera.Apply(camTarget, local, remotes);
            Equal(true, OnlineCamera.Active);
            Equal(camTarget, UI.Cameras.Current.Target);

            // Cutscene activates camera puppet (Tween = 0.022f as in kuroMomentTreeDuplicate): must hand back.
            int handBacksBefore = OnlineCamera.HandBacks;
            puppet.Tween = 0.022f;
            OnlineCamera.Apply(camTarget, local, remotes);
            Equal(false, OnlineCamera.Active);
            Equal(local.Transform, UI.Cameras.Current.Target);
            Equal(handBacksBefore + 1, OnlineCamera.HandBacks);
            Equal(0f, OnlineCamera.ZoomExtra);
        });

        // T-264 #2: Mirroring a non-destructive cutscene releases EnemySync partner scene pins immediately.
        Check("T-264: StorySync mirror releases EnemySync partner scene pins when Ori is not destroyed", delegate {
            Network net = new Network();
            Bus hostBus = net.Add(1);
            Bus guestBus = net.Add(2);
            Clock clock = new Clock { RealTime = 10f };
            TestSession session = new TestSession { Ready = true, LocalInGameplay = true };
            ResetTestWorld(hostBus, clock, session);

            SeinCharacter local = MakePlayer("seinCharacter", new Vector3(522f, 916f, 0f));
            Characters.Sein = local;

            MoonGuid kuroSceneGuid = new MoonGuid(1296920162, 315935304, -638071029, 453411483);
            MoonGuid kuroSeqGuid = new MoonGuid(100, 200, 300, 400);
            GameObject sceneRootGo = new GameObject("kuroMomentTreeDuplicate");
            SceneRoot root = sceneRootGo.AddComponent(new SceneRoot { MetaData = new SceneMetaData { SceneMoonGuid = kuroSceneGuid } });
            GameObject seqGo = sceneRootGo.AddChild("actionSequence");
            ActionSequence seq = seqGo.AddComponent(new ActionSequence { MoonGuid = kuroSeqGuid });
            seqGo.AddComponent(new LockPlayerInputManualAction { ShouldLock = true });
            seq.Actions.Add(seqGo.GetComponent<LockPlayerInputManualAction>());

            // Simulate EnemySync pinning ginsoTreeWaterRisingEnd & ginsoTreeWaterRisingBackground around P2.
            SceneManagerScene ginsoEnd = new SceneManagerScene
            {
                MetaData = new RuntimeSceneMetaData { SceneMoonGuid = new MoonGuid(1, 2, 3, 4) },
                CurrentState = SceneManagerScene.State.Loaded,
                PreventUnloading = true
            };
            Core.Scenes.Manager.ActiveScenes.Add(ginsoEnd);
            EnemySync.KeptScenes = 4;

            // Guest starts kuroMomentTreeDuplicate; host receives StartMessage and mirrors it.
            guestBus.Send(50, true, w => StoryWire.WriteStart(w, new StoryStart
            {
                Token = 5,
                Kind = 0,
                Scene = kuroSceneGuid.ToByteArray(),
                Id = kuroSeqGuid.ToByteArray(),
                Path = "",
                State = "",
                X = 527.6f,
                Y = 954.6f,
                Z = 0f,
                Classified = true
            }));

            Equal(true, StorySync.StoryActive);
            Equal(1, StorySync.StartsMirrored);
            Equal(0, EnemySync.KeptScenes);
            Equal(false, ginsoEnd.PreventUnloading);
            if (EnemySync.ReleaseCalls < 1) throw new Exception("expected EnemySync.ReleasePartnerPins to be called");
        });

        // T-264 #3: Cancelled MasterTimelineSequence preload (kuroMomentTreeFallCutsceneDuplicate) recovers immediately.
        Check("T-264: MasterTimelineSequence cancelled preload recovers instead of waiting 44s", delegate {
            Network net = new Network();
            Bus hostBus = net.Add(1);
            Clock clock = new Clock { RealTime = 20f };
            TestSession session = new TestSession { Ready = true, LocalInGameplay = true };
            ResetTestWorld(hostBus, clock, session);

            MoonGuid fallSceneGuid = new MoonGuid(-172843866, 436504499, -1307662934, 1026713766);
            MasterTimelineSequence timeline = new GameObject("timeline").AddComponent(new MasterTimelineSequence());
            timeline.Playing = true;
            MasterTimelineSequence.SceneSettings fallSettings = new MasterTimelineSequence.SceneSettings
            {
                SceneMetaData = new SceneMetaData { SceneMoonGuid = fallSceneGuid },
                StartTime = 45.3f,
                Duration = 35f,
                PreloadTime = 44.8f
            };
            timeline.Scenes.Add(fallSettings);

            // Step A: timeline preloads kuroMomentTreeFallCutsceneDuplicate at t = 0.6s.
            timeline.SampleValue(0.6f, false);
            Equal(1, Core.Scenes.Manager.Preloaded.Count);
            Equal(SceneManagerScene.State.Loading, Core.Scenes.Manager.ActiveScenes[0].CurrentState);

            // Step B: Revive.Escape.LoadScenesHere runs MarkLoadingScenesAsCancel() while instant loading.
            Core.Scenes.Manager.ActiveScenes[0].CurrentState = SceneManagerScene.State.LoadingCancelled;

            MethodInfo samplePrefix = typeof(StorySync).GetNestedType("TimelinePreloadSync", BindingFlags.NonPublic) != null
                ? typeof(StorySync).GetNestedType("TimelinePreloadSync", BindingFlags.NonPublic).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)
                : null;
            if (samplePrefix == null) throw new Exception("TimelinePreloadSync.Prefix missing on StorySync");

            // While InstantLoadScenesController.IsLoading is true, wait for it to finish.
            InstantLoadScenesController.Instance.IsLoading = true;
            samplePrefix.Invoke(null, new object[] { timeline, 1.1f });
            Equal(true, timeline.PreloadedScenes.Contains(fallSettings));

            // Outside preload window (t = 0.2f <= 0.5f, or t = 45.3f >= StartTime), never re-preload.
            InstantLoadScenesController.Instance.IsLoading = false;
            samplePrefix.Invoke(null, new object[] { timeline, 0.2f });
            Equal(true, timeline.PreloadedScenes.Contains(fallSettings));
            samplePrefix.Invoke(null, new object[] { timeline, 45.3f });
            Equal(true, timeline.PreloadedScenes.Contains(fallSettings));

            FieldInfo retriesField = typeof(StorySync).GetField("TimelinePreloadRetries", BindingFlags.Static | BindingFlags.Public);
            int retriesBefore = retriesField != null ? (int)retriesField.GetValue(null) : 0;

            // Inside preload window after instant load completes: clears stale preload mark and re-preloads immediately.
            Time.realtimeSinceStartup = 21f;
            samplePrefix.Invoke(null, new object[] { timeline, 1.1f });
            Equal(false, timeline.PreloadedScenes.Contains(fallSettings));
            timeline.SampleValue(1.1f, false);
            Equal(true, timeline.PreloadedScenes.Contains(fallSettings));
            Equal(2, Core.Scenes.Manager.Preloaded.Count);
            Equal(SceneManagerScene.State.Loading, Core.Scenes.Manager.ActiveScenes[0].CurrentState);
            if (retriesField == null) throw new Exception("TimelinePreloadRetries field missing on StorySync");
            Equal(retriesBefore + 1, (int)retriesField.GetValue(null));

            // When scene is Loading or Loaded, SampleValue Prefix must leave m_preloadedScenes untouched.
            Time.realtimeSinceStartup = 21.05f;
            samplePrefix.Invoke(null, new object[] { timeline, 1.2f });
            Equal(true, timeline.PreloadedScenes.Contains(fallSettings));
            Equal(retriesBefore + 1, (int)retriesField.GetValue(null));

            // Boundary: cooldown (0.25s) and retry cap (8) stop runaway preload retries when scene stays LoadingCancelled.
            Core.Scenes.Manager.ActiveScenes[0].CurrentState = SceneManagerScene.State.LoadingCancelled;
            Time.realtimeSinceStartup = 21.10f; // 0.10s after 21f (< 0.25s cooldown): skipped
            samplePrefix.Invoke(null, new object[] { timeline, 1.3f });
            Equal(retriesBefore + 1, (int)retriesField.GetValue(null));
            for (int r = 0; r < 10; r++)
            {
                Time.realtimeSinceStartup += 0.30f;
                samplePrefix.Invoke(null, new object[] { timeline, 1.4f + r * 0.1f });
                timeline.PreloadedScenes.Add(fallSettings);
            }
            Equal(retriesBefore + 8, (int)retriesField.GetValue(null)); // capped at MaxPreloadRetries (8)

            // Boundary: CanBeLoaded=false never retries.
            MoonGuid badGuid = new MoonGuid(9, 9, 9, 9);
            Core.Scenes.Manager.AllScenes.Add(new RuntimeSceneMetaData { SceneMoonGuid = badGuid, CanBeLoaded = false });
            MasterTimelineSequence.SceneSettings badSettings = new MasterTimelineSequence.SceneSettings
            {
                SceneMetaData = new SceneMetaData { SceneMoonGuid = badGuid },
                StartTime = 50f,
                PreloadTime = 49f
            };
            timeline.Scenes.Add(badSettings);
            timeline.PreloadedScenes.Add(badSettings);
            Time.realtimeSinceStartup += 1f;
            samplePrefix.Invoke(null, new object[] { timeline, 2.0f });
            Equal(true, timeline.PreloadedScenes.Contains(badSettings));
            Equal(retriesBefore + 8, (int)retriesField.GetValue(null));
        });

        // T-264 #4: End-to-end mirror with active camera puppet keeps puppet active and releases pins + recovers preload.
        Check("T-264: Kuro mirror end-to-end activates camera puppet, hands back influence camera, and cleans up on end", delegate {
            Network net = new Network();
            Bus hostBus = net.Add(1);
            Bus guestBus = net.Add(2);
            Clock clock = new Clock { RealTime = 30f };
            TestSession session = new TestSession { Ready = true, LocalInGameplay = true };
            ResetTestWorld(hostBus, clock, session);

            SeinCharacter local = MakePlayer("seinCharacter", new Vector3(522f, 916f, 0f));
            Characters.Sein = local;
            Transform camTarget = new GameObject("OriCoop_CameraTarget").transform;
            Transform kuroCam = new GameObject("cameraPuppet").transform;
            kuroCam.position = new Vector3(535f, 991f, 0f);
            UI.Cameras.Current.Target = camTarget;
            List<Puppet> remotes = new List<Puppet>();
            OnlineCamera.Apply(camTarget, local, remotes);
            Equal(true, OnlineCamera.Active);

            MoonGuid kuroSceneGuid = new MoonGuid(1296920162, 315935304, -638071029, 453411483);
            MoonGuid kuroSeqGuid = new MoonGuid(101, 201, 301, 401);
            GameObject sceneRootGo = new GameObject("kuroMomentTreeDuplicate");
            sceneRootGo.AddComponent(new SceneRoot { MetaData = new SceneMetaData { SceneMoonGuid = kuroSceneGuid } });
            GameObject seqGo = sceneRootGo.AddChild("actionSequence");
            ActionSequence seq = seqGo.AddComponent(new ActionSequence { MoonGuid = kuroSeqGuid });
            seqGo.AddComponent(new LockPlayerInputManualAction { ShouldLock = true });
            seq.Actions.Add(seqGo.GetComponent<LockPlayerInputManualAction>());
            seq.OnPerform = delegate {
                UI.Cameras.Current.Controller.PuppetController.CinematicPuppet = kuroCam;
                UI.Cameras.Current.Controller.PuppetController.Tween = 0.022f;
                local.Active = false;
                local.gameObject.activeInHierarchy = false;
            };

            EnemySync.KeptScenes = 4;
            guestBus.Send(50, true, w => StoryWire.WriteStart(w, new StoryStart
            {
                Token = 7, Kind = 0, Scene = kuroSceneGuid.ToByteArray(), Id = kuroSeqGuid.ToByteArray(),
                Path = "", State = "", X = 527.6f, Y = 954.6f, Z = 0f, Classified = true
            }));

            Equal(true, StorySync.StoryActive);
            Equal(0, EnemySync.KeptScenes);
            Equal(kuroCam, UI.Cameras.Current.Controller.PuppetController.CinematicPuppet);

            // Even if local Ori remained activeInHierarchy during camera puppet takeover, OnlineCamera hands back.
            local.gameObject.activeInHierarchy = true;
            OnlineCamera.Apply(camTarget, local, remotes);
            Equal(false, OnlineCamera.Active);
            Equal(local.Transform, UI.Cameras.Current.Target);

            // When story ends, CleanupNative restores puppet and StoryActive becomes false.
            seq.IsRunning = false;
            guestBus.Send(51, true, w => StoryWire.WriteToken(w, 7));
            Equal(false, StorySync.StoryActive);
            Equal((Transform)null, UI.Cameras.Current.Controller.PuppetController.CinematicPuppet);
            Equal(0f, UI.Cameras.Current.Controller.PuppetController.Tween);
        });
    }
}
