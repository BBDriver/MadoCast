# MadoCast 引き継ぎと作業指示

最終更新: 2026-12-07（claude.ai のプロジェクトチャットから VS Code のエージェントへ引き継ぎ）

このファイルは、VS Code で動く Claude（あなた）への作業指示書。上から順に進め、終わった項目はチェックを入れてこのファイルを更新すること。判断に迷ったら、勝手に決めずにユーザーに聞く。

## 0. いまの状況

| 工程 | 成果物 | 状況 |
| --- | --- | --- |
| 要件定義 | MadoCast 要件定義書（claude.ai。リポジトリには無い） | 完了 |
| 外部設計 | `docs/design/external-design.md` | 完了（録画を「接続ごと録画」に修正済み） |
| 内部設計 | `docs/design/internal-design.md` | 完了。製造前の検証の結果も反映済み（2026-12-07。原本への反映は統括の Claude） |
| 製造前の検証 | `spike/` | 完了（2026-12-07） |
| 製造・単体テスト | `src/`、`tests/`、`engine/`、`installer/` | **ここから** |
| テスト | 自分の PC → 友達の PC | 未着手 |

### 設計書について

- `docs/design/*.md` は claude.ai の Claude Docs（原本）を 2026-12-07 に Markdown に写したもの。**今後はリポジトリの Markdown を正本として更新する**
- 図（構成図、状態遷移図、画面図、アイコン案）は写せていない。図の場所には「図: …（図は Claude Docs 版を参照）」とある。図が必要になったらユーザーに原本を見てもらうか、Mermaid で起こし直す
  - 外部設計書（原本）: https://claude.ai/artifact/MbpWXyirxMpg27ZSbFWGrz
  - 内部設計書（原本）: https://claude.ai/artifact/Gt17gv7XNrd91W8Ju9BQ6y

### 経緯で知っておくこと

- 試作版（旧名 PocketMirror）は各 PC で MSYS2 から UxPlay をビルドする方式で約 3GB あった。ユーザーの PC からは削除済み、友達の PC にはまだ残っている
- UxPlay 1.74 は公式で「試験版」扱い。Bonjour 不要（内蔵 mDNS）なのでこれを使うが、コミット番号で固定する
- UxPlay の `-mp4` は接続単位でしか録画できないため、外部設計の録画を「接続ごと録画」に変えた
- `.github/` は claude.ai 側のリモート操作では書き込めなかったので、検証用ワークフローを `spike/spike-engine.yml` に置いていた（1-1 で `.github/workflows/` に移し済み）

---

## フェーズ 1: 製造前の検証（スパイク）

目的は、内部設計書 12 章「製造前の検証」の 7 項目を確かめて、設計書の「検証で確定」の箇所を埋めること。実機（iPhone と Windows）での操作はユーザーにしかできない。あなたは準備・手順の案内・ログの分析・設計書への反映を担当する。

手順の詳細は `spike/README.md`。

### 1-1. 準備

- [x] `spike/spike-engine.yml` を `.github/workflows/spike-engine.yml` に移す（`git mv`）
  - 2026-12-07: 既に同一内容のファイルが `.github/workflows/` に置かれていた（どちらも未追跡）ので、`spike/spike-engine.yml` を削除した
- [x] `spike/README.md` の「1. 検証用 engine を作る」の手順 1（手作業で移す説明）を、移し終えた前提の文に直す
- [x] `README.md` が変更扱いになっている理由を確かめる（改行コードの違いだけなら元に戻す）
  - 2026-12-07: 改行コードではなく、古い版の `spike/README.md` の内容で上書きされていた。ユーザーの了承を得てコミット済みの版に戻した
- [x] ここまでをコミットし、push してよいかユーザーに聞く（2026-12-07 push 済み）

### 1-2. 検証用 engine のビルド（GitHub Actions）

- [x] ユーザーに Actions の `spike-engine` を実行してもらう（`uxplay_ref` は `master`）
  - 2026-12-07: `spike-engine #1`（ワークフロー 5c93881）が 1 回で成功。所要 5 分 12 秒
- [x] 失敗したらログをもらって `spike-engine.yml` / `spike/collect-engine.sh` を直す。よくありそうな原因: MSYS2 のパッケージ名、cmake の引数、`ldd` の出力の形
  - 失敗しなかったので修正なし
- [x] 成功したら、UxPlay のコミット番号（ログの「Fetch UxPlay」、成果物の `uxplay-commit.txt`）を `engine/uxplay.version` に書いてコミットする
  - `dcbeb072d537521037d9a3f99e9ce00cf0a93b71`。検証用 engine（全プラグイン入り）は全 453 ファイル、合計 242,945,119 バイト（約 232MiB。`bin/` 208 ファイル・約 208MiB、`lib/` 約 26MiB）。絞り込みは 1-4 の項目 7 で行う

### 1-3. PC での検証（ユーザーが実行）

- [x] ユーザーに `spike/README.md` の 2〜3 章を案内する（成果物を `spike/pc/engine` に展開 → ファイアウォール登録 → 前提確認 → シナリオ S1〜S5 → 集計）
  - 2026-12-07 実施。この PC には Bonjour サービスが入っていたため、検証中は止めてもらった（終わったら `Start-Service "Bonjour Service"` で戻す）
- [x] スクリプトがエラーになったら直す。`.ps1` は claude.ai 側で実行確認できていない（PowerShell が無かった）ので、最初のエラーは想定内
  - `.ps1` のエラーは無し。S4 で録画が見つからなかった（`-mp4` の絶対パスが UxPlay 内で崩れる）ので `Start-Spike.ps1` を相対名に直し、S4 を再実行して確認済み

### 1-4. 結果の分析と反映

`spike/pc/work/` のログ（`logs/*-events.log`、`logs/*-uxplay.log`、`runtime-files.txt`、`spike-summary.txt`）を読んで、7 項目を判定する。

| # | 検証項目 | 判定の材料 | 反映先 |
| --- | --- | --- | --- |
| 1 | Bonjour なしで iOS 27 から見え、`-p 38700` でつながる | S1 の events.log の「接続 検知」 | 内部設計 4 章。NG なら設計を見直す（ユーザーと相談） |
| 2 | 接続・切断が TCP 接続表で判定できる | S1 の接続・切断の時刻と、ユーザーの操作の一致 | 内部設計 4 章「状態の判定」 |
| 3 | エラー時の出力文言 | 各 uxplay.log | `engine/messages.json` を新規作成 |
| 4 | パイプ越しで出力がすぐ届くか | events.log 末尾の「判定」 | 届かなければ `engine/patches/0001-unbuffered-stdout.patch` を作る |
| 5 | Ctrl+C で止めて mp4 が壊れないか | S4 の「moov=True」 | 内部設計 4 章「止め方」 |
| 6 | S-04 を × で閉じたときの動き | S5 の events.log | 内部設計 4 章「S-04 を × で閉じたとき」を、実際の動きの 1 つに絞る |
| 7 | DLL の実測と合計容量 | `runtime-files.txt`、`spike-summary.txt` | `engine/runtime-files.txt` に置き、内部設計 9 章の容量表を実測値で埋める |

- [x] 7 項目を判定し、内部設計書 12 章のチェックを更新する
  - 2026-12-07。`engine/messages.json` と `engine/runtime-files.txt` を作成。リポジトリの内部設計書を更新し、原本（Claude Docs）は統括の Claude が反映する
- [x] 容量が 200MB を超えたら、内部設計 9 章の対策 1〜3 から選ぶ案をユーザーに出す（対策 3 は作業が大きいので必ず相談）
  - 179.8MB で超えていないので対策なし
- [x] 画質の感想（遅延、カクつき、音ズレ、H.265）をユーザーに聞いて、内部設計書に一言残す
  - 遅延・カクつき・音ズレは問題なし。H.265 は 1080p 指定では H.264 で届いたが、機種差の可能性があるため C-06 は残す（ユーザー判断）
- [x] 検証後の片付け（`Remove-SpikeFirewall.ps1`）をユーザーに案内する
  - 2026-12-07 完了（ファイアウォールのルール削除、Bonjour サービスを戻した）。フェーズ 1 完了

**完了の条件**: 7 項目すべてに結果があり、設計書が更新済みで、容量の見通しが 300MB 以内。

---

## フェーズ 2: 製造・単体テスト

内部設計書 11 章のリポジトリ構成、12 章の進め方の順で作る。各ステップの終わりにビルドと単体テストが通ること。

### 2-1. ビルド基盤

- [x] `src/MadoCast/MadoCast.csproj`（SDK 形式、`net481`、`UseWPF`、`Microsoft.NETFramework.ReferenceAssemblies`）と空の `App.xaml` で起動するところまで
  - 2026-12-07。`app.manifest`（asInvoker、PerMonitorV2）と仮の `Views/MainWindow.xaml`（360×480）も入れた。ローカルで起動・終了を確認。出力は `MadoCast.exe` と `.config` の 2 ファイル
- [x] `tests/MadoCast.Tests`（MSTest、`net481`）
  - `MadoCast.sln` にまとめた。`dotnet test MadoCast.sln` で 1 件合格（ビルド確認用）
- [x] `.github/workflows/build.yml`（内部設計 9 章の手順 1〜8。engine は `engine/runtime-files.txt` で絞る。一覧の漏れ検査、300MB 超えで失敗、`manifest.json` 生成）
  - 2026-12-07 作成。手順 1〜7 まで（手順 8 のインストーラー・zip・Releases は 2-5 で足す）。engine の収集と漏れ検査は `engine/collect-engine.sh`
  - 1 回目は漏れ検査が `vulkan-1.dll` を検出して失敗（GPU ドライバーの物が System32 から読まれていたため実測一覧に無かった）。一覧に足して 2 回目で成功（45dc7b0）。成果物 `madocast-dist` は zip で約 71MB、200MB の警告なし
- [x] `engine/uxplayrc`（空ファイル）

### 2-2. 受信の制御（内部設計 4・5 章）

- [x] `EngineArguments`（設定 → 引数。単体テストで 9 項目の組み合わせを網羅）
  - 2026-12-07。`AppSettings`（9 項目のモデル）と `CommandLine`（Windows のコマンドラインにくくる）も作成。UxPlay の受け取り方に合わせ、外部設計 6 章の C-01（先頭ハイフン不可）と C-03（0001〜9999）を直した（ユーザー了承済み）
- [x] `EngineProcess`（起動・環境変数・出力の読み取り・Ctrl+C での停止・5 秒で強制終了）
  - 2026-12-07。`EnginePaths`（パスと環境変数）、`IEngineProcess`（ReceiverController のテストで差し替える口）も作成。ping・PowerShell を使った結合テストと、本物の uxplay.exe で待ち受け → Ctrl+C で終了コード 0 を確認（`MADOCAST_ENGINE_DIR` を指定したときだけ動く。CI では集めた engine で流す）。CI でこのテストが、実測一覧に `libgstautodetect.dll` が無く uxplay.exe が起動しないことを見つけたので一覧に足した
- [x] `ConnectionMonitor`（`GetExtendedTcpTable` で待ち受け・接続・切断）
  - 2026-12-07。`IpHelperTables`（OS の TCP・UDP 表を読む）、`ConnectionTracker`（判定。時刻を渡す純粋なクラス）、`PortChecker`（起動前のポート点検。M-E02 と D-06 で使う）に分けた。本物の uxplay.exe でも接続表から待ち受けを判定できることを確認
- [x] `ReceiverController`（5 章の遷移表の全行を単体テスト。OS 部分はインターフェースで差し替え）
  - 2026-12-07。遷移表 9 行と「自動」の切替え、表にない組み合わせの無視を 60 件ほどで確認（わざと壊すとテストが落ちることも確認）。部品の口は `ReceiverPorts.cs`
  - 製造時に変えた設計: 「毎回ランダム」の PIN は MadoCast が決めて `-pin nnnn` で渡す（受信待ちの間に表示するため）。内部設計 5 章に表の補足を追記。外部設計 S-04 の × の動きを検証結果で確定
  - アプリ側の実装（2-3 で作成済み）: `INetworkStatus`（Network List Manager）、`IGraphicsSupport`（D3D12CreateDevice）、`IUserPrompts`（M-W01〜03 のダイアログ）、`IUiScheduler`（Dispatcher）。2-3 の画面と一緒に作る
- [x] `RecordingManager`（作業フォルダの `rec.*.mp4` → `MadoCast_年月日_時分秒.mp4` に付け替えて保存先へ）
  - 2026-12-07。同じ秒の名前の重複、書き込み中のファイル、保存先に書けないとき、前回の残りの救出を内部設計 12 章に追記した
- [x] 出力の分類（`engine/messages.json`）
  - 2026-12-07。`OutputClassifier`。テストはリポジトリの `engine/messages.json` を読み、製造前の検証で実際に出た行で確かめる（「映像ウィンドウを閉じた」が映像エラーより先に当たること）。知らない `kind` や項目は無視して読めるようにした

### 2-3. 画面（外部設計 3・5 章）

- [x] テーマ（ライト/ダーク追従、アクセント #2F5BD3、角丸 4px、余白 8px 刻み、フォント）
  - 2026-12-07。`Themes/Light.xaml`・`Dark.xaml`・`Styles.xaml` と `Views/Theme.cs`（レジストリと `UserPreferenceChanged`、タイトルバーは DWM）。ダークでの表示は実機で確認。ライトは未確認
- [x] S-01 メイン画面（360×480、状態ごとの表示、「録画する」スイッチ、PIN 表示）
  - 2026-12-07。`MainViewModel` は ReceiverController の表示に直すだけ。状態ごとの表、PIN、録画の経過時間、お知らせ 5 秒、受信を続けたままの M-E05 を単体テスト（ReceiverRig の偽物で本物の ReceiverController を動かす）。わざと壊すとテストが落ちることも確認
  - 実機（検証用 engine）で 停止中 → 準備中（初回約 15 秒）→ 受信待ち →「録画する」で `-mp4 rec` 付きに起動し直し → 停止 → × で uxplay.exe も終わる、engine が無いと M-E01 と「診断する」、を確認
  - 2-2 で残したアプリ側の口を作った: `NetworkProbe`（D-01・D-02 と同じ判定。Network List Manager は COM の遅延バインディング）、`GraphicsSupport`（D3D12CreateDevice）、`DialogPrompts` + `MessageDialog`（M-W01〜03）、`DispatcherScheduler`
  - 画面図（ユーザーにもらった外部設計書の PDF）に合わせて直した: 受信名・PIN は区切り線のある行で値を右寄せ、PIN を大きく出す間は「PIN（iPhone に入力）」、6 は同じ幅のボタン 3 つ（○ 録画する／接続診断／⚙ 設定）。「録画する」はオンで赤の ● と藍の枠
  - 決めた細部（外部設計に無い表示）: PIN が有効で受信待ち以外のときは小さく「受信待ちの間に表示します」、録画の経過時間はバッジに「録画中 00:12:34」、案内文の受信名は開始時の名前
  - 気づいたこと: 「毎回ランダム」で受信待ち中に「録画する」を切り替えると、起動し直すので PIN も変わる（表示は追従する）
  - 2-4 に回したもの: 前回の位置の記憶（SettingsStore）、ログ（今は Trace に出すだけ）
- [x] S-02 設定画面（9 項目、入力チェック、M-W05）
  - 2026-12-07。`SettingsViewModel`（開いたときの写しを編集し、保存で返す）、入力チェックは `Services/SettingsRules`（2-4 の SettingsStore でも使う）。保存先は Windows 標準の「フォルダーの選択」（`Interop/FolderPicker`、COM の FileOpenDialog）
  - 実機で、誤りの理由の赤字と保存ボタンの無効化、× と「キャンセル」での M-W05、保存で S-01 の受信名が変わること、フォルダ選択が開くことを確認。受信中に保存したときの M-I03 は単体テストで確認
  - 選択肢はコンボボックスではなくラジオボタンで並べた（2〜3 択なので一目で分かり、ダークに合わせやすい）。項目が画面に収まらないので縦スクロール（スクロールバーもテーマに合わせた）
  - 保存しても今は settings.json に書かない（2-4 の SettingsStore で書く）→ 2-4 で書くようにした
- [x] S-03 接続診断画面（D-01〜D-08、結果のコピー）
  - 2026-12-07。点検は `Services/Diagnostics/`（`Checks.cs` に D-01〜D-08、`DiagnosticsRunner` が上から順に 1 項目 3 秒で打ち切り、例外や時間切れは「注意（確認できませんでした）」）。D-03 は COM `HNetCfg.FwPolicy2`（`Interop/Firewall.cs`、遅延バインディング）、D-05 は一時ポートからの mDNS 問い合わせ（レガシーユニキャスト。`MdnsQuery`）
  - 実機（検証用 engine で受信中）で 8 項目が通ることを確認。D-05 は uxplay.exe から受信名が返って OK。D-03 は bin\Debug の uxplay.exe に許可ルールが無いので NG（正しい。ルールはプログラムのパスで判定するため、インストール後に OK になるはず → 3 章のテストで確認）
  - 「結果をコピー」は内部設計 7 章の形どおり（単体テストと実機のクリップボードで確認）。NG の行は最初から開き、注意の行は押すと開く
  - 設計を変えた: D-06 から UDP 5353 を外した（Windows の DNS クライアントなどが常に使っているため。内部設計 7 章に理由を残した）
- [x] メッセージ 14 件（外部設計 8 章の文言どおり）
  - 2026-12-07。文言は `Resources/MessageTexts.cs` に 14 件そろえた（単体テストで件数を確認）。M-E06・M-W04・M-W05・M-I03 の表示は S-02・2-4 と一緒に
  - 2-4 で M-E06（案内文の場所に出し、「開始」で消える）と M-W04 を表示して 14 件そろった
- [x] アイコン（案 3「窓枠の M」。原本の図をユーザーに確認してから SVG と .ico を作る）
  - 2026-12-07。ユーザーにもらった PDF の図に合わせた。形の正本は `assets/make-icon.ps1` の数値で、`icon.svg`（32 px 以上）・`icon-small.svg`（16・24 px。タイルを省き窓枠を太くし、M との間を 1 px 空ける）・`MadoCast.ico`（16/24/32/48/256、PNG 形式）を書き出す。M は書体に頼らず多角形
  - .ico はビルドの入力なのでコミットする（ビルド成果物ではない）。形を変えるときはスクリプトを直して書き出し直す
  - 図の案 3 の藍の太枠は「採用」の印と読み、タイルの縁は薄い藍にした
  - exe（ApplicationIcon）と S-01〜S-03・ダイアログのタイトルバーに付けた。インストーラーのバナーは 2-5 で

### 2-4. 周辺

- [x] `SettingsStore`（壊れたファイル、型違い、未知の項目の単体テスト）
  - 2026-12-07。項目ごとに直すため、型付きの逆シリアル化ではなく `JsonReaderWriterFactory` で JSON を XML として読む（標準のみ）。メモ帳で付いた BOM も読む。保存先が見つからない項目は初期値に戻す（書けるかは録画時に M-E05）
  - 保存するのは設定画面の「保存」と終了時（位置も一緒に）。前回の位置は `Services/WindowPlacement`（純粋な判定）と `Interop/User32`
  - 実機で: 位置を動かして閉じる → 次の起動で同じ位置、画面外の位置 → 主ディスプレイの中央、壊れたファイル → .bak に退避して M-E06、設定画面の保存 → settings.json、を確認
- [x] `AppLog`（10 回分保持、10MB 上限、固定 PIN を伏せる）
  - 2026-12-07。先頭に版数・UxPlay（manifest.json の uxplayCommit）・Windows ビルド・GPU 名（`EnumDisplayDevices`）・設定（固定 PIN は ****）。部品は `Action<category, text>` で書くので、WARN/ERROR は文の決まった言い方（「〜なかった」「例外」など）で分ける（`AppLog.LevelFor`、単体テストあり）
  - 起動時刻が同じ秒なら同じファイルに追記する。書けないときは黙って書かない（アプリは止めない）
- [x] `SingleInstance`（M-W04）
  - 2026-12-07。2 つ目は、知らせる → M-W04 →「開いている画面を表示」でもう一度知らせて終了（ダイアログの裏に回った 1 つ目を前に出し直す）。前面に出す権利は `AllowSetForegroundWindow` で譲る
  - 実機で、1 つ目を最小化しておいて 2 つ目を起動 → 1 つ目が元のサイズで前面に出て、2 つ目は終わる、を確認
- [x] `AwesomeEffect`（キー判定と `AwesomePalette.At` の単体テスト。明暗の切替え 3 回/秒以下）
  - 2026-12-07。キー判定と色は `Services/AwesomeEffect.cs`（純粋）、画面側は `Views/AwesomeTitleBar.cs`。対象は S-01〜S-03 で、確認ダイアログは含めない。Shift などの修飾キーだけの押下は数えない（大文字でも打てるように）
  - 明暗は 1/3 秒ずつ（切替えはどの 1 秒でも 3 回以下。1ms 刻みで 5 秒見る単体テスト）
  - 実機で、メイン画面で「awesome」→ 虹色に光り文字色も明暗で白黒が替わる、「AWESOME」で標準に戻る、設定画面の受信名の欄で打っても光らない、を確認
  - 内部設計 8 章の「（3Hz の矩形波）」は切替え 6 回/秒と読めて N-13 と食い違うため、ユーザーの了承を得て「明・暗それぞれ 1/3 秒」に直した（2026-12-07）

### 2-5. 配布

- [x] `installer/MadoCast.iss`（内部設計 10 章）
  - 2026-12-07 作成。ローカルに Inno Setup が無いので、ビルドは build.yml（choco で入れる）で確かめた（run 47735608104 で成功、成果物 madocast-release 約 120MB = インストーラー + zip）。動きはフェーズ 3 の A・H で確かめる
  - ページは 4 つ（ようこそ・ライセンス・インストール先・完了）。「デスクトップにアイコンを作る」は追加タスクのページを増やさないよう、インストール先のページに [Code] でチェックボックスを置いた。文言は外部設計 S-05 のとおり（[Messages]）
  - 完了画面の起動は `runasoriginaluser`（管理者のまま MadoCast を起動しない）。上書き時は `{app}\engine` を消してから入れる（前の版だけのファイルを残さない）
  - バナー画像は `assets/make-icon.ps1` が `assets/installer/*.bmp`（100%・200%）に書き出す。.ico と同じくビルドの入力なのでコミットする
- [x] zip 版、`.github/workflows/release.yml`（`v*` タグで Releases に公開）
  - 2026-12-07 作成。build.yml の手順 8 でインストーラーと zip を作り、成果物 `madocast-release` に置く。release.yml は build.yml を呼び、タグと版数を確かめて Releases に**下書き**で載せる（内部設計 10 章に追記）。zip 版は CI で作れた。release.yml はタグを打つまで動かないので未確認 → **初めてタグを打ったときにチェック**。タグを打つのはテスト（フェーズ 3）のあと、ユーザーに確認してから
  - 2026-12-07 v1.0.0 のタグ（コミット 2db0bf2）で release.yml（run 47755445006）が成功（ユーザー確認）。下書きの中身（2 ファイルと説明文）はユーザーが Releases の画面で確かめてから公開する
- [x] `LICENSE`（GPL-3.0）、`THIRD-PARTY-NOTICES.md`、友達向けの `README.md`
  - 2026-12-07 作成。LICENSE は gnu.org の本文そのまま。THIRD-PARTY-NOTICES.md はリポジトリには概要を置き、同梱した MSYS2 パッケージの名前・版・ライセンスはビルドごとに `engine/list-packages.sh` が配布物の方に書き足す。CI の手順は成功したが、ログはサインインしないと読めないため、表の中身はシステムテスト A-07b で確かめる
  - README は友達向け（入れ方 2 通り、SmartScreen、使い方、録画、つながらないとき、消し方、他アカウントの AppData が残る制限）と、末尾に開発する人向けの短い節

### 単体テストの記録

- [x] HIPACE の成果物として、`docs/test/unit-test.md` に「対象・観点・件数・結果」を表でまとめる（テストコードから拾える範囲でよい）
  - 2026-12-07。349 件（合格 348、スキップ 1 は CI で流す RealEngineTests）。件数は trx から部品ごとに数えた。実機で確かめたことも補足に書いた

---

## フェーズ 3: テスト

観点は claude.ai のプロジェクトのプラン（配布版プラン 5 章）と同じ。テスト仕様書を `docs/test/system-test.md` に起こしてから、ユーザーに実機で流してもらう。

- [x] 自分の PC: インストーラー版と zip 版、容量の実測、SmartScreen、ファイアウォール確認、接続（2 回目以降も）、画質、録画、診断、全画面（Alt+Enter）、隠し要素、パブリックのとき、アンインストール
  - 2026-12-07。54 項目のうち OK 52、NG 2（D-03・D-04 の PIN。I-03 で対応しない）。C-04 は I-02 を直した版で流し直して OK。容量 185MB、起動 1 秒。結果はユーザーの Google スプレッドシート（リポジトリの外）
- [x] 友達の PC: 先に旧版（PocketMirror）のアンインストール手順を案内してから、同じ観点を流す
  - 旧版の消し方の手順書はユーザーが作成済み（2026-12-07。リポジトリの外）。こちらでは作らない
  - 2026-12-07。55 項目（P-00 を含む）のうち OK 53、NG 2（D-03・D-04 の PIN。自分の PC と同じ）。B-01 は I-01、C-04（65 秒）は I-02 を直した版で OK
- [x] 不具合は `docs/test/issues.md` に記録して直す
  - 2026-12-07。I-01（友達の PC で uxplay.exe が落ちる）と I-02（録画の音が出ない・長さが短い）を直して確認済み。I-03（PIN で映らない）は対応しない（両方の PC で同じ）。I-02 で初めて UxPlay へのパッチ（`engine/patches/0001`）を置いた
- [x] 配布（GitHub Releases、友達への案内文）
  - 友達への案内文は別のエージェントが作る（2026-12-07 ユーザー指示）。こちらは GitHub で公開するもの（Releases、README、リポジトリの公開物）だけを受け持つ
  - 2026-12-07 GitHub Releases に v1.0.0 を公開済み（https://github.com/BBDriver/MadoCast/releases/tag/v1.0.0）。インストーラー 49.0MB・zip 72.1MB（ダウンロードの大きさ）。GitHub 側の作業はこれで終わり。友達への案内はユーザーが通話で行う（2026-12-07）

---

## ユーザーに必ず確認すること

- push する前
- 設計書の内容を変えるとき（特に画面・メッセージ・録画の仕様）
- 容量対策 3（FFmpeg の自前ビルド）に入るとき
- UxPlay のコミットを上げるとき
- 友達の PC で何かしてもらうとき（手順書を先に作って見せる）
