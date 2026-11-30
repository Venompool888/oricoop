#pragma warning disable 0169, 0414, 0649
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Game;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        static int s_nextId = 1;
        public string name = "";
        readonly int m_id;
        public Object() { m_id = s_nextId++; }
        public int GetInstanceID() { return m_id; }
        public static readonly List<Object> AllObjects = new List<Object>();
        public static T FindObjectOfType<T>() where T : Object
        {
            foreach (Object o in AllObjects) { T t = o as T; if (t != null) return t; }
            return null;
        }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            List<T> list = new List<T>();
            foreach (Object o in AllObjects)
            {
                T t = o as T;
                if (t != null) list.Add(t);
            }
            return list.ToArray();
        }
        public static void Destroy(Object o) { AllObjects.Remove(o); }
        public static void DontDestroyOnLoad(Object o) { }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !ReferenceEquals(a, b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return m_id; }
    }

    public enum HideFlags { None = 0, HideAndDontSave = 61 }

    public class Component : Object
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : Component { return gameObject != null ? gameObject.GetComponent<T>() : null; }
        public Component GetComponent(Type t) { return gameObject != null ? gameObject.GetComponent(t) : null; }
        public T GetComponentInParent<T>() where T : Component { return gameObject != null ? gameObject.GetComponentInParent<T>() : null; }
        public T[] GetComponents<T>() where T : Component { return gameObject != null ? gameObject.GetComponents<T>() : new T[0]; }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : Component
        {
            T[] arr = GetComponentsInChildren<T>(includeInactive);
            return arr.Length > 0 ? arr[0] : null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component { return gameObject != null ? gameObject.GetComponentsInChildren<T>(includeInactive) : new T[0]; }
    }

    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public Coroutine StartCoroutine(IEnumerator e) { return new Coroutine(); }
    }
    public class Coroutine { }

    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> Children = new List<Transform>();
        public Vector3 position;
        public Vector3 localScale = Vector3.one;
        public Quaternion rotation = Quaternion.identity;
        public Quaternion localRotation = Quaternion.identity;
    }

    public struct SceneStub { public string name; }

    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public bool activeSelf = true;
        public SceneStub scene = new SceneStub { name = "testScene" };
        public HideFlags hideFlags;
        public readonly Transform transform = new Transform();
        public readonly List<Component> Components = new List<Component>();

        public GameObject(string n = "")
        {
            name = n;
            transform.gameObject = this;
            AllObjects.Add(this);
        }

        public void SetActive(bool v) { activeSelf = activeInHierarchy = v; }

        public T AddComponent<T>() where T : Component, new() { return AddComponent(new T()); }
        public T AddComponent<T>(T c) where T : Component
        {
            c.gameObject = this;
            if (string.IsNullOrEmpty(c.name)) c.name = name;
            Components.Add(c);
            AllObjects.Add(c);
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
        public Component GetComponent(Type t)
        {
            if (t == null) return null;
            foreach (Component c in Components) if (t.IsInstanceOfType(c)) return c;
            return null;
        }
        public T[] GetComponents<T>() where T : Component
        {
            List<T> list = new List<T>();
            foreach (Component c in Components) if (c is T) list.Add((T)c);
            return list.ToArray();
        }
        public T GetComponentInParent<T>() where T : Component
        {
            for (Transform t = transform; t != null; t = t.parent)
                if (t.gameObject != null)
                    foreach (Component c in t.gameObject.Components)
                        if (c is T) return (T)c;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : Component
        {
            T[] arr = GetComponentsInChildren<T>(includeInactive);
            return arr.Length > 0 ? arr[0] : null;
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

    public struct Vector2
    {
        public float x, y;
        public static readonly Vector2 zero = new Vector2();
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public Vector2 normalized { get { float m = (float)Math.Sqrt(x * x + y * y); return m > 0f ? new Vector2(x / m, y / m) : zero; } }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3();
        public static readonly Vector3 one = new Vector3(1f, 1f, 1f);
        public static readonly Vector3 down = new Vector3(0f, -1f, 0f);
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public Vector3 normalized { get { float m = (float)Math.Sqrt(sqrMagnitude); return m > 0f ? new Vector3(x / m, y / m, z / m) : zero; } }
        public static explicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator *(Vector3 a, float s) { return new Vector3(a.x * s, a.y * s, a.z * s); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector3 && this == (Vector3)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public static readonly Quaternion identity = new Quaternion { w = 1f };
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { x = x, y = y, z = z, w = 1f }; }
    }

    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public struct Rect { public float x, y, width, height; }
    public enum TextAnchor { UpperLeft }
    public class Material : Object { }
    public class Renderer : Component { public bool enabled = true; public Material sharedMaterial; public Material material { get { return new Material(); } } }
    public class Collider : Component { public bool enabled = true; }
    public class AnimationCurve { public float Evaluate(float t) { return t; } }
    public static class Time { public static float time; public static float realtimeSinceStartup; public static float deltaTime = 1f / 60f; public static int frameCount; }
    public static class Mathf
    {
        public static float Abs(float v) { return Math.Abs(v); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
        public static float Clamp01(float v) { return Clamp(v, 0f, 1f); }
        public static float Round(float v) { return (float)Math.Round(v); }
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static int FloorToInt(float v) { return (int)Math.Floor(v); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        {
            List<T> list = new List<T>();
            foreach (Object o in Object.AllObjects) { T t = o as T; if (t != null) list.Add(t); }
            return list.ToArray();
        }
        public static Object[] FindObjectsOfTypeAll(Type t)
        {
            List<Object> list = new List<Object>();
            foreach (Object o in Object.AllObjects) if (t.IsInstanceOfType(o)) list.Add(o);
            return list.ToArray();
        }
    }
}

namespace HarmonyLib
{
    public static class Priority { public const int First = 0; }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type t, string m) { }
        public HarmonyPatch(Type t, string m, Type[] args) { }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public class HarmonyPriority : Attribute { public HarmonyPriority(int p) { } }
    public static class AccessTools
    {
        public static Type TypeByName(string name) { return name == "BashAttackGame" ? typeof(BashAttackGame) : Type.GetType(name); }
        public static FieldInfo Field(Type t, string name)
        {
            return t == null ? null : t.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type t, string name)
        {
            return t == null ? null : t.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public static class InstantiateUtility
{
    public static Func<UnityEngine.Object, Vector3, Quaternion, UnityEngine.Object> OnInstantiate;
    public static UnityEngine.Object Instantiate(UnityEngine.Object o) { return Instantiate(o, Vector3.zero, Quaternion.identity); }
    public static UnityEngine.Object Instantiate(UnityEngine.Object o, Vector3 p, Quaternion q)
    {
        if (OnInstantiate != null) return OnInstantiate(o, p, q);
        GameObject src = o as GameObject;
        if (src == null) return null;
        GameObject clone = new GameObject(src.name + "(Clone)");
        clone.transform.position = p;
        clone.transform.rotation = q;
        foreach (Component c in src.Components)
        {
            if (c is Projectile)
            {
                Projectile sp = (Projectile)c;
                clone.AddComponent(new Projectile
                {
                    Gravity = sp.Gravity,
                    MaximumLiveTime = sp.MaximumLiveTime,
                    EnableCollisionGracePeriod = sp.EnableCollisionGracePeriod,
                    CollisionGracePeriod = sp.CollisionGracePeriod
                });
            }
            else if (c is DamageDealer)
            {
                clone.AddComponent(new DamageDealer { Activated = ((DamageDealer)c).Activated });
            }
            else if (c is BashAttackGame)
            {
                BashAttackGame bg = (BashAttackGame)c;
                GameObject arrowGo = clone.AddChild("Arrow");
                BashAttackGame nbg = clone.AddComponent(new BashAttackGame
                {
                    ArrowSprite = arrowGo.transform,
                    AppearTime = bg.AppearTime,
                    DisappearTime = bg.DisappearTime
                });
                if (bg.BashAttackCritical != null) nbg.BashAttackCritical = clone.AddComponent(new BashAttackCritical());
            }
        }
        return clone;
    }
    public static void Destroy(UnityEngine.Object o) { UnityEngine.Object.Destroy(o); }
}

public enum DamageType
{
    Water = 0, Lava = 1, Ice = 2, Spikes = 3, Laser = 4, Projectile = 5, Acid = 6, SlugSpike = 7,
    Explosion = 8, Heat = 9, Bat = 10, Enemy = 11, Crush = 12, SpiritFlame = 13, Bash = 14, Grenade = 15,
    GrenadeSplatter = 16, Stomp = 17, StompBlast = 18, Nova = 19, NightBerryDied = 20, HitSurface = 21,
    SpiritFlameSplatter = 22, LevelUp = 23, Drowning = 24, ChargeFlame = 25
}

public class Damage
{
    public float Amount;
    public Vector2 Force;
    public Vector3 Position;
    public DamageType Type;
    public GameObject Sender;
    public Damage(float amount, Vector2 force, Vector3 pos, DamageType type, GameObject sender)
    {
        Amount = amount; Force = force; Position = pos; Type = type; Sender = sender;
    }
    public void DealToComponents(GameObject target) { }
}

public interface ISerializable { }
public class MoonGuid
{
    public int A;
    public static readonly MoonGuid Empty = new MoonGuid();
    public override string ToString() { return A.ToString(); }
}
public class GuidOwner : MonoBehaviour
{
    public MoonGuid MoonGuid = new MoonGuid();
    public bool IsGuidInitialized() { return MoonGuid != null && MoonGuid.A != 0; }
}
public class SaveSerialize : GuidOwner, ISerializable { }
public class Archive { public bool Reading; }

public class DamageReciever : SaveSerialize
{
    public float Health = 10f;
    public float MaxHealth = 10f;
    public GameObject DisableTargetObj;
    public GameObject DisableTarget { get { return DisableTargetObj ?? gameObject; } }
    public int HitsReceived;
    public DamageType LastDamageType;
    public virtual void OnRecieveDamage(Damage damage)
    {
        if (DisableTarget != null && !DisableTarget.activeSelf) return;
        HitsReceived++;
        LastDamageType = damage.Type;
        Health -= damage.Amount;
        if (Health <= 0f && DisableTarget != null) DisableTarget.SetActive(false);
    }
    public void Serialize(Archive a) { }
}
public class Entity : Component { }
public class Enemy : Entity { }
public class EntityDamageReciever : DamageReciever
{
    public Entity Entity;
    public override void OnRecieveDamage(Damage damage)
    {
        if (damage.Type == DamageType.Enemy) return;
        base.OnRecieveDamage(damage);
    }
}
public class BreakingWall : MonoBehaviour
{
    public float Health = 10f;
    public int HitsReceived;
    public DamageType LastDamageType;
    public void OnRecieveDamage(Damage damage)
    {
        HitsReceived++;
        LastDamageType = damage.Type;
        Health -= damage.Amount;
    }
}

public class DamageDealer : MonoBehaviour { public bool Activated = true; }
public class Projectile : MonoBehaviour
{
    public GameObject Owner;
    public float Gravity;
    public float MaximumLiveTime = 10f;
    public float CollisionGracePeriod = 0.5f;
    public bool EnableCollisionGracePeriod;
    public bool HasBeenBashedByOri;
    float CurrentTime;
    public Vector3 Direction;
    public float Speed;
    public Vector3 Position
    {
        get { return transform.position; }
        set { transform.position = value; }
    }
    public Vector3 SpeedVector
    {
        get { return Direction * Speed; }
        set
        {
            float m = (float)Math.Sqrt(value.sqrMagnitude);
            Speed = m;
            Direction = m > 0.0001f ? value * (1f / m) : Vector3.zero;
        }
    }
    public void OnPoolSpawned() { HasBeenBashedByOri = false; CurrentTime = 0f; }
    public void OnRecieveDamage(Damage damage)
    {
        if (damage != null && damage.Type == DamageType.Bash)
        {
            HasBeenBashedByOri = true;
            float m = (float)Math.Sqrt(damage.Force.x * damage.Force.x + damage.Force.y * damage.Force.y);
            if (m > 0.0001f) Direction = new Vector3(damage.Force.x / m, damage.Force.y / m, 0f);
            Speed = 20f;
            Owner = null;
        }
    }
}

internal class BashAttackCritical : MonoBehaviour { }
internal class BashAttackGame : MonoBehaviour
{
    public float Angle;
    public Transform ArrowSprite;
    public BashAttackCritical BashAttackCritical;
    public float AppearTime = 0.1f;
    public float DisappearTime = 0.1f;
    public AnimationCurve ArrowAppearScaleCurve;
    public AnimationCurve ArrowDisappearScaleCurve;
    Vector3 m_originalArrowScale = Vector3.one;
}

public class SeinBashAttack : Component
{
    public SeinCharacter Sein;
    public Component Target;
    public Component TargetAsComponent { get { return Target; } }
    public GameObject BashAttackGamePrefab;
    public object BashChargeAnimation;
    public bool IsBashing;
    BashAttackGame m_bashAttackGame;
    float m_bashAngle;
    public void BeginBash() { IsBashing = true; }
    public void UpdateBashingState() { }
    public void JumpOffTarget(float angle) { }
    public void AttackTarget() { }
    public void ExitBash() { IsBashing = false; }
}

public class SoundSource : MonoBehaviour { }
public class SoundProvider : UnityEngine.Object { public SoundDescriptor GetSound(object ctx) { return null; } }
public class SoundDescriptor { }
public class SoundPlayer { public Transform AttachTo; }
public class DamageBasedSoundProvider : MonoBehaviour { public SoundDescriptor GetSoundForDamage(Damage d) { return null; } }
public class PrefabProvider : MonoBehaviour { public GameObject Prefab(DamageContext c) { return null; } }
public struct DamageContext { public DamageContext(Damage d) { } }
public static class Attacking { public static class DamageDisplayText { public static void Create(Damage d, Transform t) { } } }
public enum DifficultyMode { Easy, Normal, Hard }
public class DifficultyController { public static DifficultyController Instance; public DifficultyMode Difficulty; }

public class SeinCharacter : Component
{
    public Vector3 Position { get { return transform.position; } set { transform.position = value; } }
    public SeinMortality Mortality = new SeinMortality();
    public SeinAbilities Abilities = new SeinAbilities();
    public SeinPrefabs Prefabs = new SeinPrefabs();
    public PlatformBehaviour PlatformBehaviour = new PlatformBehaviour();
    public SeinSoulFlame SoulFlame = new SeinSoulFlame();
}
public class SeinMortality { public SeinHealth Health = new SeinHealth(); public SeinDamageReciever DamageReciever; }
public class SeinHealth { public float Amount = 12f; public GameObject RespawnEffect; }
public class SpiritFlameProjectile : Component { public SeinCharacter Sein; }
public class SeinDamageReciever : MonoBehaviour
{
    public SeinCharacter Sein;
    public float BadlyHurtAmount = 4f, HurtDuration = 0.2f;
    public Vector2 HurtSpeed;
    public object HurtAnimation;
    public UnityEngine.Object HurtEffect;
    public PrefabProvider DeathEffectProvider;
    public DamageBasedSoundProvider SeinHurtSound, SeinBadlyHurtSound, SeinDeathSound;
    public PlatformMovement PlatformMovement = new PlatformMovement();
    public bool Active;
    public IEnumerator FlashSprite() { yield break; }
    public bool ShouldHurtAnimationKeepPlaying() { return false; }
    public void SpriteMaterialTintColor(Color c) { }
}
public class SeinAbilities { public SeinBashAttack Bash; }
public class SeinPrefabs { public SeinPrefabSet SeinPrefabSet = new SeinPrefabSet(); }
public class SeinPrefabSet { public GameObject Bash; }
public class PlatformBehaviour { public Transform transform; public CharacterVisuals Visuals = new CharacterVisuals(); }
public class CharacterVisuals { public Renderer SpriteRenderer; public Transform SpriteMirror; public CharacterAnimation Animation = new CharacterAnimation(); }
public class CharacterAnimation
{
    public object Play(object a, int p, Func<bool> pred) { return null; }
    public void PlayLoop(object a, int p, Func<bool> pred, bool b) { }
}
public class PlatformMovement { public Vector2 LocalSpeed; }
public class SeinSoulFlame : Component { public Vector3 SoulFlamePosition; public SoundProvider SoulFlameReadySoundProvider; public void CastSoulFlame() { } }

public class SceneRoot : Component { }
public class SceneManagerScene { public SceneRoot SceneRoot; public bool HasStartBeenCalled = true; }
public class ScenesManager { public readonly List<SceneManagerScene> ActiveScenes = new List<SceneManagerScene>(); }
public class GameplayCamera { public bool IsOnScreenPadded(Vector3 pos, float pad) { return true; } }

namespace Core
{
    public static class Scenes { public static ScenesManager Manager = new ScenesManager(); }
    public static class Sound { public static SoundPlayer Play(SoundDescriptor sd, Vector3 pos, Action cb) { return null; } }
}
namespace Game
{
    public static class Characters { public static SeinCharacter Sein; }
    public static class UI { public static class Cameras { public static GameplayCamera Current; } }
}

public class GameController { public void FixedUpdate() { } }
public class ActionMethod : Component { public bool IsPerforming; public void Perform(object ctx) { } }
public class ActionWithDuration : ActionMethod { }
public class ActionSequence : ActionMethod
{
    public List<ActionMethod> Actions = new List<ActionMethod>();
    public int PerformCount;
    public new void Perform(object ctx) { PerformCount++; }
}
public class Trigger : Component { public void DoTrigger() { } }
public class PlayerCollisionTrigger : Trigger
{
    public bool Active = true, TriggerOnce, DontTriggerWhileRunning;
    public ActionMethod ActionToRun;
    public Condition Condition;
    public void DoTrigger(bool b) { }
}
public class Condition { public bool Validate(object ctx) { return true; } }
public class TimedTrigger : SaveSerialize
{
    public ActionSequence Action;
}
public class ProjectileSpawner : Component
{
    public bool WaitForProjectileToBeDestroyed;
    public void SpawnProjectile() { }
}
public class Stomper : Component { int m_state; public void PlayerTouchedTrigger() { } }
public class CollapsingSolid : Component { bool m_activated; public AnimatorRef Animator; public void OnCollisionEnter(Collision c) { } public void Serialize(Archive a) { } }
public class AnimatorRef { public AnimatorDriverRef AnimatorDriver = new AnimatorDriverRef(); }
public class AnimatorDriverRef { public void Restart() { } }
public class Collision { }
public class JumpFlipPlatform : Component
{
    bool m_active;
    public static Action OnSeinJumpEvent, OnSeinDoubleJumpEvent, OnSeinWallJumpEvent, OnSeinChargeJumpEvent;
    public void UpdateState() { }
    public void OnPlayerJump() { }
    public void OnPlayerDoubleJump() { }
    public void OnPlayerWallJump() { }
    public void OnPlayerChargeJump() { }
}
public class SinMovingPlatform : Component { float m_time; public bool IsSuspended; public void UpdatePosition() { } }
public class RisingWater : Component { public static bool Available; float m_currentSpeed; public bool IsSuspended; public void FixedUpdate() { } }
public class AttachToRope : Component { bool m_shouldBeAttachedAfterLoading; bool IsAttached() { return true; } public void BreakAttachment() { } public void Serialize(Archive a) { } }
public class StompPost : SaveSerialize { bool m_activated; public ActionMethod AllTheWayInAction; public void Serialize(Archive a) { } }
public class CarryableRigidBody : Component { public bool IsCarried; public bool CanBeCarried() { return !IsCarried; } }
public class RestoreCheckpointController { public void RestoreCheckpoint() { } }

namespace OriCoop
{
    using OriCoop.Rules;
    using OriCoop.Seams;

    public static class Plugin
    {
        public static class Log { public static void LogInfo(string s) { } public static void LogWarning(string s) { } }
    }

    public static class CoopTrace
    {
        public static readonly List<string> Events = new List<string>();
        public static void Event(string sub, string name, params object[] kv) { Events.Add(sub + ":" + name); }
        public static bool Every(string key, float sec) { return true; }
    }

    public sealed class Puppet
    {
        public int Seat;
        public bool IsLocal;
        public SeinCharacter Sein;
        public Ori Companion;
    }
    public class Ori : Component { public Vector3 Position; public AnimatorDriverRef ShootAnimation = new AnimatorDriverRef(); }

    public static class Players
    {
        public const int MaxSeats = 4;
        public static readonly List<int> LocalSeats = new List<int> { 1 };
        public static readonly List<Puppet> Remotes = new List<Puppet>();
        public static bool RemoteContext;
        public static bool IsLocal(int seat) { return LocalSeats.Contains(seat); }
        public static Puppet OfSein(SeinCharacter s) { foreach (Puppet p in Remotes) if (p.Sein == s) return p; return null; }
        public static SeinCharacter OriOf(int seat) { foreach (Puppet p in Remotes) if (p.Seat == seat) return p.Sein; return null; }
    }

    public static class P2Context { public static SeinCharacter P1; }

    public static class NetPlay
    {
        public static bool Enabled { get { return Services.Net.Enabled; } }
        public static bool Connected { get { return Services.Net.Connected; } }
        public static bool IsHost { get { return Services.Net.IsHost; } }
        public static int Sender { get { return Services.Net.Sender; } }
        public static float RttMs = 40f;
        public static bool LocalInGameplayValue = true;
        public static bool LocalInGameplay() { return LocalInGameplayValue; }
        public static int DeviceSeat(int seat)
        {
            Puppet p = Players.OfSein(Players.OriOf(seat));
            return p != null ? p.Seat : seat;
        }
        public static event Action SessionStarted { add { Services.Net.SessionStarted += value; } remove { Services.Net.SessionStarted -= value; } }
        public static event Action SessionEnded { add { Services.Net.SessionEnded += value; } remove { Services.Net.SessionEnded -= value; } }
        public static event Action<int> PlayerJoined { add { Services.Net.PlayerJoined += value; } remove { Services.Net.PlayerJoined -= value; } }
        public static void On(byte type, Action<BinaryReader> handler) { Services.Net.On(type, handler); }
        public static void Send(byte type, bool reliable, Action<BinaryWriter> body) { Services.Net.Send(type, reliable, body); }
    }

    public static class EnemySync
    {
        public sealed class ProjectileIdentity : MonoBehaviour { public bool Deflected; }
        public static bool PuppetDamageOverride;
        public static bool IsPuppetDamage(Damage d) { return PuppetDamageOverride; }
    }

    public static class WorldSync
    {
        public static bool Applying;
        public static bool RepeatingTrigger(TimedTrigger t, out bool paused, out float period) { paused = false; period = 3f; return true; }
    }

    public static class StorySync { public static bool IsStorySequence(ActionSequence s) { return false; } }
    public static class PushBlockSync { public static bool s_mutateNoForward; }
    public static class NetHud { public static void Toast(string s) { } }
    public static class L10n { public static string F(string k, params object[] args) { return k; } }
    public static class Roles { public static string Tag(int seat) { return "P" + seat; } }
    public static class Revive
    {
        public static readonly HashSet<SeinCharacter> DownedSet = new HashSet<SeinCharacter>();
        public static bool IsDowned(SeinCharacter s) { return DownedSet.Contains(s); }
        public static SeinCharacter SeinAt(int seat) { return Players.OriOf(seat); }
        public sealed class Downed { public readonly List<Renderer> Hidden = new List<Renderer>(); }
        public static Downed DownedAtSeat(int seat) { return null; }
    }

    public static class SessionRules
    {
        public static void SetLocalSeat(int seat) { ((StubRulesHost)Host).LocalSeatValue = seat; }
        internal static IRulesHost Host = new StubRulesHost();
        sealed class StubRulesHost : IRulesHost
        {
            public int LocalSeatValue = 1;
            public int LocalSeat { get { return LocalSeatValue; } }
            public int RemoteCount { get { return Players.Remotes.Count; } }
            public int PuppetCount { get { return Players.Remotes.Count; } }
            public bool PartnerHere { get { return true; } }
            public bool RemoteInGameplay { get { return true; } }
            public bool RemotePos(int seat, out Vector3 position) { position = Vector3.zero; return false; }
            public SeinCharacter P1 { get { return P2Context.P1; } }
            public SeinCharacter P2 { get { return Players.OriOf(2); } }
            public bool Inside { get { return Players.RemoteContext; } }
            public SeinCharacter SeinAt(int seat) { return Players.OriOf(seat); }
            public bool SeatInSession(int seat) { return true; }
            public IEnumerable<SeinCharacter> RemoteCharacters { get { foreach (Puppet p in Players.Remotes) if (p.Sein != null) yield return p.Sein; } }
            public int SeatOf(SeinCharacter sein)
            {
                if (sein == P2Context.P1) return LocalSeatValue;
                Puppet p = Players.OfSein(sein);
                return p != null ? p.Seat : 0;
            }
            public int SeatOfSlot(int slot) { return slot; }
            public bool IsPuppet(SeinCharacter sein) { return Players.OfSein(sein) != null; }
            public bool SaverHolding(SeinCharacter sein) { return false; }
            public void DropCarried(SeinCharacter sein) { }
            public void SetCompanionActive(SeinCharacter sein, bool active) { }
            public void ReturnCompanion(SeinCharacter sein, string reason) { }
            public void Teleport(SeinCharacter sein, Vector3 position) { }
            public bool CoopMenuOpen { get { return false; } }
            public bool StoryWatching { get { return false; } }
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
