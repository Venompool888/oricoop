using System;
using System.IO;
using BepInEx.Configuration;
using Game;
using OriCoop;
using UnityEngine;

static class SeatColorTests
{
    static int s_failed, s_cases;
    static readonly int s_mainTex = Shader.PropertyToID("_MainTex");
    static readonly int s_color = Shader.PropertyToID("_Color");
    static readonly int s_tintColor = Shader.PropertyToID("_TintColor");

    static void Run(string name, Action test)
    {
        s_cases++;
        ResetWorld();
        try { test(); Console.WriteLine("ok " + name); }
        catch (Exception e) { s_failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
    }

    static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    static void NearColor(Color expected, Color actual, string label)
    {
        float dr = Math.Abs(expected.r - actual.r);
        float dg = Math.Abs(expected.g - actual.g);
        float db = Math.Abs(expected.b - actual.b);
        float da = Math.Abs(expected.a - actual.a);
        if (dr > 0.002f || dg > 0.002f || db > 0.002f || da > 0.002f)
            throw new Exception(label + ": expected " + expected + ", got " + actual);
    }

    static float ColorDist(Color a, Color b)
    {
        float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
        return (float)Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    static void ResetWorld()
    {
        P2Skin.ResetForTest();
        Characters.Sein = null;
        P2Context.P1 = null;
        P2Context.Inside = false;
        Players.AssignedSeat = 0;
        Players.Remotes.Clear();
        NetPlay.Enabled = false;
        NetPlay.IsHost = true;
        NetPlay.RemoteSeats = new int[0];
        Resources.Atlases = new Atlas[0];
        Input.PressedKey = null;
    }

    struct Rig
    {
        public SeinCharacter Sein;
        public MeshFilter MainFilter;
        public Renderer MainRenderer;
        public MeshFilter FeatherFilter;
        public Renderer FeatherRenderer;
        public Renderer GhostTrailRenderer;
        public Renderer GlowRenderer;
        public Renderer SparkleTrailRenderer;
    }

    static Material MakeBaseMaterial(Texture2D tex, Color baseColor)
    {
        Material m = new Material { name = "OriUberPrefab" };
        m.SetTexture(s_mainTex, tex);
        m.SetColor(s_color, baseColor);
        m.SetColor(s_tintColor, Color.clear);
        return m;
    }

    static Rig MakeOri(string name, Material sharedMat)
    {
        GameObject root = new GameObject(name);
        SeinCharacter sein = root.AddComponent<SeinCharacter>();

        GameObject spriteGo = root.AddChild("sprite");
        MeshFilter mf = spriteGo.AddComponent<MeshFilter>();
        Renderer r = spriteGo.AddComponent<Renderer>();
        r.sharedMaterial = sharedMat;
        sein.PlatformBehaviour.Visuals.SpriteRenderer = r;

        GameObject ghostGo = spriteGo.AddChild("ghostTrailForDarkness");
        UberGhostTrail trail = ghostGo.AddComponent<UberGhostTrail>();
        Renderer ghostR = ghostGo.AddComponent<Renderer>();
        ghostR.sharedMaterial = sharedMat;
        trail.Renderer = ghostR;

        GameObject feet = root.AddChild("feetTransform");
        GameObject lightGo = feet.AddChild("light");
        Renderer lightR = lightGo.AddComponent<Renderer>();
        lightR.sharedMaterial = new Material(sharedMat) { name = "OriGlow" };

        GameObject sparkleGo = feet.AddChild("lightTrail");
        Renderer sparkleR = sparkleGo.AddComponent<Renderer>();
        sparkleR.sharedMaterial = new Material(sharedMat) { name = "OriSparkle" };

        GameObject featherGo = feet.AddChild("glideSprite");
        featherGo.AddComponent<GlideFeatherAnimator>();
        MeshFilter featherMf = featherGo.AddComponent<MeshFilter>();
        Renderer featherR = featherGo.AddComponent<Renderer>();
        featherR.sharedMaterial = new Material(sharedMat) { name = "KuroFeather" };

        return new Rig
        {
            Sein = sein,
            MainFilter = mf,
            MainRenderer = r,
            FeatherFilter = featherMf,
            FeatherRenderer = featherR,
            GhostTrailRenderer = ghostR,
            GlowRenderer = lightR,
            SparkleTrailRenderer = sparkleR
        };
    }

    static Atlas MakeAtlas(string name, int w = 4, int h = 4)
    {
        Texture2D tex = new Texture2D(w, h) { name = name };
        return new Atlas { name = name + "Meta", Texture = tex, ScreenMode = UberScreenMode.Red };
    }

    static int Main()
    {
        Run("SeatTint keeps seat 1 vanilla white and gives seats 2..4 distinct luminous colors", delegate {
            Color c1 = P2Skin.SeatTint(1);
            Color c0 = P2Skin.SeatTint(0);
            Color c2 = P2Skin.SeatTint(2);
            Color c3 = P2Skin.SeatTint(3);
            Color c4 = P2Skin.SeatTint(4);

            NearColor(Color.white, c1, "seat 1");
            NearColor(Color.white, c0, "seat 0 boundary");

            // Seat 2: warm gold derived from Roles.ColorOf(2)
            Check(c2.r >= 0.99f && c2.g > 0.75f && c2.g < 0.92f && c2.b < 0.60f, "seat 2 warm gold: " + c2);
            // Seat 3: luminous mint green derived from Roles.ColorOf(3)
            Check(c3.g >= 0.99f && c3.g > c3.r && c3.g > c3.b && c3.r > 0.50f, "seat 3 mint green: " + c3);
            // Seat 4: luminous coral/rose derived from Roles.ColorOf(4)
            Check(c4.r >= 0.99f && c4.b > c4.g && c4.g >= 0.55f, "seat 4 coral/rose: " + c4);

            Color[] all = { c1, c2, c3, c4 };
            for (int i = 0; i < all.Length; i++)
                for (int j = i + 1; j < all.Length; j++)
                    Check(ColorDist(all[i], all[j]) > 0.30f, "seats " + (i + 1) + " and " + (j + 1) + " too close: " + ColorDist(all[i], all[j]));

            // UberShader neutral scale (0.5 grey) is preserved for seat 1 and scaled cleanly for seat 2.
            Color baseGrey = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            NearColor(baseGrey, P2Skin.MultiplyColor(baseGrey, c1), "multiply seat 1");
            Color scaledGold = P2Skin.MultiplyColor(baseGrey, c2);
            NearColor(new Color(0.5f * c2.r, 0.5f * c2.g, 0.5f * c2.b, 0.5f), scaledGold, "multiply seat 2 preserves alpha & scale");
        });

        Run("puppet seat 2/3/4 tinting works out-of-the-box with zero PNG files and leaves P1 + companion vanilla", delegate {
            Color baseColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            Atlas atlas = MakeAtlas("seinPlatformingAtlas0");
            Material prefabMat = MakeBaseMaterial(atlas.Texture, baseColor);

            Rig p1 = MakeOri("P1", prefabMat);
            Characters.Sein = p1.Sein;
            P2Context.P1 = p1.Sein;

            Rig p2 = MakeOri("P2", prefabMat);
            Puppet puppet2 = new Puppet { Seat = 2, IsLocal = false, Sein = p2.Sein };
            GameObject compGo = new GameObject("ori_P2");
            Renderer compR = compGo.AddComponent<Renderer>();
            compR.sharedMaterial = new Material(prefabMat) { name = "OriCompanion" };
            puppet2.Owned.Add(compGo);
            puppet2.Companion = compGo;
            Players.Remotes.Add(puppet2);

            Rig p3 = MakeOri("P3", prefabMat);
            Players.Remotes.Add(new Puppet { Seat = 3, IsLocal = true, Sein = p3.Sein });

            Rig p4 = MakeOri("P4", prefabMat);
            Players.Remotes.Add(new Puppet { Seat = 4, IsLocal = false, Sein = p4.Sein });

            // Note: P2Skin.Init was NOT called (s_sources == null) - must still tint out-of-the-box.
            P2Skin.OnBindTo(p1.MainFilter, atlas);
            P2Skin.OnBindTo(p2.MainFilter, atlas);
            P2Skin.OnBindTo(p3.MainFilter, atlas);
            P2Skin.OnBindTo(p4.MainFilter, atlas);
            P2Skin.OnBindTo(p2.FeatherFilter, atlas);

            // P1 stays vanilla white on the shared prefab material.
            Check(ReferenceEquals(p1.MainRenderer.sharedMaterial, prefabMat), "P1 should keep shared prefab material");
            NearColor(baseColor, p1.MainRenderer.sharedMaterial.GetColor(s_color), "P1 main color");
            NearColor(baseColor, prefabMat.GetColor(s_color), "shared prefab material untouched");

            // P2, P3, P4 get cloned materials and seat tints across body + glow + trails.
            Check(!ReferenceEquals(p2.MainRenderer.sharedMaterial, prefabMat), "P2 must clone material");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.MainRenderer.sharedMaterial.GetColor(s_color), "P2 main color");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.GhostTrailRenderer.sharedMaterial.GetColor(s_color), "P2 ghost trail");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.GlowRenderer.sharedMaterial.GetColor(s_color), "P2 glow");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.SparkleTrailRenderer.sharedMaterial.GetColor(s_color), "P2 sparkle trail");
            NearColor(Color.clear, p2.MainRenderer.sharedMaterial.GetColor(s_tintColor), "P2 _TintColor left free for FlashSprite");

            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(3)), p3.MainRenderer.sharedMaterial.GetColor(s_color), "P3 main color");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(4)), p4.MainRenderer.sharedMaterial.GetColor(s_color), "P4 main color");

            // Companion and Kuro feather are not tinted.
            NearColor(baseColor, compR.sharedMaterial.GetColor(s_color), "companion stays blue-white");
            NearColor(baseColor, p2.FeatherRenderer.sharedMaterial.GetColor(s_color), "feather stays original color");
        });

        Run("local seat >= 2 (online guest Characters.Sein) is tinted while host stand-in seat 1 stays white", delegate {
            Color baseColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            Atlas atlas = MakeAtlas("seinPlatformingAtlas0");
            Material prefabMat = MakeBaseMaterial(atlas.Texture, baseColor);

            NetPlay.Enabled = true;
            NetPlay.IsHost = false;
            Players.AssignedSeat = 2;

            Rig ownGuest = MakeOri("GuestOwnSein", prefabMat);
            Characters.Sein = ownGuest.Sein;
            P2Context.P1 = ownGuest.Sein;

            Rig hostPuppet = MakeOri("HostStandIn", prefabMat);
            Players.Remotes.Add(new Puppet { Seat = 1, IsLocal = false, Sein = hostPuppet.Sein });

            // Preload / Tick applies tint immediately even before BindTo runs (idle frame).
            P2Skin.Preload();
            Check(!ReferenceEquals(ownGuest.MainRenderer.sharedMaterial, prefabMat), "guest own Ori cloned material");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), ownGuest.MainRenderer.sharedMaterial.GetColor(s_color), "guest own Ori tinted gold");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), ownGuest.GlowRenderer.sharedMaterial.GetColor(s_color), "guest own glow tinted gold");

            // BindTo also keeps guest seat 2 gold and host stand-in seat 1 vanilla white.
            P2Skin.OnBindTo(ownGuest.MainFilter, atlas);
            P2Skin.OnBindTo(hostPuppet.MainFilter, atlas);
            Check(ReferenceEquals(hostPuppet.MainRenderer.sharedMaterial, prefabMat), "host seat 1 puppet keeps shared prefab material");
            NearColor(baseColor, hostPuppet.MainRenderer.sharedMaterial.GetColor(s_color), "host seat 1 puppet stays white");
        });

        Run("custom PNG skin override for P2 skips double-tinting and reverts cleanly when removed", delegate {
            string tempDir = Path.Combine(Path.GetTempPath(), "oricoop_seatcolor_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // Valid stub PNG bytes: 'P','N','G', width=4, height=4
                File.WriteAllBytes(Path.Combine(tempDir, "atlasA.png"), new byte[] { (byte)'P', (byte)'N', (byte)'G', 4, 4 });

                ConfigFile cfg = new ConfigFile();
                cfg.Bind("Skin", "Folder", tempDir, "");
                P2Skin.Init(cfg);

                Color baseColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
                Atlas atlasA = MakeAtlas("atlasA", 4, 4);
                Atlas atlasB = MakeAtlas("atlasB", 4, 4);
                Material prefabMat = MakeBaseMaterial(atlasA.Texture, baseColor);

                Rig p1 = MakeOri("P1", prefabMat);
                Characters.Sein = p1.Sein;
                P2Context.P1 = p1.Sein;

                Rig p2 = MakeOri("P2", prefabMat);
                Players.Remotes.Add(new Puppet { Seat = 2, IsLocal = false, Sein = p2.Sein });

                Rig p3 = MakeOri("P3", prefabMat);
                Players.Remotes.Add(new Puppet { Seat = 3, IsLocal = false, Sein = p3.Sein });

                // P2 on atlasA gets the custom PNG texture and NO gold double-tint.
                P2Skin.OnBindTo(p2.MainFilter, atlasA);
                Texture boundA = p2.MainRenderer.sharedMaterial.GetTexture(s_mainTex);
                Check(boundA != null && !ReferenceEquals(boundA, atlasA.Texture) && boundA.name == "atlasA_P2", "P2 atlasA uses custom PNG texture");
                NearColor(baseColor, p2.MainRenderer.sharedMaterial.GetColor(s_color), "P2 custom PNG must NOT be double-tinted");

                // P3 on atlasA does NOT get P2's custom PNG; P3 keeps atlasA and gets Seat 3 mint green tint.
                P2Skin.OnBindTo(p3.MainFilter, atlasA);
                Check(ReferenceEquals(p3.MainRenderer.sharedMaterial.GetTexture(s_mainTex), atlasA.Texture), "P3 keeps original atlasA texture");
                NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(3)), p3.MainRenderer.sharedMaterial.GetColor(s_color), "P3 gets seat 3 mint tint");

                // P2 switching to unskinned atlasB restores original texture and applies Seat 2 gold tint.
                P2Skin.OnBindTo(p2.MainFilter, atlasB);
                Check(ReferenceEquals(p2.MainRenderer.sharedMaterial.GetTexture(s_mainTex), atlasB.Texture), "P2 unskinned atlasB uses original texture");
                NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.MainRenderer.sharedMaterial.GetColor(s_color), "P2 unskinned atlasB gets gold tint");

                // Back on atlasA, then remove PNG and Reload while idle: restores atlasA.Texture + applies gold tint.
                P2Skin.OnBindTo(p2.MainFilter, atlasA);
                NearColor(baseColor, p2.MainRenderer.sharedMaterial.GetColor(s_color), "P2 back on custom atlasA untinted");
                File.Delete(Path.Combine(tempDir, "atlasA.png"));
                P2Skin.Reload();
                Check(ReferenceEquals(p2.MainRenderer.sharedMaterial.GetTexture(s_mainTex), atlasA.Texture), "Reload without PNG restores original atlasA texture");
                NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), p2.MainRenderer.sharedMaterial.GetColor(s_color), "Reload without PNG falls back to Seat 2 gold tint");
            }
            finally { try { Directory.Delete(tempDir, true); } catch { } }
        });

        Run("returning to seat 1 (title / offline / SeatsRenamed / SeatColors disabled) resets tint cleanly back to white", delegate {
            Color baseColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            Atlas atlas = MakeAtlas("seinPlatformingAtlas0");
            Material prefabMat = MakeBaseMaterial(atlas.Texture, baseColor);

            ConfigFile cfg = new ConfigFile();
            var seatColorsCfg = cfg.Bind("Skin", "SeatColors", true, "");
            P2Skin.Init(cfg);

            NetPlay.Enabled = true;
            NetPlay.IsHost = false;
            Players.AssignedSeat = 2;

            Rig own = MakeOri("LocalSein", prefabMat);
            Characters.Sein = own.Sein;
            P2Context.P1 = own.Sein;
            P2Skin.Tick();
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(2)), own.MainRenderer.sharedMaterial.GetColor(s_color), "initially seat 2 gold");

            // Seat renamed from 2 to 3 updates immediately via SeatsRenamed without BindTo.
            Players.AssignedSeat = 3;
            Players.RaiseSeatsRenamed(new int[] { 0, 0, 3, 0, 0 });
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(3)), own.MainRenderer.sharedMaterial.GetColor(s_color), "renamed to seat 3 mint");
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(3)), own.GhostTrailRenderer.sharedMaterial.GetColor(s_color), "ghost trail updated to seat 3");

            // Disabling SeatColors reverts to vanilla white, re-enabling restores seat 3.
            seatColorsCfg.Value = false;
            P2Skin.Tick();
            NearColor(baseColor, own.MainRenderer.sharedMaterial.GetColor(s_color), "SeatColors=false resets to baseColor");
            seatColorsCfg.Value = true;
            P2Skin.Tick();
            NearColor(P2Skin.MultiplyColor(baseColor, P2Skin.SeatTint(3)), own.MainRenderer.sharedMaterial.GetColor(s_color), "SeatColors=true restores seat 3");

            // Leaving online / returning to title (AssignedSeat=0, NetPlay.Enabled=false -> LocalSeat=1) resets to vanilla white.
            Players.AssignedSeat = 0;
            NetPlay.Enabled = false;
            P2Skin.Tick();
            NearColor(baseColor, own.MainRenderer.sharedMaterial.GetColor(s_color), "returning to seat 1 resets main sprite");
            NearColor(baseColor, own.GhostTrailRenderer.sharedMaterial.GetColor(s_color), "returning to seat 1 resets ghost trail");
            NearColor(baseColor, own.GlowRenderer.sharedMaterial.GetColor(s_color), "returning to seat 1 resets glow");
            NearColor(baseColor, own.SparkleTrailRenderer.sharedMaterial.GetColor(s_color), "returning to seat 1 resets sparkle trail");
        });

        Console.WriteLine("SeatColorTests: " + (s_cases - s_failed) + "/" + s_cases + " passed");
        return s_failed == 0 ? 0 : 1;
    }
}
