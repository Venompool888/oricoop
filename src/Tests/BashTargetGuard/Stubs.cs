#pragma warning disable 0169, 0649
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static bool operator ==(Object a, Object b)
        {
            bool aNull = ReferenceEquals(a, null) || a.Destroyed;
            bool bNull = ReferenceEquals(b, null) || b.Destroyed;
            if (aNull && bNull) return true;
            if (aNull || bNull) return false;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public static implicit operator bool(Object o) { return !ReferenceEquals(o, null) && !o.Destroyed; }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public bool activeSelf = true;
    }

    public class Component : Object
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get; set; }

        public Component()
        {
            gameObject = new GameObject();
        }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Vector3 position;
    }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute
    {
        public Type TargetType;
        public string MethodName;
        public HarmonyPatch(Type targetType, string methodName)
        {
            TargetType = targetType;
            MethodName = methodName;
        }
    }
}

public interface IAttackable
{
    Vector3 Position { get; }
    bool IsDead();
    bool CanBeBashed();
}

public interface IBashAttackable
{
    int BashPriority { get; }
    void OnEnterBash();
    void OnBashHighlight();
    void OnBashDehighlight();
}

public static class Targets
{
    public static readonly List<IAttackable> Attackables = new List<IAttackable>();
}

public class DamageReciever : MonoBehaviour
{
    public float Health;
    public float MaxHealth;
    public bool NoHealthLeft { get { return Health <= 0f; } }
}

public class EntityDamageReciever : DamageReciever { }

public class Entity : MonoBehaviour
{
    public EntityDamageReciever DamageReciever;
    public EntityTargetting Targetting;
    public bool IsSuspended { get; set; }
    public Vector3 Position
    {
        get { return transform != null ? transform.position : Vector3.zero; }
    }
}

public class Enemy : Entity { }

public class SwarmEnemy : Enemy
{
    public RespawningPlaceholder Owner;
}

public class RespawningPlaceholder : MonoBehaviour
{
    public static readonly List<RespawningPlaceholder> All = new List<RespawningPlaceholder>();
    public bool EntityIsDead;
    public Entity CurrentEntity;
}

public class EntityTargetting : MonoBehaviour, IAttackable, IBashAttackable
{
    public Entity Entity;
    public bool Activated = true;
    public bool CanBash = true;
    public bool IsOnScreen = true;
    public Func<EntityTargetting, bool> GuardFilter;

    public Vector3 Position
    {
        get { return transform != null ? transform.position : Vector3.zero; }
    }

    public int BashPriority { get { return 100; } }

    public bool IsDead()
    {
        if ((bool)Entity && (bool)Entity.DamageReciever)
            return Entity.DamageReciever.NoHealthLeft;
        return false;
    }

    public bool VanillaCanBeBashed()
    {
        return Activated && CanBash && IsOnScreen;
    }

    public bool CanBeBashed()
    {
        bool res = VanillaCanBeBashed();
        if (GuardFilter != null && res)
            res = GuardFilter(this);
        return res;
    }

    public void OnEnterBash() { }
    public void OnBashHighlight() { }
    public void OnBashDehighlight() { }
}

public class SpiritLantern : MonoBehaviour, IAttackable, IBashAttackable
{
    public bool Activated = true;
    public Vector3 Position { get { return transform != null ? transform.position : Vector3.zero; } }
    public int BashPriority { get { return 50; } }
    public bool IsDead() { return false; }
    public bool CanBeBashed() { return Activated; }
    public void OnEnterBash() { }
    public void OnBashHighlight() { }
    public void OnBashDehighlight() { }
}

public class Projectile : MonoBehaviour, IAttackable, IBashAttackable
{
    public bool CanProjectileBeBashed = true;
    public Vector3 Position { get { return transform != null ? transform.position : Vector3.zero; } }
    public int BashPriority { get { return 40; } }
    public bool IsDead() { return false; }
    public virtual bool CanBeBashed() { return CanProjectileBeBashed; }
    public void OnEnterBash() { }
    public void OnBashHighlight() { }
    public void OnBashDehighlight() { }
}

public class SpiritGrenade : MonoBehaviour, IAttackable, IBashAttackable
{
    public bool Bashable = true;
    public bool IsInsideSpiritTorch = false;
    public Vector3 Position { get { return transform != null ? transform.position : Vector3.zero; } }
    public int BashPriority { get { return 100; } }
    // Mirrors vanilla's inverted SpiritGrenade.IsDead() quirk (returns activeSelf).
    public bool IsDead() { return gameObject != null && gameObject.activeSelf; }
    public bool CanBeBashed() { return !IsInsideSpiritTorch && Bashable; }
    public void OnEnterBash() { }
    public void OnBashHighlight() { }
    public void OnBashDehighlight() { }
}

public class SeinBashAttack : MonoBehaviour
{
    public IBashAttackable Target;
    public float Range = 4f;
    public bool HasBashAbility = true;
    public bool SeinActive = true;
    public bool RestrictedZone = false;
    public bool BeginBashEntered;
    public Vector3 SeinPosition = Vector3.zero;

    public Component TargetAsComponent { get { return Target as Component; } }

    public bool VanillaCanBash
    {
        get
        {
            if (!HasBashAbility) return false;
            if (TargetAsComponent == null) return false;
            if (!TargetAsComponent.gameObject.activeInHierarchy) return false;
            if (!SeinActive) return false;
            if (RestrictedZone) return false;
            return true;
        }
    }

    public bool CanBash { get { return VanillaCanBash; } }

    public IBashAttackable VanillaFindClosestAttackHandler()
    {
        IBashAttackable result = null;
        float bestDist = float.MaxValue;
        int bestPriority = int.MinValue;
        for (int i = 0; i < Targets.Attackables.Count; i++)
        {
            IAttackable attackable = Targets.Attackables[i];
            if (attackable.CanBeBashed())
            {
                float dist = (attackable.Position - SeinPosition).magnitude;
                IBashAttackable bashAttackable = attackable as IBashAttackable;
                if (!(dist > Range) && bashAttackable != null)
                {
                    int priority = bashAttackable.BashPriority;
                    if (priority > bestPriority || (dist <= bestDist && priority == bestPriority))
                    {
                        bestDist = dist;
                        bestPriority = priority;
                        result = bashAttackable;
                    }
                }
            }
        }
        return result;
    }

    public void BeginBash()
    {
        BeginBashEntered = true;
    }
}
