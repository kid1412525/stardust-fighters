// The five missions: fleets, start positions, reinforcement waves, briefing text, radio beats, Red difficulty.
// Coordinates: Blue starts around z = -1300 facing +Z, Red around z = +1300 facing -Z (2.6 km apart, offset in height).
using UnityEngine;

namespace Star
{
    public enum Objective { DestroyAll, SinkKeys }

    public sealed class ShipSpawn
    {
        public ShipClass cls;
        public string name;
        public Vector3 offset;          // fleet-local (x right, y up, z forward of the fleet heading)
        public bool flag, key;
        public ShipSpawn(ShipClass c, string n, float x, float y, float z, bool flag = false, bool key = false)
        { cls = c; name = n; offset = new Vector3(x, y, z); this.flag = flag; this.key = key; }
    }

    public sealed class Wave
    {
        public float minTime;           // never before this battle time
        public float time;              // arrives at this battle time …
        public int afterRedLosses;      // … or as soon as this many Red capitals have been sunk (after minTime), whichever is first
        public bool behindBlue;         // true: enters behind the Blue flagship (ambush); false: from the Red side
        public float side;              // lateral offset of the entry point (m), relative to the entry frame
        public string banner, sub;      // banner shown on arrival (null = none)
        public string speaker, line;    // radio beat on arrival
        public ShipSpawn[] ships;
    }

    public sealed class MissionDef
    {
        public string name, place;
        public string[] lines;
        public string blueFleet, redFleet;
        public Objective objective;
        public float par;               // seconds, for the rank: full points up to here, none from half as long again
        public int killTarget;          // player kills for full points (the flagship's flak counts while he commands)
        public float arena = 7000f;
        public int seed;
        public ShipSpawn[] blue, red;
        public Wave[] waves;
        public FleetMods redMods;
        public float redReserveMul = 1f;
        public int blueCraftCap = 36, redCraftCap = 40;
        // the standing air battle: fighters each side keeps in the air, without end (while the player flies / commands)
        public int airRed = 10, airBlue = 7, airRedIdle = 4, airBlueIdle = 4;
        public string[] startRadio;     // speaker, line, team ("B"/"R") triplets
        public string victoryLine, defeatLine;
        public string hintAtStart;      // missions ≥ 2: one short reminder hint (null = none)
    }

    public static class Missions
    {
        public static readonly Vector3 BlueBase = new Vector3(0f, -120f, -1300f);
        public static readonly Vector3 RedBase = new Vector3(260f, 150f, 1300f);
        public const float BlueYaw = 0f, RedYaw = 180f;

        public static string[] Names()
        {
            var n = new string[All.Length];
            for (int i = 0; i < n.Length; i++) n[i] = All[i].name;
            return n;
        }

        public static MissionDef Get(int i) { return All[Mathf.Clamp(i, 0, All.Length - 1)]; }

        static FleetMods Mods(float main, float reload, float turret, float hull, float shield, float craftDmg, float craftHull, float squadCd)
        {
            return new FleetMods
            {
                mainDamage = main, mainReload = reload, turretDamage = turret, capitalHull = hull, capitalShield = shield, shieldRegen = 1f,
                craftDamage = craftDmg, craftHull = craftHull, craftSpeed = 1f, craftFireRate = 1f, squadCooldown = squadCd
            };
        }

        public static readonly MissionDef[] All =
        {
            // ───────────── 1: tutorial skirmish ─────────────
            new MissionDef
            {
                name = "第一作戦　環外縁の遭遇戦",
                place = "土星圏・環外縁",
                lines = new[]
                {
                    "土星の環の外縁で、赫灼艦隊の哨戒部隊を捕捉した。",
                    "敵は巡洋艦〈プリンツ・オイゲン〉と駆逐艦二隻。数の上ではこちらが勝る。",
                    "司令は旗艦〈大和〉の艦橋から主砲と艦載機隊を指揮せよ。",
                    "必要とあらば自ら零式に乗り、出撃することもできる。",
                    "目標：敵艦すべての撃沈。",
                },
                blueFleet = "〈大和〉（旗艦・戦艦）\n〈雪風〉〈陽炎〉（駆逐艦）",
                redFleet = "〈プリンツ・オイゲン〉（巡洋艦）\n〈フレッチャー〉〈Z23〉（駆逐艦）",
                objective = Objective.DestroyAll,
                par = 195f, killTarget = 35, seed = 1101, arena = 6500f,
                blue = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "大和", 0, 0, 0, flag: true),
                    new ShipSpawn(ShipClass.Frigate, "雪風", -700, 60, 300),
                    new ShipSpawn(ShipClass.Frigate, "陽炎", 700, -60, 300),
                },
                red = new[]
                {
                    new ShipSpawn(ShipClass.Cruiser, "プリンツ・オイゲン", 0, 0, 0, flag: true, key: true),
                    new ShipSpawn(ShipClass.Frigate, "フレッチャー", -700, -80, 250, key: true),
                    new ShipSpawn(ShipClass.Frigate, "Z23", 700, 80, 250, key: true),
                },
                waves = new Wave[0],
                redMods = Mods(0.55f, 1.15f, 0.6f, 2.9f, 1.8f, 0.65f, 0.8f, 1.5f),
                redReserveMul = 0.6f, blueCraftCap = 24, redCraftCap = 10,
                airRed = 9, airBlue = 6, airRedIdle = 3, airBlueIdle = 3,
                startRadio = new[]
                {
                    "通信士", "敵哨戒部隊、距離二千六百。全艦、砲戦用意！", "B",
                    "〈雪風〉", "〈雪風〉、配置につきました。いつでもいけます！", "B",
                    "敵通信（傍受）", "蒼星の戦艦だと……？ 全艦、迎撃態勢！", "R",
                },
                victoryLine = "敵哨戒部隊、全滅を確認。見事な初陣です、司令！",
                defeatLine = "〈大和〉が……！ 総員、退艦せよ！",
            },
            // ───────────── 2: cruiser action vs a carrier-heavy enemy ─────────────
            new MissionDef
            {
                name = "第二作戦　雲海の空戦",
                place = "木星圏・大赤斑上空",
                lines = new[]
                {
                    "木星の雲海上空に、敵の航空戦隊が展開している。",
                    "旗艦〈ヒッパー〉は艦載機を満載した改装巡洋艦。雷撃機の群れが来るぞ。",
                    "迎撃機隊を惜しむな。司令自らの出撃も、ここでは大きな力になる。",
                    "〈高雄〉〈愛宕〉〈不知火〉が随伴する。",
                    "目標：敵旗艦〈ヒッパー〉の撃沈。旗艦を失えば敵は退く。",
                },
                blueFleet = "〈大和〉（旗艦・戦艦）\n〈高雄〉〈愛宕〉（巡洋艦）\n〈不知火〉（駆逐艦）",
                redFleet = "〈ヒッパー〉（旗艦・航空巡洋艦）\n〈ボルチモア〉（巡洋艦）\n〈フレッチャー〉〈ジョンストン〉（駆逐艦）\n※ 多数の艦載機",
                objective = Objective.SinkKeys,
                par = 215f, killTarget = 60, seed = 2202,
                blue = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "大和", 0, 0, 0, flag: true),
                    new ShipSpawn(ShipClass.Cruiser, "高雄", -780, 70, 250),
                    new ShipSpawn(ShipClass.Cruiser, "愛宕", 780, -70, 250),
                    new ShipSpawn(ShipClass.Frigate, "不知火", 0, 200, -800),
                },
                red = new[]
                {
                    new ShipSpawn(ShipClass.Cruiser, "ヒッパー", 0, 0, -300, flag: true, key: true),
                    new ShipSpawn(ShipClass.Cruiser, "ボルチモア", -800, -90, 250),
                    new ShipSpawn(ShipClass.Frigate, "フレッチャー", 800, 90, 350),
                    new ShipSpawn(ShipClass.Frigate, "ジョンストン", 0, -180, 650),
                },
                waves = new Wave[0],
                redMods = Mods(1.1f, 1.05f, 0.9f, 2.6f, 1.6f, 0.9f, 0.95f, 0.8f),
                redReserveMul = 3.2f, blueCraftCap = 36, redCraftCap = 40,
                airRed = 13, airBlue = 8, airRedIdle = 5, airBlueIdle = 4,
                startRadio = new[]
                {
                    "通信士", "敵艦隊より多数の機影！ 艦載機の大編隊です！", "B",
                    "〈高雄〉", "〈高雄〉、対空戦闘用意。雷撃機を〈大和〉に近づけるな！", "B",
                    "敵通信（傍受）", "全航空隊、発艦せよ。蒼星の旗艦を雲海に沈めてやれ！", "R",
                },
                victoryLine = "〈ヒッパー〉轟沈！ 敵艦隊、撤退していきます！",
                defeatLine = "〈大和〉、雲海に没す……",
                hintAtStart = "敵雷撃機が来たら 2 で迎撃機隊　自ら F で出撃して迎え撃つのも有効",
            },
            // ───────────── 3: ambush corridor, reinforcement waves ─────────────
            new MissionDef
            {
                name = "第三作戦　回廊の伏撃",
                place = "小惑星帯・ケレス回廊",
                lines = new[]
                {
                    "補給船団の航路を拓くため、ケレス回廊を突破する。",
                    "回廊の先に敵の前衛を確認。だが、これは囮の可能性が高い。",
                    "敵の増援が跳躍してくるはずだ。側面と背後に注意せよ。",
                    "〈長門〉〈摩耶〉が合流済み。",
                    "目標：出現する敵艦すべての撃沈。",
                },
                blueFleet = "〈大和〉（旗艦・戦艦）　〈長門〉（戦艦）\n〈摩耶〉（巡洋艦）\n〈陽炎〉〈島風〉（駆逐艦）",
                redFleet = "前衛：〈ボルチモア〉（巡洋艦）〈Z23〉〈Z25〉（駆逐艦）\n※ 増援の跳躍が予想される",
                objective = Objective.DestroyAll,
                par = 285f, killTarget = 50, seed = 3303,
                blue = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "大和", 0, 0, 0, flag: true),
                    new ShipSpawn(ShipClass.Battleship, "長門", -880, 80, -250),
                    new ShipSpawn(ShipClass.Cruiser, "摩耶", 800, -70, 200),
                    new ShipSpawn(ShipClass.Frigate, "陽炎", -640, -150, 660),
                    new ShipSpawn(ShipClass.Frigate, "島風", 450, 160, -800),
                },
                red = new[]
                {
                    new ShipSpawn(ShipClass.Cruiser, "ボルチモア", 0, 0, 0, key: true),
                    new ShipSpawn(ShipClass.Frigate, "Z23", -700, -80, 300, key: true),
                    new ShipSpawn(ShipClass.Frigate, "Z25", 700, 80, 300, key: true),
                },
                waves = new[]
                {
                    new Wave
                    {
                        minTime = 45f, time = 120f, afterRedLosses = 1, behindBlue = false, side = 1560f,
                        banner = "敵増援、跳躍出現", sub = "右舷側面より巡洋艦部隊",
                        speaker = "通信士", line = "右舷に跳躍反応！ 敵の増援です！",
                        ships = new[]
                        {
                            new ShipSpawn(ShipClass.Cruiser, "ヒッパー", 0, 0, 0, key: true),
                            new ShipSpawn(ShipClass.Frigate, "フレッチャー", -650, -90, 250, key: true),
                            new ShipSpawn(ShipClass.Frigate, "ジョンストン", 650, 90, 250, key: true),
                        },
                    },
                    new Wave
                    {
                        minTime = 120f, time = 260f, afterRedLosses = 4, behindBlue = true, side = -240f,
                        banner = "敵旗艦出現", sub = "戦艦〈ティルピッツ〉　艦隊後方に跳躍",
                        speaker = "通信士", line = "後方に大型艦の跳躍反応……戦艦〈ティルピッツ〉です！ 挟まれました！",
                        ships = new[]
                        {
                            new ShipSpawn(ShipClass.Battleship, "ティルピッツ", 0, 0, 0, flag: true, key: true),
                            new ShipSpawn(ShipClass.Frigate, "Z1", 750, -100, 300, key: true),
                        },
                    },
                },
                redMods = Mods(1.05f, 1f, 0.95f, 1.35f, 1f, 0.95f, 1f, 1f),
                redReserveMul = 1.1f, blueCraftCap = 36, redCraftCap = 34,
                airRed = 12, airBlue = 8, airRedIdle = 4, airBlueIdle = 4,
                startRadio = new[]
                {
                    "通信士", "回廊前方に敵前衛。数は三。……静かすぎますね。", "B",
                    "〈長門〉", "〈長門〉より旗艦へ。罠と承知で踏み込む。背中は任せろ。", "B",
                },
                victoryLine = "回廊の敵、すべて沈黙。航路は拓かれました！",
                defeatLine = "回廊の闇に、〈大和〉の灯が消えていく……",
                hintAtStart = "R で集中攻撃する敵艦を切替　増援が来たら脅威の大きい艦から集中攻撃を",
            },
            // ───────────── 4: battleship duel ─────────────
            new MissionDef
            {
                name = "第四作戦　鋼鉄の決闘",
                place = "火星軌道・フォボス近傍",
                lines = new[]
                {
                    "火星軌道に、赫灼艦隊の主力戦艦二隻が姿を現した。",
                    "〈ビスマルク〉と〈アイオワ〉。いずれも〈大和〉に比肩する巨艦だ。",
                    "〈武蔵〉を加えた全戦力で、真っ向から撃ち合う。",
                    "主砲は一斉射撃の機を逃すな。雷撃機隊で装甲を削れ。",
                    "目標：戦艦〈ビスマルク〉〈アイオワ〉の撃沈。",
                },
                blueFleet = "〈大和〉（旗艦・戦艦）　〈武蔵〉（戦艦）\n〈高雄〉〈鳥海〉（巡洋艦）\n〈雪風〉〈不知火〉（駆逐艦）",
                redFleet = "〈ビスマルク〉（旗艦・戦艦）　〈アイオワ〉（戦艦）\n〈ボルチモア〉（巡洋艦）\n〈フレッチャー〉〈Z23〉（駆逐艦）",
                objective = Objective.SinkKeys,
                par = 260f, killTarget = 45, seed = 4404,
                blue = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "大和", 0, 0, 0, flag: true),
                    new ShipSpawn(ShipClass.Battleship, "武蔵", -930, 90, -300),
                    new ShipSpawn(ShipClass.Cruiser, "高雄", 880, -80, -100),
                    new ShipSpawn(ShipClass.Cruiser, "鳥海", -680, -160, 690),
                    new ShipSpawn(ShipClass.Frigate, "雪風", 650, 170, 690),
                    new ShipSpawn(ShipClass.Frigate, "不知火", 300, 220, -900),
                },
                red = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "ビスマルク", -450, 0, 0, flag: true, key: true),
                    new ShipSpawn(ShipClass.Battleship, "アイオワ", 550, 60, -150, key: true),
                    new ShipSpawn(ShipClass.Cruiser, "ボルチモア", 0, -150, 700),
                    new ShipSpawn(ShipClass.Frigate, "フレッチャー", -1100, 120, 600),
                    new ShipSpawn(ShipClass.Frigate, "Z23", 1150, -120, 600),
                },
                waves = new Wave[0],
                redMods = Mods(0.87f, 1f, 0.95f, 1.17f, 0.95f, 1f, 1f, 0.95f),
                redReserveMul = 1.2f, blueCraftCap = 40, redCraftCap = 40,
                airRed = 13, airBlue = 9, airRedIdle = 5, airBlueIdle = 5,
                startRadio = new[]
                {
                    "通信士", "敵戦艦二、確認。〈ビスマルク〉と〈アイオワ〉です！", "B",
                    "〈武蔵〉", "〈武蔵〉、主砲旋回よし。姉の背中を守る。", "B",
                    "敵通信（傍受）", "あれが噂の〈大和〉か。相手にとって不足はない！", "R",
                },
                victoryLine = "敵戦艦二隻、撃沈！ 火星軌道の制宙権はこちらのものです！",
                defeatLine = "〈大和〉、火星の赤い空に散る……",
                hintAtStart = "Space の一斉射撃は全砲門が揃った瞬間に　右クリックで敵艦を指し、艦隊の火力を集中",
            },
            // ───────────── 5: the dreadnought ─────────────
            new MissionDef
            {
                name = "最終作戦　超弩級戦艦〈モンタナ〉",
                place = "海王星軌道外縁・虚空",
                lines = new[]
                {
                    "赫灼艦隊の切り札、超弩級戦艦〈モンタナ〉が出撃した。",
                    "全長は〈大和〉の倍近く。正面からの砲戦だけでは押し切れない。",
                    "まず護衛艦隊を叩き、〈モンタナ〉が現れたら全火力を集中せよ。",
                    "砲塔を潰し、障壁が落ちた瞬間に雷撃を叩き込め。",
                    "目標：超弩級戦艦〈モンタナ〉の撃沈。この戦いで、戦争を終わらせる。",
                },
                blueFleet = "〈大和〉（旗艦・戦艦）　〈武蔵〉〈長門〉（戦艦）\n〈愛宕〉（巡洋艦）\n〈雪風〉〈島風〉（駆逐艦）",
                redFleet = "護衛：〈ミズーリ〉（戦艦）〈プリンツ・オイゲン〉（巡洋艦）\n〈フレッチャー〉〈Z23〉（駆逐艦）\n本隊：超弩級戦艦〈モンタナ〉ほか",
                objective = Objective.SinkKeys,
                par = 430f, killTarget = 70, seed = 5505, arena = 7500f,
                blue = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "大和", 0, 0, 0, flag: true),
                    new ShipSpawn(ShipClass.Battleship, "武蔵", -950, 90, -300),
                    new ShipSpawn(ShipClass.Battleship, "長門", 950, -90, -300),
                    new ShipSpawn(ShipClass.Cruiser, "愛宕", -680, -200, 690),
                    new ShipSpawn(ShipClass.Frigate, "雪風", 660, 180, 690),
                    new ShipSpawn(ShipClass.Frigate, "島風", 300, 200, -900),
                },
                red = new[]
                {
                    new ShipSpawn(ShipClass.Battleship, "ミズーリ", 0, 0, 0),
                    new ShipSpawn(ShipClass.Cruiser, "プリンツ・オイゲン", -850, -90, 300),
                    new ShipSpawn(ShipClass.Frigate, "フレッチャー", 800, 100, 400),
                    new ShipSpawn(ShipClass.Frigate, "Z23", -300, 180, 900),
                },
                waves = new[]
                {
                    new Wave
                    {
                        minTime = 75f, time = 210f, afterRedLosses = 3, behindBlue = false, side = 0f,
                        banner = "超弩級戦艦〈モンタナ〉出現", sub = "赫灼艦隊旗艦　跳躍完了",
                        speaker = "通信士", line = "超大型の跳躍反応……〈モンタナ〉です！ な、なんて大きさだ……！",
                        ships = new[]
                        {
                            new ShipSpawn(ShipClass.Dreadnought, "モンタナ", 0, 120, 600, flag: true, key: true),
                            new ShipSpawn(ShipClass.Cruiser, "ボルチモア", 1100, -60, 0),
                        },
                    },
                },
                redMods = Mods(0.97f, 1f, 1f, 1.24f, 1f, 1.05f, 1f, 0.9f),
                redReserveMul = 1.25f, blueCraftCap = 40, redCraftCap = 45,
                airRed = 15, airBlue = 10, airRedIdle = 6, airBlueIdle = 5,
                startRadio = new[]
                {
                    "通信士", "敵護衛艦隊を捕捉。〈モンタナ〉の反応はまだありません。", "B",
                    "〈長門〉", "全艦、これが最後の戦いだ。〈大和〉に続け！", "B",
                    "敵通信（傍受）", "〈モンタナ〉到着まで持ちこたえろ。蒼星の艦隊はここで終わりだ。", "R",
                },
                victoryLine = "〈モンタナ〉轟沈！ 敵艦隊、総崩れです……我々の勝利です、司令！",
                defeatLine = "〈大和〉沈没……蒼星艦隊の灯が、虚空に消える……",
                hintAtStart = "〈モンタナ〉の砲塔を潰し、障壁が落ちたら 3 の雷撃機隊を",
            },
        };
    }
}
