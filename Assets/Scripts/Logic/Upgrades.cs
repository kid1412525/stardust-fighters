// Permanent upgrades (one pick per victory, saved as a list of ids; a repeated id = another stack).
// Applied to G.W.mods[Blue] when a battle is built.
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public static class Upgrades
    {
        public sealed class Def
        {
            public string id, name, desc, glyph;
            public bool fleet;
            public int max;
            public Def(string id, string glyph, string name, string desc, bool fleet, int max)
            { this.id = id; this.glyph = glyph; this.name = name; this.desc = desc; this.fleet = fleet; this.max = max; }
        }

        public static readonly Def[] All =
        {
            // fleet / flagship
            new Def("main_dmg", "砲", "主砲強化", "主砲の威力 +15%", true, 3),
            new Def("main_reload", "装", "自動装填機構", "主砲の装填時間 −12%", true, 3),
            new Def("shield_cap", "盾", "障壁増幅", "艦の防御障壁 +20%", true, 3),
            new Def("shield_regen", "復", "障壁再生炉", "障壁の再生速度 +35%", true, 2),
            new Def("hull", "甲", "装甲増厚", "艦の耐久 +15%", true, 3),
            new Def("turret_dmg", "機", "対空砲火強化", "副砲・対空砲の威力 +25%", true, 3),
            new Def("squad_size", "隊", "編隊拡充", "発艦する編隊 +1機", true, 2),
            new Def("squad_cd", "整", "整備迅速化", "編隊の発艦間隔 −15%", true, 3),
            // small craft
            new Def("craft_dmg", "弾", "機銃強化", "艦載機の機銃威力 +15%", false, 3),
            new Def("craft_hull", "翼", "機体強化", "艦載機の耐久 +20%", false, 3),
            new Def("craft_speed", "速", "推進改良", "艦載機の速度 +8%", false, 2),
            new Def("craft_rate", "連", "速射機構", "艦載機の発射速度 +12%", false, 2),
            new Def("missiles", "誘", "誘導弾増載", "零式・迎撃機のミサイル +2", false, 2),
            new Def("torpedoes", "雷", "魚雷増載", "雷撃機・零式の魚雷 +1", false, 2),
        };

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].id == id) return i;
            return -1;
        }

        public static int Count(List<string> picks, string id)
        {
            if (picks == null) return 0;
            int c = 0;
            for (int i = 0; i < picks.Count; i++) if (picks[i] == id) c++;
            return c;
        }

        public static void Reset(FleetMods m)
        {
            m.craftDamage = 1f; m.craftHull = 1f; m.craftSpeed = 1f; m.craftFireRate = 1f;
            m.mainDamage = 1f; m.mainReload = 1f; m.turretDamage = 1f; m.capitalHull = 1f; m.capitalShield = 1f; m.shieldRegen = 1f;
            m.squadSizeBonus = 0; m.missileBonus = 0; m.torpedoBonus = 0; m.squadCooldown = 1f;
        }

        public static void Copy(FleetMods dst, FleetMods src)
        {
            dst.craftDamage = src.craftDamage; dst.craftHull = src.craftHull; dst.craftSpeed = src.craftSpeed; dst.craftFireRate = src.craftFireRate;
            dst.mainDamage = src.mainDamage; dst.mainReload = src.mainReload; dst.turretDamage = src.turretDamage;
            dst.capitalHull = src.capitalHull; dst.capitalShield = src.capitalShield; dst.shieldRegen = src.shieldRegen;
            dst.squadSizeBonus = src.squadSizeBonus; dst.missileBonus = src.missileBonus; dst.torpedoBonus = src.torpedoBonus; dst.squadCooldown = src.squadCooldown;
        }

        /// <summary>Reset m and apply every saved pick (stacks capped at each card's max).</summary>
        public static void Apply(FleetMods m, List<string> picks)
        {
            Reset(m);
            if (picks == null) return;
            for (int i = 0; i < All.Length; i++)
            {
                int n = Mathf.Min(Count(picks, All[i].id), All[i].max);
                for (int k = 0; k < n; k++) ApplyOne(m, All[i].id);
            }
        }

        static void ApplyOne(FleetMods m, string id)
        {
            switch (id)
            {
                case "main_dmg": m.mainDamage += 0.15f; break;
                case "main_reload": m.mainReload *= 0.88f; break;
                case "shield_cap": m.capitalShield += 0.2f; break;
                case "shield_regen": m.shieldRegen += 0.35f; break;
                case "hull": m.capitalHull += 0.15f; break;
                case "turret_dmg": m.turretDamage += 0.25f; break;
                case "squad_size": m.squadSizeBonus += 1; break;
                case "squad_cd": m.squadCooldown *= 0.85f; break;
                case "craft_dmg": m.craftDamage += 0.15f; break;
                case "craft_hull": m.craftHull += 0.2f; break;
                case "craft_speed": m.craftSpeed += 0.08f; break;
                case "craft_rate": m.craftFireRate += 0.12f; break;
                case "missiles": m.missileBonus += 2; break;
                case "torpedoes": m.torpedoBonus += 1; break;
            }
        }

        public static UpgradeCard Card(int index, List<string> picks)
        {
            Def d = All[index];
            int have = Count(picks, d.id);
            return new UpgradeCard
            {
                id = d.id, name = d.name, glyph = d.glyph, fleet = d.fleet,
                desc = d.desc + "\n（" + (d.fleet ? "艦隊" : "艦載機") + "　" + Mathf.Min(have + 1, d.max) + " / " + d.max + "）",
            };
        }

        /// <summary>Up to 3 cards not yet maxed: at least one fleet card and one small-craft card when both kinds are available.</summary>
        public static List<UpgradeCard> Offer(List<string> picks, Rng rng)
        {
            var fleet = new List<int>();
            var craft = new List<int>();
            for (int i = 0; i < All.Length; i++)
            {
                if (Count(picks, All[i].id) >= All[i].max) continue;
                (All[i].fleet ? fleet : craft).Add(i);
            }
            var chosen = new List<int>();
            if (fleet.Count > 0) chosen.Add(TakeRandom(fleet, rng));
            if (craft.Count > 0) chosen.Add(TakeRandom(craft, rng));
            while (chosen.Count < 3 && (fleet.Count > 0 || craft.Count > 0))
            {
                bool useFleet = craft.Count == 0 || (fleet.Count > 0 && rng.Chance(0.5f));
                chosen.Add(TakeRandom(useFleet ? fleet : craft, rng));
            }
            var cards = new List<UpgradeCard>(chosen.Count);
            for (int i = 0; i < chosen.Count; i++) cards.Add(Card(chosen[i], picks));
            return cards;
        }

        static int TakeRandom(List<int> l, Rng rng)
        {
            int k = rng.Range(0, l.Count);
            int v = l[k];
            l.RemoveAt(k);
            return v;
        }
    }
}
