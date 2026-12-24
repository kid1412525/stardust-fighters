// Headless battle simulation: real Game/Battle/AutoTest bot + real SmallCraft/Shots against fake UI/Fx/Audio.
// One mission per process. Args are forwarded to AutoTest (-mission, -mode, -nobot, -god …) plus:
//   -maxtime <s>   stop after this much game time (default 1500)     -dt <s>  fixed frame time (default 1/30)
//   -seed <n>      another course of the same battle                 -upg <n> as many upgrades picked at random, as in a campaign
//   -radio         print what is said over the radio
// Build + run: Tools/check/sim_battle/run.sh -mission 0 -mode both -duration 700
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Star;
using Debug = UnityEngine.Debug;

namespace Star
{
    public static class Hands { public static bool On => false; public static void Init(int part) { } public static void Tick(float udt) { } }      // (needs real devices)
    public static class Gfx { public static float RenderScale => 1f; }
    public static class Warm { public static int Known => 0; }
    public static class Prompt { public static bool Pad => false; public static bool WasPad; }
}
namespace StarSim
{
    static class S
    {
        public static readonly Dictionary<string, int> Issues = new Dictionary<string, int>();
        public static readonly List<string> Samples = new List<string>();
        public static void Issue(string kind, string detail)
        {
            Issues.TryGetValue(kind, out int c);
            Issues[kind] = c + 1;
            if (c < 3) Samples.Add("[t=" + G.Time.ToString("F1") + "] " + kind + ": " + detail);
        }
    }

    sealed class FakeFx : IFx
    {
        public int Muzzles, Impacts, MainImpacts, MainImpactsShield, Explosions, MissileImpacts, SlowMos, Shakes;
        public float slowUntil = -1f, slowScale = 1f;
        static bool Bad(Vector3 v) => float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || Math.Abs(v.x) > 1e6f || Math.Abs(v.y) > 1e6f || Math.Abs(v.z) > 1e6f;
        public void Muzzle(Vector3 pos, Vector3 dir, ShotKind kind, Team team) { Muzzles++; if (Bad(pos) || Bad(dir)) S.Issue("fx-nan", "muzzle"); }
        public void MissileLaunch(Vector3 pos, Vector3 dir, MissileKind kind, Team team) { if (Bad(pos)) S.Issue("fx-nan", "missile launch"); }
        public void Impact(Vector3 pos, Vector3 normal, ShotKind kind, Team team, bool shield, Ship victim)
        {
            Impacts++;
            if (kind == ShotKind.MainBolt && victim != null && victim.capital) { MainImpacts++; if (shield) MainImpactsShield++; }
            if (Bad(pos)) S.Issue("fx-nan", "impact");
        }
        public void MissileImpact(Vector3 pos, MissileKind kind, bool shield, Ship victim) { MissileImpacts++; }
        public void Explosion(Vector3 pos, float size, Team team) { Explosions++; if (Bad(pos) || !(size > 0f)) S.Issue("fx-explosion", size.ToString()); }
        public int Bursts, Jumps;
        public void FlakBurst(Vector3 pos, Team team) { Bursts++; if (Bad(pos)) S.Issue("fx-nan", "flak burst"); }
        public int Sans;
        public void SanshikiBurst(Vector3 pos, Vector3 dir, float reach, Team team) { Sans++; if (Bad(pos) || Bad(dir)) S.Issue("fx-nan", "sanshiki"); }
        public void CraftJump(Vector3 pos, Vector3 dir, Team team) { Jumps++; if (Bad(pos) || Bad(dir)) S.Issue("fx-nan", "jump"); }
        public void Shake(float amount) { Shakes++; if (float.IsNaN(amount)) S.Issue("fx-nan", "shake"); }
        public void HitStop(float seconds) { }
        public void SlowMo(float scale, float seconds) { SlowMos++; slowScale = scale; slowUntil = Sim.RealT + seconds; }
        public void Flash(Color color, float strength, float seconds) { }
    }

    sealed class FakeUi : IUi
    {
        public bool Blocking => false;
        public int Titles, Briefings, Results, Choices, Pauses, Banners, Toasts, Hints, Radios, Fades, HudUpdates;
        public float lastRadioT = -99f, minRadioGap = 999f;
        public string lastHint;
        public readonly List<string> radioLog = new List<string>();
        public readonly List<string> hintLog = new List<string>();
        public ResultView lastResult;
        public void ShowTitle(TitleView view, Action<int> onStart, Action<Settings> onSettings)
        {
            Titles++;
            if (view == null || view.best == null || view.missionNames == null || view.missionNames.Length != Tables.Missions || view.settings == null) S.Issue("ui-title", "bad view");
        }
        public void HideTitle() { }
        public void ShowBriefing(BriefingView view, Action onLaunch, Action onBack) { Briefings++; if (view == null || view.lines == null || view.name == null) S.Issue("ui-briefing", "bad view"); }
        public void SetHudVisible(bool visible) { }
        public void UpdateHud(HudState s)
        {
            HudUpdates++;
            if (float.IsNaN(s.hull) || float.IsNaN(s.flagHull01) || float.IsNaN(s.mainGun01) || float.IsNaN(s.salvo01) || float.IsNaN(s.leadPoint.x)) S.Issue("hud-nan", "");
            if (s.flagHull01 < 0f || s.flagHull01 > 1f || s.salvo01 < 0f || s.salvo01 > 1f || s.mainGun01 < 0f || s.mainGun01 > 1.0001f) S.Issue("hud-range", s.flagHull01 + " " + s.salvo01 + " " + s.mainGun01);
            for (int i = 0; i < 3; i++) if (s.squads[i].ready01 < 0f || s.squads[i].ready01 > 1f || s.squads[i].reserve < 0) S.Issue("hud-squad", i + " " + s.squads[i].ready01 + " " + s.squads[i].reserve);
            if (s.missionName == null) S.Issue("hud-name", "null");
        }
        public void ShowUpgradeChoice(string title, List<UpgradeCard> cards, Action<int> onPick)
        {
            Choices++;
            bool fleet = false, craft = false;
            for (int i = 0; i < cards.Count; i++) { if (cards[i].fleet) fleet = true; else craft = true; if (string.IsNullOrEmpty(cards[i].glyph) || cards[i].glyph.Length != 1) S.Issue("ui-card-glyph", cards[i].id); }
            if (cards.Count != 3 || !fleet || !craft) S.Issue("ui-cards", cards.Count + " fleet=" + fleet + " craft=" + craft);
        }
        public void HideUpgradeChoice() { }
        public void ShowPause(PauseView view, Action onResume, Action onAbandon, Action<Settings> onSettings) { Pauses++; }
        public void HidePause() { }
        public void ShowResult(ResultView view, Action onClose) { Results++; lastResult = view; }
        public void Banner(string title, string subtitle, float seconds = 2.6f, bool alarm = false) { Banners++; if (title == null) S.Issue("ui-banner", "null"); }
        public void Toast(string text) { Toasts++; }
        public void Hint(string textOrNull)
        {
            Hints++;
            if (textOrNull != lastHint && textOrNull != null) hintLog.Add("[" + G.Time.ToString("F0") + "] " + textOrNull);
            lastHint = textOrNull;
        }
        public void Radio(string speaker, string line, Team team)
        {
            Radios++;
            float gap = G.Time - lastRadioT;
            if (lastRadioT > -90f && gap < minRadioGap) minRadioGap = gap;
            lastRadioT = G.Time;
            if (string.IsNullOrEmpty(speaker) || string.IsNullOrEmpty(line)) S.Issue("ui-radio", "empty");
            if (line.Contains("{0}") || speaker.Contains("{0}")) S.Issue("ui-radio-format", line);
            radioLog.Add("[" + G.Time.ToString("F0") + "] " + speaker + "：" + line);
        }
        public int Hits, Kills, Majors; public readonly List<string> Notes = new List<string>();
        public void HitMark(HitKind kind) { Hits++; }
        public void KillNote(string text, int score, bool major) { Kills++; if (major) { Majors++; Notes.Add("[" + G.Time.ToString("F0") + "] " + text + " +" + score); } if (string.IsNullOrEmpty(text)) S.Issue("ui-note", "empty"); }
        public void Fade(Action onCovered, Action onDone) { Fades++; onCovered?.Invoke(); onDone?.Invoke(); }
    }

    sealed class FakeAudio : IAudio
    {
        static readonly HashSet<string> LogicSfx = new HashSet<string> {
            Snd.PlayerHit, Snd.PlayerShieldHit, Snd.ShieldDown, Snd.Alarm, Snd.LockTick, Snd.LockOn, Snd.MissileWarning, Snd.Boost, Snd.Dodge,
            Snd.Catapult, Snd.BayReady, Snd.Dock, Snd.SquadOrder, Snd.TargetMark, Snd.Denied, Snd.SalvoReady, Snd.RadioIn, Snd.Banner, Snd.KillConfirm, Snd.ShellChange, Snd.Telegraph };
        public int Count;
        public readonly Dictionary<string, int> ByName = new Dictionary<string, int>();
        public readonly List<MusicState> MusicLog = new List<MusicState>();
        public void Sfx(string name, float volume = 1f, float pitch = 1f)
        {
            Count++;
            ByName.TryGetValue(name, out int c); ByName[name] = c + 1;
            if (!LogicSfx.Contains(name)) S.Issue("sfx-not-logic", name);
            if (float.IsNaN(volume) || float.IsNaN(pitch) || pitch <= 0f) S.Issue("sfx-param", name);
        }
        public void SfxAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f) { S.Issue("sfx-world-from-logic", name); }
        public void Music(MusicState state) { MusicLog.Add(state); }
        public void SetIntensity(float v) { if (float.IsNaN(v) || v < 0f || v > 1f) S.Issue("audio-intensity", v.ToString()); }
        public void SetVolumes(float master, float music, float sfx) { }
        public void SetMuffled(bool on) { }
        public void SetCockpit(bool active, PlayerMode mode, float throttle01, bool boosting) { if (float.IsNaN(throttle01)) S.Issue("audio-cockpit", "nan"); }
        public void Tick(float unscaledDt) { }
    }

    /// <summary>Wraps the real Battle to record damage by source (heuristic kinds) and capital deaths.</summary>
    sealed class DamageProxy : IBattle
    {
        readonly IBattle inner;
        public readonly float[,] Eff = new float[2, 4];      // [victim team, kind] effective hull+shield removed from capitals
        public readonly float[] VsCraft = new float[2];
        public readonly List<string> Deaths = new List<string>();
        static readonly string[] Kinds = { "main", "flak", "torp", "craft" };
        public DamageProxy(IBattle b) { inner = b; }
        public Ship Focus(Team team) => inner.Focus(team);
        public void CraftDocked(Ship craft) => inner.CraftDocked(craft);
        public void StrikeSub(Ship victim, Vector3 hitPos, Vector3 dir, float amount, int sub, bool torpedo, Ship attacker) => inner.StrikeSub(victim, hitPos, dir, amount, sub, torpedo, attacker);
        public bool Damage(Ship v, float amount, Vector3 hitPos, bool torpedo, Ship attacker)
        {
            float before = v != null ? v.hull + v.shield : 0f;
            bool died = inner.Damage(v, amount, hitPos, torpedo, attacker);
            if (v == null) return died;
            float eff = before - (v.hull + v.shield);
            int kind = attacker == null ? 3 : attacker.capital ? (amount >= 40f ? 0 : 1) : (torpedo ? 2 : 3);
            if (v.capital) Eff[(int)v.team, kind] += eff; else VsCraft[(int)v.team] += eff;
            if (died && v.capital) Deaths.Add(G.Time.ToString("F0") + "s " + v.team + " " + v.cls + "〈" + v.name + "〉 by " + Kinds[kind]);
            return died;
        }
        public string Report(int team)
        {
            float tot = 0f; for (int k = 0; k < 4; k++) tot += Eff[team, k];
            string s = (team == 0 ? "vsBlueCaps" : "vsRedCaps") + " total=" + tot.ToString("F0");
            for (int k = 0; k < 4; k++) s += " " + Kinds[k] + "=" + (tot > 0f ? Eff[team, k] / tot * 100f : 0f).ToString("F0") + "%";
            return s;
        }
    }

    /// <summary>How busy the sky is around the player's fighter (the point of flying it).</summary>
    static class Dogfight
    {
        static float time, emptyT, lonelyT, nearSum, blueSum, redAll, blueAll, nearestSum, deathsT0, behindT, worstEmpty, curEmpty, near200, near400, wing1, wing2;
        static int n;
        public static void Sample(float dt)
        {
            Ship p = G.W.player;
            if (G.W.mode != PlayerMode.Fighter || p == null || p.capital || !p.alive) { curEmpty = 0f; return; }
            int red = 0, blue = 0, ra = 0, ba = 0; float nearest = 9999f; bool chased = false, a200 = false, a400 = false;
            for (int i = 0; i < G.W.ships.Count; i++)
            {
                Ship s = G.W.ships[i];
                if (s.capital || !s.alive || s == p || s.spawn01 < 0.5f) continue;
                float d = (s.pos - p.pos).magnitude;
                if (s.team == Team.Red) { ra++; if (d < 2000f) red++; if (d < nearest) nearest = d; if (s.target == p) chased = true; if (d < 400f && Vector3.Dot(s.pos - p.pos, p.Forward) > 0.82f * d) { a400 = true; if (d < 200f) a200 = true; } }
                else { ba++; if (d < 2000f) blue++; }
            }
            time += dt; n++;
            if (ra == 0) emptyT += dt;
            if (red == 0) { lonelyT += dt; curEmpty += dt; if (curEmpty > worstEmpty) worstEmpty = curEmpty; } else curEmpty = 0f;
            if (chased) behindT += dt;
            if (a200) near200 += dt; if (a400) near400 += dt;
            int wi = G.Craft is SmallCraft sc ? sc.WingsIn : 0; if (wi > 0) wing1 += dt; if (wi > 1) wing2 += dt;
            nearSum += red; blueSum += blue; redAll += ra; blueAll += ba; nearestSum += Mathf.Min(nearest, 6000f);
        }
        public static void Report(Battle b)
        {
            if (n == 0) return;
            Console.WriteLine("SIM dogfight fighterTime=" + time.ToString("F0") + "s noRedAnywhere=" + (emptyT / time * 100f).ToString("F0") + "% noRedWithin2km=" + (lonelyT / time * 100f).ToString("F0") +
                "% longestEmpty=" + worstEmpty.ToString("F0") + "s avgRed2km=" + (nearSum / n).ToString("F1") + " avgBlue2km=" + (blueSum / n).ToString("F1") + " avgRedAll=" + (redAll / n).ToString("F1") +
                " avgBlueAll=" + (blueAll / n).ToString("F1") + " avgNearest=" + (nearestSum / n).ToString("F0") + "m chased=" + (behindT / time * 100f).ToString("F0") + "% killsPerMin=" +
                (b.PlayerKills / Mathf.Max(0.1f, time / 60f)).ToString("F1") + " deaths=" + b.PlayerCraftDeaths);
            if (G.Craft is SmallCraft c) Console.WriteLine("SIM company redAhead<200m=" + (near200 / time * 100f).ToString("F0") + "% redAhead<400m=" + (near400 / time * 100f).ToString("F0") + "% oneWing=" + (wing1 / time * 100f).ToString("F0") + "% bothWings=" + (wing2 / time * 100f).ToString("F0") + "% crossings=" + c.crossings + " flybys=" + c.flybys + " joins=" + c.wingKeeps + " crashes=" + c.crashes);
        }
    }

    static class Sim
    {
        public static float RealT;

        static void MathSelfTest()
        {
            void Check(bool ok, string what) { if (!ok) { Console.WriteLine("SHIM SELFTEST FAILED: " + what); Environment.Exit(3); } }
            Vector3 r = Quaternion.AngleAxis(90f, Vector3.up) * Vector3.forward;
            Check((r - Vector3.right).magnitude < 1e-4f, "AngleAxis(90,up)*fwd = right " + r);
            Vector3 d = Quaternion.Euler(30f, 0f, 0f) * Vector3.forward;
            Check(d.y < -0.49f && d.y > -0.51f, "Euler(+x) pitches down " + d);
            Quaternion q = Quaternion.LookRotation(new Vector3(1f, 0.3f, 2f), Vector3.up);
            Check(((q * Vector3.forward) - new Vector3(1f, 0.3f, 2f).normalized).magnitude < 1e-4f, "LookRotation forward");
            Check(Vector3.Dot(q * Vector3.right, Vector3.up) < 1e-4f && (q * Vector3.up).y > 0f, "LookRotation up");
            Check(Vector3.SignedAngle(Vector3.forward, Vector3.right, Vector3.up) > 89f, "SignedAngle sign");
            Quaternion a = Quaternion.Euler(10f, 20f, 30f), b = Quaternion.Euler(-40f, 100f, 5f);
            Vector3 v = new Vector3(0.3f, -0.2f, 0.9f);
            Check((((a * b) * v) - (a * (b * v))).magnitude < 1e-4f, "quat compose");
            Check(((Quaternion.Inverse(a) * (a * v)) - v).magnitude < 1e-4f, "quat inverse");
            Vector3 rt = Vector3.RotateTowards(Vector3.forward, Vector3.right, 30f * Mathf.Deg2Rad, 0f);
            Check(Math.Abs(Vector3.Angle(rt, Vector3.forward) - 30f) < 0.01f && rt.x > 0f, "RotateTowards");
            Check(Math.Abs(Quaternion.Angle(Quaternion.identity, Quaternion.Euler(0f, 50f, 0f)) - 50f) < 0.01f, "Quaternion.Angle");
        }

        static int Main(string[] args)
        {
            MathSelfTest();
            float maxTime = 1500f, dt = 1f / 30f;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-maxtime") float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out maxTime);
                if (args[i] == "-dt") float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dt);
            }
            bool verboseRadio = Array.IndexOf(args, "-radio") >= 0;
            bool campaign = Array.IndexOf(args, "-campaign") >= 0;
            bool screensOnly = Array.IndexOf(args, "-screens") >= 0;
            int resultsSeen = 0; GameState prevState = GameState.Title;
            var campaignLog = new List<string>();
            var fx = new FakeFx(); var ui = new FakeUi(); var au = new FakeAudio();
            G.Fx = fx; G.Ui = ui; G.Audio = au; G.Cam = null;
            G.Shots = new Shots();
            G.Craft = new SmallCraft();
            G.Game = new Game();
            G.Game.Init();
            // -seed <n>: another course of the same battle; -upg <n>: that many upgrades picked at random, as in a campaign
            int seed = 0, upg = 0;
            for (int i = 0; i < args.Length - 1; i++) { if (args[i] == "-seed") int.TryParse(args[i + 1], out seed); if (args[i] == "-upg") int.TryParse(args[i + 1], out upg); }
            if (seed != 0) for (int i = 0; i < Tables.Missions; i++) Missions.Get(i).seed += 7919 * seed;
            if (upg > 0 && G.Save is Save sv)
            {
                var pick = new Rng(31337 + 977 * seed);
                for (int i = 0; i < upg; i++) { var offer = Upgrades.Offer(sv.Data.picks, pick); sv.AddPick(offer[pick.Range(0, offer.Count)].id); }
            }
            var proxy = new DamageProxy(G.Battle);
            G.Battle = proxy;
            AutoTest.Init();
            if (!AutoTest.Enabled) { Console.WriteLine("pass -autotest"); return 2; }

            var sw = new Stopwatch();
            double tickSum = 0, tickMax = 0; int ticks = 0, exceptions = 0;
            int maxCaps = 0, maxShots = 0, maxMissiles = 0, maxCraftB = 0, maxCraftR = 0, overlapFrames = 0, outOfArena = 0;
            float minClear = float.MaxValue;
            float firstContact = -1f, flagMin = 1f;
            int frame = 0;
            string outcome = "timeout";
            Game game = Game.I;
            int turretsTotal = 0;
            while (true)
            {
                frame++;
                RealT += dt;
                if (fx.slowUntil > 0f && RealT >= fx.slowUntil) { fx.slowUntil = -1f; G.TimeScale = 1f; }
                else if (fx.slowUntil > 0f) G.TimeScale = fx.slowScale;
                float sdt = Mathf.Min(dt * G.TimeScale * AutoTest.Speed, 0.1f);
                sw.Restart();
                try { G.Game.Tick(sdt, dt); }
                catch (Exception e) { exceptions++; if (exceptions <= 5) Console.WriteLine("EXCEPTION in Game.Tick: " + e); }
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds;
                if (game.State == GameState.Playing) { tickSum += ms; ticks++; if (ms > tickMax && frame > 5) tickMax = ms; }
                try { AutoTest.Tick(dt); }
                catch (Exception e) { exceptions++; if (exceptions <= 5) Console.WriteLine("EXCEPTION in AutoTest.Tick: " + e); }

                Battle b = game.B;
                if (game.State == GameState.Playing && b.Active)
                {
                    if (b.Contact && firstContact < 0f) firstContact = b.Time;
                    int caps = b.LiveCapitals[0] + b.LiveCapitals[1];
                    if (caps > maxCaps) maxCaps = caps;
                    if (G.W.shotCount > maxShots) maxShots = G.W.shotCount;
                    if (G.W.missiles.Count > maxMissiles) maxMissiles = G.W.missiles.Count;
                    if (b.LiveCraft[0] > maxCraftB) maxCraftB = b.LiveCraft[0];
                    if (b.LiveCraft[1] > maxCraftR) maxCraftR = b.LiveCraft[1];
                    Ship f = G.W.flagship;
                    if (f != null) flagMin = Mathf.Min(flagMin, f.hull / f.maxHull);
                    if ((frame % 3) == 0) CheckWorld(b, ref overlapFrames, ref minClear, ref outOfArena, ref turretsTotal);
                    Dogfight.Sample(dt * G.TimeScale);
                }
                if (campaign || screensOnly)
                {
                    if (game.State != prevState)
                    {
                        campaignLog.Add(G.Time.ToString("F0") + ":" + game.State + (game.State == GameState.Playing ? "(m" + game.Mission + ")" : ""));
                        if (game.State == GameState.Result) resultsSeen++;
                        prevState = game.State;
                    }
                }
                else if (game.State == GameState.Result || ui.lastResult != null)
                {
                    outcome = ui.lastResult != null && ui.lastResult.victory ? "VICTORY" : "DEFEAT";
                    break;
                }
                if (Application.QuitCalled) { outcome = "quit(" + (b.Active ? "battle running" : game.State.ToString()) + ")"; break; }
                if (G.Time > maxTime) break;
            }

            Battle bb = game.B;
            ResultView r = ui.lastResult;
            float hitRate = bb.MainShotsFired > 0 ? fx.MainImpacts / (float)bb.MainShotsFired : 0f;
            Console.WriteLine("SIM mission=" + bb.MissionIndex + " outcome=" + outcome + " battleTime=" + bb.Time.ToString("F0") +
                " firstContact=" + firstContact.ToString("F0") +
                " rank=" + (r != null ? r.rank : "-") + " score=" + (r != null ? r.score : bb.Score) +
                " capsLost(blue)=" + bb.CapitalsLost + " capsDown(red)=" + bb.EnemyCapitalsDown +
                " flagHullEnd=" + (G.W.flagship != null ? (G.W.flagship.hull / G.W.flagship.maxHull * 100f).ToString("F0") : "-") + "% flagMin=" + (flagMin * 100f).ToString("F0") + "%" +
                " playerKills=" + bb.PlayerKills + " redCraftDown=" + bb.EnemyCraftDown + " blueCraftLost=" + bb.CraftLost +
                " launches=" + game.Pc.Launches + " docks=" + game.Pc.Docks + " fighterTime=" + game.Pc.FighterTime.ToString("F0") + " playerDeaths=" + bb.PlayerCraftDeaths);
            Console.WriteLine("SIM stats mainShots=" + bb.MainShotsFired + " playerMain=" + bb.PlayerMainShots + " mainHitRate=" + (hitRate * 100f).ToString("F0") + "% salvos=" + bb.SalvosFired +
                " flak=" + bb.FlakFired + " squadsByPlayer=" + bb.SquadsLaunchedByPlayer + " maxCaps=" + maxCaps + " turrets=" + turretsTotal +
                " maxCraft=" + maxCraftB + "/" + maxCraftR + " maxShots=" + maxShots + " maxMissiles=" + maxMissiles + " explosions=" + fx.Explosions);
            Console.WriteLine("SIM checks exceptions=" + exceptions + " overlapFrames=" + overlapFrames + " minHullClearance=" + (minClear == float.MaxValue ? 0f : minClear).ToString("F0") +
                "m outOfArena=" + outOfArena + " tickAvg=" + (ticks > 0 ? tickSum / ticks : 0).ToString("F2") + "ms tickMax=" + tickMax.ToString("F1") + "ms" +
                " radio=" + ui.Radios + " minRadioGap=" + (ui.minRadioGap > 900f ? 0f : ui.minRadioGap).ToString("F1") + "s hints=" + ui.hintLog.Count +
                " music=" + string.Join(">", au.MusicLog) + " warnings=" + Debug.Warnings + " errors=" + Debug.Errors);
            Console.WriteLine("SIM dmg " + proxy.Report(1) + " | " + proxy.Report(0) + " | vsCraft blue=" + proxy.VsCraft[0].ToString("F0") + " red=" + proxy.VsCraft[1].ToString("F0"));
            Console.WriteLine("SIM deaths " + string.Join(", ", proxy.Deaths));
            if (campaign || screensOnly)
                Console.WriteLine("SIM flow results=" + resultsSeen + " titles=" + ui.Titles + " briefings=" + ui.Briefings + " choices=" + ui.Choices + " resultsUi=" + ui.Results +
                    " pauses=" + ui.Pauses + " fades=" + ui.Fades + " shots=" + ScreenCapture.Shots + " states=" + string.Join(" ", campaignLog));
            Dogfight.Report(bb);
            Console.WriteLine("SIM air flightsRed=" + bb.FlightsRed + " flightsBlue=" + bb.FlightsBlue + " jumps=" + fx.Jumps + " flakBursts=" + fx.Bursts + " hits=" + ui.Hits + " kills=" + ui.Kills +
                " subsWrecked=" + bb.SubsWrecked + " byPlayer=" + bb.SubsByPlayer + " notes=" + string.Join(" | ", ui.Notes));
            foreach (var kv in S.Issues) Console.WriteLine("SIM issue " + kv.Key + " x" + kv.Value);
            foreach (var s in S.Samples) Console.WriteLine("SIM sample " + s);
            if (verboseRadio)
            {
                foreach (var l in ui.radioLog) Console.WriteLine("RADIO " + l);
                foreach (var l in ui.hintLog) Console.WriteLine("HINT " + l);
            }
            return exceptions > 0 ? 1 : 0;
        }

        static void CheckWorld(Battle b, ref int overlapFrames, ref float minClear, ref int outOfArena, ref int turretsTotal)
        {
            List<Ship> ships = G.W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (float.IsNaN(s.pos.x + s.pos.y + s.pos.z) || float.IsNaN(s.rot.x + s.rot.y + s.rot.z + s.rot.w) || float.IsNaN(s.vel.x + s.vel.y + s.vel.z))
                    S.Issue("nan-ship", s.cls + " " + s.name);
                if (s.capital && s.alive && s.pos.magnitude > G.W.arenaRadius + 600f) outOfArena++;
            }
            Vector3 ad = G.W.aimDir;
            if (float.IsNaN(ad.x) || Math.Abs(ad.magnitude - 1f) > 0.01f) S.Issue("aimdir", ad.ToString());
            if (float.IsNaN(G.W.aimPoint.x)) S.Issue("aimpoint-nan", "");
            bool overlap = false;
            int tt = 0;
            for (int i = 0; i < b.Caps.Count; i++)
            {
                Cap a = b.Caps[i];
                tt += a.s.turrets.Length;
                if (a.warping) continue;
                ShipLayout la = Layouts.Get(a.s.team, a.s.cls);
                for (int j = i + 1; j < b.Caps.Count; j++)
                {
                    Cap c = b.Caps[j];
                    if (c.warping) continue;
                    if ((a.s.pos - c.s.pos).magnitude > a.s.radius + c.s.radius + 400f) continue;
                    ShipLayout lc = Layouts.Get(c.s.team, c.s.cls);
                    for (int p = 0; p < la.hull.Length; p++)
                        for (int q = 0; q < lc.hull.Length; q++)
                        {
                            float d = (a.s.ToWorld(la.hull[p].c) - c.s.ToWorld(lc.hull[q].c)).magnitude - la.hull[p].r - lc.hull[q].r;
                            if (d < minClear) minClear = d;
                            if (d < 0f) overlap = true;
                        }
                }
                // turret aim stays within arc / elevation limits (live ships only: wrecks are not steered)
                for (int k = 0; k < a.s.turrets.Length && a.s.alive; k++)
                {
                    Turret t = a.s.turrets[k];
                    if (!t.alive) continue;
                    Vector3 up = a.s.rot * t.localUp;
                    float el = Mathf.Asin(Mathf.Clamp(Vector3.Dot(t.aimDir, up), -1f, 1f)) * Mathf.Rad2Deg;
                    if (el < -5.5f) S.Issue("turret-elev", a.s.name + " " + k + " el=" + el.ToString("F1"));
                    if (float.IsNaN(t.aimDir.x) || t.charge01 < 0f || t.charge01 > 1f) S.Issue("turret-state", a.s.name + " " + k);
                }
            }
            if (tt > turretsTotal) turretsTotal = tt;
            if (overlap) overlapFrames++;
        }
    }
}
