// Radio chatter: scripted beats and reactive lines, rate-limited (one normal line every ~6 s, important ones every ~2.5 s).
using UnityEngine;

namespace Star
{
    public enum Chat
    {
        BlueCapitalLost, RedCapitalSunk, RedCapitalSunkByPlayer, EnemyBombers, LaunchFighters, LaunchInterceptors, LaunchBombers,
        PlayerKill, PlayerStreak, FlagShieldDown, FlagHit, EnemyTurretDown, OwnTurretLost, Salvo, FocusMarked, PlayerLaunch,
        PlayerDock, PlayerDown, EnemyRetreat, FirstContact, EnemyCraftWave,
        SubShield, SubBridge, SubEngine, EnemyFlight, BlueFlight,
        ShellSan, ShellEnergy, OrdCharge, OrdFree, OrdLine, OrdEscort, OrdSecShip, OrdSecAir, OrdSecAuto, HelmLeft, HelmRight, RedCapitalSunkByAir, WingJoin, WingCover,
        LayAuto, LayOwn, FightOn, FightOff, LayOn, FireAt, FireSan, Count
    }

    public static class Radio
    {
        static float nextNormal, nextImportant;
        static readonly float[] chatCd = new float[(int)Chat.Count];
        static readonly int[] lastPick = new int[(int)Chat.Count];      // 1 + the line said last, 0 = none yet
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

        /// <summary>The battle is decided: nothing that is still waiting gets said, and the next words are said at once.</summary>
        public static void Hush() { qLine = null; nextImportant = 0f; nextNormal = G.Time + 60f; }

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
            int pick = rng.Range(0, pool.Length);
            if (pick == lastPick[k] - 1 && pool.Length > 1) pick = (pick + 1 + rng.Range(0, pool.Length - 1)) % pool.Length;       // never the same words twice running
            lastPick[k] = pick + 1;
            string line = pool[pick];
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
                case Chat.RedCapitalSunkByAir: cd = 4f; return RedSunkAir;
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
                case Chat.SubShield: cd = 3f; return SubShieldL;
                case Chat.SubBridge: cd = 3f; return SubBridgeL;
                case Chat.SubEngine: cd = 3f; return SubEngineL;
                case Chat.EnemyFlight: cd = 26f; speaker = "〈大和〉管制"; return EnemyFlightL;
                case Chat.ShellSan: cd = 0.5f; speaker = "砲術長"; return ShellSanL;
                case Chat.ShellEnergy: cd = 0.5f; speaker = "砲術長"; return ShellEnergyL;
                case Chat.OrdCharge: cd = 0.5f; speaker = "〈{0}〉"; return OrdChargeL;
                case Chat.OrdFree: cd = 0.5f; speaker = "〈{0}〉"; return OrdFreeL;
                case Chat.OrdLine: cd = 0.5f; speaker = "〈{0}〉"; return OrdLineL;
                case Chat.OrdEscort: cd = 0.5f; speaker = "〈{0}〉"; return OrdEscortL;
                case Chat.OrdSecShip: cd = 0.5f; speaker = "副砲長"; return OrdSecShipL;
                case Chat.OrdSecAir: cd = 0.5f; speaker = "副砲長"; return OrdSecAirL;
                case Chat.OrdSecAuto: cd = 0.5f; speaker = "副砲長"; return OrdSecAutoL;
                case Chat.HelmLeft: cd = 14f; speaker = "航海長"; return HelmLeftL;
                case Chat.HelmRight: cd = 14f; speaker = "航海長"; return HelmRightL;
                case Chat.BlueFlight: cd = 34f; speaker = Leader; return BlueFlightL;
                case Chat.WingJoin: cd = 20f; speaker = "零式二番機"; return WingJoinL;
                case Chat.WingCover: cd = 18f; speaker = "零式二番機"; return WingCoverL;
                case Chat.LayAuto: cd = 0.5f; speaker = "砲術長"; return LayAutoL;
                case Chat.LayOwn: cd = 0.5f; speaker = "砲術長"; return LayOwnL;
                case Chat.FightOn: cd = 0.5f; speaker = "砲術長"; return FightOnL;
                case Chat.FightOff: cd = 0.5f; speaker = "砲術長"; return FightOffL;
                case Chat.LayOn: cd = 4f; speaker = "砲術長"; return LayOnL;
                case Chat.FireAt: cd = 13f; speaker = "砲術長"; return FireAtL;
                case Chat.FireSan: cd = 13f; speaker = "砲術長"; return FireSanL;
            }
            return null;
        }

        static readonly string[] BlueLost = { "〈{0}〉、轟沈……！", "〈{0}〉の反応、消失しました！", "〈{0}〉がやられた！ 総員、仇を討て！",
            "〈{0}〉、応答なし……沈みました。", "味方の〈{0}〉が……爆沈です……！", "そんな……〈{0}〉が沈んでいく！", "無念です、〈{0}〉を失いました！", "〈{0}〉の明かりが消えた……敬礼！" };
        static readonly string[] RedSunk = { "敵艦〈{0}〉、撃沈！", "〈{0}〉轟沈を確認！", "〈{0}〉、火を噴いて沈んでいきます！",
            "やりました！ 敵艦〈{0}〉、沈みます！", "敵艦が減りました！ 〈{0}〉爆沈！", "見えますか、敵〈{0}〉の最期です！", "全艦へ、敵〈{0}〉は沈んだ！ 押せ！", "〈{0}〉が崩れていく……敵艦、撃沈！" };
        static readonly string[] RedSunkPlayer = { "司令の砲撃で〈{0}〉轟沈！", "〈大和〉の主砲が〈{0}〉を仕留めました！", "〈{0}〉撃沈、司令の戦果です！",
            "命中！ 〈{0}〉が沈みます、司令！", "本艦の一撃で〈{0}〉が沈んだ！", "司令、〈{0}〉を討ち取りました！", "主砲、〈{0}〉を貫通！ 撃沈です！", "狙いどおりです、司令！ 〈{0}〉撃破！" };
        static readonly string[] RedSunkAir = { "司令の零式が〈{0}〉を沈めました！ お見事です！", "〈{0}〉轟沈！ たった一機で仕留めたぞ！", "〈{0}〉撃沈、司令の戦果です！",
            "まさか、戦闘機で〈{0}〉を沈めるとは！", "司令機へ、〈{0}〉の撃沈を確認！", "〈{0}〉、沈没！ 司令、ご無事ですか！", "艦橋は大騒ぎです！ 〈{0}〉爆沈！", "〈{0}〉が爆発します！ 司令、離れて！" };
        static readonly string[] Bombers = { "敵雷撃機、〈大和〉に接近中！", "雷撃機の編隊、本艦に向かう！ 迎撃を！", "敵雷撃隊、突っ込んできます！",
            "対空戦闘用意！ 敵雷撃機、接近！", "狙いは本艦！ 雷撃機が来ます！", "魚雷を抱えた敵機、本艦へまっすぐ！", "近づけるな！ あれは雷撃機だ！", "迎撃機を回せ！ 〈大和〉が雷撃される！" };
        static readonly string[] LaunchF = { "零式隊、発艦！ 制宙権はいただく！", "零式隊、出るぞ！ 続け！",
            "全機上がれ！ 零式隊が道を開く！", "待ちくたびれたぞ！ 零式隊、発進！", "零式隊、出撃！ 母艦には触れさせん！", "行くぞ、零式隊の腕を見せてやれ！", "翼をそろえろ！ 零式隊、戦場へ向かう！" };
        static readonly string[] LaunchI = { "紫電隊、発艦。雷撃機は一機も通さん！", "紫電隊、迎撃に上がる！",
            "紫電隊、全機出る！ 魚雷は撃たせん！", "雷撃機は紫電隊が食い止める！ 発進！", "旗艦の盾になるぞ！ 紫電隊、続け！", "間に合わせる！ 紫電隊、全速！", "雷撃機狩りだ！ 紫電隊、上がれ！" };
        static readonly string[] LaunchB = { "天山隊、発艦！ 魚雷を叩き込んでやる！", "天山隊、雷撃に向かう！ 援護を頼む！",
            "天山隊、出撃！ でかい的を沈めてくる！", "魚雷よし、覚悟よし！ 天山隊、発進！", "敵艦の腹に風穴を開けるぞ、天山隊！", "天山隊より艦橋へ、吉報を待て！", "この魚雷、必ず届ける！ 天山隊、前へ！" };
        static readonly string[] Kill = { "撃墜確認、いい腕だ！", "敵機撃墜！ その調子です！", "一機撃墜！",
            "敵機爆発！ こちらでも見えました！", "きれいに決まった！ 一機撃破！", "敵機、宇宙のちりとなる！", "撃墜です！ 今のは完璧でした、司令！", "当たった！ 敵機、ばらばらです！" };
        static readonly string[] Streak = { "隊長機に続け！ 敵機が減っていくぞ！", "さすがは司令、撃墜王だ！",
            "また落とした！ これで何機目だ、司令！", "司令を見ろ！ あれが本物の操縦だ！", "俺の獲物まで取る気か、司令！", "負けていられん！ 司令に続いて落とせ！", "敵が司令を恐れているぞ！ 押し切れ！" };
        static readonly string[] ShieldDown = { "旗艦障壁、消失！ 装甲で耐えます！", "〈大和〉の障壁が落ちた！ 再生まで持ちこたえろ！",
            "障壁がもちません……消えました！", "障壁ゼロ！ 次は装甲に当たります！", "本艦、障壁なし！ 司令、回避を！", "障壁消滅！ 再展開を急がせます！", "守りが消えた！ 全員、衝撃に備えろ！" };
        static readonly string[] FlagHit = { "本艦に直撃！ 損害軽微！", "被弾！ 艦体に損傷！", "左舷に被弾、火災発生！ 消火急げ！",
            "うわっ……本艦、被弾しました！", "当てられた！ 各部、損害を知らせ！", "食らったが、まだ戦えます！", "敵弾を受けた！ 負傷者の確認を急げ！", "揺れます、つかまって！ ……被弾です！" };
        static readonly string[] TurretDown = { "敵砲塔、沈黙！", "敵の砲塔をひとつ潰した！",
            "敵砲塔に直撃！ 火力が落ちています！", "いいぞ、敵の砲がひとつ黙った！", "敵艦の砲塔、吹き飛びました！", "敵砲塔の破壊を確認！ 攻撃続行を！", "敵の牙を一本折った！ 砲塔、全損！" };
        static readonly string[] OwnTurret = { "砲塔をひとつやられた！", "砲塔損傷、射撃不能！" };
        static readonly string[] Salvo = { "全主砲、一斉射撃！ 撃てーっ！", "斉射！ 全砲門、撃てっ！",
            "全砲塔、息を合わせろ……放て！", "主砲全門、一度にたたき込め！", "耳をふさげ！ 全門斉射だ！", "出し惜しみなしだ、全門発射！", "これが〈大和〉の全力だ！ 受けてみろ！" };
        static readonly string[] Focus = { "目標指示、確認。全艦、火力を集中！", "目標了解。艦隊、砲撃を集中せよ！" };
        static readonly string[] Launch = { "零式、発艦を許可する。ご武運を、司令！", "カタパルト接続よし。発艦どうぞ！",
            "進路よし！ カタパルト、射出！", "管制より司令機、いつでも出られます！", "発艦準備完了。司令、暴れてきてください！", "零式、射出！ ちゃんと帰ってきてください！", "艦はお任せを。行ってらっしゃい、司令！" };
        static readonly string[] Dock = { "着艦を確認。艦橋へお戻りください、司令。", "お帰りなさい、司令。指揮を引き継ぎます。",
            "着艦完了！ ご無事で何よりです！", "司令機を収容！ 艦橋でお待ちしています！", "いい着艦でした。さあ、艦隊の指揮を！", "機体は整備班に任せて、艦橋へどうぞ！", "司令が戻られた！ 全艦に伝えろ！" };
        static readonly string[] Down = { "司令の機体が被弾！ 脱出を確認、回収します！", "零式、撃墜……！ 司令は無事です、艦橋へ転送！" };
        static readonly string[] Retreat = { "旗艦がやられた……全艦、撤退しろ！", "これ以上は無理だ、退け、退けーっ！",
            "我らの旗艦が沈んだだと……！ 引き揚げろ！", "退却だ！ 蒼星め、この借りは必ず返す！", "蒼星に負けただと？ ……全艦、反転しろ！", "もう指揮が執れん！ 蒼星に追いつかれるぞ！", "おのれ蒼星……！ 生き残った艦は下がれ！" };
        static readonly string[] Contact = { "敵艦、射程に入りました！ 砲撃開始！", "主砲射程内！ 照準よし、いつでも撃てます！" };
        static readonly string[] SubShieldL = { "〈{0}〉のシールド消失！ 全艦、今のうちに叩け！", "シールド発生装置を破壊！ 〈{0}〉は丸裸です！" };
        static readonly string[] SubBridgeL = { "〈{0}〉の艦橋に命中！ 敵の砲撃が乱れています！", "敵艦橋、沈黙！ 〈{0}〉は照準を失った！" };
        static readonly string[] SubEngineL = { "〈{0}〉、機関停止！ もう逃げられません！", "機関部を撃ち抜いた！ 〈{0}〉の足が止まった！" };
        static readonly string[] EnemyFlightL = { "新手の敵編隊、来ます！", "敵戦闘機隊、跳躍出現！ 迎え撃て！", "レーダーに新たな機影！ 敵機です！",
            "警戒！ 新たな敵編隊を捉えました！", "まだ来るのか！ 敵編隊、接近！", "敵の増援です！ 各機、気を抜くな！", "管制より全機、敵が増えた！ 備えろ！", "画面に敵影！ 編隊で向かってきます！" };
        static readonly string[] BlueFlightL = { "零式隊、援護に入る！", "増援だ、背中は任せろ！", "こちら零式隊、乱戦に加わる！",
            "間に合ったな！ 零式隊、突入する！", "苦しいか？ 零式隊が来たぞ！", "味方を囲ませるな！ 零式隊、かかれ！", "こちら隊長機、味方の穴を埋める！", "零式隊、到着だ！ まとめて相手になる！" };
        static readonly string[] WingJoinL = { "二番機、左につきます！", "お供します、司令！", "編隊に入ります。離れませんよ！",
            "二番機、合流！ どこまでもついていきます！", "司令、お待たせしました！ 二番機です！", "隣は任せてください！ 二番機、位置よし！", "司令と飛べるなんて光栄です！", "こちら二番機、司令の動きに合わせます！" };
        static readonly string[] WingCoverL = { "後ろの敵は、こちらで引き受ける！", "司令の後ろは取らせん！", "六時の敵機、もらった！",
            "二番機、割り込みます！ 司令は前だけを！", "しつこいやつめ、相手はこっちだ！", "追っ手は引きはがします！ 飛び続けて！", "司令、そのまま！ 後ろを片付けます！", "撃たせるもんか！ 司令から離れろ！" };
        static readonly string[] ShellSanL = { "三式弾、装填！ 対空戦闘用意！", "弾種、三式弾！ 信管調定よし！" };
        static readonly string[] ShellEnergyL = { "弾種転換、エネルギー弾！", "主砲、エネルギー弾に切り替え！ 充填始め！" };
        static readonly string[] OrdChargeL = { "突撃命令、了解！ 敵艦に肉薄する！", "〈{0}〉、突撃する！ 続けーっ！" };
        static readonly string[] OrdFreeL = { "了解、各個に敵を叩く！", "自由戦闘、了解。腕の見せどころだ！" };
        static readonly string[] OrdLineL = { "単縦陣、了解。旗艦の後ろにつく！", "〈{0}〉、旗艦に続航する！" };
        static readonly string[] OrdEscortL = { "輪形陣、了解。〈大和〉を守り抜く！", "〈{0}〉、護衛位置につきます！" };
        static readonly string[] OrdSecShipL = { "副砲、目標敵艦！ 撃ち方始め！", "副砲、対艦射撃に移行します！" };
        static readonly string[] OrdSecAirL = { "副砲、対空射撃用意！ 一機も近づけるな！", "副砲、目標敵機！ 信管短秒時！" };
        static readonly string[] OrdSecAutoL = { "副砲、各砲塔の判断で撃ちます！", "副砲、自由射撃、了解！" };
        static readonly string[] LayAutoL = { "照準、お任せください！ 目標を追尾します！", "自動照準、了解！ いつでも「撃て」のご命令を！" };
        static readonly string[] LayOwnL = { "照準を司令に渡します！", "手動照準に切り替え！ 司令、お願いします！" };
        static readonly string[] FightOnL = { "自動戦闘、了解！ 各砲、自由射撃！", "自動戦闘に入ります！ 撃ち方始め！" };
        static readonly string[] FightOffL = { "撃ち方待て！ ご命令を待ちます！", "自動戦闘、解除！ 次のご命令を！" };
        static readonly string[] LayOnL = { "目標変更、〈{0}〉！ 追尾よし！", "次の目標、〈{0}〉！",
            "〈{0}〉に照準合わせ！ ……よし！", "砲塔旋回！ 〈{0}〉を捉えろ！", "狙いを〈{0}〉へ移す！ 測距急げ！", "お次は〈{0}〉だ、砲身を向けろ！", "見えたぞ〈{0}〉！ 目を離すな！" };
        static readonly string[] FireAtL = { "〈{0}〉に撃ち方始め！", "撃ち方、始め！", "主砲、てーっ！",
            "司令の命令だ！ 〈{0}〉を撃て！", "了解！ 〈{0}〉へ砲撃開始！", "〈{0}〉に食らわせろ！ 撃ち込めっ！", "主砲発射！ 〈{0}〉を沈めろ！", "待っていました！ 目標〈{0}〉、発射！" };
        static readonly string[] FireSanL = { "敵編隊に三式弾、撃ち方始め！", "三式弾、てーっ！",
            "三式弾装填！ 群がる敵機を焼き払え！", "敵機をまとめて落とす！ 三式弾、撃て！", "散弾の雨だ、三式弾発射！", "固まっているぞ、三式弾をぶち込め！", "対空射撃！ 三式弾で壁を作れ！" };
        static readonly string[] HelmLeftL = { "取舵いっぱい！", "とーりかーじ！" };
        static readonly string[] HelmRightL = { "面舵いっぱい！", "おーもかーじ！" };
        static readonly string[] EnemyWave = { "第二次攻撃隊、発艦せよ！", "全機、蒼星の旗艦を狙え！",
            "休ませるな、次を出せ！ 蒼星を焼き尽くせ！", "蒼星の艦など鉄くずに変えてやれ！ 出撃！", "蒼星の連中を生かして帰すな！ 攻撃隊、出ろ！", "蒼星はまだ落ちんのか！ 次の隊を出せ！", "憎き蒼星に思い知らせろ！ 全機、行け！" };
    }
}
