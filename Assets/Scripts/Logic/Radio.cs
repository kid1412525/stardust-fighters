// Radio chatter: scripted beats and reactive lines, rate-limited (one normal line every ~6 s, important ones every ~2.5 s).
using UnityEngine;

namespace Star
{
    public enum Chat
    {
        BlueCapitalLost, RedCapitalSunk, RedCapitalSunkByPlayer, EnemyBombers, LaunchFighters, LaunchInterceptors, LaunchBombers,
        PlayerKill, PlayerStreak, FlagShieldDown, FlagHit, EnemyTurretDown, OwnTurretLost, Salvo, FocusMarked, PlayerLaunch,
        PlayerDock, PlayerDown, EnemyRetreat, FirstContact, EnemyCraftWave, Count
    }

    public static class Radio
    {
        static float nextNormal, nextImportant;
        static readonly float[] chatCd = new float[(int)Chat.Count];
        static readonly Rng rng = new Rng(9091);
        // one queued important line (if it arrives too soon after the previous one)
        static string qSpeaker, qLine; static Team qTeam; static float qUntil;
        public static int LinesSaid;

        public const string Comms = "通信士";
        public const string Leader = "零式隊長";
        public const string Interceptors = "紫電隊";
        public const string Torpedo = "天山隊";
        public const string Enemy = "敵通信（傍受）";

        public static void Reset()
        {
            nextNormal = 0f; nextImportant = 0f; qLine = null; LinesSaid = 0;
            for (int i = 0; i < chatCd.Length; i++) chatCd[i] = 0f;
        }

        /// <summary>Called every playing frame: flushes a queued important line.</summary>
        public static void Tick()
        {
            if (qLine != null && G.Time >= nextImportant)
            {
                if (G.Time <= qUntil) Emit(qSpeaker, qLine, qTeam);
                qLine = null;
            }
        }

        public static void Say(string speaker, string line, Team team, bool important)
        {
            if (string.IsNullOrEmpty(line)) return;
            float now = G.Time;
            if (important)
            {
                if (now >= nextImportant) Emit(speaker, line, team);
                else { qSpeaker = speaker; qLine = line; qTeam = team; qUntil = now + 6f; }
                return;
            }
            if (now < nextNormal || now < nextImportant) return;
            Emit(speaker, line, team);
        }

        static void Emit(string speaker, string line, Team team)
        {
            float now = G.Time;
            nextImportant = now + 2.5f;
            nextNormal = Mathf.Max(nextNormal, now + 6f);
            LinesSaid++;
            G.Ui?.Radio(speaker, line, team);
            G.Audio?.Sfx(Snd.RadioIn, 0.55f);
        }

        /// <summary>Reactive line from a pool. name fills {0} (a ship name without brackets). Each kind has its own cooldown.</summary>
        public static void Chatter(Chat c, string name = null, bool important = false)
        {
            int k = (int)c;
            float now = G.Time;
            if (now < chatCd[k]) return;
            if (!important && (now < nextNormal || now < nextImportant)) return;
            string speaker; Team team = Team.Blue; float cd = 14f;
            string[] pool = Pool(c, out speaker, ref team, ref cd);
            if (pool == null || pool.Length == 0) return;
            chatCd[k] = now + cd;
            string line = pool[rng.Range(0, pool.Length)];
            if (name != null) { line = line.Replace("{0}", name); speaker = speaker.Replace("{0}", name); }
            Say(speaker, line, team, important);
        }

        static string[] Pool(Chat c, out string speaker, ref Team team, ref float cd)
        {
            speaker = Comms;
            switch (c)
            {
                case Chat.BlueCapitalLost: cd = 4f; return BlueLost;
                case Chat.RedCapitalSunk: cd = 4f; return RedSunk;
                case Chat.RedCapitalSunkByPlayer: cd = 4f; return RedSunkPlayer;
                case Chat.EnemyBombers: cd = 35f; return Bombers;
                case Chat.LaunchFighters: speaker = Leader; cd = 10f; return LaunchF;
                case Chat.LaunchInterceptors: speaker = Interceptors; cd = 10f; return LaunchI;
                case Chat.LaunchBombers: speaker = Torpedo; cd = 10f; return LaunchB;
                case Chat.PlayerKill: speaker = "〈大和〉管制"; cd = 12f; return Kill;
                case Chat.PlayerStreak: speaker = Leader; cd = 25f; return Streak;
                case Chat.FlagShieldDown: cd = 30f; return ShieldDown;
                case Chat.FlagHit: cd = 22f; return FlagHit;
                case Chat.EnemyTurretDown: cd = 18f; return TurretDown;
                case Chat.OwnTurretLost: cd = 25f; speaker = "〈{0}〉"; return OwnTurret;
                case Chat.Salvo: cd = 20f; speaker = "砲術長"; return Salvo;
                case Chat.FocusMarked: cd = 9f; speaker = "砲術長"; return Focus;
                case Chat.PlayerLaunch: cd = 4f; speaker = "〈大和〉管制"; return Launch;
                case Chat.PlayerDock: cd = 4f; speaker = "〈大和〉管制"; return Dock;
                case Chat.PlayerDown: cd = 4f; return Down;
                case Chat.EnemyRetreat: cd = 30f; speaker = Enemy; team = Team.Red; return Retreat;
                case Chat.FirstContact: cd = 999f; speaker = "砲術長"; return Contact;
                case Chat.EnemyCraftWave: cd = 40f; speaker = Enemy; team = Team.Red; return EnemyWave;
            }
            return null;
        }

        static readonly string[] BlueLost = { "〈{0}〉、轟沈……！", "〈{0}〉の反応、消失しました！", "〈{0}〉がやられた！ 総員、仇を討て！" };
        static readonly string[] RedSunk = { "敵艦〈{0}〉、撃沈！", "〈{0}〉轟沈を確認！", "〈{0}〉、火を噴いて沈んでいきます！" };
        static readonly string[] RedSunkPlayer = { "司令の砲撃で〈{0}〉轟沈！", "〈大和〉の主砲が〈{0}〉を仕留めました！", "〈{0}〉撃沈、司令の戦果です！" };
        static readonly string[] Bombers = { "敵雷撃機、〈大和〉に接近中！", "雷撃機の編隊、本艦に向かう！ 迎撃を！", "敵雷撃隊、突っ込んできます！" };
        static readonly string[] LaunchF = { "零式隊、発艦！ 制宙権はいただく！", "零式隊、出るぞ！ 続け！" };
        static readonly string[] LaunchI = { "紫電隊、発艦。雷撃機は一機も通さん！", "紫電隊、迎撃に上がる！" };
        static readonly string[] LaunchB = { "天山隊、発艦！ 魚雷を叩き込んでやる！", "天山隊、雷撃に向かう！ 援護を頼む！" };
        static readonly string[] Kill = { "撃墜確認、いい腕だ！", "敵機撃墜！ その調子です！", "一機撃墜！" };
        static readonly string[] Streak = { "隊長機に続け！ 敵機が減っていくぞ！", "さすがは司令、撃墜王だ！" };
        static readonly string[] ShieldDown = { "旗艦障壁、消失！ 装甲で耐えます！", "〈大和〉の障壁が落ちた！ 再生まで持ちこたえろ！" };
        static readonly string[] FlagHit = { "本艦に直撃！ 損害軽微！", "被弾！ 艦体に損傷！", "左舷に被弾、火災発生！ 消火急げ！" };
        static readonly string[] TurretDown = { "敵砲塔、沈黙！", "敵の砲塔をひとつ潰した！" };
        static readonly string[] OwnTurret = { "砲塔をひとつやられた！", "砲塔損傷、射撃不能！" };
        static readonly string[] Salvo = { "全主砲、一斉射撃！ 撃てーっ！", "斉射！ 全砲門、撃てっ！" };
        static readonly string[] Focus = { "目標指示、確認。全艦、火力を集中！", "目標了解。艦隊、砲撃を集中せよ！" };
        static readonly string[] Launch = { "零式、発艦を許可する。ご武運を、司令！", "カタパルト接続よし。発艦どうぞ！" };
        static readonly string[] Dock = { "着艦を確認。艦橋へお戻りください、司令。", "お帰りなさい、司令。指揮を引き継ぎます。" };
        static readonly string[] Down = { "司令の機体が被弾！ 脱出を確認、回収します！", "零式、撃墜……！ 司令は無事です、艦橋へ転送！" };
        static readonly string[] Retreat = { "旗艦がやられた……全艦、撤退しろ！", "これ以上は無理だ、退け、退けーっ！" };
        static readonly string[] Contact = { "敵艦、射程に入りました！ 砲撃開始！", "主砲射程内！ 照準よし、いつでも撃てます！" };
        static readonly string[] EnemyWave = { "第二次攻撃隊、発艦せよ！", "全機、蒼星の旗艦を狙え！" };
    }
}
