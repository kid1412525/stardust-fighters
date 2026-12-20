# 星屑ファイターズ — STARDUST FIGHTERS

艦隊決戦と艦載機ドッグファイトを行き来する宇宙戦ゲーム（Unity 6 / URP / macOS）。
史実の艦型（大和型・高雄型・陽炎型 ／ ビスマルク型・ヒッパー型・フレッチャー型ほか）を宇宙艦に仕立てた
蒼星艦隊（自軍）と赫灼艦隊（敵軍）が、土星圏から海王星軌道の外まで全5作戦を戦います。

## ダウンロードして遊ぶ（ほかの PC から）

GitHub の **Releases** ページからお使いの OS 用の zip をダウンロードして展開します。

- **macOS**: `StardustFighters-macOS.zip` を展開して `StardustFighters.app` を開く。
  初回に「開発元を確認できません」と出たら、アプリを右クリック →「開く」。それでも開けない場合はターミナルで
  `xattr -cr StardustFighters.app` を実行してからもう一度開く。
- **Windows**（64bit）: `StardustFighters-Windows.zip` を展開して、フォルダ内の `StardustFighters.exe` を実行。
  （Windows 版は Mac 上でビルドしたもので、実機での動作確認はまだです。）
  「Windows によって PC が保護されました」と出たら「詳細情報」→「実行」。

## 遊び方

`Builds/StardustFighters.app` を開く。音を出したくないときは:

```sh
Builds/StardustFighters.app/Contents/MacOS/"Stardust Fighters" -mute
```

| 操作 | 艦橋（旗艦指揮） | 艦載機（自機） |
|---|---|---|
| マウス | 照準・視点 | 機首を向ける |
| 左クリック | 主砲射撃 | 機銃 |
| 右クリック | 集中目標の指示 | 誘導弾／対艦魚雷 |
| W / S | 速力 | 速力 |
| A / D | 旋回 | ロール |
| Space | 主砲斉射 | 回避機動 |
| Shift | — | ブースト |
| 1 / 2 / 3 | 戦闘機隊・迎撃機隊・雷撃機隊を発艦 | — |
| F | 自機で発艦 | 旗艦に近づいて着艦 |
| R | 目標切替 | 目標切替 |
| ホイール | ズーム | — |
| Esc | 一時停止 | 一時停止 |

- 旗艦〈大和〉が沈むと作戦失敗。敵の旗艦（または全艦）を沈めれば成功。
- 作戦に成功するたびに強化をひとつ選べる（艦隊強化／艦載機強化、以後ずっと有効）。
- 艦載機は撃墜されても、少し待てば旗艦から再出撃できる。

## ビルド

```sh
./build.sh          # → Builds/StardustFighters.app（macOS）
# Windows 版（Unity の Windows Build Support が必要）
/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath . \
  -buildTarget Win64 -executeMethod Star.EditorTools.Build.Windows -logFile Logs/build_win.log
```

Unity 6000.5.9f1。シーンは空で、`Assets/Scripts/Visual/Boot.cs` がすべてをコードから組み立てます。

## 構成

- `Assets/Scripts/Core` — 契約（`Contracts.cs`）と艦の配置データ（`Layouts.cs`、Blender から自動生成）
- `Assets/Scripts/Logic` — 戦闘・艦載機 AI・弾・作戦・入力・セーブ・音響・自動テスト
- `Assets/Scripts/Visual` — 描画（艦・エフェクト・カメラ・背景）
- `Assets/Scripts/UI` — HUD とメニュー（UI Toolkit）
- `Assets/Resources/Shaders` — 艦体・発光・星空・惑星・ビーム・粒子・障壁
- `Tools/blender` — 艦と機体のモデル生成（`ships.py` / `craft.py` → `Assets/Resources/Models/*.bytes`）
- `Tools/audio` — 効果音と BGM の合成
- `Tools/check` — Unity を起動しないコンパイル確認（`check.sh`）とヘッドレス戦闘シミュレーション

## 自動テスト

```sh
Builds/StardustFighters.app/Contents/MacOS/"Stardust Fighters" -autotest -mission 0 -mode both \
  -duration 100 -shotevery 6 -shotdir /tmp/shots -screen-fullscreen 0 -screen-width 1600 -screen-height 900
```

自動テストは既定で無音（`-sound` を付けたときだけ音が出ます）。`-mission -1 -screens` でメニュー画面を一巡します。

## フォント・ライセンス

Zen Kaku Gothic New、Rajdhani（いずれも SIL Open Font License、`Assets/Resources/Fonts` に同梱）。
艦のデザインは史実の艦型を下敷きにしたオリジナルで、既存の映像・ゲーム作品のデザインは使用していません。
