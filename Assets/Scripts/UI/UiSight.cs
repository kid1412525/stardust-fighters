// The sights: the captain's gunnery sight, the pilot's sight, and what goes with them. They have to be read against black space, white flashes, blue
// bolts, orange planets and orange fire. So: one clear colour that the picture itself does not have, strokes one sees at a glance, a dark seam round
// every stroke, a soft dark ground behind the whole — and a line of light round the ship that is aimed at, whatever smoke is in front of her.
// Size and colour are the player's choice (settings).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Star
{
    public sealed partial class Ui
    {
        // ───────────────────────── the player's choice ─────────────────────────
        static readonly string[] SightSizes = { "標準", "大", "特大" }, SightNames = { "緑", "白", "黄", "水色", "桃" };
        static readonly float[] SightScale = { 1f, 1.25f, 1.55f };
        static readonly Color[] SightTint = { new Color(0.34f, 1f, 0.44f), new Color(0.98f, 1f, 1f), new Color(1f, 0.92f, 0.22f), new Color(0.30f, 0.94f, 1f), new Color(1f, 0.50f, 0.93f) };
        static readonly Settings factory = new Settings();
        static Settings Opt { get { ISave s = G.Save; return s != null && s.Settings != null ? s.Settings : factory; } }
        static float SightZ(Settings s) { return SightScale[Mathf.Clamp(s.sightSize, 0, SightScale.Length - 1)]; }
        static Color SightCol(Settings s) { return SightTint[Mathf.Clamp(s.sightColor, 0, SightTint.Length - 1)]; }
        /// <summary>The colour of the sights, for the reflector sight in the cockpit.</summary>
        public static Color SightColour => SightCol(Opt);
        /// <summary>The colour of the point to aim at: never that of the sight itself.</summary>
        static Color LeadCol(Settings s) { return s.sightColor == 2 ? SightTint[0] : new Color(1f, 0.86f, 0.24f); }

        // ───────────────────────── pieces, also drawn on the settings and how-to pages ─────────────────────────
        const float RingR = 68f, PilotR = 25f;       // units, at the standard size
        bool heavy;                                  // strokes added now get the broad dark seam of a sight
        float fadeK = 1f;                            // … and are drawn this much fainter
        List<Cmd> into; readonly List<Cmd> page = new List<Cmd>(64);
        static float Fat(float z) { return Mathf.Sqrt(z); }       // a larger sight has somewhat stronger lines
        static Vector2 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }

        /// <summary>The ring is made of one arc for every main turret, bow to stern clockwise from the top; each fills as its guns load. e: 0 … 1 an enemy ship lies under the sight.
        /// open: no marks inside (the ring sits on a ship). turn: where its outer marks stand (they go round while she fights on her own).</summary>
        void GunRing(Vector2 c, float R, float z, Color g, float e, int n, byte[] st, float[] load, bool open = false, float turn = 0f)
        {
            float q = Fat(z), part = 360f / Mathf.Max(1, n), gap = n > 1 ? 11f : 0f, pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
            var arc = new Vector2(part - gap, 0f);
            for (int i = 0; i < n; i++)
            {
                float a0 = -90f + part * i + gap * 0.5f; byte k = st[i];
                heavy = true; Add(CSeam, c, R, Color.white, 5.6f * q, a0, arc, true); heavy = false;
                if (k == 0) { Add(CSeg, c, R, new Color(0.88f, 0.20f, 0.14f), 2.6f * q, a0, arc); continue; }                                  // wrecked
                if (k == 1) { Add(CSeg, c, R, new Color(0.80f, 0.86f, 0.92f, 0.62f), 2.6f * q, a0, arc); continue; }                          // cannot bear
                if (k != 4) Add(CSeg, c, R, new Color(g.r, g.g, g.b, 0.46f), 2.6f * q, a0, arc);
                float f = k == 3 ? Mathf.Clamp01(load[i]) : 1f;
                if (f > 0.02f) Add(CSeg, c, R, k == 2 ? new Color(g.r, g.g, g.b, 0.30f + 0.45f * pulse) : g, (k == 2 ? 3.8f : 5.6f) * q, a0, new Vector2(arc.x * f, 0f));
            }
            heavy = true;
            for (int i = 0; i < 4; i++)
            {
                // four marks outside the ring; when an enemy lies under the sight they come in across it
                Vector2 d = Dir(i * 90f + turn);
                Add(CLine, c + d * Mathf.Lerp(R + 9f * z, R - 13f * z, e), 0f, g, 4.4f * q, 0f, c + d * Mathf.Lerp(R + 23f * z, R + 9f * z, e), true);
                if (!open) Add(CLine, c + d * (9f * z), 0f, g, 3f * q, 0f, c + d * (18f * z), true);
            }
            if (!open) Add(CDot, c, 3.4f * q, g, 1f, 0f, default(Vector2), true);
            heavy = false;
        }

        /// <summary>The pilot's sight: the ring lies where he wants to go, the cross where the guns point. hot: 0 … 1 a burst fired now would hit.</summary>
        void PilotMarks(Vector2 c, float z, Color g, float hot, bool small, bool cross, Vector2 at)
        {
            float q = Fat(z), R = (small ? 19f : PilotR) * z;
            Color ring = Color.Lerp(new Color(0.97f, 0.99f, 1f, cross ? 0.74f : 1f), g, hot);
            Vector2 way = c - at; float off = way.magnitude;
            // (a thread between them; fainter the longer it is, so that it never cuts the picture in two)
            if (cross && off > R + 20f * z) Add(CLine, at + way / off * (19f * z), 0f, new Color(g.r, g.g, g.b, Mathf.Lerp(0.40f, 0.08f, (off - 60f) / 200f)), 2f * q, 0f, c - way / off * (R + 4f), true);
            heavy = true;
            Add(CRing, c, R * (1f - 0.10f * hot), ring, Mathf.Lerp(cross ? 2.6f : 3.2f, 4.8f, hot) * q, 0f, default(Vector2), true);
            if (cross)
            {
                for (int i = 0; i < 4; i++) { Vector2 d = Dir(i * 90f); Add(CLine, at + d * (7f * z), 0f, g, 4.6f * q, 0f, at + d * (20f * z), true); }
                Add(CDot, at, 3.4f * q, g, 1f, 0f, default(Vector2), true);
            }
            else Add(CDot, c, 2.6f * q, ring, 1f, 0f, default(Vector2), true);
            heavy = false;
        }

        /// <summary>Where to aim so that the shots and the target meet. near: within the reach of the guns.</summary>
        void LeadMark(Vector2 p, float z, Color own, Color g, float hot, bool near)
        {
            float q = Fat(z); Color c = Color.Lerp(own, g, hot);
            heavy = true;
            Add(CRing, p, 12.5f * z, near ? c : new Color(c.r, c.g, c.b, 0.75f), (near ? 3.8f : 2.4f) * q, 0f, default(Vector2), true);
            Add(CDot, p, (near ? 3.8f : 2.8f) * q, c, 1f, 0f, default(Vector2), true);
            heavy = false;
        }

        // ───────────────────────── ground and outline ─────────────────────────
        VisualElement sightShade, silEl; readonly Silhouette sil = new Silhouette();
        Ship silShip, silBad; Vector2 silMid, silHalf; bool silWant; float silA, shadeHalf = -1f;
        void BuildSight()
        {
            sightShade = E(null, hud); sightShade.style.position = Position.Absolute; sightShade.style.left = 0; sightShade.style.top = 0; sightShade.style.display = DisplayStyle.None;
            // darkest under the ring (half way out), next to nothing in the middle, where the target is
            sightShade.style.backgroundImage = new StyleBackground(Tex(128, 128, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f, d = Mathf.Sqrt(x * x + y * y), k = (d - 0.5f) / (d < 0.5f ? 0.20f : 0.24f);
                return new Color(0.002f, 0.008f, 0.016f, 0.44f * Mathf.Exp(-k * k) * Mathf.Clamp01((1f - d) * 8f));
            }));
            silEl = E(null, hud); silEl.style.position = Position.Absolute; silEl.style.left = 0; silEl.style.top = 0; silEl.style.display = DisplayStyle.None;
        }
        void Shade(Vector2 c, float half, float a)
        {
            if (a <= 0.01f) { sightShade.style.display = DisplayStyle.None; return; }
            sightShade.style.display = DisplayStyle.Flex; sightShade.style.opacity = a;
            if (Mathf.Abs(half - shadeHalf) > 0.5f) { shadeHalf = half; sightShade.style.width = half * 2f; sightShade.style.height = half * 2f; }
            Move(sightShade, c.x - half, c.y - half);
        }
        /// <summary>Asks for the outline of a ship in this frame; mid, half: the box round her on the panel.</summary>
        void Outline(Ship s, Vector2 mid, Vector2 half) { if (silShip != s) { silShip = s; silA = 0f; } silMid = mid; silHalf = half; silWant = true; }
        void TickOutline(float udt, float W, float H)
        {
            bool want = silWant; silWant = false;
            silA = Mathf.MoveTowards(silA, want ? 1f : 0f, udt / 0.12f);
            bool on = false;
            if (want && silA > 0f)
            {
                float x0 = Mathf.Max(-12f, silMid.x - silHalf.x), x1 = Mathf.Min(W + 12f, silMid.x + silHalf.x), y0 = Mathf.Max(-12f, silMid.y - silHalf.y), y1 = Mathf.Min(H + 12f, silMid.y + silHalf.y);
                var box = new Rect(x0, y0, x1 - x0, y1 - y0);
                on = sil.Draw(silShip, box, W, H, 2.3f, 2.2f);
                silBad = on ? null : silShip;                       // (then corner marks do instead)
                if (on)
                {
                    silEl.style.backgroundImage = Background.FromRenderTexture(sil.Picture);
                    silEl.style.width = box.width; silEl.style.height = box.height; Move(silEl, box.x, box.y);
                    // faint while the sight is only near her, bright when the guns are laid on her
                    silEl.style.unityBackgroundImageTintColor = new Color(1f, 0.40f, 0.24f);
                    silEl.style.opacity = silA * Mathf.Lerp(0.62f, 1f, onK);
                }
            }
            silEl.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) silA = 0f;
        }

        // ───────────────────────── where the ring lies ─────────────────────────
        object ringOn; Vector2 ringFrom, ringAt, ringDir; float ringT = 9f, ringS = 1f, ringA = 1f, eyeK; bool ringOut;
        /// <summary>Under the captain's own hand the ring is the middle of the view. When the gunnery officer lays the guns it sits on the ship they are laid on;
        /// with her out of the picture it waits at the edge, on the side where she is.</summary>
        void PlaceRing(HudState s, Vector2 mid, float W, float H, float udt)
        {
            Vector2 want = mid; float a = 1f; object on = this; bool wasOut = ringOut; ringOut = false;
            if (s.autoLay)
            {
                on = s.target;
                if (s.target == null) { a = 0f; want = ringAt; }
                else
                {
                    Vector2 p; float d, sk = Gfx.ScopeK; bool front = Proj(G.W.aimPoint, out p, out d);
                    // (with the telescope up only its round glass counts)
                    float hw = Mathf.Lerp(W * 0.5f - 150f, H * 0.36f, sk), up = Mathf.Lerp(H * 0.5f - 165f, H * 0.30f, sk), down = Mathf.Lerp(H * 0.5f - 215f, H * 0.30f, sk);
                    Vector2 v = p - mid;
                    if (!front) v = -v;
                    if (!(front && Mathf.Abs(v.x) < hw && v.y > -up && v.y < down) || Under(p, 40f))
                    {
                        if (v.sqrMagnitude < 1f) v = Vector2.up;
                        float k = Mathf.Min(hw / Mathf.Max(0.001f, Mathf.Abs(v.x)), (v.y < 0f ? up : down) / Mathf.Max(0.001f, Mathf.Abs(v.y)));
                        ringOut = true; ringDir = v.normalized; v *= Mathf.Min(1f, k);
                        if (!front || k < 1f) v = v.sqrMagnitude > 1f ? v : ringDir;
                    }
                    want = mid + v;
                    if (ringOut) for (int i = 0; i < 12 && Under(want, 74f); i++) want = Vector2.Lerp(want, mid, 0.06f);
                    if (!ringOut && bridgeOn && sk < 0.5f && !Bridge.I.SeesOut(G.W.flagship, G.W.aimPoint - Gfx.CamT.position)) a = 0.5f;      // behind a bulkhead
                }
            }
            if (!ReferenceEquals(on, ringOn) || wasOut != ringOut) { ringFrom = ringT > 8f && ringAt == Vector2.zero ? mid : ringAt; ringT = 0f; ringOn = on; }
            ringT += udt;
            ringAt = Vector2.Lerp(ringFrom, want, M.EaseOut(Mathf.Clamp01(ringT / 0.32f)));
            ringS = Mathf.MoveTowards(ringS, ringOut ? 0.62f : 1f, udt / 0.6f);
            ringA = Mathf.MoveTowards(ringA, a, udt / 0.15f);
        }

        // ───────────────────────── the gunnery sight ─────────────────────────
        float fullT = 9f, kickT = 9f; bool wasFull; int ordersWas;
        static float RingNow(float z, float scope, float e) { return Mathf.Lerp(RingR, 58f, scope) * Mathf.Lerp(1f, 0.86f, e) * z; }

        /// <summary>The ring says what the guns can do, its shape whether they lie on an enemy, one line below it what is going on in words.</summary>
        void CommandSight(HudState s, Vector2 mid, float W, float H, float tanHalf, bool refresh, float udt)
        {
            int ready = 0, bears = 0, train = 0, alive = 0;
            for (int i = 0; i < s.guns; i++)
            {
                byte g = s.gunState[i];
                if (g > 0) alive++;
                if (g >= 2) bears++;
                if (g == 2) train++;
                if (g == 4) ready++;
            }
            onK = Mathf.MoveTowards(onK, s.onTarget ? 1f : 0f, udt / 0.12f);
            Settings st = Opt; float z = SightZ(st), q = Fat(z); Color col = SightCol(st);
            bool auto = s.autoLay, san = s.shell == 1, changing = s.shellChange01 < 1f;
            string note; Color k;
            if (alive == 0) { note = "主砲 全損"; k = Red; }
            else if (auto && s.target == null) { note = san ? "射程内に敵機なし" : "敵艦なし"; k = Pale; }
            else if (bears == 0) { note = s.ownHelm ? Prompt.Text("射界外　A / D で艦を回す") : "射界外　回頭中"; k = Amber; }
            else if (s.autoFight) { note = s.ownHelm ? "自動戦闘中　操艦は司令" : "自動戦闘中"; k = col; }
            else if (auto && s.fireOrder) { note = ready > 0 || s.gunWait < 0.05f ? "撃ち方始め" : "撃ち方始め　装填 " + s.gunWait.ToString("0.0") + " 秒"; k = new Color(1f, 0.66f, 0.40f); }
            else if (ready > 0) { note = auto && s.orders < 4 ? Prompt.Text("発射よし　左クリックで撃て") : s.salvo01 >= 1f ? Prompt.Text("発射よし　Space 斉射") : "発射よし"; k = col; }
            else if (train > 0) { note = "砲塔 旋回中"; k = Pale; }
            else { note = s.gunWait > 0.05f ? "装填中 " + s.gunWait.ToString("0.0") + " 秒" : "装填中"; k = Amber; }
            if (G.Time - s.denyAt < 1.7f && s.deny.Length > 0) { note = s.deny; k = new Color(1f, 0.55f, 0.40f); }
            if (s.orders != ordersWas) { if (s.orders > ordersWas) kickT = 0f; ordersWas = s.orders; }
            kickT += udt;
            float sk = Gfx.ScopeK, e = M.Ease(onK);
            // looking down at the plotting table or up at the deckhead: the captain's own sight steps back, there is nothing to aim at
            blindK = Mathf.MoveTowards(blindK, bridgeOn && sk < 0.5f && !Bridge.I.SeesOut(G.W.flagship, G.W.aimDir) ? 1f : 0f, udt / 0.18f);
            if (blindK > 0.5f && !auto)
            {
                var dim = new Color(0.86f, 0.94f, 1f, 0.40f);
                for (int i = 0; i < 4; i++) { Vector2 d = Dir(i * 90f); Add(CLine, mid + d * 10f, 0f, dim, 2.4f, 0f, mid + d * 22f, true); }
                SightLine("", Pale, "", Pale, 0f, 0f); Shade(mid, RingR * z * 2f, 0f);
                return;
            }
            Vector2 c = auto ? ringAt : mid; float size = (auto ? z * ringS : z) * (1f - 0.20f * Mathf.Exp(-kickT * 9f)), R = RingNow(size, sk, e);
            fadeK = auto ? ringA : 1f;
            Shade(c, RingR * z * 2f, (1f - 0.4f * sk) * fadeK * (auto ? ringS : 1f));
            if (fadeK > 0.02f)
            {
                GunRing(c, R, size, col, e, s.guns, s.gunState, s.gunLoad, auto, s.autoFight ? Time.unscaledTime * 40f : 0f);
                if (ringOut) Add(CArrow, c + ringDir * (R + 32f * size), 13f, s.target == s.focus ? Amber : Hot, 2.5f, Mathf.Atan2(ringDir.y, ringDir.x), default(Vector2), true);
            }
            // every gun that bears is loaded: a ring runs outward once
            bool full = bears > 0 && ready == bears;
            if (full && !wasFull) fullT = 0f;
            wasFull = full; fullT += udt;
            if (fullT < 0.45f && !ringOut) { float f = fullT / 0.45f; Add(CRing, c, R + 34f * size * M.EaseOut(f), new Color(col.r, col.g, col.b, 0.85f * (1f - f)), 1f + 4f * (1f - f)); }
            fadeK = 1f;
            if (auto) Eyes(s, mid, z, col, udt);
            if (sk > 0.5f)
            {
                // hairlines with a scale
                float far = H * 0.43f;
                // (with the gunnery officer at the guns the scale is only an aid to the eye; the ring is the sight)
                var hair = new Color(col.r, col.g, col.b, auto ? 0.26f : 0.62f);
                if (auto && s.target != null && s.target.alive && !ringOut)
                {
                    string nm = s.target.capital ? Plate(s.target) : ClassTag(s.target.cls); float nw = TextW(nm, 22f) + 74f;
                    Mark(new Vector2(c.x - nw * 0.5f, c.y - R - 62f * size), new Color(1f, 0.84f, 0.77f), nm, s.target, G.W.player != null ? Vector3.Distance(G.W.player.pos, s.target.pos) : 0f, true);
                }
                for (int i = 0; i < 4; i++)
                {
                    Vector2 dir = Dir(i * 90f), n = new Vector2(-dir.y, dir.x); float from = RingNow(z, sk, 0f) + 30f * z;
                    Add(CLine, mid + dir * from, 0f, hair, 2f, 0f, mid + dir * far, true);
                    for (float t = 120f, m = 1; t < far; t += 40f, m++) if (t > from) Add(CLine, mid + dir * t - n * (m % 4 == 0 ? 11f : 6f), 0f, hair, 2f, 0f, mid + dir * t + n * (m % 4 == 0 ? 11f : 6f), true);
                }
                if (refresh || rangeText.Length == 0)
                    rangeText = (s.aimDist > 1f ? "距離 " + (s.aimDist / 1000f).ToString("0.00") + " km　着弾 " + (s.aimDist / (san ? Tables.SanSpeed : Tables.MainSpeed)).ToString("0.0") + " 秒　" : "") + "×" + (48f / G.W.scopeFov).ToString("0.0");
                Mark(new Vector2(mid.x - TextW(rangeText, 17f) * 0.5f - 7f, mid.y + H * 0.385f), Pale, rangeText, "range");
            }
            else if (sk < 0.3f && s.target != null && s.target.capital && s.target.alive) Particulars(s, c, RingNow(size, 0f, 0f) + 28f * size, W, H, udt);

            // what they can do, and what they are loaded with; for Type 3 shells also the range they are set to open at, and the cone they will fill
            if (refresh || lastShell.Length == 0) lastShell = changing ? "弾種転換 " + Mathf.RoundToInt(s.shellChange01 * 100f) + "%" : Prompt.Key("Q") + (san ? " 三式弾　信管 " + (s.fuse / 1000f).ToString("0.0") + " km" : " エネルギー弾");
            Color sc = changing ? Amber : san ? new Color(1f, 0.72f, 0.42f) : new Color(0.66f, 0.88f, 1f);
            // under the ring; in the telescope at the foot of the glass, clear of the ship
            if (sk > 0.5f) SightLine(note, k, lastShell, sc, mid.x, mid.y + H * 0.325f);
            else
            {
                Vector2 at = auto && s.target == null ? mid : c;
                float y = at.y + (RingR + 30f) * size + 8f;
                if (y > H - 134f) y = at.y - (RingR + 30f) * size - 38f;
                SightLine(note, k, lastShell, sc, at.x, y);
            }
            if (san && s.hasLead)
            {
                Vector2 p; float d;
                if (Proj(s.leadPoint, out p, out d) && !ringOut)
                {
                    float r = Mathf.Clamp((48f + 0.46f * 0.45f * Tables.SanReach) / (d * tanHalf) * (H * 0.5f), 14f, 300f);
                    heavy = true;
                    for (int i = 0; i < 12; i++) Add(CSeg, p, r, LeadCol(st), 3.2f, i * 30f + Time.unscaledTime * 14f, new Vector2(17f, 0f), true);
                    heavy = false;
                }
            }
        }

        /// <summary>Automatic aim: where the captain looks. Small, so that nobody takes it for the sight; it opens over an enemy he could have the guns put on.</summary>
        void Eyes(HudState s, Vector2 c, float z, Color col, float udt)
        {
            bool pick = s.looked != null;
            eyeK = Mathf.MoveTowards(eyeK, pick ? 1f : 0f, udt / 0.10f);
            float clear = ringA < 0.5f ? 1f : Mathf.Clamp01(((ringAt - c).magnitude - 40f * z) / 40f);          // (it goes under when the ring itself is there)
            fadeK = (1f - blindK) * Mathf.Max(clear, eyeK);
            if (fadeK > 0.02f)
            {
                Color g = Color.Lerp(new Color(0.94f, 0.98f, 1f, 0.78f), col, eyeK);
                heavy = pick;
                for (int i = 0; i < 4; i++) { Vector2 d = Dir(i * 90f); Add(CLine, c + d * (Mathf.Lerp(7f, 14f, eyeK) * z), 0f, g, Mathf.Lerp(2.6f, 4f, eyeK), 0f, c + d * (Mathf.Lerp(16f, 27f, eyeK) * z), true); }
                heavy = false;
                Add(CDot, c, 2.2f, g, 1f, 0f, default(Vector2), true);
                if (pick && blindK < 0.5f) Invite(s, c, z, col, udt);
            }
            fadeK = 1f;
        }

        Rect lookBox, noteBox, plateBox; int inviteK; float inviteT;      // the corners round the ship he looks at; the line under the ring; the plate beside it
        /// <summary>What a click would do now, at the corners round her: below them if nothing stands there, else beside or above.</summary>
        void Invite(HudState s, Vector2 c, float z, Color col, float udt)
        {
            string t = Prompt.Text(ShootPlate(s.looked)); float w = TextW(t, 18f) + 14f, h = 23f; Rect b = lookBox;
            if (b.width < 1f) b = new Rect(c.x - 27f * z, c.y - 27f * z, 54f * z, 54f * z);
            float r = (RingR + 26f) * z * ringS, best = 1e9f, now = 0f; var ring = new Rect(ringAt.x - r, ringAt.y - r, r * 2f, r * 2f); int k = 0;
            for (int i = 0; i < 4; i++)
            {
                Rect q = InviteAt(i, b, w, h);
                float cost = Covers(q, PanelW, PanelH) + 6f * (Overlap(q, ring) + Overlap(q, noteBox) + Overlap(q, plateBox)) + i * 60f;
                if (i == inviteK) { now = cost; cost -= 900f; }
                if (cost < best) { best = cost; k = i; }
            }
            inviteT = k != inviteK ? inviteT + udt : 0f;
            if (k != inviteK && (inviteT > 0.3f || now > 6000f || eyeK < 0.5f)) { inviteK = k; inviteT = 0f; }
            Mark(InviteAt(inviteK, b, w, h).position, col, t, "eyes");
        }
        static Rect InviteAt(int k, Rect b, float w, float h)
        {
            switch (k)
            {
                case 0: return new Rect(b.center.x - w * 0.5f, b.yMax + 7f, w, h);
                case 1: return new Rect(b.xMin - w - 9f, b.center.y - h * 0.5f, w, h);
                case 2: return new Rect(b.xMax + 9f, b.center.y - h * 0.5f, w, h);
                default: return new Rect(b.center.x - w * 0.5f, b.yMin - h - 30f, w, h);
            }
        }

        // ───────────────────────── the target's particulars, beside the ring ─────────────────────────
        readonly List<Rect> bodies = new List<Rect>(16);       // where the other ships are in the picture
        int plateK = 4; float plateT;
        static Rect PlateAt(int k, Vector2 at, float R, float w, float h)
        {
            switch (k)
            {
                case 0: return new Rect(at.x + R + 4f, at.y - 52f, w, h);
                case 1: return new Rect(at.x - R - 4f - w, at.y - 52f, w, h);
                case 2: return new Rect(at.x + R * 0.75f, at.y - R - h * 0.75f, w, h);
                case 3: return new Rect(at.x - R * 0.75f - w, at.y - R - h * 0.75f, w, h);
                default: return new Rect(at.x - w * 0.5f, at.y - R - h - 12f, w, h);
            }
        }
        float Covers(Rect r, float W, float H)
        {
            float c = 0f;
            for (int i = 0; i < solid.Count; i++) c += 6f * Overlap(r, solid[i]);
            for (int i = 0; i < bodies.Count; i++) c += Overlap(r, bodies[i]);
            for (int i = 0; i < shipMarks.Count; i++) c += 2f * Overlap(r, shipMarks[i].r);
            float off = Mathf.Max(0f, 16f - r.xMin) + Mathf.Max(0f, r.xMax - W + 16f) + Mathf.Max(0f, 16f - r.yMin) + Mathf.Max(0f, r.yMax - H + 100f);
            return c + off * 200f;
        }
        static float Overlap(Rect a, Rect b) { float x = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), y = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin); return x > 0f && y > 0f ? x * y : 0f; }

        /// <summary>Name, range and state of the ship the guns are on: to the right of the ring if there is room, else where it covers least of the others.</summary>
        void Particulars(HudState s, Vector2 at, float R, float W, float H, float udt)
        {
            Ship t = s.target; string name = Plate(t); float range = G.W.player != null ? Vector3.Distance(G.W.player.pos, t.pos) : 0f;
            float w = Mathf.Max(TextW(name, 22f) + 74f, 172f), h = ringOut ? 30f : 52f;
            int best = 0; float bc = 1e9f, now = 0f;
            for (int i = 0; i < 5; i++)
            {
                float cost = Covers(PlateAt(i, at, R, w, h), W, H) + (i == 4 ? 0f : (i + 1) * 260f);
                if (i == plateK) { now = cost; cost -= 1500f; }
                if (cost < bc) { bc = cost; best = i; }
            }
            plateT = best != plateK ? plateT + udt : 0f;
            if (best != plateK && (plateT > 0.9f || now > 9000f)) { plateK = best; plateT = 0f; }
            Rect r = PlateAt(plateK, at, R, w, h);
            plateBox = r;
            Mark(r.position, new Color(1f, 0.84f, 0.77f), name, t, range, true);
            if (ringOut) return;
            if (t.maxShield > 0f) Add(CBar, r.position + new Vector2(7f, 34f), 156f, EnemyShield, 4f, t.shield / t.maxShield);
            Add(CBar, r.position + new Vector2(7f, 42f), 156f, Red, 7f, t.maxHull > 0 ? t.hull / t.maxHull : 0f);
        }
        string rangeText = "";

        // ───────────────────────── the pilot's sight ─────────────────────────
        float hotK;
        const float GunReach = Tables.LaserSpeed * Tables.LaserLife * 0.96f, Converge = 3f;       // (SmallCraft.FirePlayerGuns: the guns help over the last three degrees)
        void PilotSight(HudState s, Ship own, Vector2 c, Vector3 camPos, bool panes, float udt)
        {
            Vector2 p; float d; Settings st = Opt; float z = SightZ(st), q = Fat(z); Color g = SightCol(st), ld = LeadCol(st);
            // the point to aim at, tied to the target it belongs to
            bool lead = false, near = false, hit = false; Vector2 lp = Vector2.zero;
            if (s.hasLead && own != null && s.target != null && Proj(s.leadPoint, out lp, out d) && !Under(lp) && !(panes && Cockpit.I.Hides(own, s.leadPoint - camPos)))
            {
                lead = true;
                Vector3 to = s.leadPoint - own.pos; float dist = to.magnitude, ang = Vector3.Angle(s.noseDir, to), size = s.target.radius;
                bool craft = !s.target.capital;
                if (!craft && s.lockSub >= 0 && s.target.subs != null && s.lockSub < s.target.subs.Length) size = s.target.subs[s.lockSub].radius;
                float miss = craft && s.lockTarget == s.target && ang < Converge ? ang * ang / Converge : ang;
                near = dist < GunReach;
                hit = near && miss < Mathf.Atan2(size * 1.05f, dist) * Mathf.Rad2Deg;
            }
            hotK = Mathf.MoveTowards(hotK, hit ? 1f : 0f, udt / (hit ? 0.05f : 0.12f));
            if (lead)
            {
                Vector2 tp;
                if (!s.target.capital && Proj(s.target.pos, out tp, out d))
                {
                    Vector2 w = lp - tp; float l = w.magnitude, r0 = TargetR(s.target, d) * 0.9f, r1 = 15f * z;
                    if (l > r0 + r1 + 6f) Add(CLine, tp + w / l * r0, 0f, new Color(ld.r, ld.g, ld.b, 0.70f), 2f * q, 0f, lp - w / l * r1, true);
                }
                LeadMark(lp, z, ld, g, hotK, near);
            }
            // where the guns point; in the cockpit the reflector sight shows it, as long as the pilot looks through its glass
            Vector2 np = c; bool cross = s.noseDir.sqrMagnitude > 0.5f && !(panes && Cockpit.I.SightShows) && Proj(camPos + s.noseDir * 900f, out np, out d);
            Shade(c, PilotR * z * 2.1f, 1f);
            PilotMarks(c, z, g, hotK, panes, cross, np);
            if (s.lockTarget != null && s.lockTarget.alive)
            {
                Vector3 at = s.lockTarget.capital && s.lockSub >= 0 && s.lockTarget.subs != null ? s.lockTarget.ToWorld(s.lockTarget.subs[s.lockSub].localPos) : s.lockTarget.pos;
                if (Proj(at, out p, out d) && !Under(p) && !(panes && Cockpit.I.Hides(G.W.player, at - camPos)))
                {
                    bool locked = s.lock01 >= 1f;
                    if (!s.lockTarget.capital)
                    {
                        float r0 = TargetR(s.lockTarget, d) * 1.32f, rr = Mathf.Lerp(r0 + 20f, r0, Mathf.Clamp01(s.lock01));
                        heavy = true; Add(CArc, p, rr, locked ? Hot : ld, (locked ? 4.2f : 3f) * q, locked ? 1f : Mathf.Clamp01(s.lock01), default(Vector2), true); heavy = false;
                        if (locked) Mark(new Vector2(p.x - 25f, p.y + rr + 9f), Hot, "LOCK", "lock");
                    }
                    else if (s.torpedoes > 0 && s.lock01 >= 0.35f) Mark(new Vector2(p.x - 75f, p.y + 34f), Hot, Prompt.Text("右クリックで魚雷"), "torp");
                }
            }
            string note = s.dockCue ? Prompt.Text("F 旗艦に着艦") : lowHull ? Prompt.Text("旗艦へ戻り F で着艦 — 機体を替える") : s.braking ? "急旋回" : s.tailing ? "追尾中" : "";
            SightLine(note, s.dockCue || lowHull ? Amber : new Color(0.62f, 0.90f, 1f), "", Pale, c.x, c.y + (PilotR + 14f) * z + 6f);
        }
        /// <summary>Half the side of the frame round a small craft, a little more than she measures on the screen.</summary>
        float TargetR(Ship t, float d) { return Mathf.Clamp(t.radius / Mathf.Max(1f, d * Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * (PanelH * 0.5f) * 1.25f, 24f, 130f); }

        /// <summary>The player's own hit, on the sight.</summary>
        void HitMark(Vector2 c, bool cmd)
        {
            float hl = hitKind == HitKind.Kill ? 0.45f : 0.18f;
            if (hitT >= hl) return;
            float k = hitT / hl, a = 1f - k * k, z = SightZ(Opt);
            bool kill = hitKind == HitKind.Kill;
            Color hc = kill ? Hot : hitKind == HitKind.Shield ? new Color(0.62f, 0.90f, 1f) : Color.white;
            hc.a = a;
            float r0 = ((cmd ? 24f : 9f) + (kill ? 7f * k : 0f)) * z, r1 = r0 + (kill ? 20f : 13f) * z;
            heavy = true;
            for (int i = 0; i < 4; i++) { Vector2 dir = Dir(45f + i * 90f); Add(CLine, c + dir * r0, 0f, hc, kill ? 5.4f : 4f, 0f, c + dir * r1, true); }
            heavy = false;
        }

        /// <summary>One line under the sight: what goes on, and beside it what is loaded.</summary>
        void SightLine(string note, Color nc, string shell, Color sc, float x, float y)
        {
            if (note != lastNote) { lastNote = note; reticleNote.text = note; reticleNote.style.display = note.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None; }
            if (shell != shownShell) { shownShell = shell; shellLabel.text = shell; shellLabel.style.display = shell.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None; }
            float a = note.Length > 0 ? TextW(note, 20f) + 26f : 0f, b = shell.Length > 0 ? TextW(shell, 20f) + 26f : 0f, g = a > 0f && b > 0f ? 4f : 0f, x0 = Mathf.Clamp(x - (a + g + b) * 0.5f, 18f, Mathf.Max(18f, PanelW - 18f - a - g - b));
            noteBox = new Rect(x0, y, a + g + b, 30f);
            if (a > 0f) { nc.a = 1f; reticleNote.style.color = nc; reticleNote.style.width = a; Move(reticleNote, x0, y); }
            if (b > 0f) { shellLabel.style.color = sc; shellLabel.style.width = b; Move(shellLabel, x0 + a + g, y); }
        }
        string shownShell = "";

        // ───────────────────────── on the pages ─────────────────────────
        static readonly byte[] egState = { 4, 4, 4, 3, 3 }; static readonly float[] egLoad = { 1f, 1f, 1f, 0.62f, 0.25f };
        /// <summary>Draws pieces of a sight into a page instead of into the battle.</summary>
        void OnPage(MeshGenerationContext ctx, System.Action draw)
        {
            List<Cmd> was = into; into = page; page.Clear();
            draw();
            into = was; Flush(ctx.painter2D, page);
        }

        /// <summary>The settings page shows what the choice looks like: the gunnery sight over space and fire, the pilot's over a bright planet.</summary>
        VisualElement SightSample(VisualElement parent, Settings s)
        {
            VisualElement e = E("set-sample", parent);
            e.style.backgroundImage = new StyleBackground(Tex(322, 76, (u, v) =>
            {
                float x = u * 4.24f, y = v;                                                  // (in heights of the strip)
                float neb = Mathf.PerlinNoise(x * 1.7f + 3f, y * 1.9f + 1f);
                Color c = Color.Lerp(new Color(0.012f, 0.016f, 0.040f), new Color(0.10f, 0.06f, 0.16f), neb * neb);
                if (Mathf.PerlinNoise(x * 61.3f, y * 57.7f) > 0.90f) c += new Color(0.5f, 0.55f, 0.6f) * Mathf.PerlinNoise(x * 17f, y * 23f);
                float fx = x - 0.98f, fy = y - 0.46f, puff = Mathf.PerlinNoise(x * 7.3f + 9f, y * 7.1f), fd = Mathf.Sqrt(fx * fx + fy * fy * 1.3f) + (puff - 0.5f) * 0.30f, fire = Mathf.Clamp01(1f - fd / 0.62f);
                c += new Color(1.25f, 0.62f, 0.20f) * (fire * fire * 1.25f) + new Color(1f, 0.9f, 0.7f) * Mathf.Pow(fire, 5f);
                float px = x - 3.35f, py = y + 0.25f, pd = Mathf.Sqrt(px * px + py * py);
                float band = 0.5f + 0.5f * Mathf.Sin((py * 0.96f + px * 0.22f) * 21f + 3.2f * Mathf.PerlinNoise(x * 2.1f, y * 5f));
                Color pl = Color.Lerp(new Color(0.93f, 0.80f, 0.60f), new Color(0.80f, 0.50f, 0.26f), band) * Mathf.Lerp(0.62f, 1.05f, Mathf.Clamp01((x - 2.1f) / 1.6f));
                c = Color.Lerp(c, pl, Mathf.Clamp01((1.28f - pd) * 60f));
                c.a = 1f; return c;
            }));
            e.generateVisualContent += ctx =>
            {
                float w = ctx.visualElement.contentRect.width, h = ctx.visualElement.contentRect.height, z = SightZ(s); Color g = SightCol(s);
                if (w < 20f) return;
                OnPage(ctx, () =>
                {
                    GunRing(new Vector2(w * 0.232f, h * 0.52f), RingR * 0.60f * z, 0.60f * z, g, 0f, 5, egState, egLoad);
                    var at = new Vector2(w * 0.655f, h * 0.60f); var c = new Vector2(w * 0.80f, h * 0.42f);
                    PilotMarks(c, z, g, 0f, false, true, at);
                });
            };
            return e;
        }

        /// <summary>How to read the sights, at the foot of the how-to page.</summary>
        void SightLegend(VisualElement parent)
        {
            string name = SightNames[Mathf.Clamp(Opt.sightColor, 0, SightNames.Length - 1)];
            VisualElement row = E("legend", parent);
            LegendItem(row, 0, "主砲の照準", "5つの弧は主砲5基の装填。自動では狙う\n敵艦の上に、手動では視界の中央に出る");
            LegendItem(row, 3, "四隅の枠", "いま見ている別の敵艦。\n左クリックで主砲がその艦を撃つ");
            LegendItem(row, 1, "機銃の照準", "白い輪は機首を向ける先、\n" + name + "の十字は弾の出る先");
            LegendItem(row, 2, "狙う点", "敵機の先に出る丸に十字を重ねて撃つ。\n当たる向きになると色が変わる");
        }
        void LegendItem(VisualElement row, int kind, string head, string text)
        {
            VisualElement it = E("legend-item", row), pic = E("legend-pic", it), tx = E("legend-text", it);
            Body(L(head, "legend-head", tx)); Body(L(text, "legend-body", tx));
            pic.generateVisualContent += ctx =>
            {
                float w = ctx.visualElement.contentRect.width, h = ctx.visualElement.contentRect.height; Settings st = Opt; Color g = SightCol(st), ld = LeadCol(st);
                if (w < 20f) return;
                var m = new Vector2(w * 0.5f, h * 0.5f);
                OnPage(ctx, () =>
                {
                    if (kind == 0) GunRing(m, RingR * 0.40f, 0.42f, g, 0f, 5, egState, egLoad);
                    else if (kind == 3) { Add(CBracket, m, 24f, g, 3f, 0f, new Vector2(24f, 15f), true); Add(CDot, m, 2.2f, g, 1f, 0f, default(Vector2), true); }
                    else if (kind == 1) PilotMarks(m + new Vector2(w * 0.20f, -h * 0.17f), 0.72f, g, 0f, false, true, m + new Vector2(-w * 0.27f, h * 0.24f));
                    else
                    {
                        var t = m + new Vector2(-w * 0.26f, h * 0.20f); var l = m + new Vector2(w * 0.22f, -h * 0.14f);
                        Add(CBracket, t, 15f, Hot, 2.6f, 0f, new Vector2(15f, 12f), true); Add(CTri, t, 5f, Hot, 1f, 0f, default(Vector2), true);
                        Vector2 d = (l - t).normalized; Add(CLine, t + d * 21f, 0f, new Color(ld.r, ld.g, ld.b, 0.7f), 2f, 0f, l - d * 14f, true);
                        LeadMark(l, 0.85f, ld, g, 0f, true);
                    }
                });
            };
        }
    }
}
