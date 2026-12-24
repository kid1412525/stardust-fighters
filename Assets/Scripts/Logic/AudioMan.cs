// AudioMan — every sound of Stardust Fighters: one-shots, cockpit/bridge loops and the music.
//
// One hidden "Audio" root (DontDestroyOnLoad) holds:
//  * A pool of 2D one-shot voices, each on its own child object with an AudioLowPassFilter. World sounds
//    (SfxAt) are spatialised by hand relative to G.Cam: per-sound distance curve (full volume inside `near`,
//    inverse-distance^roll beyond, smooth fade to silence at `far`), stereo pan from the camera-space
//    direction, distance low-pass, slight darkening behind the camera and a small distance delay for the big
//    booms. Positions are re-evaluated every frame while a world voice plays (the camera turns fast).
//  * Voice management for big battles: per-sound minimum gap and voice cap, a global cap sized from Unity's
//    real-voice budget (40 when the project allows 48+ real voices), priority = loudness after attenuation x
//    per-sound weight (the weakest voice is replaced; it fades for 30 ms on a spare source so steals don't
//    click), random variants "<name>_2/_3", pitch/volume jitter, and an automatic duck of world sounds when
//    their summed gain gets too high (cockpit and UI sounds are never ducked or stolen by world sounds).
//  * Four continuous loops: fighter cockpit engine, afterburner, flagship bridge, distant battle bed.
//  * Three music decks with equal-power cross-fades. approach/battle/critical share 126 BPM and D minor, so a
//    switch between them starts on the next bar line of the playing track; battle<->critical also keep the
//    bar position and use a long cross-fade. Victory/Defeat play once, then silence.
// Never touches AudioListener.volume (Boot uses it for -mute / autotest). No allocations per frame once warm.
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public sealed class AudioMan : IAudio
    {
        // ───────────────────────────── tuning ─────────────────────────────
        const int MaxVoices = 40;                 // logical one-shot cap (lowered if Unity's real-voice budget is smaller)
        const int ReservedRealVoices = 8;         // music decks + loops + headroom inside Unity's real-voice count
        const int SpareVoices = 8;                // extra sources so stolen voices can fade instead of clicking
        const float StealRelease = 0.03f;
        const float MinAudible = 0.004f;          // -48 dB after attenuation: dropped before it costs anything
        const float DuckThreshold = 1.8f;         // summed world-voice gain above which world sounds are turned down
        const float MusicFade = 1.5f, SyncedFade = 3.0f, StingerFadeIn = 0.15f, StingerFadeOut = 1.0f;
        const double ScheduleLead = 0.06, MinBarLead = 0.08;
        const float MuffleHz = 750f, OpenHz = 22000f, FarHz = 1800f;
        const float MuffledSfx = 0.55f, MuffledMusic = 0.75f;
        const float DelayFrom = 600f, DelayPerMetre = 1f / 4000f, MaxDelay = 0.6f;
        const float LoopCockpitVol = 0.8f, LoopBoostVol = 0.75f, LoopBridgeVol = 0.7f, LoopBedVol = 0.75f;
        const int BeatsPerBar = 4;

        static readonly float LnOpen = Mathf.Log(OpenHz), LnFar = Mathf.Log(FarHz);

        // ───────────────────────────── sound table ─────────────────────────────
        struct Def
        {
            public float vol;        // base volume
            public float near, far;  // world sounds: full volume inside near (m), silent at far (m); 0 = 2D
            public float roll;       // distance exponent beyond near (1 = inverse distance, -6 dB per doubling)
            public int max;          // concurrent voices of this sound (variants count together)
            public float gap;        // seconds between starts (a much louder request may still get through)
            public float prio;       // weight for voice stealing (cockpit/UI high)
            public bool delay;       // may arrive late with distance
            public float pitchVar, volVar;
        }

        static Def W(float vol, float near, float far, int max, float gap, float roll = 1f, float prio = 1f, bool delay = false,
                     float pv = 0.04f, float vv = 0.1f)
        {
            return new Def { vol = vol, near = near, far = far, roll = roll, max = max, gap = gap, prio = prio, delay = delay, pitchVar = pv, volVar = vv };
        }

        static Def D2(float vol, int max, float gap, float pv = 0.01f, float vv = 0f)
        {
            return new Def { vol = vol, near = 0f, far = 0f, roll = 1f, max = max, gap = gap, prio = 6f, pitchVar = pv, volVar = vv };
        }

        static readonly Def DefaultDef = D2(0.8f, 3, 0.03f);

        void Register()
        {
            //                              vol   near    far  max   gap   roll  prio delay  pitch± vol±
            Add(Snd.LaserBlue,     W(0.55f,   30f,   650f, 8, 0.030f));
            Add(Snd.LaserRed,      W(0.55f,   30f,   650f, 8, 0.030f));
            Add(Snd.Flak,          W(0.60f,   50f,   900f, 6, 0.035f));
            Add(Snd.MainCharge,    W(0.60f,  150f,  2400f, 3, 0.12f, 0.9f, 1.5f, false, 0.02f, 0.05f));
            Add(Snd.MainFire,      W(1.00f,  250f,  4200f, 5, 0.06f, 0.85f, 3f, true, 0.02f, 0.06f));
            Add(Snd.MissileLaunch, W(0.60f,   40f,   900f, 4, 0.06f));
            Add(Snd.TorpedoLaunch, W(0.75f,   80f,  1600f, 3, 0.12f, 0.9f, 1.5f));
            Add(Snd.HitHull,       W(0.60f,   40f,   900f, 6, 0.03f));
            Add(Snd.HitShield,     W(0.55f,   40f,   900f, 6, 0.03f));
            Add(Snd.HitHeavy,      W(0.95f,  200f,  3500f, 4, 0.07f, 0.85f, 2.5f, true));
            Add(Snd.ExplodeSmall,  W(0.80f,   60f,  1500f, 6, 0.04f, 1f, 1.5f));
            Add(Snd.ExplodeMedium, W(0.90f,  120f,  2500f, 4, 0.06f, 0.9f, 2f, true));
            Add(Snd.ExplodeLarge,  W(1.00f,  250f,  3800f, 3, 0.10f, 0.85f, 3f, true));
            Add(Snd.ExplodeHuge,   W(1.00f,  500f,  6000f, 2, 0.25f, 0.8f, 5f, true, 0.02f, 0.05f));
            Add(Snd.Breakup,       W(0.90f,  400f,  5000f, 2, 0.40f, 0.8f, 4f, true, 0.03f, 0.05f));
            Add(Snd.Flyby,         W(0.75f,   25f,   420f, 3, 0.15f, 1.1f, 1.5f, false, 0.06f, 0.1f));
            Add(Snd.WarpIn,        W(0.90f,  400f,  6000f, 3, 0.20f, 0.8f, 3f, false, 0.03f, 0.05f));
            Add(Snd.HangarLaunch,  W(0.60f,   60f,  1200f, 3, 0.12f));
            Add(Snd.SalvoFire,     W(1.00f,  500f,  5200f, 1, 0.50f, 0.85f, 8f, true, 0.02f, 0.03f));
            Add(Snd.SanFire,       W(1.00f,  250f,  4200f, 5, 0.06f, 0.85f, 3f, true, 0.02f, 0.06f));
            Add(Snd.SanBurst,      W(0.95f,  260f,  3600f, 5, 0.05f, 0.85f, 2.5f, true, 0.05f, 0.08f));
            Add(Snd.SecFire,       W(0.80f,  120f,  2200f, 6, 0.04f, 0.9f, 1.8f, true, 0.04f, 0.08f));
            // cockpit / logic (2D)                 vol  max   gap
            Add(Snd.PlayerHit,       D2(0.90f, 2, 0.08f, 0.04f, 0.08f));
            Add(Snd.PlayerShieldHit, D2(0.90f, 2, 0.08f, 0.04f, 0.08f));
            Add(Snd.ShieldDown,      D2(0.90f, 1, 0.50f));
            Add(Snd.Alarm,           D2(0.75f, 1, 1.00f, 0f));
            Add(Snd.LockTick,        D2(0.60f, 2, 0.05f, 0f));
            Add(Snd.LockOn,          D2(0.80f, 1, 0.30f, 0f));
            Add(Snd.MissileWarning,  D2(0.80f, 1, 0.20f, 0f));
            Add(Snd.Boost,           D2(0.80f, 1, 0.25f, 0.03f));
            Add(Snd.Dodge,           D2(0.80f, 1, 0.20f, 0.04f));
            Add(Snd.Catapult,        D2(1.00f, 1, 0.50f));
            Add(Snd.BayReady,        D2(1.00f, 1, 0.50f));
            Add(Snd.Dock,            D2(1.00f, 1, 0.50f));
            Add(Snd.SquadOrder,      D2(0.80f, 2, 0.15f));
            Add(Snd.TargetMark,      D2(0.80f, 2, 0.10f));
            Add(Snd.Denied,          D2(0.70f, 1, 0.15f));
            Add(Snd.SalvoReady,      D2(0.85f, 1, 0.50f));
            Add(Snd.RadioIn,         D2(0.70f, 2, 0.15f, 0.02f));
            Add(Snd.Banner,          D2(0.90f, 1, 0.50f));
            Add(Snd.KillConfirm,     D2(0.85f, 2, 0.08f));
            Add(Snd.HitTick,         D2(0.70f, 3, 0.035f, 0.03f));
            Add(Snd.HitTickKill,     D2(0.90f, 2, 0.08f));
            Add(Snd.ShellChange,     D2(0.95f, 1, 0.20f));
            Add(Snd.Telegraph,       D2(0.80f, 2, 0.12f));
            // UI
            Add(Snd.UiMove,          D2(0.60f, 2, 0.03f, 0.02f));
            Add(Snd.UiClick,         D2(0.70f, 2, 0.04f));
            Add(Snd.UiBack,          D2(0.70f, 2, 0.05f));
            Add(Snd.UiConfirm,       D2(0.80f, 2, 0.06f));
            Add(Snd.UpgradePick,     D2(0.90f, 1, 0.20f));
            Add(Snd.Result,          D2(0.60f, 3, 0.025f, 0.01f));
        }

        // ───────────────────────────── state ─────────────────────────────
        sealed class Slot
        {
            public string name;
            public Def def;
            public AudioClip[] clips;    // base + "_2", "_3"...; null = not loaded yet; empty = missing
            public int lastVariant = -1;
            public float lastStart = -99f, lastGain;
            public int active;           // logical voices playing this sound
        }

        sealed class Voice
        {
            public AudioSource src;
            public AudioLowPassFilter lpf;
            public Slot slot;
            public bool busy, releasing, world, lpfOn, own;      // own: the player's own main guns – never turned down, and the rest makes room for them
            public Vector3 pos;
            public float baseVol, gain, pan, cutoff = OpenHz, applied;
            public float start, end, delay, rel;
        }

        sealed class Loop
        {
            public string name;
            public AudioSource src;
            public AudioLowPassFilter lpf;
            public bool tried, lpfOn;
            public float vol, target, up, down, pitch = 1f, pitchTarget = 1f;
        }

        sealed class Deck
        {
            public AudioSource src;
            public AudioLowPassFilter lpf;
            public int track = -1;       // MusicState index, -1 = idle
            public bool active, pending, lpfOn;
            public double startDsp;
            public int startSample;
            public float fade, target, inRate = 1f / MusicFade, outRate = 1f / MusicFade;
        }

        static readonly string[] TrackClip = { null, "title", "approach", "battle", "critical", "victory", "defeat" };
        static readonly bool[] TrackLoop = { false, true, true, true, true, false, false };
        static readonly float[] TrackBpm = { 0f, 80f, 126f, 126f, 126f, 108f, 63f };
        static readonly bool[] TrackSynced = { false, false, true, true, true, false, false };     // 126 BPM, D minor
        static readonly bool[] TrackIntensity = { false, false, true, true, true, false, false };

        static readonly string[] Warm =
        {
            Snd.LaserBlue, Snd.LaserRed, Snd.Flak, Snd.MainFire, Snd.MainCharge, Snd.MissileLaunch, Snd.TorpedoLaunch,
            Snd.HitHull, Snd.HitShield, Snd.HitHeavy, Snd.ExplodeSmall, Snd.ExplodeMedium, Snd.ExplodeLarge, Snd.ExplodeHuge,
            Snd.Breakup, Snd.Flyby, Snd.WarpIn, Snd.HangarLaunch, Snd.PlayerHit, Snd.PlayerShieldHit, Snd.ShieldDown, Snd.Alarm,
            Snd.LockTick, Snd.LockOn, Snd.MissileWarning, Snd.Boost, Snd.Dodge, Snd.Catapult, Snd.BayReady, Snd.Dock, Snd.SquadOrder,
            Snd.TargetMark, Snd.Denied, Snd.SalvoReady, Snd.RadioIn, Snd.Banner, Snd.KillConfirm, Snd.UiMove, Snd.UiClick,
            Snd.UiBack, Snd.UiConfirm, Snd.UpgradePick, Snd.Result, Snd.SalvoFire, Snd.SanFire, Snd.SecFire,
        };

        readonly GameObject root;
        readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>(96);
        readonly Voice[] voices;
        readonly int cap;                 // logical voice cap
        int logical;                      // busy && !releasing
        int warmIndex;

        readonly Loop cockpit, boostLoop, bridge, bed;
        readonly Loop[] loops;

        readonly Deck[] decks = new Deck[3];   // three so a quick second switch never has to cut a deck that is still fading
        int curDeck = -1;                     // deck that represents the wanted state, -1 = none
        MusicState musicState = MusicState.None;
        readonly AudioClip[] musicClips = new AudioClip[7];
        readonly bool[] musicTried = new bool[7];
        readonly int[] prefetch = new int[8];
        int prefetchCount;

        float master = 0.8f, musicVol = 0.7f, sfxVol = 0.9f;
        bool muffled;
        float muffleCut = OpenHz, sfxMul = 1f, musicMul = 1f;
        float intensity, intensityS;
        float duck = 1f, duckTarget = 1f;

        bool cockpitActive, boosting;
        PlayerMode cockpitMode;
        float throttle;

        // camera cache (refreshed at most once per frame)
        int camFrame = -1;
        bool camValid;
        Vector3 camPos;
        Quaternion camInv = Quaternion.identity;

        // listener safety net
        Camera lastCam;
        float listenerCheckAt = 0.5f, clock;
        AudioListener ownListener;

        public AudioMan()
        {
            root = new GameObject("Audio");
            root.hideFlags = HideFlags.HideInHierarchy;
            Object.DontDestroyOnLoad(root);

            int real = AudioSettings.GetConfiguration().numRealVoices;
            cap = Mathf.Clamp(real - ReservedRealVoices, 12, MaxVoices);
            voices = new Voice[cap + SpareVoices];
            for (int i = 0; i < voices.Length; i++)
            {
                Voice v = new Voice();
                v.src = Source("Sfx " + i, 128, false, out v.lpf);
                voices[i] = v;
            }
            cockpit = MakeLoop("loop_cockpit", 2.5f, 1.5f);
            boostLoop = MakeLoop("loop_boost", 7f, 2.5f);
            bridge = MakeLoop("loop_bridge", 1.2f, 1.2f);
            bed = MakeLoop("loop_battle_far", 0.5f, 0.6f);
            loops = new[] { cockpit, boostLoop, bridge, bed };
            for (int d = 0; d < decks.Length; d++)
            {
                Deck k = new Deck();
                k.src = Source("Music " + d, 0, true, out k.lpf);
                decks[d] = k;
            }
            Register();
        }

        AudioSource Source(string name, int priority, bool loop, out AudioLowPassFilter lpf)
        {
            GameObject go = new GameObject(name);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.transform.SetParent(root.transform, false);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            s.reverbZoneMix = 0f;
            s.priority = priority;
            s.volume = 0f;
            lpf = go.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency = OpenHz;
            lpf.lowpassResonanceQ = 1f;
            lpf.enabled = false;
            return s;
        }

        Loop MakeLoop(string clipName, float up, float down)
        {
            Loop l = new Loop { name = clipName, up = up, down = down };
            l.src = Source(clipName, 16, true, out l.lpf);
            return l;
        }

        void Add(string name, Def d)
        {
            Slot s;
            if (!slots.TryGetValue(name, out s))
            {
                s = new Slot { name = name };
                slots[name] = s;
            }
            s.def = d;
        }

        // ───────────────────────────── clips ─────────────────────────────
        Slot GetSlot(string name)
        {
            Slot s;
            if (!slots.TryGetValue(name, out s))
            {
                s = new Slot { name = name, def = DefaultDef };
                slots[name] = s;
            }
            if (s.clips == null) LoadClips(s);
            return s;
        }

        static void LoadClips(Slot s)
        {
            AudioClip c = Resources.Load<AudioClip>("Audio/Sfx/" + s.name);
            if (c == null)
            {
                Debug.LogWarning("[AudioMan] missing sound: Resources/Audio/Sfx/" + s.name);
                s.clips = new AudioClip[0];
                return;
            }
            List<AudioClip> l = new List<AudioClip>(4) { c };
            for (int i = 2; i <= 6; i++)
            {
                AudioClip v = Resources.Load<AudioClip>("Audio/Sfx/" + s.name + "_" + i);
                if (v == null) break;
                l.Add(v);
            }
            s.clips = l.ToArray();
        }

        static AudioClip PickClip(Slot s)
        {
            AudioClip[] c = s.clips;
            if (c.Length == 0) return null;
            if (c.Length == 1) return c[0];
            int i = Random.Range(0, c.Length - 1);
            if (i >= s.lastVariant && s.lastVariant >= 0) i++;     // never the same variant twice in a row
            if (i >= c.Length) i = 0;
            s.lastVariant = i;
            return c[i];
        }

        AudioClip MusicClip(int track)
        {
            if (track <= 0 || track >= TrackClip.Length) return null;
            if (!musicTried[track])
            {
                musicTried[track] = true;
                AudioClip c = Resources.Load<AudioClip>("Audio/Music/" + TrackClip[track]);
                if (c == null) Debug.LogWarning("[AudioMan] missing music: Resources/Audio/Music/" + TrackClip[track]);
                else if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
                musicClips[track] = c;
            }
            return musicClips[track];
        }

        void Prefetch(int track)
        {
            if (track > 0 && !musicTried[track] && prefetchCount < prefetch.Length) prefetch[prefetchCount++] = track;
        }

        // ───────────────────────────── one-shots ─────────────────────────────
        public void Sfx(string name, float volume = 1f, float pitch = 1f)
        {
            if (string.IsNullOrEmpty(name) || volume <= 0f) return;
            Slot s = GetSlot(name);
            if (s.clips.Length == 0) return;
            Def d = s.def;
            float baseVol = d.vol * Mathf.Min(volume, 2f) * (1f + Random.Range(-d.volVar, d.volVar));
            if (baseVol < MinAudible) return;
            Start(s, baseVol, baseVol, pitch, 0f, OpenHz, false, Vector3.zero, 0f);
        }

        public void SfxAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f)
        {
            if (string.IsNullOrEmpty(name) || volume <= 0f) return;
            Slot s = GetSlot(name);
            if (s.clips.Length == 0) return;
            Def d = s.def;
            if (d.far <= 0f) d = W(d.vol, 40f, 1200f, d.max, d.gap);       // a 2D-registered sound asked for in the world
            float baseVol = d.vol * Mathf.Min(volume, 2f) * (1f + Random.Range(-d.volVar, d.volVar));
            float att, pan, cut, dist;
            if (!Spatial(pos, ref d, out att, out pan, out cut, out dist)) return;
            float gain = baseVol * att;
            if (gain < MinAudible) return;
            float delay = d.delay && dist > DelayFrom ? Mathf.Min(MaxDelay, (dist - DelayFrom) * DelayPerMetre) : 0f;
            Start(s, baseVol, gain, pitch, pan, cut, true, pos, delay);
        }

        void Start(Slot s, float baseVol, float gain, float pitch, float pan, float cutoff, bool world, Vector3 pos, float delay)
        {
            float now = Time.unscaledTime;
            int i = Acquire(s, gain, now, world);
            if (i < 0) return;
            AudioClip clip = PickClip(s);
            if (clip == null) return;
            Def d = s.def;
            Voice v = voices[i];
            float p = Mathf.Clamp(pitch * (1f + Random.Range(-d.pitchVar, d.pitchVar)), 0.05f, 3f);
            v.slot = s;
            v.busy = true;
            v.releasing = false;
            v.world = world;
            v.own = world && IsOwnGun(s.name, pos);
            if (v.own) push = Mathf.Min(push, s.name == Snd.SalvoFire ? 0.45f : 0.62f);
            if (s.name == Snd.Alarm || s.name == Snd.MissileWarning) alarmT = clip.length;
            v.pos = pos;
            v.baseVol = baseVol;
            v.gain = gain;
            v.pan = pan;
            v.cutoff = cutoff;
            v.start = now;
            v.delay = delay;
            v.end = now + delay + clip.length / p + 0.05f;
            v.src.clip = clip;
            v.src.priority = world ? 160 : 64;      // if Unity runs out of real voices, world one-shots go virtual first
            v.src.pitch = p;
            v.src.panStereo = pan;
            v.applied = Mathf.Min(1f, gain * (v.own ? UiGain() : world ? WorldGain() : UiGain()));
            v.src.volume = v.applied;
            ApplyCutoff(v.lpf, ref v.lpfOn, Mathf.Min(cutoff, Mathf.Min(muffleCut, world ? RoomCut(v.own) : OpenHz)));
            if (delay > 0.01f) v.src.PlayDelayed(delay);
            else v.src.Play();
            s.active++;
            s.lastStart = now;
            s.lastGain = gain;
            logical++;
        }

        /// <summary>Admission: per-sound gap and cap, then the global cap; returns a physical voice index or -1.</summary>
        int Acquire(Slot s, float gain, float now, bool world)
        {
            Def d = s.def;
            if (now - s.lastStart < d.gap && gain <= s.lastGain * 2f) return -1;
            float score = gain * d.prio;
            int victim = -1;
            if (s.active >= d.max)
            {
                victim = Weakest(s, now, false);
                if (victim < 0 || Score(voices[victim], now) >= score) return -1;
            }
            else if (logical >= cap)
            {
                victim = Weakest(null, now, world);
                if (victim < 0 || Score(voices[victim], now) >= score) return -1;
            }
            if (victim >= 0) Release(victim);
            for (int i = 0; i < voices.Length; i++)
                if (!voices[i].busy) return i;
            // every source is busy (only possible while many steals are still fading): cut the quietest release
            int best = -1;
            float lo = float.MaxValue;
            for (int i = 0; i < voices.Length; i++)
            {
                Voice v = voices[i];
                if (v.releasing && v.applied * v.rel < lo) { lo = v.applied * v.rel; best = i; }
            }
            if (best >= 0) HardStop(best);
            return best;
        }

        /// <summary>Weakest logical voice (of one sound, or of all), cheaper the closer it is to its end.
        /// worldOnly: a world sound may only replace another world sound, never a cockpit/UI one.</summary>
        int Weakest(Slot only, float now, bool worldOnly)
        {
            int best = -1;
            float lo = float.MaxValue;
            for (int i = 0; i < voices.Length; i++)
            {
                Voice v = voices[i];
                if (!v.busy || v.releasing) continue;
                if (only != null && v.slot != only) continue;
                if (worldOnly && !v.world) continue;
                float sc = Score(v, now);
                if (sc < lo) { lo = sc; best = i; }
            }
            return best;
        }

        static float Score(Voice v, float now)
        {
            float left = Mathf.Clamp01((v.end - now) / 0.4f);
            return v.gain * v.slot.def.prio * (0.4f + 0.6f * left);
        }

        void Release(int i)
        {
            Voice v = voices[i];
            if (!v.busy || v.releasing) return;
            v.releasing = true;
            v.rel = 1f;
            v.slot.active--;
            logical--;
        }

        void Finish(int i)
        {
            Voice v = voices[i];
            if (!v.releasing)
            {
                v.slot.active--;
                logical--;
            }
            HardStop(i);
        }

        void HardStop(int i)
        {
            Voice v = voices[i];
            v.src.Stop();
            v.src.clip = null;
            v.src.volume = 0f;
            v.busy = false;
            v.releasing = false;
            v.slot = null;
        }

        void RefreshCam()
        {
            if (camFrame == Time.frameCount) return;
            camFrame = Time.frameCount;
            Camera cam = G.Cam;
            camValid = cam != null;
            if (!camValid) return;
            Transform t = cam.transform;
            camPos = t.position;
            camInv = Quaternion.Inverse(t.rotation);
        }

        /// <summary>Distance curve, pan and low-pass for a world position. False = beyond the sound's range.</summary>
        bool Spatial(Vector3 pos, ref Def d, out float gain, out float pan, out float cutoff, out float dist)
        {
            RefreshCam();
            if (!camValid)
            {
                gain = 0.7f; pan = 0f; cutoff = OpenHz; dist = 0f;
                return true;
            }
            Vector3 rel = pos - camPos;
            dist = rel.magnitude;
            if (dist >= d.far)
            {
                gain = 0f; pan = 0f; cutoff = OpenHz;
                return false;
            }
            float g = dist <= d.near ? 1f : Mathf.Pow(d.near / dist, d.roll);
            float fadeFrom = d.far * 0.6f;
            if (dist > fadeFrom)
            {
                float u = (dist - fadeFrom) / (d.far - fadeFrom);
                g *= 1f - u * u * (3f - 2f * u);
            }
            Vector3 local = camInv * rel;
            float inv = dist > 0.001f ? 1f / dist : 0f;
            float x = local.x * inv, z = local.z * inv;
            float width = Mathf.Clamp01(dist / (d.near * 0.5f + 1f));           // very close sources sit near the centre
            pan = Mathf.Clamp(x * 0.85f * width, -0.85f, 0.85f);
            float c = Mathf.Clamp01((dist - 2f * d.near) / Mathf.Max(1f, d.far - 2f * d.near));
            cutoff = Mathf.Exp(Mathf.Lerp(LnOpen, LnFar, Mathf.Sqrt(c)));
            if (z < 0f)
            {
                g *= 1f + 0.2f * z;          // behind the camera: up to -2 dB
                cutoff *= 1f + 0.4f * z;     // and a little darker
            }
            gain = g;
            return true;
        }

        float UiGain() { return master * sfxVol * sfxMul; }
        float WorldGain() { return master * sfxVol * sfxMul * duck * push * alarmK * Mathf.Lerp(1f, 0.80f, roomK); }

        float push = 1f, alarmT, alarmK = 1f, roomK;      // own guns push the battle aside for a moment; an alarm holds it down while it sounds; roomK: 1 behind the bridge's glass
        static bool IsOwnGun(string name, Vector3 pos)
        {
            if (name != Snd.MainFire && name != Snd.SanFire && name != Snd.SalvoFire) return false;
            Ship f = G.W.flagship;
            return f != null && f.isPlayer && (pos - f.pos).sqrMagnitude < f.radius * f.radius * 1.3f;
        }
        /// <summary>What the bridge's panes let through: the battle outside is dull, the ship's own guns come in through her frames.</summary>
        float RoomCut(bool own) { return roomK < 0.01f ? OpenHz : Mathf.Exp(Mathf.Lerp(LnOpen, Mathf.Log(own ? 5200f : 2600f), roomK)); }

        static void ApplyCutoff(AudioLowPassFilter f, ref bool on, float hz)
        {
            bool want = hz < OpenHz * 0.9f;
            if (want) f.cutoffFrequency = Mathf.Max(hz, 100f);
            if (want != on)
            {
                f.enabled = want;
                on = want;
            }
        }

        // ───────────────────────────── music ─────────────────────────────
        public void Music(MusicState state)
        {
            if (state == musicState) return;
            musicState = state;
            int t = (int)state;

            if (curDeck >= 0 && decks[curDeck].pending)          // a switch that has not started yet is simply cancelled
            {
                StopDeck(decks[curDeck]);
                curDeck = Loudest();
            }
            if (t == (int)MusicState.Approach) { Prefetch((int)MusicState.Battle); Prefetch((int)MusicState.Critical); }
            if (t == (int)MusicState.Battle || t == (int)MusicState.Critical)
            {
                Prefetch((int)MusicState.Battle); Prefetch((int)MusicState.Critical);
                Prefetch((int)MusicState.Victory); Prefetch((int)MusicState.Defeat);
            }

            AudioClip clip = MusicClip(t);
            if (clip == null)                                      // None (or a missing file): everything fades out
            {
                FadeOthers(-1, 1f / MusicFade);
                curDeck = -1;
                return;
            }
            for (int i = 0; i < decks.Length; i++)                 // this loop is still sounding: bring it back, no restart
            {
                Deck d = decks[i];
                if (d.active && !d.pending && d.track == t && TrackLoop[t])
                {
                    d.target = 1f;
                    d.inRate = 1f / MusicFade;
                    FadeOthers(i, 1f / MusicFade);
                    curDeck = i;
                    return;
                }
            }

            int n = -1;                                            // an idle deck, else the quietest one that is not current
            for (int i = 0; i < decks.Length && n < 0; i++)
                if (!decks[i].active) n = i;
            if (n < 0)
            {
                float lo = float.MaxValue;
                for (int i = 0; i < decks.Length; i++)
                    if (i != curDeck && decks[i].fade < lo) { lo = decks[i].fade; n = i; }
                StopDeck(decks[n]);
            }
            Deck nd = decks[n];
            nd.track = t;
            nd.src.clip = clip;
            nd.src.loop = TrackLoop[t];
            nd.fade = 0f;
            nd.target = 1f;
            bool stinger = !TrackLoop[t];
            nd.inRate = stinger ? 1f / StingerFadeIn : 1f / MusicFade;
            nd.outRate = stinger ? 1f / StingerFadeOut : 1f / MusicFade;
            double now = AudioSettings.dspTime;
            double startAt = now + ScheduleLead;
            int startSample = 0;

            Deck cur = curDeck >= 0 ? decks[curDeck] : null;
            if (cur != null && cur.active && !cur.pending && cur.target > 0f && cur.track > 0 && TrackSynced[cur.track] &&
                TrackSynced[t] && cur.src.clip != null)
            {
                // both tracks share tempo and key: start on the next bar line of the playing track
                AudioClip cc = cur.src.clip;
                double barOld = cc.frequency * 60.0 / TrackBpm[cur.track] * BeatsPerBar;
                double pos = DeckPosition(cur, now);
                double nextBar = System.Math.Floor(pos / barOld) + 1.0;
                double wait = (nextBar * barOld - pos) / cc.frequency;
                if (wait < MinBarLead) { nextBar += 1.0; wait += barOld / cc.frequency; }
                startAt = now + wait;
                bool keepBar = (cur.track == (int)MusicState.Battle && t == (int)MusicState.Critical) ||
                               (cur.track == (int)MusicState.Critical && t == (int)MusicState.Battle);
                if (keepBar)                                       // same bar of the phrase, long equal-power cross-fade
                {
                    double barNew = clip.frequency * 60.0 / TrackBpm[t] * BeatsPerBar;
                    int barsNew = Mathf.Max(1, (int)System.Math.Round(clip.samples / barNew));
                    int barsOld = Mathf.Max(1, (int)System.Math.Round(cc.samples / barOld));
                    int bar = (int)nextBar % barsOld % barsNew;
                    startSample = Mathf.Clamp((int)(bar * barNew), 0, clip.samples - 1);
                    nd.inRate = nd.outRate = 1f / SyncedFade;
                }
            }
            nd.startDsp = startAt;
            nd.startSample = startSample;
            nd.src.timeSamples = startSample;
            nd.src.volume = 0f;
            nd.src.PlayScheduled(startAt);
            nd.active = true;
            nd.pending = true;
            curDeck = n;                // the others fade out when this one actually starts (see TickMusic)
            ApplyMusicVolumes();
        }

        int Loudest()
        {
            int best = -1;
            float hi = -1f;
            for (int i = 0; i < decks.Length; i++)
            {
                Deck d = decks[i];
                if (d.active && !d.pending && d.target > 0f && d.fade > hi) { hi = d.fade; best = i; }
            }
            return best;
        }

        void FadeOthers(int keep, float rate)
        {
            for (int i = 0; i < decks.Length; i++)
                if (i != keep) FadeOut(decks[i], rate);
        }

        static double DeckPosition(Deck d, double dspNow)
        {
            AudioClip c = d.src.clip;
            double p = d.startSample + System.Math.Max(0.0, dspNow - d.startDsp) * c.frequency;
            if (d.src.loop && c.samples > 0) p %= c.samples;
            return p;
        }

        static void FadeOut(Deck d, float rate)
        {
            if (!d.active) return;
            if (d.pending) { StopDeck(d); return; }
            d.target = 0f;
            d.outRate = rate;
        }

        static void StopDeck(Deck d)
        {
            d.src.Stop();
            d.src.clip = null;
            d.src.volume = 0f;
            d.active = false;
            d.pending = false;
            d.track = -1;
            d.fade = 0f;
            d.target = 0f;
        }

        public void SetIntensity(float v01) { intensity = Mathf.Clamp01(v01); }

        public void SetVolumes(float masterVol, float music, float sfx)
        {
            master = Mathf.Clamp01(masterVol);
            musicVol = Mathf.Clamp01(music);
            sfxVol = Mathf.Clamp01(sfx);
        }

        public void SetMuffled(bool on) { muffled = on; }

        public void SetCockpit(bool active, PlayerMode mode, float throttle01, bool boost)
        {
            cockpitActive = active;
            cockpitMode = mode;
            throttle = Mathf.Clamp01(throttle01);
            boosting = boost;
        }

        // ───────────────────────────── per frame ─────────────────────────────
        public void Tick(float unscaledDt)
        {
            float dt = Mathf.Clamp(unscaledDt, 0f, 0.1f);
            float now = Time.unscaledTime;
            clock += dt;

            // global smoothing
            float target = muffled ? MuffleHz : OpenHz;
            if (muffleCut != target)
            {
                muffleCut = Mathf.Exp(Mathf.Lerp(Mathf.Log(muffleCut), Mathf.Log(target), 1f - Mathf.Exp(-10f * dt)));
                if (Mathf.Abs(muffleCut - target) < target * 0.01f) muffleCut = target;
            }
            sfxMul = Mathf.MoveTowards(sfxMul, muffled ? MuffledSfx : 1f, dt * 3f);
            musicMul = Mathf.MoveTowards(musicMul, muffled ? MuffledMusic : 1f, dt * 3f);
            intensityS = M.Damp(intensityS, intensity, 1.5f, dt);
            duck = duckTarget < duck ? M.Damp(duck, duckTarget, 25f, dt) : M.Damp(duck, duckTarget, 2.5f, dt);

            push = Mathf.MoveTowards(push, 1f, dt * (push < 0.95f ? 0.75f : 2f));
            alarmT -= dt;
            alarmK = Mathf.MoveTowards(alarmK, alarmT > 0f ? 0.5f : 1f, dt * (alarmT > 0f ? 5f : 1.2f));
            roomK = Mathf.MoveTowards(roomK, cockpitActive && cockpitMode == PlayerMode.Command && Bridge.I != null && Bridge.I.On ? 1f : 0f, dt * 5f);

            // one-shots
            RefreshCam();
            float wg = WorldGain(), ug = UiGain();
            float sum = 0f;
            for (int i = 0; i < voices.Length; i++)
            {
                Voice v = voices[i];
                if (!v.busy) continue;
                if (v.releasing)
                {
                    v.rel -= dt / StealRelease;
                    if (v.rel <= 0f) { HardStop(i); continue; }
                    v.src.volume = v.applied * v.rel;
                    continue;
                }
                if (now >= v.end || (!v.src.isPlaying && now > v.start + v.delay + 0.1f)) { Finish(i); continue; }
                if (v.world)
                {
                    Def d = v.slot.def;
                    if (d.far <= 0f) d = W(d.vol, 40f, 1200f, d.max, d.gap);
                    float att, pan, cut, dist;
                    if (Spatial(v.pos, ref d, out att, out pan, out cut, out dist))
                    {
                        v.gain = v.baseVol * att;
                        v.pan = pan;
                        v.cutoff = cut;
                    }
                    else v.gain = 0f;
                    if (!v.own) sum += v.gain;
                    v.applied = Mathf.Min(1f, v.gain * (v.own ? ug : wg));
                    v.src.panStereo = v.pan;
                }
                else v.applied = Mathf.Min(1f, v.gain * ug);
                v.src.volume = v.applied;
                ApplyCutoff(v.lpf, ref v.lpfOn, Mathf.Min(v.cutoff, Mathf.Min(muffleCut, v.world ? RoomCut(v.own) : OpenHz)));
            }
            duckTarget = sum > DuckThreshold ? DuckThreshold / sum : 1f;

            TickLoops(dt);
            TickMusic(dt);

            // background work, one item per frame: music prefetch, then sfx warm-up
            if (prefetchCount > 0) MusicClip(prefetch[--prefetchCount]);
            else if (warmIndex < Warm.Length) GetSlot(Warm[warmIndex++]);

            CheckListener();
        }

        void TickLoops(float dt)
        {
            bool fighter = cockpitActive && cockpitMode != PlayerMode.Command;
            float thr = throttle;
            if (cockpitMode == PlayerMode.Launching) thr = Mathf.Max(thr, G.W.launch01);
            cockpit.target = fighter ? LoopCockpitVol * Mathf.Lerp(0.55f, 1f, thr) : 0f;
            cockpit.pitchTarget = Mathf.Lerp(0.85f, 1.3f, thr) + (boosting ? 0.12f : 0f);
            boostLoop.target = fighter && boosting ? LoopBoostVol : 0f;
            boostLoop.pitchTarget = Mathf.Lerp(0.95f, 1.1f, thr);
            bridge.target = cockpitActive && cockpitMode == PlayerMode.Command ? LoopBridgeVol * roomK : 0f;
            float k = Mathf.Clamp01((intensityS - 0.25f) / 0.65f);
            bed.target = cockpitActive ? LoopBedVol * k * k * (3f - 2f * k) : 0f;

            float g = UiGain();
            for (int i = 0; i < loops.Length; i++)
            {
                Loop l = loops[i];
                l.vol = Mathf.MoveTowards(l.vol, l.target, (l.target > l.vol ? l.up : l.down) * dt);
                l.pitch = M.Damp(l.pitch, l.pitchTarget, 5f, dt);
                if (l.vol > 0.0005f)
                {
                    if (!l.src.isPlaying)
                    {
                        if (l.src.clip == null && !l.tried)
                        {
                            l.tried = true;
                            l.src.clip = Resources.Load<AudioClip>("Audio/Sfx/" + l.name);
                            if (l.src.clip == null) Debug.LogWarning("[AudioMan] missing loop: Resources/Audio/Sfx/" + l.name);
                        }
                        if (l.src.clip != null)
                        {
                            l.src.timeSamples = Random.Range(0, Mathf.Max(1, l.src.clip.samples - 1));
                            l.src.Play();
                        }
                    }
                }
                else if (l.target <= 0f && l.src.isPlaying) l.src.Stop();
                l.src.volume = Mathf.Min(1f, l.vol * g);
                l.src.pitch = l.pitch;
                ApplyCutoff(l.lpf, ref l.lpfOn, muffleCut);
            }
        }

        void TickMusic(float dt)
        {
            double dsp = AudioSettings.dspTime;
            for (int i = 0; i < decks.Length; i++)
            {
                Deck d = decks[i];
                if (!d.active) continue;
                if (d.pending)
                {
                    if (dsp < d.startDsp) continue;
                    d.pending = false;
                    if (i == curDeck)
                        for (int j = 0; j < decks.Length; j++)
                            if (j != i && decks[j].active && !decks[j].pending) FadeOut(decks[j], d.outRate);
                }
                float rate = d.target > d.fade ? d.inRate : d.outRate;
                d.fade = Mathf.MoveTowards(d.fade, d.target, rate * dt);
                if (d.fade <= 0f && d.target <= 0f) { StopDeck(d); continue; }
                if (!d.src.loop && !d.src.isPlaying && dsp > d.startDsp + 0.25) { StopDeck(d); continue; }
                if (d.src.loop && !d.src.isPlaying && dsp > d.startDsp + 0.25) d.src.Play();               // another output device: everything that played has stopped
            }
            ApplyMusicVolumes();
        }

        void ApplyMusicVolumes()
        {
            float g = master * musicVol * musicMul;
            float k = Mathf.Clamp01(intensityS / 0.6f);
            float iVol = Mathf.Lerp(0.82f, 1f, intensityS);
            float iCut = Mathf.Exp(Mathf.Lerp(Mathf.Log(6500f), LnOpen, k * k * (3f - 2f * k)));
            for (int i = 0; i < decks.Length; i++)
            {
                Deck d = decks[i];
                if (!d.active) continue;
                bool inten = d.track > 0 && TrackIntensity[d.track];
                float e = d.pending ? 0f : Mathf.Sin(Mathf.Clamp01(d.fade) * Mathf.PI * 0.5f);     // equal-power envelope
                d.src.volume = g * e * (inten ? iVol : 1f);
                ApplyCutoff(d.lpf, ref d.lpfOn, Mathf.Min(muffleCut, inten ? iCut : OpenHz));
            }
        }

        /// <summary>Without any AudioListener nothing is heard: add one (on our own object) only if the scene has none,
        /// and remove ours again if a camera brings its own later.</summary>
        void CheckListener()
        {
            Camera cam = G.Cam;
            if (cam != lastCam) { lastCam = cam; listenerCheckAt = clock + 0.25f; }
            if (clock < listenerCheckAt || (cam == null && clock < 3f)) return;     // give the scene's camera time to appear
            listenerCheckAt = ownListener != null ? clock + 5f : float.MaxValue;
            if (ownListener == null)
            {
                if (Object.FindAnyObjectByType<AudioListener>() == null) { ownListener = root.AddComponent<AudioListener>(); listenerCheckAt = clock + 5f; }
            }
            else if (Object.FindObjectsByType<AudioListener>().Length > 1)
            {
                Object.Destroy(ownListener);
                ownListener = null;
            }
        }
    }
}
