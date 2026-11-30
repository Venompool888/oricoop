#pragma warning disable 0169, 0649
using System;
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

    public class Component : Object
    {
        public Transform transform { get; set; }
    }

    public class Transform : Component
    {
        public Vector3 position;
        public Vector3 InverseTransformDirection(Vector3 direction) { return direction; }
    }

    public class MonoBehaviour : Component { }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is Vector3 && this == (Vector3)obj; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
        public override string ToString() { return string.Format("({0}, {1}, {2})", x, y, z); }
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

namespace Game
{
    public static class Characters
    {
        public static SeinCharacter Sein;
    }
}

public class PlatformMovement : MonoBehaviour
{
    public Vector3 Position;
}

public class PlatformBehaviour : MonoBehaviour
{
    public PlatformMovement PlatformMovement;
}

public class SeinController : MonoBehaviour
{
    public bool CanMove = true;
}

public class SeinCharacter : MonoBehaviour
{
    public PlatformBehaviour PlatformBehaviour;
    public SeinController Controller;
}

public class EntityController : MonoBehaviour
{
    public bool NearSeinFlag;

    public bool VanillaNearSein
    {
        get { return NearSeinFlag && Game.Characters.Sein.Controller.CanMove; }
    }
}

public class Entity : MonoBehaviour
{
    public EntityController Controller;

    public Vector3 Position
    {
        get { return transform.position; }
    }

    public Vector3 VanillaPlayerPosition
    {
        get { return Game.Characters.Sein.PlatformBehaviour.PlatformMovement.Position; }
    }
}
