// STARDUST FIGHTERS — the spine shared by logic, visuals, UI and audio.
// Units: metres-ish. Ship space: +Z forward, +Y up, +X right (Unity). Time: G.Time is scaled game time.
// Pull model: logic owns the data in G.W (ships, shots, missiles); the visual layer reads it every frame.
// Logic never touches GameObjects, materials or the camera transform.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public static class G
    {
        public static IFx Fx; public static IUi Ui; public static IAudio Audio;                 // visual / UI / audio layers
        public static IGame Game; public static IBattle Battle; public static ISmallCraft Craft;    // logic
        public static IShots Shots; public static IInputs Input; public static ISave Save;
        public static readonly World W = new World();
        public static Camera Cam;
        /// <summary>Scaled game time (stops in menus / pause).</summary>
        public static float Time;
        /// <summary>Set by the visual layer (hit-stop, slow motion). Boot multiplies dt by it.</summary>
        public static float TimeScale = 1f;
        /// <summary>The settings screen is up: Esc closes it and not the pause menu behind it.</summary>
        public static bool SettingsOpen;
        /// <summary>Distance along a ray to a capital's real plating (set by the visual layer, which owns the meshes; null in headless runs).
        /// Returns the distance, -1 = nothing within len, -2 = no geometry for this ship (use its hull spheres).</summary>
        public static HullRayFn HullRay;
    }
    public delegate float HullRayFn(Ship ship, Vector3 from, Vector3 dir, float len, out Vector3 normal);

    public enum Team { Blue = 0, Red = 1 }                 // Blue = the player's fleet (Japanese-style hulls), Red = the enemy (foreign-style hulls)
    public enum ShipClass { Fighter, Interceptor, Bomber, Frigate, Cruiser, Battleship, Dreadnought }
    public enum HpKind { MainGun, Turret, Hangar, Engine }
    public enum ShotKind { Laser, Flak, MainBolt, Secondary, Sanshiki }   // small-craft guns, capital point defence, main battery, secondary battery, Type 3 anti-aircraft shell
    public enum FleetOrder { Escort, Line, Charge, Free }  // how the player's escorts sail: ring round the flagship, line astern, close in, on their own
    public enum SecMode { Auto, AntiAir, AntiShip }        // what the flagship's secondary battery is told to shoot at
    public enum MissileKind { Missile, Torpedo }           // anti-fighter homing missile, anti-capital torpedo
    public enum SubKind { Bridge, Shield, Engine }         // weak points of an enemy capital
    public enum HitKind { Shield, Hull, Kill }             // what the player's own shot just did (hit marker)
    public enum PlayerMode { Command, Launching, Fighter } // on the flagship's bridge, riding the catapult, flying
    public enum GameState { Title, Briefing, Playing, Choosing, Paused, Result }
    public enum MusicState { None, Title, Approach, Battle, Critical, Victory, Defeat }

    // ───────────────────────────── world data (owned by logic) ─────────────────────────────
    public sealed class Ship
    {
        public int id;
        public Team team;
        public ShipClass cls;
        public bool capital;                 // Frigate and larger
        public bool isPlayer;                // currently controlled by the player (flagship in Command, the fighter in Fighter)
        public string name;                  // capitals only (shown on the HUD)
        public Vector3 pos, vel;
        public Quaternion rot = Quaternion.identity;
        public float radius;                 // bounding sphere
        public float hull, maxHull, shield, maxShield;
        /// <summary>False from the moment of death. Set it BEFORE removing the ship from G.W.ships. Ship objects are never reused.</summary>
        public bool alive = true;
        /// <summary>Capitals stay in G.W.ships for Tables.CapitalDeathTime seconds after death (break-up sequence); deadT counts up.</summary>
        public float deadT;
        /// <summary>Left play by docking with its carrier (alive is false too): the visual layer plays no explosion.</summary>
        public bool docked;
        public float throttle01;             // engine glow 0..1
        public bool boosting;
        public float lastHitTime = -99f;     // G.Time of the last damage taken
        public Vector3 lastHitPos;           // world
        public bool lastHitShield;           // the last hit was absorbed by the shield
        /// <summary>0..1 while leaving a hangar (small craft) or dropping out of warp (capitals); 1 = normal.</summary>
        public float spawn01 = 1f;
        public Ship carrier;                 // small craft: the capital it launched from (may be dead/null)
        public int squadron;                 // small craft: squadron id (0 = none)
        public bool air;                     // small craft of the standing air battle (does not count against the squadron limits)
        public Ship target;                  // what it is attacking right now (for HUD / tracers), may be null
        public Turret[] turrets;             // capitals: one per MainGun/Turret hardpoint of its layout, same order
        public float[] hangarGlow;           // capitals: one per Hangar hardpoint, 0..1 (1 right after a launch)
        public Subsystem[] subs;             // enemy capitals: weak points a fighter can wreck (null = none)
        public bool powder;                  // main guns are loaded with powder shells (Type 3): no energy gathers at the muzzles
        public object view;                  // cache slot for the visual layer; logic leaves it alone

        /// <summary>Small craft: the up direction a camera behind it levels on — part of the bank, none of a barrel roll. Zero = not set.</summary>
        public Vector3 rideUp;

        public Vector3 Forward => rot * Vector3.forward;
        public Vector3 Up => rot * Vector3.up;
        public Vector3 Right => rot * Vector3.right;
        public Vector3 ToWorld(Vector3 local) { return pos + rot * local; }
    }

    public sealed class Turret
    {
        public HpKind kind;                  // MainGun or Turret
        public Vector3 localPos, localUp, localFwd;   // in ship space (copied from the layout hardpoint)
        public float arcDeg = 180f, size = 1f;        // copied from the layout hardpoint
        /// <summary>World direction the barrels point along (logic eases it and keeps it inside the arc and ≥ -5° above the turret's deck plane).</summary>
        public Vector3 aimDir = Vector3.forward;
        public float hp, maxHp;
        public bool alive = true;
        public float charge01;               // main guns: glow that builds just before firing
        public float lastFireTime = -99f;    // G.Time (visual recoil / muzzle)
        public float cooldown;               // logic's own timer
    }

    /// <summary>A weak point on a capital: shoot it out from a fighter to cripple the ship.</summary>
    public sealed class Subsystem
    {
        public SubKind kind;
        public Vector3 localPos, localUp = Vector3.up;   // ship space
        public float radius;                 // hit sphere (m)
        public float hp, maxHp;
        public bool alive = true;
        public float lastHitTime = -99f, deadTime = -99f;   // G.Time
        public static string Name(SubKind k) { return k == SubKind.Bridge ? "艦橋" : k == SubKind.Shield ? "シールド発生装置" : "機関部"; }
    }

    public struct Shot
    {
        public Vector3 pos, vel;
        public float life;                   // seconds left
        public Team team;
        public ShotKind kind;
        public float damage;
        public Ship owner;
    }

    public sealed class Missile
    {
        public Vector3 pos, vel;
        public Team team;
        public MissileKind kind;
        public Ship target, owner;
        public int sub = -1;                 // torpedoes: weak point of the target it steers for (-1 = the hull)
        public float speed, turnDeg;         // 0 = the kind's standard value from Tables
        public float life, damage;
        public bool alive = true;            // set false before removal
        public object view;
    }

    public sealed class FleetMods            // per-team multipliers (upgrades for Blue, difficulty for Red)
    {
        public float craftDamage = 1f, craftHull = 1f, craftSpeed = 1f, craftFireRate = 1f;
        public float mainDamage = 1f, mainReload = 1f, turretDamage = 1f, capitalHull = 1f, capitalShield = 1f, shieldRegen = 1f;
        public int squadSizeBonus = 0, missileBonus = 0, torpedoBonus = 0;
        public float squadCooldown = 1f;
    }

    public sealed class World
    {
        /// <summary>Every ship in play. Dead capitals stay until their break-up ends; dead small craft are removed at once.</summary>
        public readonly List<Ship> ships = new List<Ship>();
        public readonly Shot[] shots = new Shot[3000];
        public int shotCount;                                   // live shots are shots[0..shotCount)
        public readonly List<Missile> missiles = new List<Missile>();
        public Ship player;                                     // the ship the player controls now (flagship or fighter); may be null
        public Ship flagship, enemyFlagship;                    // may be dead or null
        public PlayerMode mode;
        /// <summary>World direction the player looks/aims along. The camera follows it; in Fighter mode the ship steers toward it.</summary>
        public Vector3 aimDir = Vector3.forward;
        /// <summary>World point under the reticle (a ship surface or a far point). Main guns converge on it.</summary>
        public Vector3 aimPoint;
        public float camZoom01 = 0.5f;                          // Command mode: 0 close … 1 far
        public float launch01;                                  // Launching mode: 0..1 along the catapult
        /// <summary>The launch hall inside the flagship while the player's fighter rides its catapult: its mouth, looking outward (LaunchBay.cs draws it).</summary>
        public bool hallOn; public Vector3 hallPos; public Quaternion hallRot = Quaternion.identity;
        /// <summary>The player's fighter is coming home through the hall (mode Launching, played backwards); land01: how far along.</summary>
        public bool landing; public float land01;
        public float hallZ, hallHold;                           // the fighter's place on the rails (m from the mouth, negative = inside); 0..1 the count before the catapult fires
        public bool firstPerson;                                // fighter seen from the cockpit instead of from behind
        public bool scope; public float scopeFov = 13f;         // Command mode: looking through the gun director (telescopic sight)
        public bool onBridge = true;                            // Command mode: seen from the captain's place inside the bridge (false = from outside)
        /// <summary>Where the small craft are meant to fight (around the player while flying); off = craft follow their own orders.</summary>
        public bool airZoneOn; public Vector3 airZone;
        public float hullNear = 999f;                           // player's fighter: metres to the nearest capital plating (for rumble)
        public float arenaRadius = 7000f;
        public int mission, seed;                               // the backdrop (planet, nebula colours) is derived from these
        public readonly FleetMods[] mods = { new FleetMods(), new FleetMods() };

        public void Clear()
        {
            for (int i = 0; i < ships.Count; i++) { ships[i].alive = false; ships[i].docked = true; }      // put away, not destroyed: nothing blows up
            for (int i = 0; i < missiles.Count; i++) missiles[i].alive = false;
            ships.Clear(); missiles.Clear(); shotCount = 0; player = null; flagship = null; enemyFlagship = null;
            mode = PlayerMode.Command; launch01 = 0f; hallOn = false; hallHold = 0f; landing = false; land01 = 0f; scope = false; airZoneOn = false; hullNear = 999f;
        }
    }

    // ───────────────────────────── services ─────────────────────────────
    /// <summary>Visual effects. Ship deaths are NOT sent here: the visual layer sees ship.alive turn false and plays the right explosion itself.</summary>
    public interface IFx
    {
        void Muzzle(Vector3 pos, Vector3 dir, ShotKind kind, Team team);
        void MissileLaunch(Vector3 pos, Vector3 dir, MissileKind kind, Team team);
        /// <summary>A shot or missile hit something. shield = absorbed by a shield. victim may be null (asteroid, self-destruct).</summary>
        void Impact(Vector3 pos, Vector3 normal, ShotKind kind, Team team, bool shield, Ship victim);
        void MissileImpact(Vector3 pos, MissileKind kind, bool shield, Ship victim);
        /// <summary>Generic blast with no ship attached (missile shot down, turret destroyed…). size ≈ radius in metres.</summary>
        void Explosion(Vector3 pos, float size, Team team);
        /// <summary>A Type 3 shell opening: a cone of burning pellets thrown forward along dir. reach = length of the lethal cone.</summary>
        void SanshikiBurst(Vector3 pos, Vector3 dir, float reach, Team team);
        /// <summary>A flak shell bursting in empty space beside the player's fighter.</summary>
        void FlakBurst(Vector3 pos, Team team);
        /// <summary>A small craft dropping out of its jump at pos, flying along dir.</summary>
        void CraftJump(Vector3 pos, Vector3 dir, Team team);
        void Shake(float amount);                         // 0..1 trauma
        void HitStop(float seconds);
        void SlowMo(float scale, float seconds);
        void Flash(Color color, float strength, float seconds);
    }

    public interface IUi
    {
        /// <summary>True while a modal screen (title, briefing, upgrade choice, pause, result) has focus.</summary>
        bool Blocking { get; }
        void ShowTitle(TitleView view, Action<int> onStart, Action<Settings> onSettings);    // onStart(mission index)
        void HideTitle();
        void ShowBriefing(BriefingView view, Action onLaunch, Action onBack);
        void SetHudVisible(bool visible);
        void UpdateHud(HudState s);                       // every frame while playing
        void ShowUpgradeChoice(string title, List<UpgradeCard> cards, Action<int> onPick);
        void HideUpgradeChoice();
        void ShowPause(PauseView view, Action onResume, Action onAbandon, Action<Settings> onSettings);
        void HidePause();
        void ShowResult(ResultView view, Action onClose);
        void Banner(string title, string subtitle, float seconds = 2.6f, bool alarm = false);        // alarm: news in the middle of a fight, above the sight
        void Toast(string text);
        void Hint(string textOrNull);                     // persistent key hint line; null hides
        void Radio(string speaker, string line, Team team);   // comm chatter subtitle, a few seconds
        void HitMark(HitKind kind);                       // the player's shot landed: marker on the reticle
        /// <summary>Big confirmation under the reticle: a kill or a wrecked weak point. major = capital / weak point.</summary>
        void KillNote(string text, int score, bool major);
        /// <summary>Fade to black; onCovered fires when hidden (swap scenes there), onDone after fading back in.</summary>
        void Fade(Action onCovered, Action onDone);
    }

    public interface IAudio
    {
        void Sfx(string name, float volume = 1f, float pitch = 1f);                 // 2D (UI, cockpit)
        void SfxAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f);  // positioned relative to the camera
        void Music(MusicState state);
        void SetIntensity(float v01);
        void SetVolumes(float master, float music, float sfx);
        void SetMuffled(bool on);
        /// <summary>Continuous cockpit/bridge loops. Called every frame by Game while playing; active=false silences them (menus).</summary>
        void SetCockpit(bool active, PlayerMode mode, float throttle01, bool boosting);
        void Tick(float unscaledDt);
    }

    public interface IGame
    {
        GameState State { get; }
        void Init();
        void Tick(float dt, float unscaledDt);            // dt already scaled by G.TimeScale; called once per frame by Boot
        void DebugStart(int mission);                     // jump straight into a mission (automated test)
        bool AutoPilot { get; set; }                      // automated test: menus advance on their own
        bool GodMode { get; set; }                        // the Blue flagship and the player's fighter cannot die
    }

    /// <summary>Capital ships, fleets, missions and all damage bookkeeping.</summary>
    public interface IBattle
    {
        /// <summary>Apply damage: shields, hull, turret damage near hitPos, death, scoring, radio chatter. Returns true if the ship died from it.</summary>
        bool Damage(Ship victim, float amount, Vector3 hitPos, bool torpedo, Ship attacker);
        /// <summary>A weapon struck a capital at hitPos travelling along dir: damages the weak point it was heading into, if any.
        /// sub ≥ 0 names the weak point aimed at (torpedoes). Call before Damage.</summary>
        void StrikeSub(Ship victim, Vector3 hitPos, Vector3 dir, float amount, int sub, bool torpedo, Ship attacker);
        /// <summary>The ship this team's fleet is told to focus (the player's designation for Blue). May be null.</summary>
        Ship Focus(Team team);
        /// <summary>Called by small-craft logic when an AI craft has flown back into its carrier (it already set alive=false, docked=true
        /// and removed it from G.W.ships), so the carrier's reserve can be refilled. Deaths are never reported here: Damage() knows.</summary>
        void CraftDocked(Ship craft);
    }

    /// <summary>Fighters, interceptors, bombers: flight, AI, and the player's own fighter.</summary>
    public interface ISmallCraft
    {
        /// <summary>Create a small craft. carrier != null → it starts inside that hangar and flies out (spawn01 0→1). isPlayer → flown with G.Input / G.W.aimDir.</summary>
        Ship Spawn(Team team, ShipClass cls, Vector3 pos, Quaternion rot, Ship carrier, int squadron, bool isPlayer);
        /// <summary>A craft of the standing air battle: it only fights other craft, inside G.W.airZone while that is on.
        /// carrier = null → it jumps in at pos (spawn01 0→1).</summary>
        Ship SpawnAir(Team team, ShipClass cls, Vector3 pos, Quaternion rot, Ship carrier, int squadron);
        /// <summary>The player's fighter is taken over in front of the nearest hall of its carrier and brought in (G.W.landing, land01). false: she has no hall.</summary>
        bool Land(Ship craft, Ship carrier);
        void Tick(float dt);
        void Clear();
        /// <summary>The player's fighter (valid while G.W.mode is Launching/Fighter). Same object every call.</summary>
        CraftStatus PlayerStatus { get; }
    }

    /// <summary>All projectiles: movement, collision against ships (capital hull spheres from Layouts), calling G.Battle.Damage and G.Fx.</summary>
    public interface IShots
    {
        void Fire(Ship owner, ShotKind kind, Vector3 pos, Vector3 dir, float speed, float damage, float life);
        void FireMissile(Ship owner, MissileKind kind, Vector3 pos, Vector3 dir, Ship target, float damage);
        void Tick(float dt);
        void Clear();
    }

    public sealed class CraftStatus
    {
        public float boost01 = 1f, lock01;                  // lock01: 0..1 lock-on progress on lockTarget
        public int missiles, missilesMax, torpedoes, torpedoesMax;
        public Ship lockTarget;                             // may be null
        public int lockSub = -1;                            // weak point of a capital lockTarget (-1 = the hull)
        public float missileReload01, torpedoReload01;      // progress of the next round being loaded (1 = full rack)
        public bool braking, tailing;                       // air-brake turn; speed matched to the craft ahead
        public Ship chaser;                                 // enemy craft on the player's tail (may be null)
        public bool missileWarning;                         // an enemy missile is homing on the player
        public float gunHeat01;                             // 0..1 (1 = overheated)
    }

    public interface IInputs
    {
        InputState State { get; }
        Func<InputState> Override { get; set; }            // automated test bot
        void Tick();
    }

    /// <summary>SaveSoon: written at the next pause, result or quit (no file access in the middle of a fight).</summary>
    public interface ISave { Settings Settings { get; } void SaveNow(); void SaveSoon(); }

    // ───────────────────────────── data ─────────────────────────────
    public struct InputState
    {
        public Vector2 look;         // aim change this frame in degrees (x = yaw right, y = pitch up), sensitivity/invert applied
        public float throttle;       // W/S: -1..1
        public float strafe;         // A/D: -1..1 (fighter: roll; command: turn the flagship)
        public bool fire;            // LMB held
        public bool altFire;         // RMB pressed this frame (fighter: missile/torpedo; command: mark focus target)
        public bool altHeld;         // RMB held (command: look through the gun director)
        public bool viewToggle;      // V pressed: cockpit / chase view; bridge / outside view
        public bool shellToggle;     // Q pressed (command): energy bolts / Type 3 shells
        public bool orderHeld;       // E held (command): order wheel; the look input then moves its pointer
        public bool boost;           // Shift held (fighter)
        public bool dodge;           // Space pressed (fighter: barrel roll; command: full salvo)
        public bool switchMode;      // F pressed: launch in a fighter / dock
        public bool targetNext;      // R pressed: cycle target
        public int launchSquad;      // 1,2,3 pressed this frame (command: launch fighter / interceptor / bomber squadron), else 0
        public float zoom;           // scroll this frame (command camera)
        public bool zoomStep;        // gamepad (command): next distance of the outside view
        public bool pause;           // Esc pressed
        public bool aimToggle;       // T pressed (command): the gunnery officer lays the main guns / the captain does
        public int digit;            // 1..8 pressed (order wheel)
        public bool fightToggle;     // G pressed (command): the ship fights on her own / waits for orders
    }

    [Serializable]
    public class Settings
    {
        public float master = 0.8f, music = 0.7f, sfx = 0.9f;
        public int quality = 2;              // 0 low, 1 medium, 2 high
        public bool screenShake = true;
        public bool invertY = false;
        public bool firstPerson = false;     // fighter view: cockpit (true) or from behind
        public bool bridgeView = true;       // command view: inside the bridge (true) or from outside
        public float sensitivity = 1f;       // 0.4 .. 2
        public bool fullscreen = true;
        public int frameCap = 60;            // frames per second at most (0 = the display's own rate)
        public int sightSize;                // 0 standard, 1 large, 2 very large
        public int sightColor;               // 0 green, 1 white, 2 yellow, 3 light blue, 4 pink
        public bool manualAim;               // main guns: laid with the captain's own sight (true) or by the gunnery officer
        public int rev;                      // which version of the game wrote this (Save.cs)
    }

    /// <summary>pos/up/fwd in ship space. MainGun/Turret: up = turret axis, fwd = rest direction of the barrels (centre of the firing arc),
    /// arcDeg = half-angle of traverse either side of fwd (180 = all round). Hangar: fwd = launch direction. Engine: fwd = exhaust direction.
    /// size: 1 = standard for that kind (main-gun calibre / turret scale / nozzle radius factor).</summary>
    public struct Hardpoint
    {
        public HpKind kind; public Vector3 pos, up, fwd; public float arcDeg, size;
        public Hardpoint(HpKind k, Vector3 p, Vector3 u, Vector3 f, float arc = 180f, float sz = 1f) { kind = k; pos = p; up = u; fwd = f; arcDeg = arc; size = sz; }
    }
    public struct Sphere { public Vector3 c; public float r; public Sphere(Vector3 c, float r) { this.c = c; this.r = r; } }
    public sealed class ShipLayout
    {
        public float length, radius;         // overall length along Z, bounding radius
        public Hardpoint[] points;           // MainGun / Turret / Hangar / Engine
        public Sphere[] hull;                // capitals: collision spheres in ship space (small craft: one sphere)
    }

    // ───────────────────────────── UI view models ─────────────────────────────
    public sealed class SquadSlot { public ShipClass cls; public float ready01; public int reserve, active; }

    public class HudState
    {
        public PlayerMode mode;
        public float hull, maxHull, shield, maxShield;      // the ship under control
        public float flagHull01, flagShield01;              // Blue flagship (always)
        public float speed, throttle01;
        // fighter
        public float boost01, lock01, gunHeat01; public int missiles, missilesMax, torpedoes, torpedoesMax; public Ship lockTarget; public bool missileWarning;
        public int lockSub = -1; public float missileReload01, torpedoReload01; public bool braking, tailing;
        public Ship chaser;                                 // an enemy craft on the player's tail (may be null)
        public bool canDock;                                // close enough to the flagship: F docks
        public bool dockCue;                                // … and coming home, not just launched: say so at the sight
        // command
        public float mainGun01, salvo01;                    // 1 = ready
        public int guns;                                    // main turrets of the flagship, and the state of each:
        public readonly byte[] gunState = new byte[16];     // 0 wrecked, 1 cannot bear, 2 training round, 3 loading, 4 ready
        public readonly float[] gunLoad = new float[16];    // 0..1
        public float gunWait;                               // seconds until the next turret that bears can fire
        public bool onTarget; public float aimDist;         // the reticle is on an enemy capital; range to it
        public bool autoLay, autoFight;                     // the gunnery officer lays the guns (target = the ship they are on); the ship fights without waiting for orders
        public bool fireOrder, ownHelm; public int orders;  // an order to fire is being carried out; the captain steers himself; orders to fire so far
        public Ship looked;                                 // autoLay: another enemy ship the captain is looking at (may be null)
        public bool scope;                                  // looking through the gun director
        public int shell; public float shellChange01 = 1f;  // 0 energy bolts, 1 Type 3 shells; progress of changing over (1 = done)
        public float fuse;                                  // range the Type 3 shells are set to burst at (m)
        public FleetOrder fleetOrder; public SecMode secMode; public int secGuns, secFiring;
        public bool orderOpen; public int orderSel = -1; public Vector2 orderVec;   // order wheel
        public int telegraph;                               // engine telegraph step, see Tables.Telegraph
        public readonly SquadSlot[] squads = { new SquadSlot(), new SquadSlot(), new SquadSlot() };
        public bool canLaunch; public float relaunchIn;     // F launches the player's fighter (or seconds until it can)
        public Ship focus;                                  // Blue fleet's focus target (may be null)
        // aiming
        public Ship target;                                 // ship under / nearest the reticle (may be null)
        public bool hasLead; public Vector3 leadPoint;      // where to shoot to hit `target`
        public Vector3 noseDir;                             // fighter: where the guns point (world)
        // battle
        public int blueCapitals, redCapitals, blueCraft, redCraft, blueLost, redLost;
        public string goal = "";                            // what wins this battle, and how far it has come
        public string deny = ""; public float denyAt = -99f;   // an order that could not be carried out, and when (G.Time)
        public bool enemyFlagVisible; public string enemyFlagName; public float enemyFlagHull01, enemyFlagShield01;
        public int score, mission; public string missionName; public float time;
        public bool outOfBounds;
    }

    public class TitleView { public int unlocked; public int[] best; public string[] missionNames, places; public Settings settings; }
    public class BriefingView { public int index; public string name, place; public string[] lines; public string blueFleet, redFleet; }
    public class UpgradeCard { public string id, name, desc, glyph; public bool fleet; }      // fleet = flagship/fleet upgrade, else small craft
    public class PauseView { public string missionName; public float time; public int score; public Settings settings; }
    public class ResultView
    {
        public bool victory, campaignComplete, hasNext, newBest;
        public string missionName, rank;                    // rank "S","A","B","C"
        public float time;
        public int score, best, playerKills, enemyCraftDown, enemyCapitalsDown, craftLost, capitalsLost;
    }

    // ───────────────────────────── shared numbers ─────────────────────────────
    public struct ClassStats { public float hull, shield, speed, boostSpeed, turnDeg, accel, radius, length; public int score; }

    public static class Tables
    {
        public const int Missions = 5;
        public const float CapitalDeathTime = 7f;           // seconds a destroyed capital keeps breaking up before it is removed
        public const float LaserSpeed = 720f, LaserLife = 1.3f, LaserDamage = 8f;
        public const float FlakSpeed = 520f, FlakLife = 1.5f, FlakDamage = 5f;
        public const float MainSpeed = 620f, MainLife = 8f, MainDamage = 420f;
        public const float SecSpeed = 700f, SecRange = 2700f, SecDamage = 15f, SecBurst = 24f, SecBurstDamage = 24f;      // secondary battery (per shell)
        public const float SanSpeed = 640f, SanReach = 430f, SanDamage = 150f, SanFuse = 65f, SanMinFuse = 420f, SanMaxFuse = 5200f;   // Type 3 shell
        public static readonly string[] Telegraph = { "後進", "停止", "微速", "半速", "原速", "強速", "最大戦速" };
        /// <summary>Order wheel, clockwise from the top.</summary>
        public static readonly string[] OrderNames = { "目標を集中攻撃", "全艦 突撃", "副砲 対艦射撃", "副砲 対空射撃", "全艦 自由戦闘", "単縦陣", "輪形陣 本艦を護衛", "副砲 自動" };
        public static readonly string[] OrderGlyphs = { "撃", "突", "艦", "空", "散", "縦", "輪", "自" };
        public const float MissileSpeed = 250f, MissileTurnDeg = 130f, MissileLife = 7f, MissileDamage = 45f;
        public const float TorpedoSpeed = 135f, TorpedoTurnDeg = 22f, TorpedoLife = 16f, TorpedoDamage = 650f;
        public const float DockRange = 420f;
        public static readonly string[] TeamNames = { "蒼星艦隊", "赫灼艦隊" };

        public static ClassStats Stats(ShipClass c)
        {
            switch (c)
            {
                case ShipClass.Fighter: return new ClassStats { hull = 60, shield = 30, speed = 115, boostSpeed = 195, turnDeg = 95, accel = 90, radius = 7, length = 14, score = 100 };
                case ShipClass.Interceptor: return new ClassStats { hull = 40, shield = 20, speed = 140, boostSpeed = 215, turnDeg = 125, accel = 120, radius = 6, length = 12, score = 120 };
                case ShipClass.Bomber: return new ClassStats { hull = 120, shield = 40, speed = 82, boostSpeed = 130, turnDeg = 58, accel = 55, radius = 9, length = 18, score = 150 };
                case ShipClass.Frigate: return new ClassStats { hull = 3600, shield = 1500, speed = 30, boostSpeed = 30, turnDeg = 7, accel = 6, radius = 130, length = 230, score = 1500 };
                case ShipClass.Cruiser: return new ClassStats { hull = 8500, shield = 3500, speed = 22, boostSpeed = 22, turnDeg = 4.5f, accel = 4, radius = 230, length = 430, score = 3500 };
                case ShipClass.Battleship: return new ClassStats { hull = 17000, shield = 7000, speed = 16, boostSpeed = 16, turnDeg = 3.2f, accel = 3, radius = 340, length = 650, score = 8000 };
                default: return new ClassStats { hull = 42000, shield = 15000, speed = 10, boostSpeed = 10, turnDeg = 2f, accel = 2, radius = 580, length = 1100, score = 25000 };
            }
        }
        public static bool IsCapital(ShipClass c) { return c >= ShipClass.Frigate; }
        public static string ClassName(ShipClass c)
        {
            switch (c)
            {
                case ShipClass.Fighter: return "戦闘機";
                case ShipClass.Interceptor: return "迎撃機";
                case ShipClass.Bomber: return "雷撃機";
                case ShipClass.Frigate: return "駆逐艦";
                case ShipClass.Cruiser: return "巡洋艦";
                case ShipClass.Battleship: return "戦艦";
                default: return "超弩級戦艦";
            }
        }
        public static Color TeamColor(Team t) { return t == Team.Blue ? new Color(0.35f, 0.75f, 1f) : new Color(1f, 0.32f, 0.22f); }
    }

    /// <summary>Sound names (files Assets/Resources/Audio/Sfx/&lt;name&gt;.wav). World sounds (weapons, impacts, explosions, fly-bys) are
    /// played by the visual Fx layer; logic plays only the ones under "logic".</summary>
    public static class Snd
    {
        // world — played by the Fx layer with SfxAt
        public const string LaserBlue = "laser_blue", LaserRed = "laser_red", Flak = "flak", MainFire = "main_fire", MainCharge = "main_charge";
        public const string MissileLaunch = "missile_launch", TorpedoLaunch = "torpedo_launch";
        public const string HitHull = "hit_hull", HitShield = "hit_shield", HitHeavy = "hit_heavy";
        public const string ExplodeSmall = "explode_small", ExplodeMedium = "explode_medium", ExplodeLarge = "explode_large", ExplodeHuge = "explode_huge";
        public const string Breakup = "breakup", Flyby = "flyby", WarpIn = "warp_in", HangarLaunch = "hangar_launch";
        // logic — played by game logic with Sfx (2D)
        public const string PlayerHit = "player_hit", PlayerShieldHit = "player_shield_hit", ShieldDown = "shield_down", Alarm = "alarm";
        public const string LockTick = "lock_tick", LockOn = "lock_on", MissileWarning = "missile_warning", Boost = "boost", Dodge = "dodge";
        public const string BayReady = "bay_ready", Catapult = "catapult", Dock = "dock", SquadOrder = "squad_order", TargetMark = "target_mark", Denied = "denied", SalvoReady = "salvo_ready";
        public const string RadioIn = "radio_in", Banner = "banner", KillConfirm = "kill_confirm";
        public const string HitTick = "hit_tick", HitTickKill = "hit_tick_kill";      // hit marker (played by the UI layer)
        public const string ShellChange = "shell_change", Telegraph = "telegraph";    // bridge: ammunition changed, order acknowledged
        public const string SanFire = "san_fire", SanBurst = "san_burst", SecFire = "sec_fire", SalvoFire = "salvo_fire";   // world: Type 3 shell, secondary battery
        // UI — played by the UI layer
        public const string UiMove = "ui_move", UiClick = "ui_click", UiBack = "ui_back", UiConfirm = "ui_confirm", UpgradePick = "upgrade_pick", Result = "result_tally";
    }

    // ───────────────────────────── helpers ─────────────────────────────
    public static class M
    {
        public static float Damp(float a, float b, float lambda, float dt) { return Mathf.Lerp(a, b, 1f - Mathf.Exp(-lambda * dt)); }
        public static Vector3 Damp(Vector3 a, Vector3 b, float lambda, float dt) { return Vector3.Lerp(a, b, 1f - Mathf.Exp(-lambda * dt)); }
        public static Quaternion Damp(Quaternion a, Quaternion b, float lambda, float dt) { return Quaternion.Slerp(a, b, 1f - Mathf.Exp(-lambda * dt)); }
        public static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        public static float EaseOut(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }
        public static float EaseIn(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        /// <summary>Rotate direction `from` toward `to` by at most maxDeg degrees. Both normalised.</summary>
        public static Vector3 TurnToward(Vector3 from, Vector3 to, float maxDeg) { return Vector3.RotateTowards(from, to, maxDeg * Mathf.Deg2Rad, 0f).normalized; }
        /// <summary>First-order intercept point for a projectile of speed s fired from `from` at a target moving with velocity tv.</summary>
        public static Vector3 Lead(Vector3 from, Vector3 fromVel, Vector3 target, Vector3 tv, float s)
        {
            Vector3 d = target - from, rv = tv - fromVel;
            float a = Vector3.Dot(rv, rv) - s * s, b = 2f * Vector3.Dot(d, rv), c = Vector3.Dot(d, d);
            float t;
            if (Mathf.Abs(a) < 1e-4f) t = b < -1e-4f ? -c / b : 0f;
            else { float disc = b * b - 4f * a * c; if (disc < 0f) t = 0f; else { float sq = Mathf.Sqrt(disc); float t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a); t = t1 > 0f ? (t2 > 0f ? Mathf.Min(t1, t2) : t1) : Mathf.Max(t2, 0f); } }
            return target + rv * Mathf.Clamp(t, 0f, 12f);
        }
    }

    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed * 747796405u + 2891336453u; if (s == 0) s = 1; }
        uint Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        public float Value => (Next() & 0xFFFFFF) / 16777216f;
        public float Range(float a, float b) { return a + (b - a) * Value; }
        public int Range(int a, int bExclusive) { return bExclusive <= a ? a : a + (int)(Next() % (uint)(bExclusive - a)); }
        public bool Chance(float p) { return Value < p; }
        public Vector3 OnSphere() { float z = Range(-1f, 1f), a = Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z)); return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a)); }
        public T Pick<T>(IList<T> l) { return l[Range(0, l.Count)]; }
    }
}
