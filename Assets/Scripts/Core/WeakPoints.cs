// Weak points of the enemy capitals: bridge, shield generator, engines. Ship space (+Z forward, +Y up), metres.
// Measured on the models in Resources/Models (deck / tower heights along the keel line). The shield generator is a model of its
// own (R_ShieldGen) that the visual layer stands at localPos - localUp * ModelScale * 0.5; the other two are parts of the hull.
using UnityEngine;

namespace Star
{
    public static class WeakPoints
    {
        /// <summary>Generator model scale (its dome has radius 1) for a weak point of this hit radius.</summary>
        public static float ModelScale(Subsystem s) { return s.radius / 1.35f; }

        public static Subsystem[] Make(Team team, ShipClass cls)
        {
            if (team != Team.Red) return null;
            switch (cls)
            {
                case ShipClass.Frigate:
                    return Set(P(0, 22, 46), 10, 260, P(0, -18, -3), 8, 260, P(0, -3, -116), 13, 320, true);
                case ShipClass.Cruiser:
                    return Set(P(0, 48, 56), 15, 460, P(0, 34.8f, -22), 10, 460, P(0, -5.2f, -215), 20, 560, false);
                case ShipClass.Battleship:
                    return Set(P(0, 78, 57), 22, 800, P(0, 54.5f, -60), 15, 760, P(0, -9.5f, -326), 34, 950, false);
                case ShipClass.Dreadnought:
                    return Set(P(0, 138, 116), 34, 1500, P(0, 78.5f, -163), 23, 1400, P(0, -15.2f, -553), 54, 1800, false);
                default: return null;
            }
        }

        static Vector3 P(float x, float y, float z) { return new Vector3(x, y, z); }

        static Subsystem[] Set(Vector3 bridge, float br, float bhp, Vector3 gen, float gr, float ghp, Vector3 eng, float er, float ehp, bool genBelow)
        {
            return new[]
            {
                new Subsystem { kind = SubKind.Bridge, localPos = bridge, radius = br, hp = bhp, maxHp = bhp },
                new Subsystem { kind = SubKind.Shield, localPos = gen, radius = gr, hp = ghp, maxHp = ghp, localUp = genBelow ? Vector3.down : Vector3.up },
                new Subsystem { kind = SubKind.Engine, localPos = eng, radius = er, hp = ehp, maxHp = ehp, localUp = Vector3.back },
            };
        }
    }
}
