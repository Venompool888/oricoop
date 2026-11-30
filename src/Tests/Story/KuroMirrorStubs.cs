#pragma warning disable 0169, 0649, 0414
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Game;
using HarmonyLib;
using OriCoop.Seams;
using OriCoop.Story;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        int m_instanceId;
        static int s_nextId = 1;
        public Object() { m_instanceId = s_nextId++; }
        public int GetInstanceID() { return m_instanceId; }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !ReferenceEquals(a, b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return m_instanceId; }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            List<T> list = new List<T>();
            foreach (Object o in Resources.All) if (o is T) list.Add((T)o);
            return list.ToArray();
        }
    }

    public static class Resources
    {
        public static readonly List<Object> All = new List<Object>();
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        {
            List<T> list = new List<T>();
            foreach (Object o in All) if (o is T) list.Add((T)o);
            return list.ToArray();
        }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : Component { return gameObject != null ? gameObject.GetComponent<T>() : null; }
        public T GetComponentInParent<T>() where T : Component { return gameObject != null ? gameObject.GetComponentInParent<T>() : null; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        { return gameObject != null ? gameObject.GetComponentsInChildren<T>(includeInactive) : new T[0]; }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> Children = new List<Transform>();
        public Vector3 position;
        public int childCount { get { return Children.Count; } }
        public Transform GetChild(int index) { return Children[index]; }
        public bool IsChildOf(Transform other)
        {
            for (Transform t = this; t != null; t = t.parent) if (t == other) return true;
            return false;
        }
    }

    public class GameObject : Object
    {
        public bool activeSelf = true;
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        public readonly List<Component> Components = new List<Component>();

        public GameObject(string n = "")
        {
            name = n;
            transform.gameObject = this;
        }

        public void SetActive(bool value) { activeSelf = value; activeInHierarchy = value; }

        public T AddComponent<T>(T c) where T : Component
        {
            c.gameObject = this;
            Components.Add(c);
            if (!Resources.All.Contains(c)) Resources.All.Add(c);
            return c;
        }

        public GameObject AddChild(string childName = "")
        {
            GameObject child = new GameObject(childName);
            child.transform.parent = transform;
            transform.Children.Add(child.transform);
            return child;
        }

        public T GetComponent<T>() where T : Component
        {
            foreach (Component c in Components) if (c is T) return (T)c;
            return null;
        }

        public T GetComponentInParent<T>() where T : Component
        {
            for (Transform t = transform; t != null; t = t.parent)
                if (t.gameObject != null)
                    foreach (Component c in t.gameObject.Components)
                        if (c is T) return (T)c;
            return null;
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> list = new List<T>();
            Collect(this, includeInactive, list);
            return list.ToArray();
        }

        static void Collect<T>(GameObject go, bool includeInactive, List<T> list) where T : Component
        {
            if (go == null || (!includeInactive && !go.activeInHierarchy)) return;
            foreach (Component c in go.Components) if (c is T) list.Add((T)c);
            foreach (Transform ch in go.transform.Children) Collect(ch.gameObject, includeInactive, list);
        }
    }

    public class Renderer : Component { public bool enabled = true; }
    public class Collider : Component { }
    public class Camera : Component { public float fieldOfView = 60f; public float aspect = 16f / 9f; }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3();
        public static readonly Vector3 right = new Vector3 { x = 1f };
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static float Distance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
    }

    public static class Mathf
    {
        public const float Deg2Rad = (float)(Math.PI / 180.0);
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Tan(float f) { return (float)Math.Tan(f); }
    }

    public static class Time
    {
        public static float realtimeSinceStartup;
        public static float unscaledDeltaTime = 1f / 60f;
        public static int frameCount;
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type t, string m) { }
        public HarmonyPatch(Type t, string m, Type[] args) { }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int p) { } }
    public static class Priority { public const int First = 800; }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name)
        { return t == null ? null : t.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type t, string name)
        { return t == null ? null : t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo PropertySetter(Type t, string name)
        {
            PropertyInfo p = t == null ? null : t.GetProperty(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null ? p.GetSetMethod(true) : null;
        }
    }
}

public sealed class MoonGuid : IEquatable<MoonGuid>
{
    public static readonly MoonGuid Empty = new MoonGuid(0, 0, 0, 0);
    public int A, B, C, D;
    public MoonGuid(int a, int b, int c, int d) { A = a; B = b; C = c; D = d; }
    public MoonGuid(MoonGuid other) { if (other != null) { A = other.A; B = other.B; C = other.C; D = other.D; } }
    public MoonGuid(BinaryReader r) { A = r.ReadInt32(); B = r.ReadInt32(); C = r.ReadInt32(); D = r.ReadInt32(); }
    public byte[] ToByteArray()
    {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        { w.Write(A); w.Write(B); w.Write(C); w.Write(D); return ms.ToArray(); }
    }
    public bool Equals(MoonGuid other) { return other != null && A == other.A && B == other.B && C == other.C && D == other.D; }
    public override bool Equals(object obj) { return Equals(obj as MoonGuid); }
    public override int GetHashCode() { return A ^ (B * 397) ^ (C * 17) ^ (D * 31); }
    public static bool operator ==(MoonGuid x, MoonGuid y) { return ReferenceEquals(x, y) || (!ReferenceEquals(x, null) && x.Equals(y)); }
    public static bool operator !=(MoonGuid x, MoonGuid y) { return !(x == y); }
    public override string ToString() { return A + " " + B + " " + C + " " + D; }
}

public interface IContext { }
public interface ICharacter { }
public class Archive { public bool Reading; }
public class ActionMethod : Behaviour { }
public class PerformingAction : ActionMethod
{
    public bool IsPerforming;
    public virtual void Perform(IContext context) { IsPerforming = true; }
    public virtual void Stop() { IsPerforming = false; }
}

public class ActionSequence : PerformingAction
{
    public MoonGuid MoonGuid = MoonGuid.Empty;
    public List<ActionMethod> Actions = new List<ActionMethod>();
    public bool IsRunning;
    public int Index;
    public Action<ActionSequence> OnPerform;
    public override void Perform(IContext context)
    {
        IsRunning = true; IsPerforming = true;
        if (OnPerform != null) OnPerform(this);
    }
    public override void Stop() { IsRunning = false; IsPerforming = false; }
}
public class ActionSequenceSerializer : Component { }

public class PerformActionAction : ActionMethod { public ActionMethod SequenceToRun; }
public class RunActionOnce : ActionMethod { public ActionMethod Action; }
public class StopActionAction : ActionMethod { }
public class StopTimedActionSequenceAction : ActionMethod { }
public class LockPlayerInputAction : PerformingAction { public void StopCoroutine(string name) { } }
public class LockPlayerInputManualAction : ActionMethod { public bool ShouldLock; }
public class LockMovementAction : ActionMethod { public bool ShouldLock; }
public class LetterboxAction : ActionMethod { public bool ShowLetterboxes; }
public class CutsceneState : Behaviour { public virtual void OnExit() { } }
public class NormalBackwardsCutsceneState : CutsceneState { }
public class MovingCutsceneState : CutsceneState { }
public class PlayAnimationCutsceneState : CutsceneState { }
public class CutsceneController : Behaviour
{
    public CutsceneState CurrentState;
    public void ChangeState(CutsceneState state) { CurrentState = state; }
}
public class ChangeCutsceneStateAction : ActionMethod { public CutsceneState State; public CutsceneController Cutscene; }
public class PauseGameAction : PerformingAction { public bool SuspendPlayer; public bool ShowLetterbox; }
public class SetCameraTargetAction : ActionMethod { public Transform Target; }
public class MoveCameraAction : ActionMethod { }
public class MoveCameraHereAction : ActionMethod { }
public class ReturnToTitleScreenAction : ActionMethod { }
public class AnimatorDriver { public bool IsPlaying; public float Speed; public float CurrentTime; }
public class BaseAnimator : Behaviour
{
    public bool IsSuspended;
    public AnimatorDriver AnimatorDriver = new AnimatorDriver();
}
public class GameplayToCinematicAnimator : BaseAnimator { }
public class BaseAnimatorAction : ActionMethod { public BaseAnimator[] Animators; public GameObject Target; }
public class SceneMetaData
{
    public MoonGuid SceneMoonGuid = MoonGuid.Empty;
    public bool CanBeLoaded { get { return true; } }
}
public class RuntimeSceneMetaData
{
    public MoonGuid SceneMoonGuid = MoonGuid.Empty;
    public bool CanBeLoaded { get; set; }
    public RuntimeSceneMetaData() { CanBeLoaded = true; }
}
public class SceneManagerScene
{
    public enum State { Disabling = 0, Disabled = 1, Loading = 2, LoadingCancelled = 3, Loaded = 4 }
    public RuntimeSceneMetaData MetaData;
    public SceneRoot SceneRoot;
    public State CurrentState;
    public bool PreventUnloading;
}
public class SaveSceneManager { public object IdToSaveSerialize(MoonGuid id) { return null; } }
public class SceneRoot : Component
{
    public SceneMetaData MetaData;
    public SaveSceneManager SaveSceneManager;
}
public class ScenesManager
{
    public readonly List<SceneManagerScene> ActiveScenes = new List<SceneManagerScene>();
    public readonly List<RuntimeSceneMetaData> AllScenes = new List<RuntimeSceneMetaData>();
    public bool AutoLoadingUnloading = true;
    public readonly List<SceneMetaData> Preloaded = new List<SceneMetaData>();
    public void AdditivelyLoadScenesInsideRect(Rect r, bool a, bool b, bool c) { }
    public void PreloadScene(SceneMetaData meta)
    {
        Preloaded.Add(meta);
        if (meta == null) return;
        foreach (SceneManagerScene s in ActiveScenes)
        {
            if (s.MetaData != null && s.MetaData.SceneMoonGuid == meta.SceneMoonGuid)
            {
                if (s.CurrentState == SceneManagerScene.State.LoadingCancelled) s.CurrentState = SceneManagerScene.State.Loading;
                s.PreventUnloading = true;
                return;
            }
        }
        ActiveScenes.Add(new SceneManagerScene
        {
            MetaData = new RuntimeSceneMetaData { SceneMoonGuid = meta.SceneMoonGuid },
            CurrentState = SceneManagerScene.State.Loading,
            PreventUnloading = true
        });
    }
    public RuntimeSceneMetaData FindRuntimeSceneMetaData(MoonGuid guid)
    {
        foreach (RuntimeSceneMetaData r in AllScenes) if (r != null && r.SceneMoonGuid == guid) return r;
        foreach (SceneManagerScene s in ActiveScenes) if (s.MetaData != null && s.MetaData.SceneMoonGuid == guid) return s.MetaData;
        return null;
    }
}
public class MasterTimelineSequence : BaseAnimator
{
    public class SceneSettings
    {
        public SceneMetaData SceneMetaData;
        public float StartTime;
        public float Duration;
        public float CrossfadeDuration;
        public float PreloadTime;
    }
    public List<SceneSettings> Scenes = new List<SceneSettings>();
    public bool IsLooping { get { return false; } }
    public float Duration = 81f;
    bool m_playing;
    HashSet<SceneSettings> m_preloadedScenes = new HashSet<SceneSettings>();
    public bool Playing { get { return m_playing; } set { m_playing = value; } }
    public HashSet<SceneSettings> PreloadedScenes { get { return m_preloadedScenes; } }
    public void SampleValue(float value, bool forceSample)
    {
        foreach (SceneSettings s in Scenes)
        {
            if (m_preloadedScenes.Contains(s)) continue;
            if (s.StartTime - s.PreloadTime < value && value < s.StartTime)
            {
                m_preloadedScenes.Add(s);
                if (Core.Scenes.Manager != null) Core.Scenes.Manager.PreloadScene(s.SceneMetaData);
                break;
            }
        }
    }
}
public class InstantLoadScenesController
{
    public static InstantLoadScenesController Instance;
    public bool IsLoading { get; set; }
}
public class GoToSceneController
{
    public static GoToSceneController Instance;
    bool m_useAfterSceneLoad;
    public void SetTrip(bool v) { m_useAfterSceneLoad = v; }
}
public static class Core
{
    public static class Scenes { public static ScenesManager Manager; }
}
public class MessageBox : Component { public void HideMessageScreen() { } }
public class ShowStoryTextAction : PerformingAction { MessageBox m_messageBox; }
public class MenuScreenManager : Component { }
public class MenuScreen : Component { }
public class CleverMenuItem : Component { }
public class SavePedestal : Component { public ActionMethod OnOpenedAction; }
public class GetAbilityPedestal : Component
{
    public enum States { Inactive, Completed }
    public States CurrentState;
    public ActionMethod ActivatePedestalSequence;
}
public class TriggerByString : Component
{
    public class TriggerData { public string String; }
    public TriggerData Data;
    public ActionMethod ActionToRun;
    public static void Deregister(string s) { }
}
public class CutsceneTrigger : Component { }
public class SkipCutsceneController
{
    public static SkipCutsceneController Instance;
    public bool SkippingAvailable;
    public void SkipCutscene() { }
}
public class LoadSceneAction : ActionMethod { }
public class RegisterStringTriggerAction : ActionMethod { public string String; }
public class RegisterSkipCutsceneAction : ActionMethod { }
public class WatchCutsceneAction : ActionMethod { }
public class ActivateAction : PerformingAction { public GameObject Target; }

public class CameraPuppetController
{
    public Transform CinematicPuppet;
    public Transform GameplayPuppet;
    public float Tween;
    public float WideScreenHorizontalPanStrength, WideScreenVerticalPanStrength, WideScreenZoomStrength;
}
public class CameraController { public CameraPuppetController PuppetController; }
public class CameraOffsetController { public Vector3 Offset = new Vector3(0f, 0f, -20f); }
public class GameplayCamera
{
    public enum MotionType { Chase, Move }
    public Transform Target;
    public Camera Camera = new Camera();
    public CameraController Controller = new CameraController();
    public CameraOffsetController OffsetController = new CameraOffsetController();
    public MotionType Motion = MotionType.Chase;
    public bool IsSuspended;
    public void ChangeTargetToCurrentCharacter() { Target = Game.Characters.Sein != null ? Game.Characters.Sein.Transform : null; }
}
public class CutsceneComponent { public bool Active; public void Exit() { Active = false; } }
public class SeinController
{
    public bool LockMovementInput;
    public bool IgnoreControllerInput;
    public bool IsPlayingAnimation;
}
public class GravityBehaviour { public bool Active = true; }
public class PlatformMovementData { public bool UseCenterRayForGroundAngle; }
public class PlatformBehaviourData
{
    public GravityBehaviour Gravity = new GravityBehaviour();
    public PlatformMovementData PlatformMovement = new PlatformMovementData();
}
public class SeinCharacter : Component, ICharacter
{
    public Transform Transform { get { return transform; } }
    public Vector3 Position { get { return transform.position; } }
    public bool Active = true;
    public Vector3 Speed;
    public CutsceneComponent CutsceneBlocked = new CutsceneComponent();
    public CutsceneComponent CutsceneMovement = new CutsceneComponent();
    public SeinController Controller = new SeinController();
    public PlatformBehaviourData PlatformBehaviour = new PlatformBehaviourData();
}
public class Ori : Component
{
    public enum State { Hovering, MoveToPosition, MoveAlongCurve }
    public State CurrentState = State.Hovering;
    public void BackToPlayerController() { CurrentState = State.Hovering; }
}
public class FaderB
{
    public enum State { Invisible, FadeToBlack, FadeStay, FadeFromBlack }
    public State CurrentState;
    public void FadeOut(float d) { CurrentState = State.FadeFromBlack; }
}
public class SeinUIData { public bool ShowUI = true; }
public static class Letterbox { public static bool ShowLetterboxes; }
public class GameController
{
    public static GameController Instance;
    public bool LockInput, LockInputByAction, IsLoadingGame, GameplaySuspended, InputLocked, GameplaySuspendedForUI, IsSuspended;
}

namespace Game
{
    public static class UI
    {
        public static SeinUIData SeinUI = new SeinUIData();
        public static class Cameras { public static GameplayCamera Current; }
        public static FaderB Fader = new FaderB();
    }
    public static class Characters
    {
        public static SeinCharacter Sein;
        public static global::Ori Ori;
        public static ICharacter Current;
    }
}

namespace OriCoop
{
    public static partial class StorySync
    {
        static readonly object skipControl;
        static bool HostControlsEnabled { get { return false; } }
        static bool CurrentSkip(object control) { return false; }
        static bool Belongs(object control, Story story) { return false; }
        static void InitControls() { }
        static void ResetControls() { }
        static void TickControls() { }
        static bool ControlledSkip(out bool allowed) { allowed = true; return false; }
        static void WatchBox(ShowStoryTextAction action) { }
        static void CloseBox(ShowStoryTextAction action) { }
    }

    public static class CoopCamera { public static float Extra; }
    public sealed class Puppet { public SeinCharacter Sein; }
    public static class Players { public static int LocalSeat = 1; }
    public static class SharedPrologue { public static bool OwnsInput; }
    public static class TestHarness { public static bool Enabled; }
    public static class SubsystemGuard { public static void Run(string name, Action a) { if (a != null) a(); } }
    public static class CutsceneAnimSync { public static void Init() { } public static void Tick() { } }
    public static class CutsceneRespawn { public static void Tick() { } }
    public static class ForcedSync { public static void Init() { } public static void Tick() { } public static void StoryStarted() { } }

    public static class EnemySync
    {
        public static int KeptScenes;
        public static int ReleaseCalls;
        public static void ReleasePartnerPins()
        {
            ReleaseCalls++;
            KeptScenes = 0;
            if (Core.Scenes.Manager != null)
                foreach (SceneManagerScene s in Core.Scenes.Manager.ActiveScenes)
                    s.PreventUnloading = false;
        }
    }

    public static class CutsceneGuard
    {
        public static bool PedestalWindow;
        public static bool Off;
        public static CameraPuppetController CameraPuppet()
        { return Game.UI.Cameras.Current != null && Game.UI.Cameras.Current.Controller != null ? Game.UI.Cameras.Current.Controller.PuppetController : null; }
        public static void Init() { }
        public static void Tick() { }
        public static void Log(string msg) { }
        public static void SnapSpirit(string why) { }
    }

    public static class Revive
    {
        public sealed class Downed { }
        public static bool AnyDowned;
        public static bool IsDowned(SeinCharacter s) { return false; }
        public static Downed[] LocalStoryDowns() { return null; }
        internal static StoryRecovery StorySurvivors() { return null; }
        internal static void FinishStory(Downed[] down, StoryRecovery r) { }
    }

    public static class NetPlay
    {
        public struct Frame
        {
            public uint Tick;
            public Vector3 Vel, Pos;
            public sbyte LX, LY;
            public byte Flags;
        }
    }

    namespace Story
    {
        internal sealed class GameStoryHost : IStoryHost
        {
            public static void InitIntroNetwork() { }
            public static MoonGuid ReadGuid(byte[] bytes) { return new MoonGuid(new BinaryReader(new MemoryStream(bytes))); }
            public SeinCharacter P1 { get { return Game.Characters.Sein; } }
            public SeinCharacter P2 { get { return null; } }
            public bool Inside { get { return false; } }
            public int LocalSeat { get { return Players.LocalSeat; } }
            public bool IsPuppet(SeinCharacter sein) { return false; }
            public bool IsPuppetComponent(Component component) { return false; }
            public bool WorldApplying { get { return false; } }
            public object FindAny(MoonGuid id) { return null; }
            public void MarkCollected(MoonGuid id) { }
            public void MarkPedestal(MoonGuid id) { }
            public void Rebroadcast(BinaryReader reader) { }
            public bool NewestRemoteFrame(int seat, uint tick) { return false; }
            public void PositionChanged() { }
            public void Teleport(SeinCharacter sein, Vector3 position) { if (sein != null) sein.transform.position = position; }
            public void Trace(string subsystem, string name, params object[] values) { }
            public void PatchPickupShortcut(MethodInfo original) { }
            public bool IsPluginCameraTarget(Transform target) { return false; }
            public bool IntroAuthority { get { return false; } }
            public bool IntroPlaying { get { return false; } }
            public bool IntroP1Free { get { return true; } }
            public bool IntroAtTitle { get { return false; } }
            public StoryPoint IntroP1Position { get { return new StoryPoint(); } }
            public int[] IntroSeats { get { return new int[0]; } }
            public int[] IntroSessionSeats { get { return null; } }
            public bool CanPlaceIntroSeat(int seat) { return false; }
            public IntroState RemoteIntro { get { return null; } }
            public bool IntroHostSession { get { return false; } }
            public bool TryIntroGround(StoryPoint candidate, out StoryPoint spot) { spot = candidate; return false; }
            public void SetIntroHeld(int seat, bool held) { }
            public void PlaceIntroSeat(int seat, StoryPoint position) { }
            public void PublishIntro(IntroState state) { }
        }
    }
}
