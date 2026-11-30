#pragma warning disable 0169, 0649
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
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
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; set; }
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;

        public bool IsChildOf(Transform other)
        {
            for (Transform t = this; t != null; t = t.parent)
                if (ReferenceEquals(t, other)) return true;
            return false;
        }
    }

    public class GameObject : Object
    {
        bool m_activeSelf = true;
        public readonly Transform transform = new Transform();

        public GameObject(string n = "")
        {
            name = n;
            transform.gameObject = this;
        }

        public bool activeSelf { get { return m_activeSelf; } }

        public bool activeInHierarchy
        {
            get
            {
                if (Destroyed || !m_activeSelf) return false;
                for (Transform p = transform.parent; p != null; p = p.parent)
                    if (p.gameObject == null || p.gameObject.Destroyed || !p.gameObject.m_activeSelf) return false;
                return true;
            }
        }

        public void SetActive(bool value) { m_activeSelf = value; }

        public T AddComponent<T>(T c) where T : Component
        {
            c.gameObject = this;
            return c;
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3();
        public static readonly Vector3 right = new Vector3 { x = 1f };

        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        public static float Distance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class HarmonyPatch : Attribute
    {
        public Type TargetType;
        public string MethodName;
        public HarmonyPatch(Type t, string m) { TargetType = t; MethodName = m; }
    }

    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name)
        {
            return t.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }

        public static MethodInfo Method(Type t, string name)
        {
            return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

namespace Game
{
    public static class Characters
    {
        public static SeinCharacter Sein;
        public static Ori Ori;
    }
}

public class SeinCharacter : MonoBehaviour
{
    public SeinAbilities Abilities = new SeinAbilities();
    public Vector3 Position
    {
        get { return transform.position; }
        set { transform.position = value; }
    }
}

public class SeinAbilities
{
    public SeinSpiritFlameAbility SpiritFlame = new SeinSpiritFlameAbility();
}

public class SeinSpiritFlameAbility
{
    public readonly HashSet<string> Locks = new HashSet<string>();
    public bool LockShootingSpiritFlame { get { return Locks.Count > 0; } }
    public void AddLock(string lockName) { Locks.Add(lockName); }
    public void RemoveLock(string lockName) { Locks.Remove(lockName); }
}

public class Ori : MonoBehaviour
{
    public enum State { Hovering, MoveToPosition, MoveAlongCurve, HoverForGrenade }
    public bool InsideDoor;
    public bool InsideMapstone;
    public State CurrentState;
    public bool EnableHoverWobbling = true;
    public Vector3 Position
    {
        get { return transform.position; }
        set { transform.position = value; }
    }
    public void ChangeState(State state) { CurrentState = state; }
}

public class MessageBox : MonoBehaviour
{
    public int HideCalls;
    public void HideMessageScreen() { HideCalls++; }
}

public class SavePedestal : MonoBehaviour
{
    public enum State { Normal, Highlighted }
    public static List<SavePedestal> All = new List<SavePedestal>();

    public float Radius = 2f;
    public State CurrentState;
    private bool m_used;
    private MessageBox m_hint;
    public int UnhighlightCalls;

    public bool IsInsideRaw { get { return CurrentState == State.Highlighted; } }
    public bool IsInside
    {
        get { return SpiritWellPatchDriver.InvokeIsInside(this, IsInsideRaw); }
    }

    public bool UsedFlag { get { return m_used; } set { m_used = value; } }
    public MessageBox HintBox { get { return m_hint; } set { m_hint = value; } }

    public void Highlight()
    {
        if (Game.Characters.Ori != null)
        {
            Game.Characters.Ori.ChangeState(Ori.State.MoveToPosition);
            Game.Characters.Ori.EnableHoverWobbling = false;
            Game.Characters.Ori.Position = transform.position;
        }
        if (Game.Characters.Sein != null && Game.Characters.Sein.Abilities.SpiritFlame != null)
            Game.Characters.Sein.Abilities.SpiritFlame.AddLock("savePedestal");
        CurrentState = State.Highlighted;
        m_used = true;
    }

    public void Unhighlight()
    {
        UnhighlightCalls++;
        m_used = false;
        if (Game.Characters.Ori != null)
        {
            Game.Characters.Ori.ChangeState(Ori.State.Hovering);
            Game.Characters.Ori.EnableHoverWobbling = true;
        }
        if (Game.Characters.Sein != null && Game.Characters.Sein.Abilities.SpiritFlame != null)
            Game.Characters.Sein.Abilities.SpiritFlame.RemoveLock("savePedestal");
        if (m_hint != null) m_hint.HideMessageScreen();
    }
}

public class SeinSoulFlame : MonoBehaviour
{
    public enum SoulFlamePlacementSafety
    {
        Safe,
        UnsafeEnemies,
        UnsafeGround,
        UnsafeZone,
        SavePedestal
    }

    private SeinCharacter m_sein;

    public void SetSein(SeinCharacter sein) { m_sein = sein; }

    public SoulFlamePlacementSafety IsSafeToCastSoulFlame
    {
        get { return SpiritWellPatchDriver.InvokeIsSafeToCast(this, m_sein); }
    }

    internal SoulFlamePlacementSafety RawIsSafeToCastSoulFlame()
    {
        for (int i = 0; i < SavePedestal.All.Count; i++)
        {
            SavePedestal savePedestal = SavePedestal.All[i];
            if (savePedestal.IsInside)
                return SoulFlamePlacementSafety.SavePedestal;
        }
        return SoulFlamePlacementSafety.Safe;
    }
}

public class SceneRoot : MonoBehaviour
{
    public int UnloadCalls;

    public void DisableScene()
    {
        gameObject.SetActive(false);
        SpiritWellPatchDriver.InvokeDisableScenePostfix(this);
    }

    public void SaveAndUnload()
    {
        SpiritWellPatchDriver.InvokeSaveAndUnloadPrefix(this);
        UnloadCalls++;
        gameObject.SetActive(false);
    }
}

public static class SpiritWellPatchDriver
{
    static Type FindPatch(Type targetType, string methodName)
    {
        Type guard = typeof(OriCoop.SpiritWellGuard);
        foreach (Type nested in guard.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (object attr in nested.GetCustomAttributes(typeof(HarmonyLib.HarmonyPatch), false))
            {
                HarmonyLib.HarmonyPatch hp = attr as HarmonyLib.HarmonyPatch;
                if (hp != null && hp.TargetType == targetType && hp.MethodName == methodName)
                    return nested;
            }
        }
        return null;
    }

    public static bool InvokeIsInside(SavePedestal pedestal, bool rawResult)
    {
        Type patch = FindPatch(typeof(SavePedestal), "get_IsInside");
        if (patch != null)
        {
            MethodInfo postfix = patch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (postfix != null)
            {
                object[] args = new object[] { pedestal, rawResult };
                postfix.Invoke(null, args);
                return (bool)args[1];
            }
        }
        return rawResult;
    }

    public static SeinSoulFlame.SoulFlamePlacementSafety InvokeIsSafeToCast(SeinSoulFlame flame, SeinCharacter sein)
    {
        Type patch = FindPatch(typeof(SeinSoulFlame), "get_IsSafeToCastSoulFlame");
        MethodInfo prefix = patch != null ? patch.GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        MethodInfo finalizer = patch != null ? patch.GetMethod("Finalizer", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        object state = null;
        if (prefix != null)
        {
            object[] args = new object[] { sein, null };
            prefix.Invoke(null, args);
            state = args[1];
        }
        try
        {
            return flame.RawIsSafeToCastSoulFlame();
        }
        finally
        {
            if (finalizer != null)
                finalizer.Invoke(null, new object[] { state });
        }
    }

    public static void InvokeDisableScenePostfix(SceneRoot root)
    {
        Type patch = FindPatch(typeof(SceneRoot), "DisableScene");
        MethodInfo postfix = patch != null ? patch.GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        if (postfix != null)
            postfix.Invoke(null, new object[] { root });
    }

    public static void InvokeSaveAndUnloadPrefix(SceneRoot root)
    {
        Type patch = FindPatch(typeof(SceneRoot), "SaveAndUnload");
        MethodInfo prefix = patch != null ? patch.GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        if (prefix != null)
            prefix.Invoke(null, new object[] { root });
    }
}
