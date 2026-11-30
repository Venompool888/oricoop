#pragma warning disable 0169, 0649
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        static int s_nextId = 1;
        readonly int m_id;
        internal bool Destroyed;
        public string name = "";

        public Object() { m_id = s_nextId++; }
        public int GetInstanceID() { return m_id; }

        public static void Destroy(Object obj)
        {
            if (!ReferenceEquals(obj, null)) obj.Destroyed = true;
        }

        public static bool operator ==(Object a, Object b)
        {
            bool aNull = ReferenceEquals(a, null) || a.Destroyed;
            bool bNull = ReferenceEquals(b, null) || b.Destroyed;
            if (aNull || bNull) return aNull == bNull;
            return ReferenceEquals(a, b);
        }

        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return m_id; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
        public static Color clear { get { return new Color(0f, 0f, 0f, 0f); } }
        public static Color red { get { return new Color(1f, 0f, 0f, 1f); } }
        public static bool operator ==(Color x, Color y) { return x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a; }
        public static bool operator !=(Color x, Color y) { return !(x == y); }
        public override bool Equals(object o) { return o is Color && this == (Color)o; }
        public override int GetHashCode() { return r.GetHashCode() ^ g.GetHashCode() ^ b.GetHashCode() ^ a.GetHashCode(); }
        public override string ToString() { return "(" + r.ToString("F3") + ", " + g.ToString("F3") + ", " + b.ToString("F3") + ", " + a.ToString("F3") + ")"; }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c)
        {
            return new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f));
        }
    }

    public static class Mathf
    {
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
    }

    public static class Shader
    {
        static readonly Dictionary<string, int> s_ids = new Dictionary<string, int>();
        public static int PropertyToID(string name)
        {
            int id;
            if (!s_ids.TryGetValue(name, out id)) { id = s_ids.Count + 1; s_ids[name] = id; }
            return id;
        }
    }

    public enum TextureFormat { ARGB32, RGB24 }
    public enum FilterMode { Point, Bilinear }
    public enum TextureWrapMode { Repeat, Clamp }

    public class Texture : Object
    {
        public int width, height, mipmapCount = 1;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public int anisoLevel;
    }

    public class Texture2D : Texture
    {
        Color32[] m_pixels = new Color32[0];
        public Texture2D(int w, int h, TextureFormat fmt = TextureFormat.ARGB32, bool mip = false)
        {
            width = w; height = h; mipmapCount = mip ? 2 : 1;
            m_pixels = new Color32[Math.Max(1, w * h)];
            for (int i = 0; i < m_pixels.Length; i++) m_pixels[i] = new Color32(255, 255, 255, 255);
        }
        public bool LoadImage(byte[] data)
        {
            if (data == null || data.Length < 4 || data[0] != (byte)'P' || data[1] != (byte)'N' || data[2] != (byte)'G') return false;
            width = data[3]; height = data.Length > 4 ? data[4] : data[3];
            m_pixels = new Color32[Math.Max(1, width * height)];
            for (int i = 0; i < m_pixels.Length; i++) m_pixels[i] = new Color32(80, 160, 255, 255);
            return true;
        }
        public Color32[] GetPixels32() { return m_pixels; }
        public void SetPixels32(Color32[] px) { m_pixels = px; }
        public void Apply(bool updateMipmaps = true, bool makeNoLongerReadable = false) { }
        public void Compress(bool highQuality) { }
    }

    public class Material : Object
    {
        readonly Dictionary<int, Color> m_colors = new Dictionary<int, Color>();
        readonly Dictionary<int, Texture> m_textures = new Dictionary<int, Texture>();

        public Material() { }
        public Material(Material src)
        {
            name = src.name;
            foreach (var kv in src.m_colors) m_colors[kv.Key] = kv.Value;
            foreach (var kv in src.m_textures) m_textures[kv.Key] = kv.Value;
        }
        public bool HasProperty(int id) { return m_colors.ContainsKey(id) || m_textures.ContainsKey(id); }
        public Color GetColor(int id) { Color c; return m_colors.TryGetValue(id, out c) ? c : Color.clear; }
        public void SetColor(int id, Color c) { m_colors[id] = c; }
        public Texture GetTexture(int id) { Texture t; return m_textures.TryGetValue(id, out t) ? t : null; }
        public void SetTexture(int id, Texture t) { m_textures[id] = t; }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : Component { return gameObject != null ? gameObject.GetComponent<T>() : null; }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : Component
        { return gameObject != null ? gameObject.GetComponentsInChildren<T>(includeInactive) : new T[0]; }
    }

    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> Children = new List<Transform>();
        public bool IsChildOf(Transform other)
        {
            for (Transform t = this; t != null; t = t.parent) if (t == other) return true;
            return false;
        }
        public Transform Find(string path)
        {
            if (string.IsNullOrEmpty(path)) return this;
            string[] parts = path.Split('/');
            Transform cur = this;
            for (int i = 0; i < parts.Length; i++)
            {
                Transform next = null;
                foreach (Transform ch in cur.Children)
                    if (ch != null && ch.gameObject != null && ch.gameObject.name == parts[i]) { next = ch; break; }
                if (next == null) return null;
                cur = next;
            }
            return cur;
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

        public T AddComponent<T>() where T : Component, new()
        {
            T c = new T();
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

        public T GetComponent<T>() where T : Component
        {
            foreach (Component c in Components) if (c is T) return (T)c;
            return null;
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : Component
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

    public class Renderer : Component
    {
        Material m_shared;
        bool m_instanced;

        public Material sharedMaterial
        {
            get { return m_shared; }
            set { m_shared = value; m_instanced = false; }
        }

        public Material material
        {
            get
            {
                if (m_shared != null && !m_instanced) { m_shared = new Material(m_shared); m_instanced = true; }
                return m_shared;
            }
        }
    }

    public class MeshFilter : Component { }
    public static class Resources
    {
        public static Atlas[] Atlases = new Atlas[0];
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        {
            if (typeof(T) == typeof(Atlas)) return (T[])(object)Atlases;
            return new T[0];
        }
    }
    public enum KeyCode { F7 }
    public static class Input
    {
        public static KeyCode? PressedKey;
        public static bool GetKeyDown(KeyCode k) { return PressedKey.HasValue && PressedKey.Value == k; }
    }
    public static class Time { public static float realtimeSinceStartup; }
}

namespace BepInEx
{
    public static class Paths { public static string PluginPath = "."; }
    namespace Logging
    {
        public class ManualLogSource
        {
            public void LogInfo(object msg) { }
            public void LogWarning(object msg) { }
            public void LogError(object msg) { }
        }
    }
    namespace Configuration
    {
        public class ConfigEntry<T> { public T Value; }
        public class ConfigFile
        {
            readonly Dictionary<string, object> m_entries = new Dictionary<string, object>();
            public ConfigEntry<T> Bind<T>(string section, string key, T def, string desc)
            {
                string k = section + "." + key;
                object existing;
                if (m_entries.TryGetValue(k, out existing)) return (ConfigEntry<T>)existing;
                var entry = new ConfigEntry<T> { Value = def };
                m_entries[k] = entry;
                return entry;
            }
        }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type t, string m) { }
    }
}

public enum UberScreenMode { None, Red, Green, Blue }

public class Atlas : UnityEngine.Object
{
    public Texture2D Texture;
    public UberScreenMode ScreenMode = UberScreenMode.Red;
}

public class AtlasSpriteTextureBinder
{
    public void BindTo(MeshFilter filter, Material material, Atlas atlas, UberScreenMode mode, object texture) { }
}

public class CharacterVisuals { public Renderer SpriteRenderer; }
public class PlatformBehaviour { public CharacterVisuals Visuals = new CharacterVisuals(); }
public class SeinCharacter : Component { public PlatformBehaviour PlatformBehaviour = new PlatformBehaviour(); }
public class GlideFeatherAnimator : Component { }
public class UberGhostTrail : Component { public Renderer Renderer; }

namespace Game
{
    public static class Characters { public static SeinCharacter Sein; }
}

namespace OriCoop
{
    public sealed class Puppet
    {
        public int Seat;
        public bool IsLocal;
        public SeinCharacter Sein;
        public readonly List<GameObject> Owned = new List<GameObject>();
        public GameObject Companion;
    }

    public static class Plugin
    {
        public static readonly BepInEx.Logging.ManualLogSource Log = new BepInEx.Logging.ManualLogSource();
    }

    public static class L10n
    {
        public static string T(string k) { return k; }
        public static string F(string k, params object[] a) { return k; }
        public static string RoleKey(bool s, bool m) { return s ? "owner" : "host"; }
    }

    public static class CsLobby { public static int ManagerSeat = 1; }

    public static class TeammateIdentity
    {
        public static string Label(int seat) { return "P" + seat; }
        public static string Name(int seat) { return ""; }
        public static string Clean(string s) { return s; }
    }

    public static class NetPlay
    {
        public static bool Enabled;
        public static bool IsHost = true;
        public static bool UsesCServer;
        public static int[] RemoteSeats = new int[0];
        public static string SteamPartnerName = "";
    }

    public static class P2Context
    {
        public static SeinCharacter P1;
        public static bool Inside;
    }

    public static class Players
    {
        public static int AssignedSeat;
        public static int LocalSeat { get { return Roles.Mine; } }
        public static readonly List<Puppet> Remotes = new List<Puppet>();
        public static event Action<int[]> SeatsRenamed;

        public static void RaiseSeatsRenamed(int[] renamed)
        {
            if (SeatsRenamed != null) SeatsRenamed(renamed);
        }

        public static Puppet Of(Component c)
        {
            if (c == null) return null;
            foreach (Puppet p in Remotes)
            {
                if (p.Sein != null && c.transform.IsChildOf(p.Sein.transform)) return p;
                foreach (GameObject g in p.Owned)
                    if (g != null && c.transform.IsChildOf(g.transform)) return p;
            }
            return null;
        }

        public static int SeatOf(SeinCharacter s)
        {
            if (s == null) return 0;
            foreach (Puppet p in Remotes) if (p.Sein == s) return p.Seat;
            return s == P2Context.P1 || (!P2Context.Inside && s == Game.Characters.Sein) ? LocalSeat : 0;
        }
    }
}
