using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using Game;
using HarmonyLib;
using UnityEngine;

namespace OriCoop
{
    // Seat-based Ori appearance distinction + optional Player 2 custom PNG skin:
    //   - Seat 1 keeps vanilla white so P1 preserves the original art.
    //   - Seats 2..4 (warm gold, mint green, coral/rose) are tinted via _Color on Ori's sprite/glow/trail materials,
    //     for every non-P1 Ori on every screen (remote stand-ins, extra local players, and the local player's own
    //     Characters.Sein when assigned seat >= 2).
    //   - Using _Color (preserving the shader's baseline scale, e.g. 0.5 grey in UberShader) leaves _TintColor free
    //     for SeinDamageReciever.FlashSprite (red hurt flash) and PartnerFx revive fade.
    //   - Put custom PNGs (or their zip) in BepInEx\plugins\OriCoop_P2Skin\ to override Seat 2 atlases; when a custom
    //     PNG atlas is active for Seat 2, it is not double-tinted.
    public static class P2Skin
    {
        static ConfigEntry<bool> s_enabled;
        static ConfigEntry<bool> s_seatColors;
        static ConfigEntry<string> s_folder;
        static ConfigEntry<KeyCode> s_reloadKey;
        static readonly int s_mainTex = Shader.PropertyToID("_MainTex");
        static readonly int s_color = Shader.PropertyToID("_Color");

        static Dictionary<string, byte[]> s_sources;                          // texture name -> PNG bytes
        static readonly Dictionary<string, Texture2D> s_ready = new Dictionary<string, Texture2D>();
        static readonly HashSet<string> s_failed = new HashSet<string>();
        static readonly HashSet<int> s_ownMaterial = new HashSet<int>();      // renderers given their own material
        static readonly HashSet<int> s_customTextured = new HashSet<int>();   // renderers currently showing a custom PNG atlas
        static readonly Dictionary<int, Atlas> s_lastAtlas = new Dictionary<int, Atlas>();
        static readonly Dictionary<int, Color> s_baseColors = new Dictionary<int, Color>();
        static readonly Dictionary<int, int> s_appliedSeat = new Dictionary<int, int>(); // 0 = custom PNG, 1 = vanilla, 2..4 = seat tint
        static readonly Dictionary<int, Renderer> s_trackedRenderers = new Dictionary<int, Renderer>();
        static readonly Dictionary<int, SeinCharacter> s_trackedSeins = new Dictionary<int, SeinCharacter>();
        static readonly Dictionary<int, int> s_seinSeats = new Dictionary<int, int>();
        static readonly Queue<Atlas> s_preload = new Queue<Atlas>();
        static bool s_lastSeatColorsEnabled = true;

        public static string Folder { get { string f = s_folder != null ? s_folder.Value : "OriCoop_P2Skin"; return Path.IsPathRooted(f) ? f : Path.Combine(Paths.PluginPath, f); } }
        public static int LoadedCount { get { return s_ready.Count; } }
        static bool CustomSkinEnabled { get { return s_enabled == null || s_enabled.Value; } }
        public static bool SeatColorsEnabled { get { return s_seatColors == null || s_seatColors.Value; } }
        public static bool HasSkin { get { return CustomSkinEnabled && s_sources != null && s_sources.Count > 0; } }

        // Seat 1 stays vanilla white; Seats 2..4 derive from Roles.ColorOf(seat) and keep peak luminosity = 1.0
        // so Ori remains bright and readable against dark caves and Ginso water/projectiles.
        public static Color SeatTint(int seat)
        {
            if (seat <= 1) return Color.white;
            Color c = Roles.ColorOf(seat);
            float peak = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (peak > 0.001f && peak < 1f) { c.r /= peak; c.g /= peak; c.b /= peak; }
            const float lift = 0.10f;
            return new Color(
                c.r + (1f - c.r) * lift,
                c.g + (1f - c.g) * lift,
                c.b + (1f - c.b) * lift,
                1f);
        }

        public static Color MultiplyColor(Color baseColor, Color tint)
        {
            return new Color(baseColor.r * tint.r, baseColor.g * tint.g, baseColor.b * tint.b, baseColor.a);
        }

        public static void Init(ConfigFile cfg)
        {
            s_enabled = cfg.Bind("Skin", "Enabled", true, "Use the player 2 skin found in Folder (if any).");
            s_seatColors = cfg.Bind("Skin", "SeatColors", true, "Tint players 2-4 by seat colour when no custom PNG skin is active.");
            s_folder = cfg.Bind("Skin", "Folder", "OriCoop_P2Skin", "Folder with the P2 skin: repainted atlas PNGs and/or the artist's zip. Relative to BepInEx\\plugins.");
            s_reloadKey = cfg.Bind("Skin", "ReloadKey", KeyCode.F7, "Reload the P2 skin from Folder while playing (for testing new art).");
            Players.SeatsRenamed -= OnSeatsRenamed;
            Players.SeatsRenamed += OnSeatsRenamed;
            ReadSources();
        }

        static void OnSeatsRenamed(int[] renamed)
        {
            ApplyAll(true);
        }

        static void ReadSources()
        {
            s_sources = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            string dir = Folder;
            if (!Directory.Exists(dir)) { try { Directory.CreateDirectory(dir); } catch { } return; }
            Predicate<string> png = n => n.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            // Zips first, loose PNGs override them (so a single fixed file can be dropped next to the zip).
            foreach (string zip in Directory.GetFiles(dir, "*.zip"))
            {
                try { foreach (var kv in MiniZip.Read(zip, png)) s_sources[Path.GetFileNameWithoutExtension(kv.Key)] = kv.Value; }
                catch (Exception e) { Plugin.Log.LogError("P2 skin: can't read " + Path.GetFileName(zip) + ": " + e.Message); }
            }
            foreach (string f in Directory.GetFiles(dir, "*.png"))
            {
                try { s_sources[Path.GetFileNameWithoutExtension(f)] = File.ReadAllBytes(f); }
                catch (Exception e) { Plugin.Log.LogError("P2 skin: can't read " + Path.GetFileName(f) + ": " + e.Message); }
            }
            if (s_sources.Count > 0) Plugin.Log.LogInfo("P2 skin: " + s_sources.Count + " images in " + dir + " (" + string.Join(", ", new List<string>(s_sources.Keys).ToArray()) + ")");
        }

        // Called when a puppet joins: apply seat tint immediately and queue any custom PNG preloads.
        public static void Preload()
        {
            ApplyAll(true);
            if (!HasSkin) return;
            foreach (Atlas a in Resources.FindObjectsOfTypeAll<Atlas>())
                if (a != null && a.Texture != null && s_sources.ContainsKey(a.Texture.name) && !s_ready.ContainsKey(a.Texture.name)) s_preload.Enqueue(a);
        }

        public static void Tick()
        {
            if (s_reloadKey != null && Input.GetKeyDown(s_reloadKey.Value)) Reload();
            if (s_preload.Count > 0) { try { Get(s_preload.Dequeue()); } catch (Exception e) { Plugin.Log.LogError(e); } }
            ApplyAll(false);
        }

        public static void Reload()
        {
            s_customTextured.Clear();
            ReadSources();
            // ApplyAll(true) restores original textures before old custom Texture2Ds are destroyed.
            ApplyAll(true);
            foreach (Texture2D t in s_ready.Values) if (t != null) UnityEngine.Object.Destroy(t);
            s_ready.Clear(); s_failed.Clear(); s_preload.Clear();
            Plugin.Log.LogInfo("P2 skin reloaded: " + s_sources.Count + " images");
            Preload();
        }

        static Texture2D Get(Atlas atlas)
        {
            if (atlas == null || s_sources == null || s_sources.Count == 0) return null;
            Texture2D orig = atlas.Texture;
            if (orig == null) return null;
            string name = orig.name;
            Texture2D t;
            if (s_ready.TryGetValue(name, out t)) return t;
            byte[] png;
            if (s_failed.Contains(name) || !s_sources.TryGetValue(name, out png)) return null;
            t = Prepare(name, png, orig, atlas.ScreenMode);
            if (t == null) s_failed.Add(name); else s_ready[name] = t;
            return t;
        }

        static Texture2D Prepare(string name, byte[] png, Texture2D orig, UberScreenMode mode)
        {
            float t0 = Time.realtimeSinceStartup;
            Texture2D img = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            try
            {
                if (!img.LoadImage(png)) { Plugin.Log.LogError("P2 skin: " + name + ".png is not a valid PNG"); return null; }
                if (img.width != orig.width || img.height != orig.height)
                {
                    Plugin.Log.LogError("P2 skin: " + name + ".png is " + img.width + "x" + img.height + ", must be " + orig.width + "x" + orig.height + " like the original; skipped");
                    return null;
                }
                Color32[] px = img.GetPixels32();
                Color32 key = mode == UberScreenMode.Red ? new Color32(255, 0, 0, 255) : mode == UberScreenMode.Green ? new Color32(0, 255, 0, 255) : mode == UberScreenMode.Blue ? new Color32(0, 0, 255, 255) : new Color32(0, 0, 0, 255);
                int transparent = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 c = px[i];
                    if (c.a == 255) continue;
                    transparent++;
                    int a = c.a, ia = 255 - a;
                    px[i] = new Color32((byte)((c.r * a + key.r * ia) / 255), (byte)((c.g * a + key.g * ia) / 255), (byte)((c.b * a + key.b * ia) / 255), 255);
                }
                Texture2D t = new Texture2D(orig.width, orig.height, TextureFormat.RGB24, orig.mipmapCount > 1);
                t.name = name + "_P2";
                t.SetPixels32(px);
                t.Apply(true);
                t.Compress(true);                  // DXT1 like the original: 2048x2048 is ~2.7 MB instead of ~16 MB
                t.filterMode = orig.filterMode;
                t.wrapMode = orig.wrapMode;
                t.anisoLevel = orig.anisoLevel;
                t.Apply(false, true);              // upload and free the CPU copy
                Plugin.Log.LogInfo("P2 skin: " + name + " ready (" + (transparent > 0 ? "transparent background filled with " + mode + " key" : "key-color background") + ", " + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("F0") + " ms)");
                return t;
            }
            finally { UnityEngine.Object.Destroy(img); }
        }

        static SeinCharacter LocalSein()
        {
            if (P2Context.P1 != null) return P2Context.P1;
            return !P2Context.Inside ? Characters.Sein : null;
        }

        static bool ResolveSein(Component c, out SeinCharacter sein, out int seat)
        {
            Puppet puppet = Players.Of(c);
            if (puppet != null)
            {
                // Owned objects outside puppet.Sein (such as the Ori spirit companion) keep their native look.
                if (puppet.Sein != null && c.transform.IsChildOf(puppet.Sein.transform))
                {
                    sein = puppet.Sein;
                    seat = puppet.Seat;
                    return seat > 0;
                }
                sein = null;
                seat = 0;
                return false;
            }
            SeinCharacter local = LocalSein();
            if (local != null && c.transform.IsChildOf(local.transform))
            {
                sein = local;
                seat = Players.SeatOf(local);
                return seat > 0;
            }
            sein = null;
            seat = 0;
            return false;
        }

        static int TargetSeatForTint(int seat, bool customActive)
        {
            if (customActive) return 0;
            return SeatColorsEnabled && seat >= 2 ? seat : 1;
        }

        static void ApplyColor(Material m, int id, int targetSeat)
        {
            if (!m.HasProperty(s_color)) return;
            Color baseColor;
            if (!s_baseColors.TryGetValue(id, out baseColor))
            {
                Color current = m.GetColor(s_color);
                if (current.r + current.g + current.b <= 0.01f) return;
                baseColor = current;
                s_baseColors[id] = baseColor;
            }
            Color desired = targetSeat >= 2 ? MultiplyColor(baseColor, SeatTint(targetSeat)) : baseColor;
            if (m.GetColor(s_color) != desired) m.SetColor(s_color, desired);
        }

        static void ApplyRenderer(Renderer r, int targetSeat, Texture2D skin, Atlas atlas)
        {
            if (r == null) return;
            int id = r.GetInstanceID();
            bool needOwn = targetSeat != 1;
            if (!needOwn && !s_ownMaterial.Contains(id) && !s_baseColors.ContainsKey(id)) return;

            if (needOwn && s_ownMaterial.Add(id))
            {
                Material own = r.material; // clones once; sharedMaterial is then the clone
                if (own != null) own.name += " (P2)";
            }

            Material m = r.sharedMaterial;
            if (m == null) return;

            if (atlas != null) s_lastAtlas[id] = atlas;
            else s_lastAtlas.TryGetValue(id, out atlas);
            Texture originalTex = atlas != null ? atlas.Texture : null;

            if (skin != null)
            {
                if (m.GetTexture(s_mainTex) != skin) m.SetTexture(s_mainTex, skin);
                s_customTextured.Add(id);
            }
            else if (s_ownMaterial.Contains(id))
            {
                s_customTextured.Remove(id);
                if (originalTex != null && m.GetTexture(s_mainTex) != originalTex) m.SetTexture(s_mainTex, originalTex);
            }

            ApplyColor(m, id, targetSeat);
            s_appliedSeat[id] = targetSeat;
            s_trackedRenderers[id] = r;
        }

        static void ApplySein(SeinCharacter sein, int seat, bool force)
        {
            if (sein == null) return;
            int seinId = sein.GetInstanceID();
            s_trackedSeins[seinId] = sein;
            int prevSeinSeat;
            bool seatChanged = force || !s_seinSeats.TryGetValue(seinId, out prevSeinSeat) || prevSeinSeat != seat;

            Renderer main = sein.PlatformBehaviour != null && sein.PlatformBehaviour.Visuals != null
                ? sein.PlatformBehaviour.Visuals.SpriteRenderer : null;
            bool customOnMain = false;
            if (main != null)
            {
                int mainId = main.GetInstanceID();
                Atlas knownAtlas;
                Texture2D skin = null;
                if (s_lastAtlas.TryGetValue(mainId, out knownAtlas))
                    skin = seat == 2 && CustomSkinEnabled ? Get(knownAtlas) : null;
                else if (seat == 2 && HasSkin && !s_appliedSeat.ContainsKey(mainId))
                    skin = null; // BindTo will resolve whether the first atlas has a PNG override.

                customOnMain = skin != null || (seat == 2 && CustomSkinEnabled && s_customTextured.Contains(mainId));
                bool deferForSkin = !customOnMain && seat == 2 && HasSkin && knownAtlas == null && !s_appliedSeat.ContainsKey(mainId);
                if (!deferForSkin)
                {
                    int target = TargetSeatForTint(seat, customOnMain);
                    int prevTarget;
                    if (force || !s_appliedSeat.TryGetValue(mainId, out prevTarget) || prevTarget != target)
                        ApplyRenderer(main, target, skin, knownAtlas);
                }
            }

            if (seatChanged)
            {
                int effectTarget = TargetSeatForTint(seat, customOnMain);
                foreach (UberGhostTrail trail in sein.GetComponentsInChildren<UberGhostTrail>(true))
                {
                    if (trail != null && trail.Renderer != null)
                        ApplyRenderer(trail.Renderer, effectTarget, null, null);
                }
                ApplyChildRenderer(sein.transform, "feetTransform/light", effectTarget);
                ApplyChildRenderer(sein.transform, "feetTransform/lightTrail", effectTarget);
                s_seinSeats[seinId] = seat;
            }
        }

        static void ApplyChildRenderer(Transform root, string path, int targetSeat)
        {
            if (root == null) return;
            Transform t = root.Find(path);
            if (t == null) return;
            Renderer r = t.GetComponent<Renderer>();
            if (r != null) ApplyRenderer(r, targetSeat, null, null);
        }

        static void PruneDead()
        {
            if (s_trackedRenderers.Count > 0)
            {
                List<int> dead = null;
                foreach (KeyValuePair<int, Renderer> kv in s_trackedRenderers)
                    if (kv.Value == null) { if (dead == null) dead = new List<int>(); dead.Add(kv.Key); }
                if (dead != null)
                {
                    foreach (int id in dead)
                    {
                        s_trackedRenderers.Remove(id);
                        s_ownMaterial.Remove(id);
                        s_customTextured.Remove(id);
                        s_lastAtlas.Remove(id);
                        s_baseColors.Remove(id);
                        s_appliedSeat.Remove(id);
                    }
                }
            }
            if (s_trackedSeins.Count > 0)
            {
                List<int> deadSeins = null;
                foreach (KeyValuePair<int, SeinCharacter> kv in s_trackedSeins)
                    if (kv.Value == null) { if (deadSeins == null) deadSeins = new List<int>(); deadSeins.Add(kv.Key); }
                if (deadSeins != null)
                {
                    foreach (int id in deadSeins)
                    {
                        s_trackedSeins.Remove(id);
                        s_seinSeats.Remove(id);
                    }
                }
            }
        }

        internal static void ApplyAll(bool force)
        {
            bool colorsEnabled = SeatColorsEnabled;
            if (colorsEnabled != s_lastSeatColorsEnabled) { s_lastSeatColorsEnabled = colorsEnabled; force = true; }
            if (!force && s_trackedRenderers.Count == 0 && s_trackedSeins.Count == 0 && Players.Remotes.Count == 0 && Players.LocalSeat <= 1) return;
            PruneDead();

            SeinCharacter local = LocalSein();
            if (local != null) ApplySein(local, Players.SeatOf(local), force);
            foreach (Puppet p in Players.Remotes)
            {
                if (p != null && p.Sein != null) ApplySein(p.Sein, p.Seat, force);
            }
        }

        internal static void OnBindTo(MeshFilter filter, Atlas atlas)
        {
            if (filter == null || atlas == null) return;
            SeinCharacter sein;
            int seat;
            if (!ResolveSein(filter, out sein, out seat)) return;
            Renderer r = filter.GetComponent<Renderer>();
            if (r == null) return;

            bool isFeather = filter.GetComponent<GlideFeatherAnimator>() != null;
            Texture2D skin = seat == 2 && CustomSkinEnabled ? Get(atlas) : null;
            int targetSeat = isFeather ? (skin != null ? 0 : 1) : TargetSeatForTint(seat, skin != null);
            ApplyRenderer(r, targetSeat, skin, atlas);
            if (!isFeather && sein != null)
            {
                int prevSeinSeat;
                if (!s_seinSeats.TryGetValue(sein.GetInstanceID(), out prevSeinSeat) || prevSeinSeat != seat)
                    ApplySein(sein, seat, true);
            }
        }

        internal static void ResetForTest()
        {
            foreach (Texture2D t in s_ready.Values) if (t != null) UnityEngine.Object.Destroy(t);
            s_ready.Clear();
            s_failed.Clear();
            s_preload.Clear();
            s_sources = null;
            s_ownMaterial.Clear();
            s_customTextured.Clear();
            s_lastAtlas.Clear();
            s_baseColors.Clear();
            s_appliedSeat.Clear();
            s_trackedRenderers.Clear();
            s_trackedSeins.Clear();
            s_seinSeats.Clear();
            s_enabled = null;
            s_seatColors = null;
            s_folder = null;
            s_reloadKey = null;
            s_lastSeatColorsEnabled = true;
        }

        [HarmonyPatch(typeof(AtlasSpriteTextureBinder), "BindTo")]
        static class BindToPatch
        {
            static void Postfix(MeshFilter filter, Atlas atlas)
            {
                OnBindTo(filter, atlas);
            }
        }
    }
}
