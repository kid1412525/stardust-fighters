# 星屑ファイターズ — STARDUST FIGHTERS

戦艦の艦橋で艦隊を指揮し、必要なら自分も零式に乗って飛び出す宇宙戦ゲーム（Unity 6 / URP / macOS・Windows）。
史実の艦型・機体（大和型・高雄型・陽炎型・零戦・震電 ／ ビスマルク型・ヒッパー型・フレッチャー型ほか）を下敷きにした
蒼星艦隊（自軍）と赫灼艦隊（敵軍）が、土星圏から海王星軌道の外まで全5作戦を戦います。

- **艦橋で指揮する** — 操舵員や砲術長の後ろに立ち、窓の外の戦いを見ながら主砲・副砲・艦載機・艦隊に命令を出します。
  中央の作戦盤には、戦場がそのまま立体の縮図で映ります。V で艦の外からの視点にも切り替えられます。
- **照準は任せても、自分でつけてもいい** — 自動照準なら砲術長が敵艦を狙い続け、司令は「撃て」と命じるだけ。G の「自動戦闘」では
  砲撃も操艦も艦に任せられます。手動照準に切り替えれば、自分で狙って撃てます。
- **主砲は二種類の弾** — 敵艦を撃ち抜くエネルギー弾と、敵機の群れの手前で開く三式弾を Q で切り替えます。
- **途切れない空中戦** — 味方機と敵機が入り乱れる中を飛び、敵艦の弱点（艦橋・シールド発生装置・機関部）を直接叩けます。
  三人称と操縦席視点は V で切り替えられます。
- **格納庫から飛び立ち、格納庫へ帰る** — 発艦も着艦も、整備員が働く〈大和〉の格納庫の中を実際に通ります。

## ダウンロードして遊ぶ（ほかの PC から）

GitHub の **Releases** ページからお使いの OS 用の zip をダウンロードして展開します。

- **macOS**: `StardustFighters-macOS.zip` を展開して `StardustFighters.app` を開く。
  初回に「開発元を確認できません」と出たら、アプリを右クリック →「開く」。それでも開けない場合はターミナルで
  `xattr -cr StardustFighters.app` を実行してからもう一度開く。
- **Windows**（64bit）: `StardustFighters-Windows.zip` を展開して、フォルダ内の `StardustFighters.exe` を実行。
  （Windows 版は Mac 上でビルドしたもので、実機での動作確認はまだです。）
  「Windows によって PC が保護されました」と出たら「詳細情報」→「実行」。

## 操作

| 操作 | 艦橋（旗艦の指揮） | 零式（自機） |
|---|---|---|
| マウス | 照準・見回す | 機首を向ける |
| 左クリック | 「撃て」の命令（押し続けると撃ち続ける） ／ 手動照準中: 主砲を撃つ | 機銃 |
| T | 照準 自動 ⇄ 手動 | — |
| G | 自動戦闘を命じる ／ やめさせる | — |
| 右クリック | 短く: 見ている艦への集中攻撃を艦隊に指示 ／ 長押し: 望遠照準（ホイールで倍率） | 誘導弾・対艦魚雷 |
| Space | 全主砲で一斉射撃 | 回避機動 |
| Q | エネルギー弾 ⇄ 三式弾 | — |
| E（長押し） | 艦隊への命令の輪。マウスで選んで離すと決定（1〜8 の数字キーでも選べる）、中央に戻して離すか右クリックで取消 | — |
| 1 / 2 / 3 | 戦闘機隊・迎撃機隊・雷撃機隊を発艦 | — |
| W / S | 速力の指示 | 全速 ／ 減速して急旋回 |
| A / D | 旋回 | ロール |
| Shift | — | ブースト |
| F | 零式で発艦 | 旗艦に近づいて着艦 |
| R | 目標切替 | 目標切替 |
| V | 艦橋 ⇄ 艦外 | 機体後方 ⇄ 操縦席 |
| ホイール | 艦外の視点: 距離（近・中・遠） ／ 望遠照準中: 倍率 | — |
| Esc | 一時停止 | 一時停止 |

ゲームパッドにも対応しています。割り当ては、タイトル画面と一時停止画面の「操作方法」に載せてあります。
戦闘中のボタン表示は、キーボード・マウスとゲームパッドのうち、最後に触ったほうの名前に自動で切り替わります。

### 二つの撃ち方

- **自動照準**（はじめの設定） — 砲術長が主砲を敵艦に向け続けます。司令は周りを見回しながら、左クリックで「撃て」と命じます。
  一度の命令で、射界にある主砲が一発ずつ撃ちます。別の敵艦を見て左クリックすると、目標がその艦に移ります。
  三式弾のときは、いちばん密集した敵機の群れを追います。
  - **自動戦闘**（G） — 命令を待たずに撃ち続け、沈めたら次の敵艦を自分で選びます。操艦と艦載機の発艦も艦が行います。
    その間も命令はいつでも出せます。W/A/S/D に触れると操艦は司令の手に移り、離して 5 秒たつと艦に戻ります。
- **手動照準**（T で切替） — 視界の中央の照準を自分で合わせて撃ちます。弱点を選んで狙いたいときに。

### 照準の見かた

- **主砲**（艦橋・艦外・望遠） — 輪を作る 5 つの弧が主砲 5 基で、装填が進むと伸びます。全門そろうと輪がひとつ広がって消えます。
  輪は、自動照準では狙っている敵艦の上に、手動照準では視界の中央に出ます。敵艦が視界の外にいるときは、いる側の画面の端で待ちます。
  主砲が敵艦を捉えると輪が締まり、その艦の縁が光るので、煙や爆発の中でも見失いません。遠い艦は右クリックの長押しで拡大して見られます。
- **機銃** — 白い輪は機首を向ける先、十字は弾の出る先。敵機の少し先に出る丸に十字を重ねて撃つと当たります（当たる向きになると色が変わります）。
- 照準の大きさ（3 段階）と色（5 色）は、設定画面で見本を見ながら選べます。

- 旗艦〈大和〉が沈むと作戦失敗。画面の上の「目標」に出ている敵艦（金色の「撃沈目標」の印がつく艦）を沈めれば成功。
- 敵艦のシールド発生装置を壊すとシールドが消え、艦隊の主砲が直撃します。艦橋を壊すと敵の砲撃が乱れ、機関部を壊すと足が止まります。
- 第四作戦までは、成功するたびに強化をひとつ選べます（以後ずっと有効）。零式は撃墜されても、少し待てば再出撃できます。
- 画質・フレーム上限（既定 60）・視点の初期値・主砲の照準（自動／手動）・照準の見た目・音量は設定画面で変えられます。描画が追いつかないときは、解像度が自動で少し下がります。

音を出したくないときは:

```sh
Builds/StardustFighters.app/Contents/MacOS/"Stardust Fighters" -mute
```

## ビルド

```sh
./build.sh          # → Builds/StardustFighters.app（macOS）。LOW=1 を付けると PC を使いながらでも重くなりにくい
# Windows 版（Unity の Windows Build Support が必要）
/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath . \
  -buildTarget Win64 -executeMethod Star.EditorTools.Build.Windows -logFile Logs/build_win.log
```

Unity 6000.5.9f1。シーンは空で、`Assets/Scripts/Visual/Boot.cs` がすべてをコードから組み立てます。

## 構成

- `Assets/Scripts/Core` — 契約（`Contracts.cs`）、艦の配置データ（`Layouts.cs`、Blender から自動生成）、敵艦の弱点（`WeakPoints.cs`）
- `Assets/Scripts/Logic` — 戦闘・艦載機 AI・弾・作戦・入力・セーブ・音響・自動テスト
- `Assets/Scripts/Visual` — 描画（艦・エフェクト・カメラ・背景）、艦橋（`Bridge.cs`）、操縦席（`Cockpit.cs`）、格納庫（`LaunchBay.cs`）、撃沈時の望遠映像（`KillCam.cs`）
- `Assets/Scripts/UI` — HUD とメニュー（UI Toolkit）。照準は `UiSight.cs`、敵艦の縁取りは `Visual/Silhouette.cs`
- `Assets/Resources/Shaders` — 艦体・発光・星空・惑星・弾・粒子・障壁・立体映像
- `Tools/blender` — モデル生成（艦 `ships.py`、艦尾と推進器 `stern.py`、艤装 `fitout.py`、艦尾の艦名 `names.py`、艦載機 `craft.py`、残骸 `wreck.py`、塗装 `livery.py`、艦橋 `bridge.py`、乗員 `crew.py`、操縦席 `cockpit.py`、格納庫 `launchbay.py`）
- `Tools/vfx` — 爆発・炎・煙の連番画像。気体の流れを GPU で計算し（`blast.py`、Apple シリコンと mlx が必要）、ゲーム用の画像にまとめます（`pack.py`）
- `Tools/damage` — 被弾の跡。裂けてめくれた装甲・焼けた縁・内側の肋材と火を立体で計算して画像にする `breach.py` と、焼けた塗装の `scorch.py`
- `Tools/rocks` — 小惑星の形と表面の計算（`rocks.py`）
- `Tools/space` — 天の川の画像から星を取り除く `starless.py`、海王星の色を最近の観測に合わせる `neptune.py`
- `Tools/ui` — ロゴ（`logo.py`）とアプリのアイコン（`icon.py`）
- `Tools/audio` — 効果音と BGM の合成
- `Tools/check` — Unity を起動しないコンパイル確認（`check.sh`）とヘッドレス戦闘シミュレーション

## 自動テスト

```sh
Builds/StardustFighters.app/Contents/MacOS/"Stardust Fighters" -autotest -mission 0 -mode both \
  -duration 100 -shotevery 6 -shotdir /tmp/shots -screen-fullscreen 0 -screen-width 1600 -screen-height 900
```

自動テストは既定で無音（`-sound` を付けたときだけ音が出ます）。`-mission -1 -screens` でメニュー画面を一巡します。
`-mission -1 -hands -duration 900` は、仮想のマウス・キーボード・ゲームパッドをつないで人と同じ手順で一通り操作し、1 手ごとに結果を確かめます（`Hands.cs`。ログの `[Hands]` に成否が出ます）。
ほかのオプションは `Assets/Scripts/Logic/AutoTest.cs` の先頭にあります。

敵艦や艦外から見える格納庫の入口には、ゲーム内で撮った格納庫の絵（`Assets/Resources/Space/Hall.png`）を使っています。
格納庫のモデルを変えたら `-mission 0 -mode fighter -god -land 10 -view 0 -hallshot <出力先.png>` で撮り直してください。

## 使わせていただいた素材

- 惑星の地図（木星・土星とその環・火星・海王星・月・準惑星）: [Solar System Scope](https://www.solarsystemscope.com/textures/) — [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)（大きさと圧縮を変更し、ゲーム内で明るさ・彩度を調整。海王星は色を描き直し、薄い雲を加えています）
- 天の川の全天画像: NASA/Goddard Space Flight Center Scientific Visualization Studio, *Deep Star Maps 2020*（Gaia DR2: ESA/Gaia/DPAC）。個々の星を取り除いて使用
- 乗員と整備員の人体・肌・目・眉・制服・作業服・靴: [MakeHuman](https://static.makehumancommunity.org/) コミュニティの素材（CC0）。制帽・記章・小物・姿勢は自作
- 塗装の剥げと金属の質感: [ambientCG](https://ambientcg.com/) PaintedMetal001 / PaintedMetal004 / Metal038（CC0）
- 書体: Zen Kaku Gothic New、Rajdhani（SIL Open Font License、`Assets/Resources/Fonts` に同梱）。ロゴの文字は M PLUS 1p Black と Rajdhani（同ライセンス）をもとに作成

艦と機体のデザインは史実の艦型・機体を下敷きにしたオリジナルで、既存の映像・ゲーム作品のデザインは使用していません。
