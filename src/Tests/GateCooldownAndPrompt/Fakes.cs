using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 up = new Vector3(0f, 1f, 0f);
        public static readonly Vector3 down = new Vector3(0f, -1f, 0f);
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator *(Vector3 a, float s) { return new Vector3(a.x * s, a.y * s, a.z * s); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is Vector3 && this == (Vector3)obj; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
        public override string ToString() { return "(" + x + "," + y + "," + z + ")"; }
    }

    public struct Quaternion
    {
        public static readonly Quaternion identity = new Quaternion();
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public static implicit operator Color32(Color c)
        {
            return new Color32 {
                r = (byte)(Mathf.Clamp01(c.r) * 255f),
                g = (byte)(Mathf.Clamp01(c.g) * 255f),
                b = (byte)(Mathf.Clamp01(c.b) * 255f),
                a = (byte)(Mathf.Clamp01(c.a) * 255f),
            };
        }
    }

    public struct Rect
    {
        public float xMin, yMin, xMax, yMax;
        public Rect(float x, float y, float w, float h) { xMin = x; yMin = y; xMax = x + w; yMax = y + h; }
        public float width { get { return xMax - xMin; } }
        public float height { get { return yMax - yMin; } }
        public Vector2 center { get { return new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f); } }
        public bool Contains(Vector2 p) { return p.x >= xMin && p.x <= xMax && p.y >= yMin && p.y <= yMax; }
    }

    public struct Bounds
    {
        public Vector3 center, size;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; this.size = size; }
        public Vector3 min { get { return center - size * 0.5f; } }
        public Vector3 max { get { return center + size * 0.5f; } }
    }

    public struct RaycastHit { public Vector3 point; }
    public enum QueryTriggerInteraction { Ignore }
    public enum HideFlags { HideAndDontSave }
    public enum TextAnchor { LowerCenter }
    public enum TextAlignment { Center }
    public enum FontStyle { Bold }
    public enum KeyCode { E, C }

    public static class Mathf
    {
        public static float Abs(float v) { return v < 0f ? -v : v; }
        public static float Clamp(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
        public static float Clamp01(float v) { return Clamp(v, 0f, 1f); }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static int FloorToInt(float v) { return (int)Math.Floor(v); }
        public static int CeilToInt(float v) { return (int)Math.Ceiling(v); }
        public static float Round(float v) { return (float)Math.Round(v); }
        public static float Sin(float v) { return (float)Math.Sin(v); }
        public static float Cos(float v) { return (float)Math.Cos(v); }
        public const float PI = (float)Math.PI;
    }

    public static class Time
    {
        public static float realtimeSinceStartup;
        public static float deltaTime = 0.016f;
        public static float time;
    }

    public class Object
    {
        public string name;
        public HideFlags hideFlags;
        public int InstanceId = ++s_nextId;
        static int s_nextId;
        public int GetInstanceID() { return InstanceId; }
        public static void DontDestroyOnLoad(Object o) { }
        public static void Destroy(Object o) { }
    }

    public class GameObject : Object
    {
        public static readonly List<GameObject> All = new List<GameObject>();
        public readonly Transform transform;
        public bool activeSelf = true;
        public bool activeInHierarchy = true;
        public int layer;
        readonly List<object> m_components = new List<object>();

        public GameObject(string n) { name = n; transform = new Transform { gameObject = this }; All.Add(this); }
        public GameObject() : this("GameObject") { }
        public static GameObject Find(string n)
        {
            for (int i = All.Count - 1; i >= 0; i--) if (All[i].name == n && All[i].activeInHierarchy) return All[i];
            return null;
        }
        public void SetActive(bool v) { activeSelf = v; activeInHierarchy = v; }
        public T AddComponent<T>() where T : Component, new()
        {
            T c = new T();
            c.gameObject = this;
            c.transform = transform;
            m_components.Add(c);
            if (typeof(T) == typeof(TextMesh) && GetComponent<MeshRenderer>() == null) AddComponent<MeshRenderer>();
            return c;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (object o in m_components) if (o is T) return (T)o;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : class { return GetComponent<T>(); }
    }

    public class Transform
    {
        public GameObject gameObject;
        public string name { get { return gameObject != null ? gameObject.name : ""; } }
        public Transform parent;
        public Vector3 position, localPosition, localScale = new Vector3(1f, 1f, 1f);
        public Quaternion rotation;
        public Vector3 lossyScale { get { return new Vector3(1f, 1f, 1f); } }
        public void SetParent(Transform p, bool worldPositionStays) { parent = p; }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled { get { return enabled && (gameObject == null || gameObject.activeInHierarchy); } }
    }

    public class Collider : Component { public Bounds bounds; }
    public class Rigidbody : Component { public Vector3 velocity; }

    public class Shader : Object { public static Shader Find(string name) { return new Shader(); } }

    public class Material : Object
    {
        public Shader shader;
        public int renderQueue;
        public Material(Shader s) { shader = s; }
        public Material(Material m) { shader = m.shader; }
        public bool HasProperty(string p) { return false; }
        public void SetColor(string p, Color c) { }
        public void CopyPropertiesFromMaterial(Material m) { }
    }

    public class Font : Object { public Material material = new Material(new Shader()); }

    public class Renderer : Component
    {
        public Material sharedMaterial;
        public int sortingOrder;
        public bool isVisible = true;
        public Bounds bounds;
    }

    public class MeshRenderer : Renderer { }

    public class Mesh : Object
    {
        public Vector3[] vertices;
        public Color[] colors;
        public int[] triangles;
        public void MarkDynamic() { }
        public void Clear() { }
        public void RecalculateBounds() { }
    }

    public class MeshFilter : Component { public Mesh sharedMesh; }

    public class TextMesh : Component
    {
        public Font font;
        public int fontSize;
        public float characterSize;
        public TextAnchor anchor;
        public TextAlignment alignment;
        public FontStyle fontStyle;
        public string text;
        public Color color;
    }

    public class Camera : Component
    {
        public bool orthographic = true;
        public float orthographicSize = 7.5f;
        public int cullingMask = 1 << 8;
        public Vector3 Center = new Vector3(10f, 2f, 0f);
        public float WorldWidth = 26.67f;
        public float WorldHeight = 15f;

        public Vector3 WorldToViewportPoint(Vector3 w)
        {
            return new Vector3((w.x - Center.x) / WorldWidth + 0.5f, (w.y - Center.y) / WorldHeight + 0.5f, 8f);
        }

        public Vector3 ViewportToWorldPoint(Vector3 vp)
        {
            return new Vector3((vp.x - 0.5f) * WorldWidth + Center.x, (vp.y - 0.5f) * WorldHeight + Center.y, vp.z);
        }
    }

    public static class Physics
    {
        public static bool Raycast(Vector3 o, Vector3 d, out RaycastHit hit, float dist, int mask, QueryTriggerInteraction q)
        {
            hit = new RaycastHit();
            return false;
        }
    }

    public static class Resources
    {
        public static readonly List<Object> All = new List<Object>();
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        {
            List<T> found = new List<T>();
            foreach (Object o in All) if (o is T) found.Add((T)o);
            return found.ToArray();
        }
        public static T GetBuiltinResource<T>(string name) where T : Object { return null; }
    }
}

namespace HarmonyLib
{
    public enum Priority { Last = 0 }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type t, string m) { }
        public HarmonyPatch(Type t, string m, Type[] args) { }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public class HarmonyPriority : Attribute { public HarmonyPriority(Priority p) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); }
    }
}

namespace CatlikeCoding.TextBox
{
    public enum HorizontalAnchorMode { Center }
    public enum VerticalAnchorMode { Bottom }
    public enum AlignmentMode { Center }
    public class TextRenderer { public T GetComponent<T>() where T : class { return null; } }
    public class TextBox
    {
        public HorizontalAnchorMode horizontalAnchor;
        public VerticalAnchorMode verticalAnchor;
        public AlignmentMode alignment;
        public UnityEngine.Color color;
        public TextRenderer[] textRenderers;
        public void RenderText() { }
    }
}

namespace Core
{
    public static class Input
    {
        public class InputButtonProcessor { public bool IsPressed, WasPressed; }
        public static InputButtonProcessor SoulFlame = new InputButtonProcessor();
        public static InputButtonProcessor Start = new InputButtonProcessor();
        public static InputButtonProcessor Bash = new InputButtonProcessor();
        public static InputButtonProcessor Left = new InputButtonProcessor();
        public static InputButtonProcessor Right = new InputButtonProcessor();
        public static InputButtonProcessor Up = new InputButtonProcessor();
        public static InputButtonProcessor Down = new InputButtonProcessor();
        public static InputButtonProcessor Jump = new InputButtonProcessor();
        public static InputButtonProcessor SpiritFlame = new InputButtonProcessor();
        public static InputButtonProcessor ChargeJump = new InputButtonProcessor();
        public static InputButtonProcessor Glide = new InputButtonProcessor();
        public static InputButtonProcessor Grab = new InputButtonProcessor();
        public static InputButtonProcessor LeftShoulder = new InputButtonProcessor();
        public static InputButtonProcessor RightShoulder = new InputButtonProcessor();
        public static float Horizontal, Vertical, HorizontalAnalogLeft, VerticalAnalogLeft;
        public static int HorizontalDigiPad, VerticalDigiPad;
    }

    public static class Scenes
    {
        public class ScenesManager
        {
            public readonly List<SceneManagerScene> ActiveScenes = new List<SceneManagerScene>();
        }
        public static ScenesManager Manager = new ScenesManager();
    }
}

public class SceneMetaData
{
    public bool DependantScene;
    public bool IsInsideSceneBounds(UnityEngine.Vector3 p) { return true; }
}

public class SceneManagerScene
{
    public SceneRoot SceneRoot;
    public bool IsVisible = true;
    public SceneMetaData MetaData = new SceneMetaData();
}

public class SceneRoot : UnityEngine.Component
{
    public static SceneRoot FindFromTransform(UnityEngine.Transform t) { return null; }
    public void Unload() { }
}

public static class MoonInput { public static bool GetKey(UnityEngine.KeyCode k) { return false; } }

public class MessageBox
{
    public CatlikeCoding.TextBox.TextBox TextBox = new CatlikeCoding.TextBox.TextBox();
}

public class MessageControllerB { public UnityEngine.GameObject HintMessage; }

public class SeinUI
{
    public UnityEngine.GameObject UI = new UnityEngine.GameObject("SeinUI");
    public float m_lastOpacity = 1f;
}

namespace Game
{
    public static class Characters
    {
        public static SeinCharacter Current;
        public static SeinCharacter Sein;
    }

    public static class UI
    {
        public class CamHolder { public UnityEngine.Camera Camera; }
        public class CamerasSystem
        {
            public CamHolder GUICamera = new CamHolder { Camera = new UnityEngine.Camera() };
        }
        public static CamHolder CamerasCurrent = new CamHolder { Camera = new UnityEngine.Camera() };
        public static class Cameras
        {
            public static CamHolder Current { get { return CamerasCurrent; } }
            public static CamerasSystem System = new CamerasSystem();
        }
        public static bool MainMenuVisible;
        public static SeinUI SeinUI = new SeinUI();
        public static MessageControllerB MessageController = new MessageControllerB();
    }
}

public class SeinHealth { public float Amount = 12f; }
public class SeinMortality { public SeinHealth Health = new SeinHealth(); }
public class PlatformMovement : UnityEngine.Component
{
    public bool IsSuspended;
    public UnityEngine.Vector3 Position;
    public void FixedUpdate() { }
}
public class PlatformingMovement : PlatformMovement { }
public class PlatformMovementRigidbodyMoonCharacterControllerPenetrate : PlatformMovement { }
public class SeinPlatformBehaviour { public PlatformMovement PlatformMovement = new PlatformMovement(); }
public class SeinController { public SeinCharacter Sein; public bool InputLocked { get { return false; } } }
public class SeinDamageReciever { public SeinCharacter Sein; public void OnRecieveDamage() { } }

public class SeinCharacter
{
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject("Sein");
    public UnityEngine.GameObject GameObject { get { return gameObject; } }
    public UnityEngine.Vector3 Position
    {
        get { return PlatformBehaviour.PlatformMovement.Position; }
        set { PlatformBehaviour.PlatformMovement.Position = value; }
    }
    public UnityEngine.Vector3 Speed;
    public bool IsOnGround = true;
    public SeinMortality Mortality = new SeinMortality();
    public SeinPlatformBehaviour PlatformBehaviour = new SeinPlatformBehaviour();
}

public class TriggerCondition { public bool Validate(object ctx) { return true; } }
public class ActionWithDuration { public bool IsPerforming; }
public class ActionSequence : ActionWithDuration { public bool IsRunning; public int Index; }
public class ButtonPressedCondition { }

public class Trigger : UnityEngine.Behaviour
{
    public bool Active = true;
    public bool TriggerOnce;
    public bool DontTriggerWhileRunning;
    public object ActionToRun;
    public TriggerCondition Condition;
    public IEnumerator ProcessTrigger() { yield break; }
    public void DoTrigger(bool check) { }
}

public class PlayerCollisionTrigger : Trigger { }
public class PlayerCollisionStayTrigger : Trigger { }
public class CutsceneState { }
public class Cutscene { public void ChangeState(CutsceneState s) { } }
public class CutsceneTrigger : UnityEngine.Behaviour
{
    public bool m_wasTriggered;
    public Cutscene Cutscene = new Cutscene();
    public CutsceneState State = new CutsceneState();
    public void OnTriggerEnter(UnityEngine.Collider c) { }
}

public static class Utility
{
    public static UnityEngine.Bounds BoundsFromTransform(UnityEngine.Transform t)
    {
        return new UnityEngine.Bounds(t.position, new UnityEngine.Vector3(2f, 2f, 0f));
    }
    public static UnityEngine.Rect RectFromBounds(UnityEngine.Bounds b)
    {
        return new UnityEngine.Rect(b.min.x, b.min.y, b.size.x, b.size.y);
    }
}

public static class ButtonIconUtility
{
    public static string GetButtonString(Core.Input.InputButtonProcessor b)
    {
        return b == Core.Input.Bash ? "<icon>Y</>" : "<icon>B</>";
    }
}

public class PlayerInput
{
    public static readonly PlayerInput Instance = new PlayerInput();
    public Core.Input.InputButtonProcessor Bash { get { return Core.Input.Bash; } }
    public Core.Input.InputButtonProcessor SoulFlame { get { return Core.Input.SoulFlame; } }
    public void FixedUpdate() { }
}

namespace OriCoop
{
    namespace Ui
    {
        public static class OsFonts
        {
            static readonly UnityEngine.Font s_font = new UnityEngine.Font();
            public static UnityEngine.Font Shared(string[] names, int size) { return s_font; }
        }
    }

    public class Puppet
    {
        public int Seat;
        public SeinCharacter Sein;
    }

    public static class Players
    {
        public static int LocalSeat = 1;
        public static int[] LocalSeats = new int[] { 1 };
        public static readonly Dictionary<int, SeinCharacter> Oris = new Dictionary<int, SeinCharacter>();
        public static readonly List<Puppet> Remotes = new List<Puppet>();
        public static Puppet First { get { return Remotes.Count > 0 ? Remotes[0] : null; } }
        public static int RemoteCount { get { return Remotes.Count; } }
        public static SeinCharacter OriOf(int seat) { SeinCharacter s; return Oris.TryGetValue(seat, out s) ? s : null; }
        public static int SeatOf(SeinCharacter s)
        {
            foreach (KeyValuePair<int, SeinCharacter> kv in Oris) if (kv.Value == s) return kv.Key;
            return 0;
        }
        public static Puppet OfSein(SeinCharacter s)
        {
            foreach (Puppet p in Remotes) if (p.Sein == s) return p;
            return null;
        }
    }

    public static class P2Context
    {
        public static SeinCharacter P1, P2;
        public static bool Inside;
    }

    public static class NetPlay
    {
        public static bool Enabled, EndingByChoice;
        public static string SteamPartnerName = "";
        static readonly Dictionary<int, int> s_devices = new Dictionary<int, int>();
        static readonly HashSet<int> s_loading = new HashSet<int>();
        public static readonly Dictionary<int, UnityEngine.Vector3> RemotePositions = new Dictionary<int, UnityEngine.Vector3>();
        public static void SetDeviceSeat(int seat, int dev) { s_devices[seat] = dev; }
        public static int DeviceSeat(int seat) { int d; return s_devices.TryGetValue(seat, out d) ? d : seat; }
        public static bool RemoteInSession(int seat)
        {
            foreach (Puppet p in Players.Remotes) if (p.Seat == seat) return true;
            return false;
        }
        public static bool RemoteLoading(int seat) { return s_loading.Contains(seat); }
        public static bool RemotePos(int seat, out UnityEngine.Vector3 pos) { return RemotePositions.TryGetValue(seat, out pos); }
        public static bool LocalInGameplay() { return true; }
    }

    public static class SaveSync { public static bool Ready = true; }

    public static class StorySync
    {
        public static int RealStories;
        public static float LastStoryActivity = -1f;
        public static readonly Dictionary<UnityEngine.Component, string> Keys = new Dictionary<UnityEngine.Component, string>();
        public static string ComponentKey(UnityEngine.Component c)
        {
            string k;
            return Keys.TryGetValue(c, out k) ? k : (c != null ? c.name : "");
        }
        public static int TakeoverMaskPublic() { return 0; }
        public static bool IsTakeoverAction(object a) { return true; }
        public static bool IsStoryCutscene(Cutscene c) { return true; }
    }

    public static class CutsceneGuard { public static void SnapSpirit(string why) { } }
    public static class CoopMenu { public static bool IsOpen; }
    public static class SessionRules
    {
        public static bool NoPause;
        public static bool LocalPaused;
        public static bool ScreenInputLocked(SeinCharacter s) { return false; }
    }
    public static class SceneFPSTest { public static bool IsRunning() { return false; } }

    public class InputDevice { public enum DeviceKind { Gamepad, KeyboardMouse } public DeviceKind Kind; }
    public static class OnlineLocalPlayers { public static InputDevice InputOf(int seat) { return new InputDevice(); } }
    public static class GameSeatView { public static int ExtraInput(int seat) { return 0; } }
    public class InputState { public void Swap() { } }

    public static class Revive
    {
        public static bool SpectateActive;
        public static readonly HashSet<SeinCharacter> Downed = new HashSet<SeinCharacter>();
        public static bool IsDowned(SeinCharacter s) { return Downed.Contains(s); }
        public static SeinCharacter DownedAtSeat(int seat) { return null; }
    }

    public static class BottomHud { public static bool RemoteDownOrDead(int seat) { return false; } }

    public static class Roles
    {
        public const int Partner = 2;
        public static string Tag(int role) { return "P" + role; }
        public static string Word(int role) { return role == 1 ? "房主" : "成员"; }
        public static string PlayerLabel(int role) { return "P" + role + " · " + Word(role); }
        public static UnityEngine.Color ColorOf(int role) { return role == 1 ? new UnityEngine.Color(0.5f, 0.9f, 1f) : new UnityEngine.Color(1f, 0.85f, 0.3f); }
        public static string Hex(int role, float a) { return "#FFFFFFFF"; }
        public static string HexOf(UnityEngine.Color c, float a) { return "#FFFFFFFF"; }
    }

    public static class TeammateIdentity { public static string Name(int seat) { return ""; } }

    public static class L10n
    {
        public static string T(string key) { return key; }
        public static string F(string key, params object[] args)
        {
            if (key == "gate.wait") return "等待 " + args[0] + "… (" + args[1] + "/" + args[2] + ")";
            if (key == "gate.count") return "(" + args[0] + "/" + args[1] + ")";
            if (key == "gate.force") return "长按 " + args[0] + " 强制开始";
            if (key == "gate.leave") return "按 " + args[0] + " 离开";
            return key;
        }
    }

    public class Logger
    {
        public readonly List<string> Lines = new List<string>();
        public void LogInfo(string s) { Lines.Add(s); }
        public void LogWarning(string s) { Lines.Add("WARN: " + s); }
    }

    public static class Plugin
    {
        public static readonly Logger Log = new Logger();
        public static void Teleport(SeinCharacter ori, UnityEngine.Vector3 pos) { ori.Position = pos; }
    }

    public static class CoopTrace { public static void Event(string cat, string ev, params object[] kv) { } }

    public class GameText
    {
        public static readonly float PromptHeight = 0.06f;
        public static readonly Dictionary<string, GameText> Instances = new Dictionary<string, GameText>();
        public UnityEngine.GameObject Go;
        public readonly string Name;
        public string BrightDebug = "";
        public bool Ok { get { return Go != null; } }
        public bool LightGateBacking;
        public bool NoBacking;
        public string LastText = "";
        public float ViewportX, ViewportY, ScreenFraction, MaxWidthFraction;

        public GameText(string name)
        {
            Name = name;
            Go = new UnityEngine.GameObject(name);
            Go.SetActive(false);
            Instances[name] = this;
        }
        public bool SetText(string text) { LastText = text; return true; }
        public bool Place(UnityEngine.Vector3 world, float screenFraction, float maxWidthFraction, float alpha)
        {
            UnityEngine.Camera cam = Game.UI.Cameras.Current.Camera;
            UnityEngine.Vector3 vp = cam.WorldToViewportPoint(world);
            return PlaceViewport(vp.x, vp.y, screenFraction, maxWidthFraction);
        }
        public bool PlaceViewport(float x, float y, float screenFraction, float maxWidthFraction)
        {
            Instances[Name] = this;
            Go.SetActive(true);
            ViewportX = x; ViewportY = y;
            ScreenFraction = screenFraction;
            MaxWidthFraction = maxWidthFraction;
            return true;
        }
        public bool OnScreen(bool icon) { return Go != null && Go.activeInHierarchy && !string.IsNullOrEmpty(LastText); }
        public float BackingAlpha() { return 0.25f; }
        public float TextAlpha() { return 1f; }
        public float ScreenHeight() { return ScreenFraction; }
        public static bool NativeSized(float h, float n) { return true; }
        public void Hide() { if (Go != null) Go.SetActive(false); }
        public void Destroy() { Go = null; }
        public static float TextAlphaOf(MessageBox b) { return 1f; }
    }

    public class GlowRing
    {
        public static readonly Dictionary<string, GlowRing> Instances = new Dictionary<string, GlowRing>();
        public UnityEngine.GameObject Go;
        public bool Ok { get { return Go != null; } }
        public GlowRing(string name) : this(name, new UnityEngine.Color(), new UnityEngine.Color(), 1f) { }
        internal GlowRing(string name, UnityEngine.Color core, UnityEngine.Color track, float aspectY)
        {
            Go = new UnityEngine.GameObject(name);
            Go.SetActive(false);
            Instances[name] = this;
        }
        public bool Place(UnityEngine.Vector3 world, float screenFraction, float fill, float alpha)
        {
            if (Go == null || alpha <= 0.01f) { Hide(); return false; }
            Go.SetActive(true);
            return true;
        }
        public void Hide() { if (Go != null) Go.SetActive(false); }
        public void Destroy() { Go = null; }
    }

    public sealed class FakeBus : OriCoop.Seams.INetBus
    {
        public bool Enabled { get; set; }
        public bool Connected { get; set; }
        public bool IsHost { get; set; }
        public int Sender { get; set; }
        public int HostSeat { get { return 1; } }
        readonly Dictionary<byte, Action<BinaryReader>> m_handlers = new Dictionary<byte, Action<BinaryReader>>();
        public event Action SessionStarted;
        public event Action SessionEnded;
        public event Action<int> PlayerJoined;
        public event Action<int> PlayerLeft;

        public void On(byte type, Action<BinaryReader> handler) { m_handlers[type] = handler; }
        public void Send(byte type, bool reliable, Action<BinaryWriter> body) { }
        public void SendTo(int seat, byte type, bool reliable, Action<BinaryWriter> body) { }
        public void Forward(params byte[] types) { }

        public void Deliver(int sender, byte type, Action<BinaryWriter> write)
        {
            MemoryStream ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            write(w); w.Flush(); ms.Position = 0;
            Sender = sender;
            Action<BinaryReader> h;
            if (m_handlers.TryGetValue(type, out h)) h(new BinaryReader(ms));
        }

        public void EndSession() { if (SessionEnded != null) SessionEnded(); }
        public void StartSession() { if (SessionStarted != null) SessionStarted(); }
        public void Join(int seat) { if (PlayerJoined != null) PlayerJoined(seat); }
        public void Leave(int seat) { if (PlayerLeft != null) PlayerLeft(seat); }
    }
}
