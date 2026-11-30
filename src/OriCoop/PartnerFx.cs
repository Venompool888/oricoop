using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Game;
using HarmonyLib;
using UnityEngine;

using OriCoop.Seams;
using OriCoop.Rules;

namespace OriCoop
{
    // Partner visuals (playtest 2026-11-16, P4):
    // - Online the partner's Ori is a puppet that never takes damage here (NetPlay.PuppetNoDamage), so its hurt flash,
    //   hurt animation, knockback and death burst never showed. The owner's game now sends message 66 when its own Ori
    //   is hurt or goes down, and this PC replays the game's own hurt / death visuals on the puppet
    //   (SeinDamageReciever: sound, HurtEffect, red FlashSprite, HurtAnimation + knockback, DeathEffectProvider).
    // - A downed Ori (local or online) skips the game's OnKill, so its death burst is played here too.
    // - Revive: the game's own checkpoint-respawn glow (SeinHealthController.RespawnEffect) plus a native chime, the
    //   revived Ori hidden for GlowSeconds and then faded in from white. Both PCs play it from the revive messages they
    //   already get (no extra message).
    //   66 PuppetFx  owner -> others   { byte seat, byte kind (0 hurt, 1 down), byte damageType, byte flags (1 badly hurt), float drop, float forceX }  reliable
    // - T-116: a device's extra local players (T-059) are puppets too, but that device owns them: their hurt / down is
    //   reported by it like its own Ori's (with their seat), and their death burst plays there.
    public static class PartnerFx
    {
        static IRulesHost Host { get { return SessionRules.Host; } }
        public const byte MsgPuppetFx = 66;
        public const byte MsgSoulLink = 80;   // docs/net-msg-ids.md (T-029)
        public const byte MsgBashFx = 105;    // T-267: remote Bash aim arrow & deflected projectile feedback (ignored by older net16)
        public const byte KindHurt = 0, KindDown = 1;
        public const float GlowSeconds = 0.55f, FadeSeconds = 0.4f;

        // counters for tests / logs
        public static int HurtSent, DownSent, HurtReceived, DownReceived, HurtPlayed, DownPlayed, LocalDownPlayed;
        public static int RevivesPlayed, ReviveEffects, ReviveSounds;
        public static string LastReviveEffect = "", LastReviveSound = "";
        public static float LastHurtPlayedAt = -1f, LastReviveAt = -1f;
        public static bool LastHurtStateOn, LastHurtAnimOn;
        public static int SoulLinksSent, SoulLinksReceived;
        public static int BashAimsSent, BashAimUpdatesSent, BashAimsReceived, BashDeflectsSent, BashDeflectsReceived, BashDeflectsApplied, BashDeflectsSpawned;

        static bool s_registered;

        static void Log(string msg)
        {
            Services.Log.Info("[fx " + DateTime.Now.ToString("HH:mm:ss.fff") + " t=" + Time.time.ToString("F2") + "] " + msg);
        }

        public static void EnsureRegistered()
        {
            if (s_registered) return;
            s_registered = true;
            Services.Net.On(MsgPuppetFx, OnNetPuppetFx);
            Services.Net.On(MsgSoulLink, OnNetSoulLink);
            Services.Net.On(MsgBashFx, OnNetBashFx);
            Services.Net.SessionEnded += ClearAllBashState;
            Services.Net.PlayerLeft += ClearBashSeat;
            // Guests only talk to the P2P host: it relays their cast notices and Bash FX to the other guests.
            if (!PushBlockSync.s_mutateNoForward) Services.Net.Forward(MsgSoulLink, MsgBashFx);
        }
        // Test: send the cast notice without changing the room save.
        internal static void TestSendSoulLink() { TestSendSoulLink(Host.LocalSeat); }
        // seat: the seat the message names (a test may name one that no player can have).
        internal static void TestSendSoulLink(int seat)
        {
            if (Host.P1 == null) return;
            Vector3 at = Host.P1.Position;
            Services.Net.Send(MsgSoulLink, true, w => { w.Write((byte)seat); w.Write(at.x); w.Write(at.y); w.Write(at.z); });
        }

        // Message 80 only announces the cast. The accepted room save supplies the native marker.
        [HarmonyPatch(typeof(SeinSoulFlame), "CastSoulFlame")]
        static class SoulLinkWatch
        {
            static void Postfix(SeinCharacter ___m_sein)
            {
                try
                {
                    if (!Online || ___m_sein != Host.P1 && !OwnedLocalPuppet(___m_sein)) return;
                    int seat = Host.SeatOf(___m_sein);
                    if (seat < 1) return;
                    Vector3 at = Host.P1.SoulFlame.SoulFlamePosition;
                    Services.Net.Send(MsgSoulLink, true, w => { w.Write((byte)seat); w.Write(at.x); w.Write(at.y); w.Write(at.z); });
                    SoulLinksSent++;
                    Log("soul link of P" + seat + " at " + at + " sent to the other devices");
                }
                catch (Exception e) { Services.Log.Warn("soul link send: " + e.Message); }
            }
        }

        static void OnNetSoulLink(BinaryReader r)
        {
            int seat = r.ReadByte();
            if (seat < 1 || seat > Players.MaxSeats || Players.IsLocal(seat)) return;
            SoulLinksReceived++;
            NetHud.Toast(L10n.F("revive.link_made", Roles.Tag(seat)));
        }

        static bool Online { get { return Services.Net.Enabled && Services.Net.Connected && Host.P1 != null; } }

        // An extra local player of this device (T-059): a puppet that this device, not the network, drives.
        static bool OwnedLocalPuppet(SeinCharacter s)
        {
            Puppet p = Players.OfSein(s);
            return p != null && p.IsLocal;
        }

        // ---- owner side: our Ori was hurt / went down ---------------------------------------------------------------
        struct Before { public SeinCharacter Sein; public float Health; public bool Downed; public Vector3 Pos; public bool Badly; }

        // The game's own "badly hurt" sound choice: the damage after difficulty scaling vs BadlyHurtAmount.
        static bool BadlyHurt(SeinDamageReciever dr, Damage damage)
        {
            if (damage == null) return false;
            float a = Mathf.Round(damage.Amount);
            if (a < 100f && DifficultyController.Instance != null)
            {
                DifficultyMode m = DifficultyController.Instance.Difficulty;
                if (m == DifficultyMode.Easy)
                {
                    if (damage.Type != DamageType.Lava && damage.Type != DamageType.Spikes) a /= 2f;
                    else { int n = Mathf.RoundToInt(a / 4f); if (n > 3) n = Mathf.FloorToInt((n - 3) * 0.5f) + 3; a = n * 4; }
                }
                else if (m == DifficultyMode.Hard) { a *= 2f; if (a < 8f) a = 8f; }
            }
            return a >= dr.BadlyHurtAmount;
        }

        [HarmonyPatch(typeof(SeinDamageReciever), "OnRecieveDamage")]
        static class HurtWatch
        {
            [HarmonyPriority(Priority.First)]
            static void Prefix(SeinDamageReciever __instance, Damage damage, out Before __state)
            {
                __state = new Before();
                try
                {
                    SeinCharacter s = __instance.Sein;
                    if (s == null) return;
                    __state.Sein = s;
                    __state.Health = s.Mortality.Health.Amount;
                    __state.Downed = Revive.IsDowned(s);
                    __state.Pos = s.Position;
                    __state.Badly = BadlyHurt(__instance, damage);
                }
                catch (Exception) { }
            }

            static void Postfix(SeinDamageReciever __instance, Damage damage, Before __state)
            {
                try { After(__instance, damage, __state); }
                catch (Exception e) { Services.Log.Warn("[fx] hurt watch failed: " + e.Message); }
            }
        }

        static void After(SeinDamageReciever dr, Damage damage, Before b)
        {
            SeinCharacter s = b.Sein;
            if (s == null || b.Downed) return;
            float now = s.Mortality.Health.Amount;
            bool downNow = Revive.IsDowned(s);
            float drop = b.Health - now;
            if (!downNow && drop <= 0f) return;      // not accepted (invincible, immortal, puppet, ...)
            bool ownedHere = s == Host.P1 || OwnedLocalPuppet(s);   // T-116: our extra local players are ours too
            if (Services.Net.Enabled && Host.IsPuppet(s) && !ownedHere) return; // another device's Ori: its owner's game reports it
            DamageType type = damage != null ? damage.Type : DamageType.Spikes;
            float forceX = damage != null ? damage.Force.x : 0f;

            if (downNow)
            {
                // The game's OnKill was skipped (downed instead): play its death burst ourselves.
                PlayDeath(s, b.Pos, type, Mathf.Max(drop, 1f));
                LocalDownPlayed++;
                Log("P" + Host.SeatOf(s) + " down: death burst played locally at " + b.Pos + " (" + type + ")");
                Host.Trace("player", "down.fx", "who", "P" + Host.SeatOf(s), "local", 1, "pos", b.Pos, "type", type);
            }
            if (!ownedHere || !Online) return;
            EnsureRegistered();
            int seat = Host.SeatOf(s);
            if (seat < 1) return;
            if (now <= 0f) downNow = true;           // a real death (both down): the game shows ours, the partner sees the burst
            byte kind = downNow ? KindDown : KindHurt;
            float d = drop;
            Services.Net.Send(MsgPuppetFx, true, w => { w.Write((byte)seat); w.Write(kind); w.Write((byte)type); w.Write((byte)(b.Badly ? 1 : 0)); w.Write(d); w.Write(forceX); });
            if (downNow) DownSent++; else HurtSent++;
            Log("sent " + (downNow ? "down" : "hurt") + " seat=" + seat + " drop=" + d.ToString("F1") + " type=" + type + " forceX=" + forceX.ToString("F1"));
            Host.Trace("player", downNow ? "down.send" : "hurt.send", "who", "P" + seat, "drop", d, "type", type, "badly", b.Badly, "forceX", forceX);
        }

        // ---- other side: replay on the puppet ------------------------------------------------------------------------
        static void OnNetPuppetFx(BinaryReader r)
        {
            int seat = r.ReadByte();
            byte kind = r.ReadByte();
            DamageType type = (DamageType)r.ReadByte();
            bool badly = (r.ReadByte() & 1) != 0;
            float drop = r.ReadSingle();
            float forceX = r.ReadSingle();
            if (kind == KindDown) DownReceived++; else HurtReceived++;
            SeinCharacter s = Revive.SeinAt(seat);
            if (s == null || s == Host.P1 || OwnedLocalPuppet(s)) { Log("got " + kind + " for seat " + seat + " but no puppet"); return; }
            try
            {
                if (kind == KindDown) { PlayDeath(s, s.Position, type, Mathf.Max(drop, 1f)); DownPlayed++; }
                else PlayHurt(s, type, badly, drop, forceX);
                Log("partner P" + seat + " " + (kind == KindDown ? "down: death burst" : "hurt: flash + animation") + " played on the puppet (drop=" + drop.ToString("F1") + ", " + type + ")");
                if (kind == KindDown) Host.Trace("player", "down.fx", "who", "P" + seat, "local", 0, "pos", s.Position, "type", type);
                else Host.Trace("player", "hurt.anim", "who", "P" + seat, "played", 1, "state", LastHurtStateOn, "anim", LastHurtAnimOn, "drop", drop, "type", type);
            }
            catch (Exception e) { Services.Log.Warn("[fx] puppet " + kind + " failed: " + e); }
        }

        static readonly System.Reflection.FieldInfo s_hurtTime = AccessTools.Field(typeof(SeinDamageReciever), "m_hurtTimeRemaining");

        // The cosmetic half of SeinDamageReciever.OnRecieveDamage, on a puppet.
        public static void PlayHurt(SeinCharacter s, DamageType type, bool badly, float drop, float forceX)
        {
            SeinDamageReciever dr = s.Mortality.DamageReciever;
            if (dr == null || !s.gameObject.activeInHierarchy || Revive.IsDowned(s)) return;
            Damage dmg = new Damage(drop, new Vector2(forceX, 0f), s.Position, type, null);
            SeparateMaterials();
            PlaySound(badly ? dr.SeinBadlyHurtSound : dr.SeinHurtSound, dmg, s);
            try { Attacking.DamageDisplayText.Create(new Damage(Mathf.Max(1f, Mathf.Round(drop / 4f)), Vector2.zero, s.Position, type, null), s.transform); } catch (Exception) { }
            dr.StartCoroutine(dr.FlashSprite());
            if (type != DamageType.Drowning)
            {
                PlatformMovement pm = dr.PlatformMovement;
                if (dr.HurtEffect != null)
                {
                    GameObject fx = (GameObject)InstantiateUtility.Instantiate(dr.HurtEffect);
                    fx.transform.position = dr.transform.position;
                    Vector3 v = (Vector3)pm.LocalSpeed.normalized + new Vector3(forceX, 0f, 0f).normalized;
                    fx.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * 57.29578f);
                }
                dr.Active = true;
                pm.LocalSpeed = forceX > 0f ? dr.HurtSpeed : new Vector2(-dr.HurtSpeed.x, dr.HurtSpeed.y);
                if (s_hurtTime != null) s_hurtTime.SetValue(dr, dr.HurtDuration);
                var st = s.PlatformBehaviour.Visuals.Animation.Play(dr.HurtAnimation, 140, dr.ShouldHurtAnimationKeepPlaying);
                LastHurtStateOn = dr.Active;
                LastHurtAnimOn = st != null && dr.HurtAnimation != null;
            }
            HurtPlayed++;
            LastHurtPlayedAt = Time.time;
        }

        // The game's death burst (SeinDamageReciever.InstantiateDeathEffect) and death sound, at `at`.
        public static void PlayDeath(SeinCharacter s, Vector3 at, DamageType type, float amount)
        {
            SeinDamageReciever dr = s.Mortality.DamageReciever;
            if (dr == null) return;
            Damage dmg = new Damage(amount, Vector2.zero, at, type, null);
            PlaySound(dr.SeinDeathSound, dmg, null, at);
            if (dr.DeathEffectProvider == null) return;
            GameObject prefab = dr.DeathEffectProvider.Prefab(new DamageContext(dmg));
            if (prefab == null) return;
            GameObject go = (GameObject)InstantiateUtility.Instantiate(prefab);
            try { dmg.DealToComponents(go); } catch (Exception) { }
            Transform mirror = s.PlatformBehaviour.Visuals.SpriteMirror.transform;
            go.transform.position = new Vector3(at.x, at.y, mirror.position.z);
            go.transform.localScale = mirror.localScale;
            go.transform.localRotation = mirror.localRotation;
        }

        static void PlaySound(DamageBasedSoundProvider p, Damage dmg, SeinCharacter attach, Vector3? at = null)
        {
            if (p == null) return;
            SoundDescriptor sd = p.GetSoundForDamage(dmg);
            if (sd == null) return;
            Vector3 pos = at ?? (attach != null ? attach.Position : Vector3.zero);
            SoundPlayer sp = Core.Sound.Play(sd, pos, null);
            if (sp != null && attach != null) sp.AttachTo = attach.PlatformBehaviour.transform;
        }

        // ---- revive --------------------------------------------------------------------------------------------------
        // Preferred native chimes, by SoundProvider asset name (first one found wins); fallback: soul-link "ready".
        // Picked by listening to the game's sound providers: Ori's own respawn sound first.
        public static readonly string[] ReviveSoundNames = { "seinRespawnSoundProvider", "seinSoulFlameReadySoundProvider", "checkpointSpawnSoundProvider" };
        static SoundProvider s_reviveSound;

        static SoundProvider ReviveSound(SeinCharacter s)
        {
            if (s_reviveSound != null) return s_reviveSound;
            if (ReviveSoundNames.Length > 0)
            {
                try
                {
                    SoundProvider[] all = Resources.FindObjectsOfTypeAll<SoundProvider>();
                    foreach (string n in ReviveSoundNames)
                        foreach (SoundProvider p in all)
                            if (p != null && p.name == n) { s_reviveSound = p; return p; }
                }
                catch (Exception) { }
            }
            SeinCharacter src = Host.P1 ?? s;
            // Not cached: a named provider may only be loaded later.
            return src != null && src.SoulFlame != null ? src.SoulFlame.SoulFlameReadySoundProvider : null;
        }

        // Glow -> reappear on the revived Ori `s`, centred at `at` (where it comes back).
        public static void PlayRevive(SeinCharacter s, Vector3 at)
        {
            if (s == null) return;
            try
            {
                RevivesPlayed++;
                LastReviveAt = Time.time;
                GameObject glowPrefab = s.Mortality.Health.RespawnEffect;
                if (glowPrefab == null && Host.P1 != null) glowPrefab = Host.P1.Mortality.Health.RespawnEffect;
                if (glowPrefab != null)
                {
                    InstantiateUtility.Instantiate(glowPrefab, at, Quaternion.identity);
                    ReviveEffects++;
                    LastReviveEffect = glowPrefab.name;
                }
                SoundProvider sp = ReviveSound(s);
                if (sp != null)
                {
                    SoundDescriptor sd = sp.GetSound(null);
                    if (sd != null) { Core.Sound.Play(sd, at, null); ReviveSounds++; LastReviveSound = sp.name; }
                }
                Runner.Get().StartCoroutine(Reappear(s));
                if (ReviveHook != null) { try { ReviveHook(s); } catch (Exception) { } }
                Host.Trace("player", "revive.fx", "who", "P" + Host.SeatOf(s), "pos", at, "glow", glowPrefab != null ? glowPrefab.name : "none", "sound", sp != null ? sp.name : "none");
                Log("revive P" + Host.SeatOf(s) + " at " + at + ": glow=" + (glowPrefab != null ? glowPrefab.name : "none") + " sound=" + (sp != null ? sp.name : "none"));
            }
            catch (Exception e) { Services.Log.Warn("[fx] revive effect failed: " + e); }
        }

        // One running revive sequence per Ori; a newer one takes over the renderers the older one hid.
        sealed class FxState { public int Token; public List<Renderer> Hidden = new List<Renderer>(); }
        static readonly Dictionary<int, FxState> s_fx = new Dictionary<int, FxState>();

        static IEnumerator Reappear(SeinCharacter s)
        {
            int id = s.GetInstanceID();
            FxState st;
            if (!s_fx.TryGetValue(id, out st)) { st = new FxState(); s_fx[id] = st; }
            int token = ++st.Token;
            SeparateMaterials();
            foreach (Renderer r in s.GetComponentsInChildren<Renderer>(false)) if (r.enabled) { r.enabled = false; st.Hidden.Add(r); }
            SeinDamageReciever dr = s.Mortality.DamageReciever;
            float t = 0f;
            while (t < GlowSeconds)
            {
                yield return null; t += Time.deltaTime;
                if (s == null) { s_fx.Remove(id); yield break; }
                if (st.Token != token) yield break;          // superseded: the newer sequence owns st.Hidden
                if (Revive.IsDowned(s)) { HandBackToRevive(s, st); yield break; }
            }
            foreach (Renderer r in st.Hidden) if (r != null) r.enabled = true;
            st.Hidden.Clear();
            for (t = 0f; t < FadeSeconds; t += Time.deltaTime)
            {
                if (s == null || dr == null || st.Token != token || Revive.IsDowned(s)) break;
                float a = 1f - t / FadeSeconds;
                dr.SpriteMaterialTintColor(new Color(a, a, a, a));
                yield return null;
            }
            if (dr != null && (st.Token == token)) dr.SpriteMaterialTintColor(new Color(0f, 0f, 0f, 0f));
            if (st.Token == token) s_fx.Remove(id);
        }

        // Downed again during the glow: Revive now hides this Ori; give it the renderers we hid so its restore shows them.
        static void HandBackToRevive(SeinCharacter s, FxState st)
        {
            Revive.Downed d = Revive.DownedAtSeat(Host.SeatOf(s));
            if (d != null) { foreach (Renderer r in st.Hidden) if (r != null && !d.Hidden.Contains(r)) d.Hidden.Add(r); }
            else foreach (Renderer r in st.Hidden) if (r != null) r.enabled = true;
            st.Hidden.Clear();
            s_fx.Remove(s.GetInstanceID());
        }

        // The game tints Sprite.sharedMaterial (FlashSprite, our fade). A puppet without a skin shares the local Ori's
        // material, so a tint on one would show on both: give such puppets their own copy first.
        static void SeparateMaterials()
        {
            try
            {
                SeinCharacter p1 = Host.P1;
                Renderer mine = p1 != null ? p1.PlatformBehaviour.Visuals.SpriteRenderer : null;
                if (mine == null) return;
                foreach (SeinCharacter remote in Host.RemoteCharacters)
                {
                    if (remote == null) continue;
                    Renderer r = remote.PlatformBehaviour.Visuals.SpriteRenderer;
                    if (r != null && r.sharedMaterial == mine.sharedMaterial) { Material own = r.material; own.name += " (puppet fx)"; MaterialsSeparated++; }
                }
            }
            catch (Exception) { }
        }
        public static int MaterialsSeparated;

        public static Action<SeinCharacter> ReviveHook;   // tests

        public static void RunLater(float seconds, Action a) { Runner.Get().StartCoroutine(Later(seconds, a)); }
        static IEnumerator Later(float seconds, Action a)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
            try { a(); } catch (Exception) { }
        }

        // ---- T-267: remote Bash aim arrow & deflected projectile trajectory sync -------------------------------------
        internal enum BashFxKind : byte { AimStart = 0, AimUpdate = 1, AimEnd = 2, AimAbort = 3, Deflect = 4 }

        internal struct BashAimPacket
        {
            public byte Seat;
            public BashFxKind Kind;
            public float X, Y, Z, Angle;
            public bool IsProjectile;
        }

        internal struct BashDeflectPacket
        {
            public byte Seat;
            public float X, Y, Z, Vx, Vy, Gravity, Lifetime;
            public string Prefab;
        }

        internal static class BashWire
        {
            public const float MaxDistance = 40f;
            public const float MaxSpeed = 250f;
            public const float MaxLifetime = 60f;
            public const int MaxPrefabLength = 128;

            public static bool IsNear(float x, float y, float z, float px, float py, float pz)
            {
                float dx = x - px, dy = y - py, dz = z - pz;
                return dx * dx + dy * dy + dz * dz <= MaxDistance * MaxDistance;
            }

            public static string StripClone(string name)
            {
                if (string.IsNullOrEmpty(name)) return "";
                const string clone = "(Clone)";
                int idx = name.IndexOf(clone, StringComparison.Ordinal);
                return idx >= 0 ? name.Substring(0, idx) : name;
            }

            public static float ReadFinite(BinaryReader r)
            {
                float v = r.ReadSingle();
                if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("bash fx non-finite float");
                return v;
            }

            public static void WriteAim(BinaryWriter w, BashAimPacket p)
            {
                w.Write(p.Seat);
                w.Write((byte)p.Kind);
                w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
                w.Write(p.Angle);
                w.Write((byte)(p.IsProjectile ? 1 : 0));
            }

            public static BashAimPacket ReadAim(BinaryReader r, byte seat, BashFxKind kind)
            {
                if (seat < 1 || seat > Players.MaxSeats || kind > BashFxKind.AimAbort)
                    throw new InvalidDataException("bash aim header");
                BashAimPacket p = new BashAimPacket();
                p.Seat = seat; p.Kind = kind;
                p.X = ReadFinite(r); p.Y = ReadFinite(r); p.Z = ReadFinite(r);
                p.Angle = ReadFinite(r);
                if (p.Angle < -720f || p.Angle > 720f) throw new InvalidDataException("bash aim angle");
                p.IsProjectile = (r.ReadByte() & 1) != 0;
                return p;
            }

            public static void WriteDeflect(BinaryWriter w, BashDeflectPacket p)
            {
                w.Write(p.Seat);
                w.Write((byte)BashFxKind.Deflect);
                w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
                w.Write(p.Vx); w.Write(p.Vy);
                w.Write(p.Gravity); w.Write(p.Lifetime);
                string prefab = StripClone(p.Prefab);
                if (prefab.Length > MaxPrefabLength) prefab = prefab.Substring(0, MaxPrefabLength);
                w.Write(prefab);
            }

            public static BashDeflectPacket ReadDeflect(BinaryReader r, byte seat)
            {
                if (seat < 1 || seat > Players.MaxSeats) throw new InvalidDataException("bash deflect seat");
                BashDeflectPacket p = new BashDeflectPacket();
                p.Seat = seat;
                p.X = ReadFinite(r); p.Y = ReadFinite(r); p.Z = ReadFinite(r);
                p.Vx = ReadFinite(r); p.Vy = ReadFinite(r);
                if (p.Vx * p.Vx + p.Vy * p.Vy > MaxSpeed * MaxSpeed) throw new InvalidDataException("bash deflect speed");
                p.Gravity = ReadFinite(r);
                p.Lifetime = ReadFinite(r);
                if (p.Lifetime <= 0f || p.Lifetime > MaxLifetime) throw new InvalidDataException("bash deflect lifetime");
                p.Prefab = StripClone(r.ReadString());
                if (p.Prefab.Length > MaxPrefabLength) throw new InvalidDataException("bash deflect prefab");
                return p;
            }
        }

        internal sealed class BashAimThrottle
        {
            public const float MinInterval = 0.025f;
            public const float HeartbeatInterval = 0.05f;
            public const float AngleStep = 1.5f;
            public const float PosStepSq = 0.04f;

            public bool Active;
            public bool EndedByJump;
            public float LastSentAt;
            public float LastAngle;
            public float LastX, LastY, LastZ;

            static float DeltaAngle(float a, float b)
            {
                float d = (a - b) % 360f;
                if (d > 180f) d -= 360f;
                if (d < -180f) d += 360f;
                return d;
            }

            public bool ShouldSendUpdate(float now, float angle, float x, float y, float z)
            {
                if (!Active || now - LastSentAt < MinInterval) return false;
                float dx = x - LastX, dy = y - LastY, dz = z - LastZ;
                bool changed = Math.Abs(DeltaAngle(angle, LastAngle)) >= AngleStep
                    || (dx * dx + dy * dy + dz * dz) >= PosStepSq
                    || (now - LastSentAt) >= HeartbeatInterval;
                if (!changed) return false;
                Record(now, angle, x, y, z);
                return true;
            }

            public void Record(float now, float angle, float x, float y, float z)
            {
                LastSentAt = now; LastAngle = angle; LastX = x; LastY = y; LastZ = z;
            }

            public void Reset() { Active = false; EndedByJump = false; }
        }

        sealed class RemoteBashVisual
        {
            public int Seat;
            public Puppet Puppet;
            public GameObject Root;
            public Transform Arrow;
            public Transform Rotator;
            public Vector3 OriginalScale;
            public float AppearTime, DisappearTime;
            public AnimationCurve AppearCurve, DisappearCurve;
            public Vector3 TargetPos;
            public float Angle;
            public bool Disappearing;
            public float StateTime;
            public float LastHeardAt;
        }

        static readonly Dictionary<int, BashAimThrottle> s_localBash = new Dictionary<int, BashAimThrottle>();
        static readonly Dictionary<int, RemoteBashVisual> s_remoteBash = new Dictionary<int, RemoteBashVisual>();
        static readonly HashSet<int> s_remoteDeflected = new HashSet<int>();
        static readonly Dictionary<int, bool> s_origDealerActivated = new Dictionary<int, bool>();
        static readonly Dictionary<string, GameObject> s_projPrefabs = new Dictionary<string, GameObject>();
        static readonly System.Type T_bashGame = AccessTools.TypeByName("BashAttackGame");
        static readonly System.Reflection.FieldInfo F_bashGame = AccessTools.Field(typeof(SeinBashAttack), "m_bashAttackGame");
        static readonly System.Reflection.FieldInfo F_bashAngle = AccessTools.Field(typeof(SeinBashAttack), "m_bashAngle");
        static readonly System.Reflection.FieldInfo F_bashGameAngle = T_bashGame != null ? AccessTools.Field(T_bashGame, "Angle") : null;
        static readonly System.Reflection.FieldInfo F_bashArrowSprite = T_bashGame != null ? AccessTools.Field(T_bashGame, "ArrowSprite") : null;
        static readonly System.Reflection.FieldInfo F_bashCritical = T_bashGame != null ? AccessTools.Field(T_bashGame, "BashAttackCritical") : null;
        static readonly System.Reflection.FieldInfo F_bashAppearTime = T_bashGame != null ? AccessTools.Field(T_bashGame, "AppearTime") : null;
        static readonly System.Reflection.FieldInfo F_bashDisappearTime = T_bashGame != null ? AccessTools.Field(T_bashGame, "DisappearTime") : null;
        static readonly System.Reflection.FieldInfo F_bashAppearCurve = T_bashGame != null ? AccessTools.Field(T_bashGame, "ArrowAppearScaleCurve") : null;
        static readonly System.Reflection.FieldInfo F_bashDisappearCurve = T_bashGame != null ? AccessTools.Field(T_bashGame, "ArrowDisappearScaleCurve") : null;
        static readonly System.Reflection.FieldInfo F_bashOrigScale = T_bashGame != null ? AccessTools.Field(T_bashGame, "m_originalArrowScale") : null;
        static readonly System.Reflection.FieldInfo F_projCurrentTime = AccessTools.Field(typeof(Projectile), "CurrentTime");
        static bool s_applyingRemoteDeflect;
        static int s_localBashAttackSeat;
        static int s_lastSentDeflectId, s_lastSentDeflectFrame = -1;

        public static bool IsRemoteDeflectedProjectile(GameObject sender)
        {
            if (sender == null) return false;
            Projectile p = sender.GetComponentInParent<Projectile>();
            return p != null && s_remoteDeflected.Contains(p.gameObject.GetInstanceID());
        }

        public static bool HasRemoteBashAim(int seat)
        {
            RemoteBashVisual v;
            return s_remoteBash.TryGetValue(seat, out v) && v != null && !v.Disappearing && v.Root != null;
        }

        static bool IsLocalCaster(SeinCharacter s)
        {
            return s != null && (s == Host.P1 || OwnedLocalPuppet(s));
        }

        static bool IsRemotePuppet(SeinCharacter s)
        {
            return Online && s != null && Host.IsPuppet(s) && !OwnedLocalPuppet(s);
        }

        static BashAimThrottle LocalBashOf(int seat)
        {
            BashAimThrottle t;
            if (!s_localBash.TryGetValue(seat, out t)) { t = new BashAimThrottle(); s_localBash[seat] = t; }
            return t;
        }

        static void ClearAllBashState()
        {
            s_localBash.Clear();
            foreach (int seat in new List<int>(s_remoteBash.Keys)) DestroyRemoteBashVisual(seat);
            s_remoteBash.Clear();
            s_remoteDeflected.Clear();
            s_origDealerActivated.Clear();
        }

        static void ClearBashSeat(int seat)
        {
            s_localBash.Remove(seat);
            DestroyRemoteBashVisual(seat);
        }

        static void DestroyRemoteBashVisual(int seat)
        {
            RemoteBashVisual v;
            if (!s_remoteBash.TryGetValue(seat, out v)) return;
            s_remoteBash.Remove(seat);
            if (v != null && v.Root != null) InstantiateUtility.Destroy(v.Root);
        }

        static Vector3 BashTargetPos(SeinBashAttack bash)
        {
            Component target = bash != null ? bash.TargetAsComponent : null;
            if (target != null) return target.transform.position;
            return bash != null && bash.Sein != null ? bash.Sein.Position : Vector3.zero;
        }

        static float BashAngleOf(SeinBashAttack bash)
        {
            if (bash == null) return 0f;
            if (F_bashGame != null && F_bashGameAngle != null)
            {
                object bg = F_bashGame.GetValue(bash);
                if (bg != null)
                {
                    try { return Convert.ToSingle(F_bashGameAngle.GetValue(bg)); } catch (Exception) { }
                }
            }
            if (F_bashAngle != null)
            {
                try { return Convert.ToSingle(F_bashAngle.GetValue(bash)); } catch (Exception) { }
            }
            return 0f;
        }

        static float ProjCurrentTime(Projectile p)
        {
            if (p == null || F_projCurrentTime == null) return 0f;
            try { return Convert.ToSingle(F_projCurrentTime.GetValue(p)); } catch (Exception) { return 0f; }
        }

        static void SetProjCurrentTime(Projectile p, float value)
        {
            if (p != null && F_projCurrentTime != null)
                try { F_projCurrentTime.SetValue(p, value); } catch (Exception) { }
        }

        static void SendAim(int seat, BashFxKind kind, Vector3 pos, float angle, bool isProj, bool reliable)
        {
            EnsureRegistered();
            BashAimPacket pkt = new BashAimPacket
            {
                Seat = (byte)seat, Kind = kind, X = pos.x, Y = pos.y, Z = pos.z, Angle = angle, IsProjectile = isProj
            };
            Services.Net.Send(MsgBashFx, reliable, w => BashWire.WriteAim(w, pkt));
        }

        [HarmonyPatch(typeof(RestoreCheckpointController), "RestoreCheckpoint")]
        static class BashCheckpointReset { static void Prefix() { ClearAllBashState(); } }

        [HarmonyPatch(typeof(SeinBashAttack), "BeginBash")]
        static class BashBeginWatch
        {
            static bool Prefix(SeinBashAttack __instance)
            {
                return !(__instance != null && IsRemotePuppet(__instance.Sein));
            }
            static void Postfix(SeinBashAttack __instance, bool __runOriginal)
            {
                try
                {
                    if (!__runOriginal || !Online || __instance == null || !__instance.IsBashing || !IsLocalCaster(__instance.Sein)) return;
                    int seat = Host.SeatOf(__instance.Sein);
                    if (seat < 1) return;
                    Vector3 pos = BashTargetPos(__instance);
                    float angle = BashAngleOf(__instance);
                    bool isProj = __instance.TargetAsComponent is Projectile;
                    BashAimThrottle st = LocalBashOf(seat);
                    st.Active = true; st.EndedByJump = false;
                    st.Record(Time.realtimeSinceStartup, angle, pos.x, pos.y, pos.z);
                    SendAim(seat, BashFxKind.AimStart, pos, angle, isProj, true);
                    BashAimsSent++;
                }
                catch (Exception e) { Services.Log.Warn("[fx] bash begin send: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "UpdateBashingState")]
        static class BashUpdateWatch
        {
            static bool Prefix(SeinBashAttack __instance)
            {
                return !(__instance != null && IsRemotePuppet(__instance.Sein));
            }
            static void Postfix(SeinBashAttack __instance)
            {
                try
                {
                    if (!Online || __instance == null || !__instance.IsBashing || !IsLocalCaster(__instance.Sein)) return;
                    int seat = Host.SeatOf(__instance.Sein);
                    if (seat < 1) return;
                    BashAimThrottle st = LocalBashOf(seat);
                    if (!st.Active) return;
                    Vector3 pos = BashTargetPos(__instance);
                    float angle = BashAngleOf(__instance);
                    if (st.ShouldSendUpdate(Time.realtimeSinceStartup, angle, pos.x, pos.y, pos.z))
                    {
                        SendAim(seat, BashFxKind.AimUpdate, pos, angle, __instance.TargetAsComponent is Projectile, false);
                        BashAimUpdatesSent++;
                    }
                }
                catch (Exception e) { Services.Log.Warn("[fx] bash update send: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "JumpOffTarget", new Type[] { typeof(float) })]
        static class BashJumpWatch
        {
            static void Postfix(SeinBashAttack __instance, float angle)
            {
                try
                {
                    if (!Online || __instance == null || !IsLocalCaster(__instance.Sein)) return;
                    int seat = Host.SeatOf(__instance.Sein);
                    if (seat < 1) return;
                    BashAimThrottle st = LocalBashOf(seat);
                    if (!st.Active) return;
                    st.EndedByJump = true;
                    Vector3 pos = BashTargetPos(__instance);
                    SendAim(seat, BashFxKind.AimEnd, pos, angle, __instance.TargetAsComponent is Projectile, true);
                }
                catch (Exception e) { Services.Log.Warn("[fx] bash jump send: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "AttackTarget")]
        static class BashAttackWatch
        {
            static void Prefix(SeinBashAttack __instance, out int __state)
            {
                __state = s_localBashAttackSeat;
                if (Online && __instance != null && IsLocalCaster(__instance.Sein))
                {
                    int seat = Host.SeatOf(__instance.Sein);
                    if (seat >= 1) s_localBashAttackSeat = seat;
                }
            }
            static Exception Finalizer(Exception __exception, int __state)
            {
                s_localBashAttackSeat = __state;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(SeinBashAttack), "ExitBash")]
        static class BashExitWatch
        {
            static void Postfix(SeinBashAttack __instance)
            {
                try
                {
                    if (!Online || __instance == null || !IsLocalCaster(__instance.Sein)) return;
                    int seat = Host.SeatOf(__instance.Sein);
                    if (seat < 1) return;
                    BashAimThrottle st = LocalBashOf(seat);
                    if (!st.Active) return;
                    bool sendAbort = !st.EndedByJump;
                    st.Reset();
                    if (sendAbort) SendAim(seat, BashFxKind.AimAbort, BashTargetPos(__instance), BashAngleOf(__instance), false, true);
                }
                catch (Exception e) { Services.Log.Warn("[fx] bash exit send: " + e.Message); }
            }
        }

        struct DeflectBefore { public bool PrevBashed; public Vector3 PrevDir; public int Seat; }

        static int LocalDeflectCasterSeat(Damage d)
        {
            if (s_localBashAttackSeat >= 1) return s_localBashAttackSeat;
            if (d == null || Players.RemoteContext || EnemySync.IsPuppetDamage(d)) return 0;
            if (d.Sender != null)
            {
                SeinCharacter sc = d.Sender.GetComponentInParent<SeinCharacter>();
                if (sc != null) return IsLocalCaster(sc) ? Host.SeatOf(sc) : 0;
                SpiritFlameProjectile flame = d.Sender.GetComponent<SpiritFlameProjectile>();
                if (flame != null && flame.Sein != null) return IsLocalCaster(flame.Sein) ? Host.SeatOf(flame.Sein) : 0;
            }
            return Host.P1 != null ? Host.SeatOf(Host.P1) : 0;
        }

        static bool IsDeflectType(DamageType t)
        {
            return t == DamageType.Bash || t == DamageType.ChargeFlame || t == DamageType.Grenade || t == DamageType.StompBlast;
        }

        [HarmonyPatch(typeof(Projectile), "OnPoolSpawned")]
        static class RemoteProjectilePoolReset
        {
            static void Prefix(Projectile __instance)
            {
                if (__instance == null) return;
                int id = __instance.gameObject.GetInstanceID();
                s_remoteDeflected.Remove(id);
                RestoreDamageDealers(__instance.gameObject);
            }
        }

        [HarmonyPatch(typeof(Projectile), "OnRecieveDamage")]
        static class ProjectileDeflectWatch
        {
            static void Prefix(Projectile __instance, Damage damage, out DeflectBefore __state)
            {
                __state = new DeflectBefore();
                if (!Online || s_applyingRemoteDeflect || __instance == null || damage == null || !IsDeflectType(damage.Type)) return;
                int seat = LocalDeflectCasterSeat(damage);
                if (seat < 1) return;
                __state.PrevBashed = __instance.HasBeenBashedByOri;
                __state.PrevDir = __instance.Direction;
                __state.Seat = seat;
            }

            static void Postfix(Projectile __instance, Damage damage, DeflectBefore __state)
            {
                try
                {
                    if (!Online || s_applyingRemoteDeflect || __instance == null || __state.Seat < 1 || damage == null) return;
                    bool deflected = s_localBashAttackSeat >= 1
                        || (__instance.HasBeenBashedByOri && !__state.PrevBashed)
                        || (__instance.Direction != __state.PrevDir);
                    if (!deflected) return;
                    int instId = __instance.GetInstanceID();
                    if (s_lastSentDeflectFrame == Time.frameCount && s_lastSentDeflectId == instId) return;
                    s_lastSentDeflectFrame = Time.frameCount; s_lastSentDeflectId = instId;
                    EnsureRegistered();
                    Vector3 pos = __instance.Position;
                    Vector3 vel = __instance.SpeedVector;
                    float life = Mathf.Clamp(__instance.MaximumLiveTime - ProjCurrentTime(__instance), 0.25f, BashWire.MaxLifetime);
                    string prefab = BashWire.StripClone(__instance.name);
                    BashDeflectPacket pkt = new BashDeflectPacket
                    {
                        Seat = (byte)__state.Seat, X = pos.x, Y = pos.y, Z = pos.z,
                        Vx = vel.x, Vy = vel.y, Gravity = __instance.Gravity, Lifetime = life, Prefab = prefab
                    };
                    Services.Net.Send(MsgBashFx, true, w => BashWire.WriteDeflect(w, pkt));
                    BashDeflectsSent++;
                    Host.Trace("player", "bash.deflect.send", "who", "P" + __state.Seat, "pos", pos, "vel", vel, "prefab", prefab);
                }
                catch (Exception e) { Services.Log.Warn("[fx] projectile deflect send: " + e.Message); }
            }
        }

        static void OnNetBashFx(BinaryReader r)
        {
            try
            {
                byte seat = r.ReadByte();
                BashFxKind kind = (BashFxKind)r.ReadByte();
                if (NetPlay.DeviceSeat(seat) != Services.Net.Sender || Players.IsLocal(seat)) return;
                Puppet puppet = Players.OfSein(Players.OriOf(seat));
                if (puppet == null || puppet.IsLocal || puppet.Sein == null) return;

                if (kind == BashFxKind.Deflect)
                {
                    BashDeflectPacket pkt = BashWire.ReadDeflect(r, seat);
                    BashDeflectsReceived++;
                    if (!NetPlay.LocalInGameplay() || !puppet.Sein.gameObject.activeInHierarchy) return;
                    Vector3 pPos = puppet.Sein.Position;
                    if (!BashWire.IsNear(pkt.X, pkt.Y, pkt.Z, pPos.x, pPos.y, pPos.z)) return;
                    ApplyRemoteDeflect(pkt);
                    return;
                }

                BashAimPacket aim = BashWire.ReadAim(r, seat, kind);
                ApplyRemoteBashAim(puppet, aim);
            }
            catch (Exception e) { Services.Log.Warn("[fx] remote bash fx failed: " + e.Message); }
        }

        static void ApplyRemoteBashAim(Puppet puppet, BashAimPacket aim)
        {
            if (aim.Kind == BashFxKind.AimEnd || aim.Kind == BashFxKind.AimAbort)
            {
                RemoteBashVisual existing;
                if (s_remoteBash.TryGetValue(aim.Seat, out existing) && existing != null)
                {
                    existing.TargetPos = new Vector3(aim.X, aim.Y, aim.Z);
                    existing.Angle = aim.Angle;
                    if (!existing.Disappearing) { existing.Disappearing = true; existing.StateTime = 0f; }
                }
                return;
            }
            if (!NetPlay.LocalInGameplay() || !puppet.Sein.gameObject.activeInHierarchy || Revive.IsDowned(puppet.Sein)) return;
            Vector3 pPos = puppet.Sein.Position;
            if (!BashWire.IsNear(aim.X, aim.Y, aim.Z, pPos.x, pPos.y, pPos.z)) return;
            Vector3 at = new Vector3(aim.X, aim.Y, aim.Z);
            if (UI.Cameras.Current != null && !UI.Cameras.Current.IsOnScreenPadded(at, 10f)) return;

            BashAimsReceived++;
            RemoteBashVisual v;
            if (!s_remoteBash.TryGetValue(aim.Seat, out v) || v == null || v.Root == null || v.Disappearing)
            {
                DestroyRemoteBashVisual(aim.Seat);
                v = CreateRemoteBashVisual(puppet, at, aim.Angle);
                if (v == null) return;
                s_remoteBash[aim.Seat] = v;
                PlayRemoteBashChargeAnimation(puppet, aim.Seat);
            }
            v.TargetPos = at;
            v.Angle = aim.Angle;
            v.LastHeardAt = Time.realtimeSinceStartup;
            UpdateRemoteBashTransform(v);
        }

        static GameObject FindBashGamePrefab(Puppet puppet)
        {
            if (puppet != null && puppet.Sein != null && puppet.Sein.Prefabs != null && puppet.Sein.Prefabs.SeinPrefabSet != null
                && puppet.Sein.Prefabs.SeinPrefabSet.Bash != null)
            {
                SeinBashAttack bash = puppet.Sein.Prefabs.SeinPrefabSet.Bash.GetComponentInChildren<SeinBashAttack>(true);
                if (bash != null && bash.BashAttackGamePrefab != null) return bash.BashAttackGamePrefab;
            }
            SeinCharacter p1 = Host.P1;
            if (p1 != null && p1.Abilities != null && p1.Abilities.Bash != null) return p1.Abilities.Bash.BashAttackGamePrefab;
            return null;
        }

        static RemoteBashVisual CreateRemoteBashVisual(Puppet puppet, Vector3 at, float angle)
        {
            GameObject prefab = FindBashGamePrefab(puppet);
            if (prefab == null || T_bashGame == null) return null;
            GameObject go = (GameObject)InstantiateUtility.Instantiate(prefab, at, Quaternion.identity);
            if (go == null) return null;
            MonoBehaviour bg = go.GetComponent(T_bashGame) as MonoBehaviour;
            if (bg == null) { InstantiateUtility.Destroy(go); return null; }

            Transform arrow = F_bashArrowSprite != null ? F_bashArrowSprite.GetValue(bg) as Transform : null;
            Vector3 origScale = Vector3.one;
            if (F_bashOrigScale != null)
            {
                try { origScale = (Vector3)F_bashOrigScale.GetValue(bg); } catch (Exception) { }
            }
            if (origScale == Vector3.zero && arrow != null) origScale = arrow.localScale;
            if (origScale == Vector3.zero) origScale = Vector3.one;

            // Disable local input / audio / critical gameplay components on this visual replica.
            bg.enabled = false;
            MonoBehaviour crit = F_bashCritical != null ? F_bashCritical.GetValue(bg) as MonoBehaviour : null;
            if (crit != null) crit.enabled = false;
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) if (c != null) c.enabled = false;
            foreach (SoundSource s in go.GetComponentsInChildren<SoundSource>(true)) if (s != null) s.enabled = false;

            Transform rotator = arrow != null && arrow.parent != null ? arrow.parent : go.transform;
            if (arrow != null) arrow.localScale = Vector3.zero;

            float appearTime = 0.1f, disappearTime = 0.1f;
            if (F_bashAppearTime != null) try { appearTime = Convert.ToSingle(F_bashAppearTime.GetValue(bg)); } catch (Exception) { }
            if (F_bashDisappearTime != null) try { disappearTime = Convert.ToSingle(F_bashDisappearTime.GetValue(bg)); } catch (Exception) { }
            AnimationCurve appearCurve = F_bashAppearCurve != null ? F_bashAppearCurve.GetValue(bg) as AnimationCurve : null;
            AnimationCurve disappearCurve = F_bashDisappearCurve != null ? F_bashDisappearCurve.GetValue(bg) as AnimationCurve : null;

            RemoteBashVisual v = new RemoteBashVisual
            {
                Seat = puppet.Seat, Puppet = puppet, Root = go, Arrow = arrow, Rotator = rotator,
                OriginalScale = origScale,
                AppearTime = Mathf.Max(0.01f, appearTime),
                DisappearTime = Mathf.Max(0.01f, disappearTime),
                AppearCurve = appearCurve,
                DisappearCurve = disappearCurve,
                TargetPos = at, Angle = angle, LastHeardAt = Time.realtimeSinceStartup
            };
            Runner.Get();
            return v;
        }

        static void PlayRemoteBashChargeAnimation(Puppet puppet, int seat)
        {
            try
            {
                if (puppet == null || puppet.Sein == null || puppet.Sein.PlatformBehaviour == null
                    || puppet.Sein.PlatformBehaviour.Visuals == null || puppet.Sein.PlatformBehaviour.Visuals.Animation == null) return;
                SeinBashAttack bash = puppet.Sein.Abilities != null ? puppet.Sein.Abilities.Bash : null;
                if (bash == null || bash.BashChargeAnimation == null) return;
                puppet.Sein.PlatformBehaviour.Visuals.Animation.PlayLoop(bash.BashChargeAnimation, 10,
                    delegate { return HasRemoteBashAim(seat); }, false);
            }
            catch (Exception) { }
        }

        static void UpdateRemoteBashTransform(RemoteBashVisual v)
        {
            if (v == null || v.Root == null) return;
            v.Root.transform.position = v.TargetPos;
            if (v.Rotator != null) v.Rotator.rotation = Quaternion.Euler(0f, 0f, v.Angle);
        }

        static void TickRemoteBashVisuals()
        {
            if (s_remoteBash.Count == 0) return;
            float dt = Time.deltaTime;
            float now = Time.realtimeSinceStartup;
            List<int> remove = null;
            foreach (KeyValuePair<int, RemoteBashVisual> kv in s_remoteBash)
            {
                RemoteBashVisual v = kv.Value;
                if (v == null || v.Root == null || !Online || v.Puppet == null || v.Puppet.Sein == null
                    || !v.Puppet.Sein.gameObject.activeInHierarchy || Revive.IsDowned(v.Puppet.Sein))
                {
                    if (remove == null) remove = new List<int>();
                    remove.Add(kv.Key);
                    continue;
                }
                if (!v.Disappearing && now - v.LastHeardAt > 4f) { v.Disappearing = true; v.StateTime = 0f; }
                v.StateTime += dt;
                UpdateRemoteBashTransform(v);
                if (v.Disappearing)
                {
                    float u = Mathf.Clamp01(v.StateTime / v.DisappearTime);
                    float s = v.DisappearCurve != null ? v.DisappearCurve.Evaluate(u) : (1f - u);
                    if (v.Arrow != null) v.Arrow.localScale = v.OriginalScale * s;
                    if (u >= 1f) { if (remove == null) remove = new List<int>(); remove.Add(kv.Key); }
                }
                else
                {
                    float u = Mathf.Clamp01(v.StateTime / v.AppearTime);
                    float s = v.AppearCurve != null ? v.AppearCurve.Evaluate(u) : u;
                    if (v.Arrow != null) v.Arrow.localScale = v.OriginalScale * s;
                }
            }
            if (remove != null) foreach (int seat in remove) DestroyRemoteBashVisual(seat);
        }

        static void MarkRemoteDeflected(GameObject go)
        {
            if (go == null) return;
            s_remoteDeflected.Add(go.GetInstanceID());
            foreach (DamageDealer d in go.GetComponentsInChildren<DamageDealer>(true))
            {
                if (d == null) continue;
                int id = d.GetInstanceID();
                if (!s_origDealerActivated.ContainsKey(id)) s_origDealerActivated[id] = d.Activated;
                d.Activated = false;
            }
        }

        static void RestoreDamageDealers(GameObject go)
        {
            if (go == null || s_origDealerActivated.Count == 0) return;
            foreach (DamageDealer d in go.GetComponentsInChildren<DamageDealer>(true))
            {
                if (d == null) continue;
                int id = d.GetInstanceID();
                bool orig;
                if (s_origDealerActivated.TryGetValue(id, out orig)) { d.Activated = orig; s_origDealerActivated.Remove(id); }
            }
        }

        static Projectile FindMatchingProjectile(Vector3 pos, string prefabName)
        {
            Projectile bestNamed = null, bestAny = null;
            float bestNamedDist = 4.5f * 4.5f, bestAnyDist = 2.5f * 2.5f;
            foreach (Projectile p in UnityEngine.Object.FindObjectsOfType<Projectile>())
            {
                if (p == null || !p.gameObject.activeInHierarchy || p.HasBeenBashedByOri || s_remoteDeflected.Contains(p.gameObject.GetInstanceID())) continue;
                float d2 = (p.Position - pos).sqrMagnitude;
                if (!string.IsNullOrEmpty(prefabName) && BashWire.StripClone(p.name) == prefabName)
                {
                    if (d2 <= bestNamedDist) { bestNamedDist = d2; bestNamed = p; }
                }
                else if (d2 <= bestAnyDist) { bestAnyDist = d2; bestAny = p; }
            }
            return bestNamed ?? bestAny;
        }

        static GameObject FindProjectilePrefab(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return null;
            GameObject prefab;
            if (s_projPrefabs.TryGetValue(prefabName, out prefab) && prefab != null) return prefab;
            foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(Projectile)))
            {
                Projectile p = o as Projectile;
                if (p == null || p.name.IndexOf("(Clone)", StringComparison.Ordinal) >= 0) continue;
                if (BashWire.StripClone(p.name) == prefabName) { s_projPrefabs[prefabName] = p.gameObject; return p.gameObject; }
            }
            return null;
        }

        static void ApplyRemoteDeflect(BashDeflectPacket pkt)
        {
            Vector3 pos = new Vector3(pkt.X, pkt.Y, pkt.Z);
            Vector3 vel = new Vector3(pkt.Vx, pkt.Vy, 0f);
            Projectile existing = FindMatchingProjectile(pos, pkt.Prefab);
            if (existing != null)
            {
                existing.Position = pos;
                existing.SpeedVector = vel;
                existing.Gravity = pkt.Gravity;
                existing.HasBeenBashedByOri = true;
                existing.Owner = null;
                existing.MaximumLiveTime = Mathf.Max(existing.MaximumLiveTime, ProjCurrentTime(existing) + pkt.Lifetime);
                MarkRemoteDeflected(existing.gameObject);
                BashDeflectsApplied++;
                Host.Trace("player", "bash.deflect.apply", "who", "P" + pkt.Seat, "pos", pos, "vel", vel, "prefab", pkt.Prefab, "mode", "redirect");
                return;
            }
            GameObject prefab = FindProjectilePrefab(pkt.Prefab);
            if (prefab == null) return;
            s_applyingRemoteDeflect = true;
            try
            {
                GameObject go = (GameObject)InstantiateUtility.Instantiate(prefab, pos, Quaternion.identity);
                if (go == null) return;
                Projectile p = go.GetComponent<Projectile>();
                if (p == null) { InstantiateUtility.Destroy(go); return; }
                p.SpeedVector = vel;
                p.Gravity = pkt.Gravity;
                p.HasBeenBashedByOri = true;
                p.Owner = null;
                float startTime = p.EnableCollisionGracePeriod ? Mathf.Max(0f, p.CollisionGracePeriod + 0.01f) : 0f;
                SetProjCurrentTime(p, startTime);
                p.MaximumLiveTime = startTime + pkt.Lifetime;
                Collider col = go.GetComponent<Collider>();
                if (col != null) col.enabled = true;
                MarkRemoteDeflected(go);
                BashDeflectsSpawned++;
                Host.Trace("player", "bash.deflect.apply", "who", "P" + pkt.Seat, "pos", pos, "vel", vel, "prefab", pkt.Prefab, "mode", "spawn");
            }
            finally { s_applyingRemoteDeflect = false; }
        }

        class Runner : MonoBehaviour
        {
            static Runner s_inst;
            public static Runner Get()
            {
                if (s_inst != null) return s_inst;
                GameObject go = new GameObject("OriCoop_PartnerFx");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                s_inst = go.AddComponent<Runner>();
                return s_inst;
            }
            void Update() { TickRemoteBashVisuals(); }
        }
    }
}
