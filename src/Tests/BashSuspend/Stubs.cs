#pragma warning disable 0169, 0649
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !ReferenceEquals(a, b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : Component { return gameObject != null ? gameObject.GetComponentInParent<T>() : null; }
        public T GetComponentInParent<T>() where T : Component { return gameObject != null ? gameObject.GetComponentInParent<T>() : null; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component { return gameObject != null ? gameObject.GetComponentsInChildren<T>(includeInactive) : new T[0]; }
    }

    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> Children = new List<Transform>();
        public Vector3 position;
        public bool IsChildOf(Transform other)
        {
            for (Transform t = this; t != null; t = t.parent) if (t == other) return true;
            return false;
        }
    }

    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        public readonly List<Component> Components = new List<Component>();

        public GameObject(string n = "")
        {
            name = n;
            transform.gameObject = this;
        }

        public T AddComponent<T>(T c) where T : Component
        {
            c.gameObject = this;
            Components.Add(c);
            return c;
        }

        public GameObject AddChild(string childName = "")
        {
            GameObject child = new GameObject(childName);
            child.transform.parent = transform;
            transform.Children.Add(child.transform);
            return child;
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

        public void GetComponentsInChildren(bool includeInactive, List<ISuspendable> results)
        {
            results.Clear();
            CollectSuspendables(this, includeInactive, results);
        }

        static void Collect<T>(GameObject go, bool includeInactive, List<T> list) where T : Component
        {
            if (go == null || (!includeInactive && !go.activeInHierarchy)) return;
            foreach (Component c in go.Components) if (c is T) list.Add((T)c);
            foreach (Transform ch in go.transform.Children) Collect(ch.gameObject, includeInactive, list);
        }

        static void CollectSuspendables(GameObject go, bool includeInactive, List<ISuspendable> list)
        {
            if (go == null || (!includeInactive && !go.activeInHierarchy)) return;
            foreach (Component c in go.Components) if (c is ISuspendable) list.Add((ISuspendable)c);
            foreach (Transform ch in go.transform.Children) CollectSuspendables(ch.gameObject, includeInactive, list);
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3();
        public static readonly Vector3 right = new Vector3 { x = 1f };
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public struct Rect { public float x, y, width, height; }
    public enum TextAnchor { UpperLeft }
    public class Material : Object { }
    public class Renderer : Component { public Material sharedMaterial; }
    public static class Time { public static float realtimeSinceStartup; }
}

namespace HarmonyLib
{
    public static class Priority { public const int Last = 0; }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute
    {
        public Type TargetType;
        public string MethodName;
        public HarmonyPatch() { }
        public HarmonyPatch(Type t, string m) { TargetType = t; MethodName = m; }
        public HarmonyPatch(Type t, string m, Type[] args) { TargetType = t; MethodName = m; }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public class HarmonyPriority : Attribute { public HarmonyPriority(int p) { } }
    public class ExceptionBlock { }

    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public List<Label> labels = new List<Label>();
        public List<ExceptionBlock> blocks = new List<ExceptionBlock>();
        public CodeInstruction(OpCode op, object operand = null) { opcode = op; this.operand = operand; }
        public bool Calls(MethodInfo m) { return m != null && (opcode == OpCodes.Call || opcode == OpCodes.Callvirt) && ReferenceEquals(operand, m); }
    }

    public static class AccessTools
    {
        public static Type TypeByName(string name)
        {
            if (name == "ShowPagesAction") return typeof(ShowPagesAction);
            return Type.GetType(name);
        }
        public static FieldInfo Field(Type t, string name)
        {
            if (t == null) return null;
            return t.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type t, string name, Type[] parameters = null)
        {
            if (t == null) return null;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (parameters != null) return t.GetMethod(name, flags, null, parameters, null);
            return t.GetMethod(name, flags);
        }
        public static MethodInfo PropertyGetter(Type t, string name)
        {
            if (t == null) return null;
            PropertyInfo p = t.GetProperty(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null ? p.GetGetMethod(true) : null;
        }
    }
}

public interface ISuspendable { bool IsSuspended { get; set; } }

public static class SuspensionManager
{
    static readonly Dictionary<ISuspendable, int> s_suspended = new Dictionary<ISuspendable, int>();
    static readonly HashSet<ISuspendable> s_suspendedIterate = new HashSet<ISuspendable>();
    static readonly List<ISuspendable> s_suspenableList = new List<ISuspendable>();

    public static int SuspendAllCalls, SuspendExcludingCalls, ResumeAllCalls, ResumeExcludingCalls, ResumeSetCalls;

    public static void Reset()
    {
        s_suspended.Clear();
        s_suspendedIterate.Clear();
        s_suspenableList.Clear();
        SuspendAllCalls = SuspendExcludingCalls = ResumeAllCalls = ResumeExcludingCalls = ResumeSetCalls = 0;
    }

    public static void Register(ISuspendable s)
    {
        if (!s_suspended.ContainsKey(s)) { s_suspended.Add(s, 0); s_suspendedIterate.Add(s); }
    }

    public static void Unregister(ISuspendable s)
    {
        s_suspended.Remove(s); s_suspendedIterate.Remove(s);
    }

    public static int CountOf(ISuspendable s)
    {
        int c;
        return s != null && s_suspended.TryGetValue(s, out c) ? c : 0;
    }

    public static void GetSuspendables(HashSet<ISuspendable> suspendables, GameObject go)
    {
        GetSuspendables(suspendables, false, go);
    }

    public static HashSet<ISuspendable> GetSuspendables(HashSet<ISuspendable> suspendables, bool includeInactive, GameObject go)
    {
        suspendables.Clear();
        if (go == null) return suspendables;
        go.GetComponentsInChildren(includeInactive, s_suspenableList);
        foreach (ISuspendable s in s_suspenableList) suspendables.Add(s);
        s_suspenableList.Clear();
        return suspendables;
    }

    public static void Suspend(ISuspendable s)
    {
        if (s as Component == null) return;
        int c;
        if (!s_suspended.TryGetValue(s, out c)) return;
        c++;
        if (c == 1) s.IsSuspended = true;
        s_suspended[s] = c;
    }

    public static void Resume(ISuspendable s)
    {
        if (s as Component == null) return;
        int c;
        if (!s_suspended.TryGetValue(s, out c) || c == 0) return;
        c--;
        if (c == 0) s.IsSuspended = false;
        s_suspended[s] = c;
    }

    public static void Suspend(HashSet<ISuspendable> set) { foreach (ISuspendable s in set) Suspend(s); }
    public static void Resume(HashSet<ISuspendable> set) { ResumeSetCalls++; foreach (ISuspendable s in set) Resume(s); }
    public static void SuspendAll() { SuspendAllCalls++; foreach (ISuspendable s in new List<ISuspendable>(s_suspendedIterate)) Suspend(s); }
    public static void ResumeAll() { ResumeAllCalls++; foreach (ISuspendable s in new List<ISuspendable>(s_suspendedIterate)) Resume(s); }
    public static void SuspendExcluding(HashSet<ISuspendable> exclude)
    {
        SuspendExcludingCalls++;
        foreach (ISuspendable s in new List<ISuspendable>(s_suspendedIterate)) if (!exclude.Contains(s)) Suspend(s);
    }
    public static void ResumeExcluding(HashSet<ISuspendable> exclude)
    {
        ResumeExcludingCalls++;
        foreach (ISuspendable s in new List<ISuspendable>(s_suspendedIterate)) if (!exclude.Contains(s)) Resume(s);
    }
}

public class SuspendableStub : Component, ISuspendable
{
    public bool IsSuspended { get; set; }
}

public class GameController
{
    public static GameController Instance = new GameController();
    public bool GameplaySuspended { get; set; }
    public bool LockInput { get; set; }
    public int SuspendGameplayCalls, ResumeGameplayCalls;
    HashSet<ISuspendable> m_suspendablesToIgnoreForGameplay = new HashSet<ISuspendable>();

    public void Reset()
    {
        GameplaySuspended = false; LockInput = false;
        SuspendGameplayCalls = ResumeGameplayCalls = 0;
        m_suspendablesToIgnoreForGameplay.Clear();
    }

    public void SuspendGameplay()
    {
        SuspendGameplayCalls++;
        if (!GameplaySuspended)
        {
            m_suspendablesToIgnoreForGameplay.Clear();
            if (Game.Characters.Sein != null && Game.Characters.Sein.Controller != null && Game.Characters.Sein.Controller.Suspendables != null)
                foreach (Component c in Game.Characters.Sein.Controller.Suspendables)
                    if (c is ISuspendable) m_suspendablesToIgnoreForGameplay.Add((ISuspendable)c);
            SuspensionManager.SuspendExcluding(m_suspendablesToIgnoreForGameplay);
            GameplaySuspended = true;
        }
    }

    public void ResumeGameplay()
    {
        ResumeGameplayCalls++;
        if (GameplaySuspended)
        {
            SuspensionManager.ResumeExcluding(m_suspendablesToIgnoreForGameplay);
            m_suspendablesToIgnoreForGameplay.Clear();
            GameplaySuspended = false;
        }
    }
}

public interface IBashAttackable { }
public class Entity : SuspendableStub { }
public class EntityTargetting : Component, IBashAttackable { public Entity Entity; }
public class Projectile : SuspendableStub, IBashAttackable { }
public class SpiritLantern : Component, IBashAttackable { }

public class SeinBashAttack : Component
{
    public SeinCharacter Sein;
    public IBashAttackable Target;
    public Component TargetAsComponent { get { return Target as Component; } }
    public bool IsBashing;
    public readonly HashSet<ISuspendable> m_bashSuspendables = new HashSet<ISuspendable>();
    public void BeginBash() { }
    public void JumpOffTarget(float angle) { }
    public void ExitBash() { }
}

public class GameplayCamera { public GameObject GameObject; }
public class Fader { public void Fade(float a, float b, float c, Action d, Action e) { } }

namespace Game
{
    public static class Characters { public static SeinCharacter Sein; }
    public static class UI
    {
        public static bool MainMenuVisible;
        public static MenuScreenManager Menu = new MenuScreenManager();
        public static Fader Fader = new Fader();
        public static class Cameras { public static GameplayCamera Current; }
    }
}

public class MenuScreenManager : Component
{
    public enum Screens { Options, WorldMap }
    public bool MainMenuVisible;
    public Screens CurrentScreen;
    public void ShowMenuScreen(Screens s, bool b) { }
    public void HideMenuScreen(bool b) { }
    public void HideResumeScreen() { }
    public void FixedUpdate() { }
}

public class ResumeGameController : Component
{
    public static bool IsGameSuspended;
    public void FixedUpdate() { }
    public void Hide() { }
}

public class SavePedestal : Component { public float DistanceToSein, Radius; public void TeleportOnPedestal() { } }
public class GameMapUI { public static GameMapUI Instance; public bool ShowingTeleporters; }
public class GameMapTeleporters { public static void Advance() { } }
public class MessageBox : Component
{
    public void HideMessageScreen() { }
    public IEnumerable<ISuspendable> GetSuspendables() { yield break; }
}
public class InteractiveMessageBox : Component, ISuspendable
{
    public MessageBox MessageBox;
    public bool IsSuspended { get; set; }
    public void Start() { }
    public void EndMessageBox() { }
}
public class MessageControllerB
{
    public GameObject HelpMessage, AbilityMessage, PickupMessage;
    public MessageBox ShowMessageBoxB(GameObject prefab) { return null; }
}
public class ShowPagesAction { MessageBox m_message; public void Perform() { } public void OnFinishedReading() { } public void Stop() { } }
public class ShowWispTextAction { MessageBox m_messageBox; public void Perform() { } public void OnFinishedReading() { } }
public class ShowHelpTextAction { public void Perform() { } public void OnMessageScreenHide() { } }
public class InventoryManager { public void OnMenuItemPressed() { } public void OnMessageScreenHide() { } }
public class CleverMenuItemSelectionManager : Component { public void FixedUpdate() { } }
public class ButtonPressedCondition { public bool Validate() { return true; } }
public class RestoreCheckpointController { public void FinishLoading() { } }
public class UberShaderAPI { public static void SetColorCustom(Renderer gameObject) { } }
public class LegacyAnimator { }

public class SeinCharacter : Component
{
    public SeinController Controller = new SeinController();
    public PlatformBehaviour PlatformBehaviour = new PlatformBehaviour();
    public SeinMortality Mortality = new SeinMortality();
    public SeinAbilities Abilities = new SeinAbilities();
    public SeinSoulFlame SoulFlame;
    public Vector3 Position;
    public Vector3 Speed;
    public bool Active = true;
}
public class SeinController : Component, ISuspendable
{
    public SeinCharacter Sein;
    public Component[] Suspendables;
    public bool IsSuspended { get; set; }
    public bool CanMove { get { return true; } }
    public void FixedUpdate() { }
    public void get_InputLocked() { }
}
public class PlatformBehaviour { public PlatformMovement PlatformMovement = new PlatformMovement(); public CapsuleController CapsuleController = new CapsuleController(); }
public class PlatformMovement : SuspendableStub { public bool IsOnGround; }
public class CapsuleController { public void EnableCollider(bool on) { } }
public class SeinMortality { public SeinDamageReciever DamageReciever = new SeinDamageReciever(); public SeinHealth Health = new SeinHealth(); }
public class SeinDamageReciever : Component { public bool enabled; public void OnRecieveDamage() { } public void SpriteMaterialTintColor(Color c) { } public void MakeInvincible(float t) { } }
public class SeinHealth { public void RestoreAllHealth() { } }
public class GoThroughPlatformHandler : Component { public void UpdateColliders() { } }
public class SeinAbilities { public SeinGrenadeAbility Grenade; public SeinChargeFlameAbility ChargeFlame; }
public class SeinGrenadeAbility { public void CancelAiming() { } }
public class SeinChargeFlameAbility { public void OnExit() { } public void RestoreEnergy() { } public void OnRestoreCheckpoint() { } public void ReleaseChargeBurst() { } }
public class SeinSoulFlame : Component { bool m_isCasting; float m_tapRemainingTime; public void UpdateCharacterState() { } }
public class EntityController { public bool NearSein { get { return false; } } }
public class SeinInput { public void Update() { } }
public class SeinLogicCycle { public void FixedUpdate() { } }
public class RockTreeSetup { public void FixedUpdate() { } }

namespace OriCoop
{
    using OriCoop.Rules;

    public sealed class Puppet
    {
        public int Seat;
        public bool IsLocal;
        public bool ScreenInputLocked;
        public SeinCharacter Sein;
    }

    public static class Players
    {
        public static readonly List<int> LocalSeats = new List<int> { 1 };
        public static readonly List<Puppet> Remotes = new List<Puppet>();
        public static Puppet OfSein(SeinCharacter ori)
        {
            foreach (Puppet p in Remotes) if (p.Sein == ori) return p;
            return null;
        }
        public static SeinCharacter OriOf(int seat)
        {
            foreach (Puppet p in Remotes) if (p.Seat == seat) return p.Sein;
            return null;
        }
    }

    public class InputState { public void Swap() { } }
    public static class CoopMenu { public static int OpeningSeat; public static void Close() { } public static void SessionPauseChanged(bool live) { } }
    public static class CsRoomPage { public static bool InGame; public static void Close() { } }
    public static class OnlineRoomScreen { public static bool SteamInGame; public static void CloseInGame() { } }
    public static class PauseMenuEntry { public static void Release() { } }
    public static class Revive
    {
        public static bool IsDowned(SeinCharacter s) { return false; }
        public static SeinCharacter SeinAt(int seat) { return Players.OriOf(seat); }
        public static SeinCharacter NearestLiving(Vector3 pos, SeinCharacter exclude) { return null; }
    }
    public static class PartnerFx { public static void PlayRevive(SeinCharacter s, Vector3 pos) { } }
    public static class SubsystemGuard { public static void Run(string name, Action a) { a(); } }
    public static class SessionScreens { public static void Tick() { } }
    public static class ForcedSync { public static void Tick() { } }

    namespace Rules
    {
        internal sealed class GameRulesHost : IRulesHost
        {
            public static GameRulesHost Current = new GameRulesHost();
            public int LocalSeatValue = 1;
            public bool StoryWatchingValue, CoopMenuOpenValue;
            public int LocalSeat { get { return LocalSeatValue; } }
            public int RemoteCount { get { return 1; } }
            public int PuppetCount { get { return Players.Remotes.Count; } }
            public bool PartnerHere { get { return true; } }
            public bool RemoteInGameplay { get { return true; } }
            public bool RemotePos(int seat, out Vector3 position) { position = Vector3.zero; return false; }
            public SeinCharacter P1 { get { return Game.Characters.Sein; } }
            public SeinCharacter P2 { get { return null; } }
            public bool Inside { get { return false; } }
            public SeinCharacter SeinAt(int seat) { return Players.OriOf(seat); }
            public bool SeatInSession(int seat) { return true; }
            public IEnumerable<SeinCharacter> RemoteCharacters { get { yield break; } }
            public int SeatOf(SeinCharacter sein) { return 1; }
            public int SeatOfSlot(int slot) { return slot; }
            public bool IsPuppet(SeinCharacter sein) { return Players.OfSein(sein) != null; }
            public bool SaverHolding(SeinCharacter sein) { return false; }
            public void DropCarried(SeinCharacter sein) { }
            public void SetCompanionActive(SeinCharacter sein, bool active) { }
            public void ReturnCompanion(SeinCharacter sein, string reason) { }
            public void Teleport(SeinCharacter sein, Vector3 position) { }
            public bool CoopMenuOpen { get { return CoopMenuOpenValue; } }
            public bool StoryWatching { get { return StoryWatchingValue; } }
            public void InitStory() { }
            public void TickStory() { }
            public void ResetStory() { }
            public void SessionStarted() { }
            public void SessionEnded() { }
            public void Toast(string message) { }
            public void PushCheckpoint() { }
            public bool SaveStarted { get { return false; } }
            public bool SavePending { get { return false; } }
            public bool SaveLoading { get { return false; } }
            public bool SaveDisabled { get { return false; } }
            public bool GuestWaiting { get { return false; } }
            public bool GuestNeedsSlot { get { return false; } }
            public bool PrologueWatching { get { return false; } }
            public bool HostInPrologue { get { return false; } }
            public bool PrologueCatchingUp { get { return false; } }
            public float PrologueCatchUpProgress { get { return -1f; } }
            public bool IncomingProgress(out int have, out int total) { have = total = 0; return false; }
            public bool L10nProbeOn { get { return false; } }
            public string Text(string key) { return key; }
            public string Format(string key, params object[] args) { return key; }
            public bool NativeGuiAvailable { get { return false; } }
            public void BeginPage(string page) { }
            public void EndPage() { }
            public void Label(string id, Rect rect, string text, float fontSize, TextAnchor anchor, Color color) { }
            public void Panel(string id, Rect rect, Color color) { }
            public void Trace(string subsystem, string name, params object[] values) { }
        }
    }
}
