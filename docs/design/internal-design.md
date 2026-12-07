<!-- 原本: https://claude.ai/artifact/Gt17gv7XNrd91W8Ju9BQ6y（Claude Docs）。この Markdown は 2026-12-07 時点の写し。図は原本を参照 -->

# MadoCast 内部設計書

2026-12-07 · Mr.BBD

## 1. 概要

MadoCast は「WPF（.NET Framework 4.8.1）のランチャー」と「GitHub Actions でビルドした UxPlay 1.74 一式」を Inno Setup でまとめて配る。本書は HIPACE の内部設計工程の成果物で、外部設計書で決めた振る舞いを、どの部品がどう実現するかに落とす。

### 入力

- MadoCast 外部設計書（2026-12-07 確定、11 章「内部設計で決めること」6 点）
- MadoCast 要件定義書（F-01〜F-18、N-01〜N-13）
- UxPlay 公式 README（1.74、2026-06）

### 主な設計判断

| # | 論点 | 決めたこと | 根拠 |
| --- | --- | --- | --- |
| 1 | ランチャーの作り | WPF / .NET Framework 4.8.1、外部ライブラリなし | Windows 11 に最初から入っているため同梱 0MB（2 章） |
| 2 | 接続・切断の判定 | uxplay.exe の TCP 接続を OS から直接見る。ログの文言には頼らない | UxPlay は接続時の文言を仕様として公開していない（4 章） |
| 3 | 受信ポート | TCP・UDP とも 38700〜38702 に固定（`-p 38700`） | ファイアウォールのルールと D-06 の点検を合わせる（4 章） |
| 4 | uxplay.exe の止め方 | Ctrl+C 相当を送り、5 秒で終わらなければ強制終了 | 録画の mp4 を壊さず閉じるため（4 章） |
| 5 | 同梱物の決め方 | 試作版の実行中に読み込まれた DLL を実測し、その一覧だけ同梱 | 容量 上限 300MB を守る（9 章） |
| 6 | 録画の方式 | **A 案**（12 章）。接続ごと録画（2026-12-07 決定）。受信待ちの間に「録画する」をオンにすると、次の接続を切断まで丸ごと録画する | UxPlay の `-mp4` は接続ごとに丸ごと記録する仕様 |

製造に入る前に、試作版を使った検証（スパイク）を 1 回行い、4 章と 9 章の「検証で確定」の箇所を埋める。

## 2. 技術選定

ランチャーは C# 7.3 + WPF、ターゲットは .NET Framework 4.8.1 に決める。Windows 11 に標準で入っているので、ランタイムを同梱せずに済み、容量の枠をすべて UxPlay 一式に回せる。

| 候補 | 同梱する容量 | 画面の作りやすさ | タイトルバーの色替え（F-18） | 判定 |
| --- | --- | --- | --- | --- |
| WPF / .NET Framework 4.8.1 | 0MB（OS に同梱） | XAML で外部設計の画面をそのまま組める。ライト/ダークは自前の配色辞書で切り替え | DWM の API で可能 | **採用** |
| WPF / .NET 8 自己完結 | 数十MB 以上（ランタイム一式） | 同上。言語機能は新しい | 同上 | 容量の余裕が UxPlay 側の実測まで読めないため見送り |
| WinForms / .NET Framework 4.8.1 | 0MB | 角丸ボタン・状態バッジ・ダーク対応に手作りが多い | 同上 | 見送り |

### 決めごと

- **外部ライブラリは使わない**: JSON は標準の `DataContractJsonSerializer`、MVVM は自前の小さな基底クラス（`ObservableObject`、`RelayCommand`）で足りる。NuGet の DLL を配らずに済む
- **ライト/ダーク**: レジストリ `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` を読み、`SystemEvents.UserPreferenceChanged` で切り替わりを拾って配色辞書を差し替える。タイトルバーは `DWMWA_USE_IMMERSIVE_DARK_MODE` で合わせる
- **角丸・フォント**: ウィンドウの角丸は Windows 11 が自動で付ける。ボタンの角丸 4px、余白 8px 刻み、Yu Gothic UI / Segoe UI Variable はスタイル定義に集約する
- **高 DPI**: アプリマニフェストで `PerMonitorV2` を宣言する
- **動作条件**: Windows 11（ビルド 22000 以降）。それ未満で起動したときは「Windows 11 でのみ動作します」と出して終了する（N-02）

## 3. ソフトウェア構成

MadoCast.exe は「画面」「受信の制御」「周辺機能」「OS 呼び出し」の 4 層に分け、画面から uxplay.exe には直接触らせない。状態はすべて ReceiverController が持ち、画面はそれを表示するだけにする。

> 図: MadoCast.exe の構成 · 4 層と uxplay.exe（図は Claude Docs 版を参照）

画面の操作はすべて ReceiverController に集まり、uxplay.exe に触れるのは EngineProcess だけ。接続の有無は ConnectionMonitor が OS の TCP 接続表から読む。

| 層 | クラス | 責務 | 対応 |
| --- | --- | --- | --- |
| 画面 | MainWindow / MainViewModel | S-01。状態バッジ、案内文、開始/停止、録画、PIN 表示 | F-04〜F-07、F-10 |
| 画面 | SettingsWindow / SettingsViewModel | S-02。9 項目の編集、入力チェック、M-W05 | F-08、F-09 |
| 画面 | DiagnosticsWindow / DiagnosticsViewModel | S-03。点検の実行と表示、結果コピー | F-12 |
| 画面 | Toast | M-I01〜M-I03 を 5 秒表示 | 8 章 |
| 受信の制御 | ReceiverController | 状態遷移（5 章）の唯一の持ち主。イベントを受けて状態を変え、通知する | F-04、F-05 |
| 受信の制御 | EngineProcess | uxplay.exe の起動・停止、標準出力の読み取り、異常終了の検知 | 4 章 |
| 受信の制御 | EngineArguments | 設定から起動引数を組み立てる（純粋な関数。単体テストの中心） | 4 章 |
| 受信の制御 | ConnectionMonitor | uxplay.exe の待ち受けと TCP 接続を 500ms ごとに見る | 4 章 |
| 受信の制御 | RecordingManager | 録画ファイルの確定、名前の付け替え、保存先への移動 | F-10 |
| 周辺機能 | SettingsStore | settings.json の読み書き、壊れていたら初期値（M-E06） | F-09、6 章 |
| 周辺機能 | AppLog | ログの書き出しと 10 回分の保持 | F-11 |
| 周辺機能 | DiagnosticsRunner + Check × 8 | D-01〜D-08 の点検 | 7 章 |
| 周辺機能 | AwesomeEffect | 隠し要素のキー判定と光らせ方 | F-18、8 章 |
| 周辺機能 | SingleInstance | 多重起動の防止と既存画面の呼び出し（M-W04） | 6 章 |
| OS 呼び出し | Interop.Dwm / Console / IpHelper / NetworkList / Firewall / D3D12 | Win32・COM の宣言だけを置く | 各章 |

名前空間は層ごとに `MadoCast.Views`、`MadoCast.Engine`、`MadoCast.Services`、`MadoCast.Interop` とする。

## 4. UxPlay 連携

MadoCast は uxplay.exe を「コンソールを出さない子プロセス」として起動し、状態は OS の TCP 接続表で、エラーは標準出力で判定する。UxPlay は接続・切断時の出力文言を仕様として公開していないため、文言は補助にとどめる。

### 起動引数の対応表

| 設定 | 値 | 渡す引数 |
| --- | --- | --- |
| C-01 受信名 | MadoCast | `-n "MadoCast" -nh`（`@PC名` を付けない） |
| C-02/C-03 PIN | なし / 毎回ランダム / 固定 | なし: 付けない / ランダム: MadoCast が起動のたびに 0001〜9999 を決めて `-pin 0042` / 固定: `-pin 1234`。ランダムを UxPlay に任せる（値なしの `-pin`）と、PIN は接続の瞬間に決まり文字の絵で出力されるだけで、受信待ちの間に表示できない（外部設計 S-01 の項目 5）ため、2026-12-07 製造時に変更 |
| C-04 フレームレート | 60fps / 30fps | `-fps 60` / `-fps 30`（UxPlay の既定は 30 なので常に明示） |
| C-05 解像度 | 1920×1080 / 1280×720 | `-s 1920x1080@60` / `-s 1280x720@60`（@ の後ろは C-04 と同じ値） |
| C-06 H.265 | オン / オフ | オン: `-h265`（解像度は C-05 を明示して 4K にしない）。検証（2026-12-07）では 1080p 指定のまま iPhone 15（iOS 27）は H.264 で送ってきた。機種によって H.265 になる可能性があるため項目は残す |
| C-07 映像の出力方式 | 自動 / d3d12 / d3d11 | `-vs d3d12videosink` / `-vs d3d11videosink`。自動は 5 章の切替え規則 |
| C-08 音声 | オン / オフ | オン: `-as wasapisink` / オフ: `-as 0` |
| 録画 | 「録画する」がオンのとき | `-mp4 rec`（作業フォルダからの相対名。下の注を参照） |
| 固定 | ― | `-p 38700`（TCP・UDP とも 38700〜38702）、`-vsync no`（ミラーリング専用で遅延を減らす） |

ユーザーの `~/.uxplayrc` に引きずられないよう、`-rc "<インストール先>\engine\uxplayrc"`（空ファイル）を必ず先頭に付ける。

`-mp4` に絶対パスを渡してはいけない。UxPlay は録画先を GStreamer の文字列（`filesink location=<パス>`）に埋め込むため、`\` がエスケープとして消え、空白でも途中で切れる。検証では `D:\...\rec\x` が `D:...recx` になり、ドライブ相対のパスとして作業フォルダに書かれた。作業フォルダ（子プロセスのカレントフォルダ）からの相対名 `rec` だけを渡し、`<作業フォルダ>\rec.<番号>.<形式>.mp4` に書かせる。

### 子プロセスの環境

- 作業フォルダは `%LOCALAPPDATA%\MadoCast\engine-home`。環境変数 `HOME` もここに向け、UxPlay が作る `.uxplay.register` などを利用者のホームに散らかさない（アンインストールで消える）
- GStreamer の探索先を同梱物に固定する: `GST_PLUGIN_SYSTEM_PATH_1_0` と `GST_PLUGIN_PATH_1_0` に `engine\lib\gstreamer-1.0`、`GST_PLUGIN_SCANNER` に `engine\libexec\gstreamer-1.0\gst-plugin-scanner.exe`、`GST_REGISTRY_1_0` に `%LOCALAPPDATA%\MadoCast\gst-registry.bin`
- `PATH` は `engine\bin`・`System32`・`Windows` の 3 つだけにし、他のアプリが入れた同名 DLL を拾わないようにする（2026-12-07 変更: 「先頭に入れる」から、製造前の検証で動いた構成に合わせた）
- `CreateNoWindow = true`、標準出力と標準エラーをリダイレクト

### 状態の判定

| 判定したいこと | 方法 | 周期・時間 |
| --- | --- | --- |
| ポートが空いている | 起動前に `GetExtendedTcpTable` / `GetExtendedUdpTable` で 38700〜38702 を見て、他のプロセスが使っていれば起動せず M-E02（D-06 と同じ判定） | 開始時に 1 回 |
| 受信待ちになった | uxplay.exe（PID 一致）が TCP 38700〜38702 のどれかで待ち受けを始めた（`GetExtendedTcpTable`）。検証では TCP 38701 で待ち受けた | 200ms ごと、30 秒で来なければエラー |
| 接続した | 同 PID の TCP 38700〜38702 に相手のある接続（ESTABLISHED）ができた | 500ms ごと |
| 切断した | その接続が 1.5 秒続けて無い | 500ms ごと |
| 異常終了 | `Process.Exited` で、MadoCast が止めていないのに終わった | 即時 |
| エラーの種類 | 標準出力・標準エラーの行をキーワード表で分類（M-E03 映像を出せない、M-E05 録画先に書けない など） | 1 行ごと |

キーワード表は `engine\messages.json` に外出しし、UxPlay を上げたときにコードを直さず追従できるようにする。中身は製造前の検証（2026-12-07）の実ログから作った。

検証で分かった、出力だけでは判定できない動き（2026-12-07）:

- **ポート使用中でも起動してしまう**: 同じポートで 2 つ目の uxplay.exe を起動しても、エラーを出さずに待ち受けた（1 つ目が IPv6、2 つ目が IPv4 で待ち受け）。このため M-E02 は出力ではなく起動前のポート点検で出す
- **映像の出力方式を組み立てられなくても終了しない**: `gst_parse_launch failed to create video pipeline` を出したあとも待ち受けを続ける。この行を見たら MadoCast から止めてエラーにする
- **録画先に書けないときはすぐ終わる**: `cannot be written to:` を出して終了コード 1
- **初回起動は待ち受けまで約 15 秒**: GStreamer がプラグイン一覧（`gst-registry.bin`）を作るため。2 回目からは 1 秒以内。待ち受けの待ち時間を 10 秒から 30 秒にした。初回は「起動中」が長くなる

### 標準出力のバッファ

パイプにつなぐと C の標準出力は溜めてから出す動きになり、エラーの行がすぐ届かないおそれがあった。検証（2026-12-07）では、パイプ越しでも出力は 1 行ずつその都度届いたため、パッチ（`0001-unbuffered-stdout.patch`）は当てない。UxPlay のコミットを上げたときは同じ点を確かめ直す。

### 止め方

1. `AttachConsole(PID)` → 自分への Ctrl+C を無視する設定 → `GenerateConsoleCtrlEvent(CTRL_C_EVENT)` → `FreeConsole` の順で Ctrl+C を送る。無視の設定は子プロセスに引き継がれるため、相手が終わる（または時間切れ）まで待ってから必ず元に戻す（戻さないと、次に起動した uxplay.exe が Ctrl+C で止まらない）
2. 5 秒待って終わらなければ `Process.Kill` で強制終了し、ログに「強制終了」と残す
3. 強制終了した場合、録画の mp4 は壊れている可能性があるため M-E05 を出す

検証（2026-12-07）では、Ctrl+C を送ってから約 0.7 秒で終了コード 0 で終わり、録画中の mp4 も目次（moov）が書かれて壊れていなかった（6 回とも同じ）。

### S-04 を「×」で閉じたとき

検証（2026-12-07）で、uxplay.exe は生き残り、iPhone との接続だけが切れることを確かめた。出力に `GStreamer error (video): d3d12videosink_h264 Output window was closed` が 1 行出て、約 0.5 秒後に接続が閉じ、そのまま待ち受けを続ける。

- 通常の切断として受信待ちに戻す（録画中なら確定・保存して M-I01）
- この行は messages.json で「利用者が閉じた」に分類し、映像の出力エラー（d3d11 への切替えや M-E03）として扱わない

## 5. 状態管理

状態は外部設計 4 章の 6 つ（停止中・起動中・受信待ち・接続中・録画中・エラー）をそのまま enum `ReceiverState` にし、ReceiverController が UI スレッド上で 1 イベントずつ処理する。表にない組み合わせのイベントは無視してログにだけ残す。

| 今の状態 | イベント | 処理 | 次の状態 |
| --- | --- | --- | --- |
| 停止中 / エラー | 開始ボタン | ネットワーク確認（未接続なら M-W02、パブリックなら M-W01）→ ポート点検（使用中なら M-E02 でエラー）→ 出力方式を決める → uxplay.exe 起動（「録画する」がオンなら `-mp4` 付き） | 起動中 |
| 起動中 | 待ち受け開始を検知 | PIN を表示（有効時） | 受信待ち |
| 起動中 | 30 秒たっても待ち受けない / 起動直後に終了 | 出力を分類して M-E01・M-E03・M-E05 | エラー |
| 受信待ち | 「録画する」の切替え | uxplay.exe を `-mp4` あり／なしで起動し直す（接続前なので iPhone 側の操作は要らない） | 起動中 |
| 受信待ち | 接続を検知 | 「録画する」がオンなら接続開始時刻を記録 | 接続中 / 録画中 |
| 接続中 / 録画中 | 切断を検知 | 録画中なら RecordingManager が確定・保存して M-I01 | 受信待ち |
| 受信待ち / 接続中 | 停止ボタン | uxplay.exe を止める（4 章） | 停止中 |
| 録画中 | 停止ボタン / ×ボタン | M-W03 →「保存して終了」で uxplay.exe を止め、録画を確定・保存 | 停止中 |
| 受信待ち / 接続中 / 録画中 | 異常終了 | 録画中なら確定を試みる → M-E04 | エラー |

「録画する」は停止中と受信待ちの間だけ切り替えられ、接続中・録画中は押せない。値は settings.json に保存せず、起動のたびにオフから始める。

表の補足（2026-12-07 製造時に決めた細部）:

- 確認ダイアログの待ちや uxplay.exe の停止中は「処理中」（`IsBusy`）とし、その間の操作は無視する。画面はボタンを押せなくする
- 録画の保存に失敗したとき（切断時）は M-E05 を出すが、状態は受信待ちのまま受信を続ける
- 停止で強制終了になった録画は、保存はするが壊れている可能性があるので M-I01 ではなく M-E05 を出す（4 章「止め方」）
- 起動中に終了したときの理由は、それまでの出力の分類で決める: 録画先に書けない → M-E05、同梱のプラグインが足りない → M-E01、それ以外 → M-E04
- 起動した uxplay.exe ごとに番号を持ち、止めたあとに遅れて届いた古い uxplay.exe のイベントは捨てる
- 映像のエラーで起動し直すときに録画中だったら、先に録画を保存する。「録画する」はオンのまま起動し直す

### 映像の出力方式「自動」の切替え

1. 起動前に `D3D12CreateDevice` で d3d12 が使えるかを確かめ、使えなければ最初から d3d11 で起動して M-I02 を出す
2. d3d12 で起動したあと、出力に映像のエラー（messages.json の `video-output-failed`）が出た場合は、uxplay.exe を止めて d3d11 で起動し直して受信待ちに戻し、M-I02 を出す。uxplay.exe は映像のエラーでは終了しないことがある（検証 2026-12-07）ため、終了を待たずに出力の行で判断する。「利用者が閉じた」の行は対象外。この切替えはそのセッションの間だけ覚え、settings.json には書かない。d3d12 が使えない PC での実際の文言はまだ観測していない
3. d3d11 でも出せなければ M-E03

### スレッド

- 標準出力の読み取り、接続の監視、点検はバックグラウンドで動かし、結果は `Dispatcher.BeginInvoke` で UI スレッドの ReceiverController に渡す
- 状態を書き換えるのは ReceiverController だけにし、ロックを使わずに済ませる

## 6. 設定・ログ・多重起動の実装

設定は版番号付きの JSON 1 ファイル、ログは起動ごとに 1 ファイル、多重起動は名前付き Mutex で防ぐ。

### settings.json

保存先は `%APPDATA%\MadoCast\settings.json`。書き込みは一時ファイル `settings.json.tmp` に書いてから置き換え、途中で落ちても壊れないようにする。

```json
{
  "schemaVersion": 1,
  "receiverName": "MadoCast",
  "pinMode": "None",
  "fixedPin": "1234",
  "frameRate": 60,
  "resolution": "1920x1080",
  "useH265": false,
  "videoSink": "Auto",
  "audioEnabled": true,
  "recordingFolder": "",
  "window": { "left": 120, "top": 120 }
}
```

- `pinMode` は `None` / `Random` / `Fixed`、`videoSink` は `Auto` / `D3D12` / `D3D11`
- `recordingFolder` が空なら「ビデオ\MadoCast」（`KnownFolders.Videos` から求める）。初期値を絶対パスで保存しないことで、ビデオフォルダを移した人にも追従する
- 読めない・項目の型が違う・入力チェックに反する値 → その項目だけ初期値に戻す。ファイル全体が読めないときは `settings.json.bak` に退避して初期値で起動し M-E06
- `schemaVersion` は将来の項目追加用。知らない項目は読み飛ばす（N-12 の上書きインストールで設定を引き継ぐ）
- 前回の位置が今の画面の外なら、主ディスプレイの中央に開く
- （2026-12-07 製造で追記）`window` は画面のピクセル座標（左上の角）。モニターごとに拡大率が違っても開くモニターがぶれないため。「画面の外」はタイトルバーがどのモニターの作業領域にも 64×16 px 以上見えないとき

### ログ

- 場所: `%LOCALAPPDATA%\MadoCast\logs\MadoCast_20261207_211530.log`（起動時刻）。起動時に古いものから消して 10 個に保つ
- 形式: `2026-12-07 21:15:30.123 [INFO ] [Engine] 受信待ちになりました` の 1 行 1 件、UTF-8
- 種類: `INFO` / `WARN` / `ERROR`。uxplay.exe の出力は `[uxplay]` を付けてそのまま残す
- 先頭に必ず書くもの: MadoCast の版数、UxPlay の版数、Windows のビルド番号、GPU 名、設定の全項目（固定 PIN は `****` に伏せる）
- 1 ファイルの上限は 10MB。超えたら以降を捨てて「ログ上限に達しました」と 1 行残す

### 多重起動の防止（M-W04）

1. 起動直後に `Local\MadoCast.SingleInstance` という Mutex を作る
2. すでにあれば、名前付きイベント `Local\MadoCast.Activate` を立てて M-W04 を出し、自分は終了する
3. 1 つ目の MadoCast はこのイベントを待つスレッドを持ち、立ったらメイン画面を元のサイズに戻して前に出す

## 7. 接続診断の実装

8 項目はすべて管理者権限なしで読める OS の API で判定し、1 項目 3 秒で打ち切って「注意（確認できませんでした）」にする。各項目は共通のインターフェース `IDiagnosticCheck`（ID、名前、`Task<CheckResult> RunAsync()`）を実装し、DiagnosticsRunner が上から順に呼ぶ。

| ID | 判定に使うもの | OK / 注意 / NG の分け方 |
| --- | --- | --- |
| D-01 ネットワーク接続 | `NetworkInterface.GetAllNetworkInterfaces()` | 稼働中の Wi-Fi か有線 LAN があり IPv4 アドレスを持てば OK、なければ NG |
| D-02 ネットワークの種類 | Network List Manager（COM `INetworkListManager`）の接続中ネットワークのカテゴリ | すべてプライベート（またはドメイン）なら OK、パブリックが 1 つでもあれば NG。対処ボタンは `ms-settings:network-status` を開く |
| D-03 ファイアウォールの許可 | COM `HNetCfg.FwPolicy2` のルール一覧 | ルール「MadoCast」が有効・受信・許可・プライベートを含み、プログラムが同梱の uxplay.exe なら OK。zip 版は uxplay.exe を対象にした許可ルールがあれば OK |
| D-04 VPN | 稼働中アダプターの種類（`Ppp`）と説明文（VPN、WireGuard、TAP など） | 該当なしで OK、ありで注意 |
| D-05 受信名の公開 | 受信中なら `_airplay._tcp.local` を mDNS で自分に問い合わせ、受信名が返るか | 返れば OK、返らなければ NG。受信していないときは「開始してから点検すると確認できます」と注意 |
| D-06 受信に使うポート | `GetExtendedTcpTable` / `GetExtendedUdpTable` で 38700〜38702 の持ち主、`netsh int ipv4 show excludedportrange` の予約範囲 | 空き、または持ち主が自分の uxplay.exe なら OK。他プロセスなら NG でそのプロセス名を表示。予約範囲に重なれば NG（Hyper-V などが予約） |
| D-07 受信エンジン | 同梱の `engine\manifest.json`（ファイル名とサイズの一覧。ビルド時に生成） | すべてそろってサイズが一致すれば OK。欠けがあれば NG で欠けたファイル数を表示 |
| D-08 映像の出力方式 | `D3D12CreateDevice(null, D3D_FEATURE_LEVEL_11_0, ...)` の戻り値 | 成功で OK、失敗で注意（d3d11 で動く） |

（2026-12-07 製造で変更）D-06 から UDP 5353 を外した。Windows の DNS クライアントやブラウザーが常に 5353 を共有で開いているため、持ち主で判定すると誰の PC でも NG になる。受信名が公開できているかは D-05 で見る。

### 結果のコピー

「結果をコピー」は次の形のテキストをクリップボードに入れる。友達がそのまま送れるよう、ログの場所も添える。

```text
MadoCast 1.0.0 / Windows 11 26100 / 2026-12-07 21:15
D-01 ネットワーク接続 OK
D-02 ネットワークの種類 NG パブリック（Wi-Fi: home-5G）
...
ログ: C:\Users\<名前>\AppData\Local\MadoCast\logs
```

ネットワーク名は自宅の識別につながるため、コピーには含めるが画面にもそのまま表示し、本人が見て送れるようにする。

## 8. 隠し要素（F-18）の実装

タイトルバーは自分で描かず、Windows 11 の標準タイトルバーの色を DWM の API（`DwmSetWindowAttribute` の `DWMWA_CAPTION_COLOR`）で 1 秒に 30 回書き換えて光らせる。ボタンや最小化・閉じるの動きは Windows のまま残る。

### キーの判定

- `EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, ...)` で、S-01〜S-03 のどのウィンドウのキー入力も 1 か所で受ける
- フォーカスが `TextBox` / `PasswordBox` / `ComboBox` の編集欄にあるときは数えない
- 期待する次の文字と一致すれば進め、違えば最初から（その押したキーが `a` なら 1 文字目として数える）。前のキーから 2 秒あいたら最初から
- 7 文字そろったらオン/オフを切り替え、ログに「隠し要素 オン」「隠し要素 オフ」とだけ書く

### 光らせ方

| 項目 | 値 |
| --- | --- |
| 更新間隔 | `DispatcherTimer` 33ms（約 30 回/秒） |
| 色相 | 経過時間 1 秒で 0°→360° を 1 周 |
| 明暗 | 明るさを 1 秒に 3 回、100% と 45% の間で切り替える（明・暗それぞれ 1/3 秒）。3 回/秒を超えない値をコード上の定数で固定する（N-13） |
| 彩度 | 90% |
| 文字色 | 背景の明るさに応じて白か黒を `DWMWA_TEXT_COLOR` で切り替え、タイトルを読めるようにする |
| 対象 | 開いている S-01〜S-03 の全ウィンドウ。オンの間に新しく開いたウィンドウも、表示時に対象へ加える |
| オフ | 色の値に `DWMWA_COLOR_DEFAULT`（0xFFFFFFFF）を設定して標準に戻し、タイマーを止める |

（2026-12-07 製造で修正）明暗の括弧書きを「3Hz の矩形波」から直した。3Hz の矩形波では切替えが 1 秒に 6 回になり、N-13 の「切替え 3 回以下」と食い違うため。

色の計算は時刻を引数にとる純粋な関数 `AwesomePalette.At(TimeSpan)` にまとめ、単体テストで「1 秒で 1 周」「明暗の切替えが 1 秒に 3 回以下」を確かめる。

## 9. ビルドと同梱物

GitHub Actions の Windows 環境で UxPlay と MadoCast.exe をビルドし、「実測した DLL 一覧」に載ったものだけを engine フォルダに集める。容量 上限 300MB の最大のリスクは GStreamer の libav（FFmpeg）が引き連れる DLL で、実測するまで数字は読めない。

### ワークフロー（.github/workflows/build.yml）

1. `msys2/setup-msys2` で UCRT64 環境を用意し、`cmake`・`gcc`・`ninja`・`libplist`・`gstreamer`・`gst-plugins-base`・`gst-plugins-good`・`gst-plugins-bad`・`gst-libav` を入れる
2. UxPlay を `engine/uxplay.version` に書いたコミットで取得し、`engine/patches/` のパッチを当てる（1.74 は「試験版」扱いのため、タグではなくコミットで固定する）。（2026-12-07 テストで追加）`0001-mp4-aac-lc-audio.patch`: 録画（`-mp4`）の音声を受け取った AAC-ELD のまま書くと Windows の「メディア プレーヤー」で音が出ない（Media Foundation に AAC-ELD の復号が無い）ため、`avdec_aac ! audioconvert ! audiorate ! audioresample ! avenc_aac` で AAC-LC に変換して書く。あわせて、音声が映像より遅れて始まったときに UxPlay が無音を「生の PCM」のまま AAC の流れに入れていた処理を消し、無音は `audiorate` が復号後に作る（issues.md I-02）。このため実測一覧に `libgstaudiorate.dll` を足した
3. `cmake -DCMAKE_BUILD_TYPE=Release -DNO_MARCH_NATIVE=ON ..` → `ninja` でビルド。Bonjour を使わない既定（内蔵 mDNS）のまま。（2026-12-07 テストで変更）`-DNO_MARCH_NATIVE=ON` を足した。UxPlay は既定で `lib/` を `-march=native` でビルドし、GitHub の CPU にある命令を持たない PC で uxplay.exe が「不正な命令」（0xC000001D）で落ちたため（issues.md I-01）。cmake の出力に「Not using -march=native」が無ければビルドを失敗させる
4. `engine/runtime-files.txt`（実測一覧）に従い、`uxplay.exe`・DLL・GStreamer プラグイン・`gst-plugin-scanner.exe` を `dist/MadoCast/engine/` に複写する。一覧にあるのに見つからないファイルがあればビルドを失敗させる
5. 複写したすべての exe と DLL のインポート表を `objdump -p` で読み、UCRT64 の DLL で一覧に漏れたものがあればビルドを失敗させる（一覧の書き忘れを防ぐ）。2026-12-07 に `ntldd -R` から変更: DLL を読み込んで調べる方式は PATH の状態で結果が変わるため、読み込まずに表を読む方式にした。4・5 は `engine/collect-engine.sh` が行う
6. `dotnet test` で単体テストを流し、`dotnet build` で MadoCast.exe をビルドする（SDK 形式の csproj と参照アセンブリのパッケージで、.NET SDK だけで net481 をビルドできる）
7. `engine/uxplayrc` と `engine/messages.json` を `dist/MadoCast/engine/` に複写し、`engine/manifest.json`（D-07 用。engine 内の全ファイルのパスとサイズ）を生成する。`dist/MadoCast` の合計サイズをジョブの結果に出し、200MB を超えたら警告、300MB を超えたらビルドを失敗させる
8. Inno Setup でインストーラー、`Compress-Archive` で zip 版を作り、成果物として保存する。`v*` のタグを打ったときは GitHub Releases に載せる

### 実測一覧の作り方

次の 4 つの場面を再現し、そのたびに PowerShell の `(Get-Process uxplay).Modules` で読み込まれた DLL を記録して、和集合を `runtime-files.txt` にする。2026-12-07 に実施し、153 ファイル（うち GStreamer プラグイン 15 個と `gst-plugin-scanner.exe`）を `engine/runtime-files.txt` に置いた。

- d3d12 で接続して映す（音声あり、H.264）
- H.265 をオンにして映す
- d3d11 を指定して映す
- 録画しながら映す（`-mp4`）

自分の PC の試作版は削除済みのため、GitHub Actions で全プラグイン入りの engine を一度作って自分の PC に置き、同じ手順で測る。

実測では System32 から読まれた DLL を一覧に入れないため、Windows 標準ではなく GPU ドライバーなどが System32 に入れる DLL は手で足す。2026-12-07 に `vulkan-1.dll`（`libplacebo` が使う Vulkan のローダー、MSYS2 の vulkan-loader）を足した。測った PC では GPU ドライバーの物が使われていたが、Vulkan ランタイムの無い PC では libav の読み込みが失敗するため同梱する。手順 5 の漏れ検査がこの種の DLL を見つける。

もう 1 つ、読み込まれないのに必要なものがある。uxplay.exe は起動時に GStreamer のプラグイン一覧で `app`・`libav`・`playback`・`autodetect`・`videoparsersbad` の 5 つが「有るか」を確かめ、1 つでも無ければ止まる（`audio_renderer.c` の `check_plugins`）。`autodetect` は実際には読み込まれないため実測に出ず、2026-12-07 に `libgstautodetect.dll` を手で足した。build.yml の単体テストで、集めた engine の uxplay.exe が待ち受けまで進むことを確かめて、この種の欠けを見つける（`RealEngineTests`）。

### 容量の見積もり

2026-12-07 の実測（UxPlay `dcbeb07`、MSYS2 UCRT64）。合計は目標 200MB 以内に収まった。

| 中身 | 実測 | 備考 |
| --- | --- | --- |
| MadoCast.exe | 1MB 未満（見込み） | 外部ライブラリなし |
| uxplay.exe | 0.7MB | |
| GStreamer 本体とプラグイン | 10.9MB | プラグイン 15 個と scanner を含む |
| libav（FFmpeg）本体 | 33.5MB | avcodec 20.4MB、avfilter 6.6MB、avformat 3.0MB など |
| FFmpeg などが引き連れる依存 DLL | 134.8MB | libx265 21.6MB、librsvg 11.2MB、libshaderc 10.2MB、libaom 9.2MB、libSvtAv1Enc 7.7MB など。多くは使わないエンコーダー |
| 合計 | **179.8MB**（153 ファイル） | 全プラグイン入りの検証用 engine は 231.7MB |

200MB を超えていないので、下の対策は今は行わない。依存 DLL の大半は録画にも受信にも使わないエンコーダーなので、将来容量を減らしたくなったら対策 3 の効果が大きい。

実測で 200MB を超えた場合の対策を、効く順に用意しておく。

1. 実測一覧で使っていないプラグインを外す（一覧方式なので既定でそうなる）
2. 映像の復号を d3d11 / d3d12 のハードウェア復号に寄せ、libav は音声（AAC-ELD・ALAC）だけに使う
3. 音声と映像の復号器だけを有効にした FFmpeg を自前でビルドし、MSYS2 の FFmpeg と差し替える（作業量が大きいため、上限 300MB を超えたときだけ実施）

## 10. インストーラーと zip 版

Inno Setup 6 で管理者権限のインストーラーを作り、ファイアウォールのルール登録と削除をインストーラーに任せる。MadoCast.exe 自身は管理者権限を求めない。

### インストーラー（installer/MadoCast.iss）

| 項目 | 設定 |
| --- | --- |
| AppId | 固定の GUID（上書きインストールで同じアプリと認識させる、N-12） |
| 権限 | `PrivilegesRequired=admin`（UAC の確認が 1 回出る） |
| インストール先 | `{autopf}\MadoCast`（C:\Program Files\MadoCast） |
| 動作条件 | `MinVersion=10.0.22000`（Windows 11 未満では進めない） |
| 見た目 | 左のバナー画像をアクセント色 #2F5BD3 とアイコンで作る。ページはようこそ・ライセンス・インストール先・完了の 4 つ |
| 選択肢 | 「デスクトップにアイコンを作る」（初期値オン）、完了画面の「MadoCast を起動する」（初期値オン） |
| 起動中の MadoCast | `CloseApplications=yes` で閉じてから上書きする |

### ファイアウォールのルール

インストール時に `netsh advfirewall firewall add rule` で次の 2 本を同じ名前「MadoCast」で登録し、アンインストール時に `netsh advfirewall firewall delete rule name="MadoCast"` で消す。上書きインストール時は一度消してから登録し直す。

| プロトコル | ポート | 対象プログラム | プロファイル |
| --- | --- | --- | --- |
| TCP | 38700-38702 | `{app}\engine\bin\uxplay.exe` | プライベート |
| UDP | 38700-38702, 5353 | 同上 | プライベート |

UDP 5353 は UxPlay 1.74 内蔵の mDNS が受信名を公開するために使う。

### アンインストール

- 消す: Program Files の本体、ファイアウォールのルール、ショートカット、`%APPDATA%\MadoCast`、`%LOCALAPPDATA%\MadoCast`
- 残す: 録画フォルダ（利用者のデータ）
- AppData は、アンインストールを実行した利用者のものだけが対象になる。別の Windows アカウントで使っていた分は残る（制限事項として配布時の案内に書く）

### zip 版

- 中身はインストーラー版の Program Files 以下と同じ。`MadoCast-1.0.0.zip` を展開して MadoCast.exe を起動する
- ファイアウォールのルールは登録しない。初回接続時に Windows が出す確認画面で「プライベート」を許可してもらう（外部設計 5 章）
- 設定とログの場所はインストーラー版と同じ（AppData）

### 公開物（GitHub Releases）

- `MadoCast-Setup-1.0.0.exe`、`MadoCast-1.0.0.zip`
- GPL-3.0 に合わせ、リポジトリ全体（MadoCast のソース、UxPlay のコミット番号とパッチ）を公開し、`THIRD-PARTY-NOTICES.md` に同梱した MSYS2 パッケージの名前と版を一覧で載せる
- （2026-12-07 製造で追記）release.yml は Releases に「下書き」で載せ、中身を確かめてから人が公開する（公開は取り消しにくいため）。タグと csproj の版数が違えば止める。同梱パッケージの一覧は `engine/list-packages.sh` がビルドごとに `pacman -Qo` で調べ、配布物の `THIRD-PARTY-NOTICES.md` の末尾に書き足す

## 11. リポジトリ構成

GitHub の公開リポジトリ「MadoCast」に、アプリ・受信エンジンのビルド定義・インストーラー・素材をまとめる。UxPlay のソースは取り込まず、コミット番号とパッチだけを置く。

```text
MadoCast/
├─ .github/workflows/
│  ├─ build.yml            # push・PR ごとのビルドとテスト（9 章）
│  └─ release.yml          # v* タグで Releases に公開
├─ src/MadoCast/           # WPF アプリ（.NET Framework 4.8.1）
│  ├─ Views/               # S-01〜S-03 の XAML とトースト
│  ├─ ViewModels/
│  ├─ Engine/              # ReceiverController, EngineProcess, EngineArguments, ConnectionMonitor, RecordingManager
│  ├─ Services/            # SettingsStore, AppLog, Diagnostics/, AwesomeEffect, SingleInstance
│  ├─ Interop/             # Win32・COM の宣言
│  ├─ Themes/              # Light.xaml, Dark.xaml, Styles.xaml
│  └─ Resources/           # 文言（8 章のメッセージ）、アイコン
├─ tests/MadoCast.Tests/   # 単体テスト（MSTest）
├─ MadoCast.sln
├─ engine/
│  ├─ uxplay.version       # 使う UxPlay のコミット番号
│  ├─ patches/             # UxPlay に当てるパッチ（録画の音声を AAC-LC にする 0001。9 章 手順 2）
│  ├─ runtime-files.txt    # 実測した同梱ファイル一覧
│  ├─ messages.json        # 出力の分類キーワード
│  ├─ uxplayrc             # 空ファイル
│  └─ collect-engine.sh    # 実測一覧で engine を集め、漏れを検査する（9 章 手順 4・5）
├─ installer/MadoCast.iss
├─ assets/                 # アイコン原図（SVG）、.ico、インストーラーのバナー
├─ LICENSE                 # GPL-3.0
├─ THIRD-PARTY-NOTICES.md
└─ README.md               # 友達向けの使い方と注意（SmartScreen、プライベート許可、同じ Wi-Fi）
```

### 単体テストの対象

画面や OS に触れない純粋な部分を重点的にテストする。

- EngineArguments: 9 項目の組み合わせから期待どおりの引数になるか
- 設定の読み込み: 壊れたファイル、型違い、範囲外の値、知らない項目
- 出力の分類: messages.json のキーワードで M-E03・M-E05 と「利用者が閉じた」に振り分けられるか（`Output window was closed` を映像エラーにしないこと）
- ReceiverController: 5 章の遷移表の全行（OS 部分は差し替え可能なインターフェースにする）
- AwesomeEffect: キー判定（2 秒、入力欄、言い直し）と光らせ方の周期

## 12. 未決事項と次工程への引き継ぎ

未決事項はない。録画の方式は 2026-12-07 に A 案（接続ごと録画）に決めた。製造前の検証を済ませたら、製造・単体テストに進む。

### 録画の方式（A 案に決定）

UxPlay の `-mp4` は「起動時に指定すると、接続ごとに丸ごと 1 ファイルに記録する」仕組みで、受信中に録画を始めたり止めたりはできない。外部設計の「接続中に録画ボタンで開始・停止」と合わないため、次の 3 案から選ぶ。

| 案 | 使い方 | 外部設計への影響 | 製造の重さ | 推奨 |
| --- | --- | --- | --- | --- |
| A 接続ごと録画 | メイン画面の「録画する」をオンにしてから接続すると、切断まで丸ごと録画。受信待ちの間だけ切り替えられる | S-01 の録画ボタンを切替スイッチに、状態「録画中」を「接続中（録画あり）」に変える | 軽い。UxPlay の機能をそのまま使う | **推奨** |
| B 再起動方式 | 接続中に録画ボタン → 受信を録画付きで入れ直す → iPhone でもう一度「MadoCast」を選ぶ。停止時も同じ | 録画の開始・停止のたびに映像が切れ、案内文が増える | 軽い | ― |
| C 常時記録＋切り出し | 外部設計どおり。裏では接続中ずっと一時フォルダに記録し、切断後に押した区間だけを切り出す | 保存完了が「録画停止時」でなく「切断時」になる。切り出し位置は数秒ずれることがある | 重い。切り出し用の小さな FFmpeg を自前ビルドし同梱、接続中は常にディスクを使う | ― |

A 案を採用した（2026-12-07）。外部設計書は次の 3 か所を A 案に合わせて直した（2026-12-07、状態遷移図と S-01 の画面図も更新済み）。

- 5 章 S-01 の項目 6: 録画ボタンを「録画する」の切替えスイッチにし、停止中と受信待ちの間だけ押せる。録画中は「● 録画中 00:12:34」と経過時間を表示する
- 4 章 状態遷移: 「接続中 → 録画中」の遷移をなくし、「受信待ち → 録画中」（録画するがオンで接続）にする
- 8 章 M-W03: そのまま使う（録画中に停止・×を押したとき）

録画の中身は H.264（または H.265）の映像と AAC-LC の音声（2026-12-07 テストで変更。受け取った AAC-ELD のままでは Windows で音が出ないため。9 章 手順 2、issues.md I-02）。

どの案でも、録画ファイルは作業フォルダに `rec.<番号>.<形式>.mp4` で書かれるため、確定後に RecordingManager が `MadoCast_年月日_時分秒.mp4`（接続開始時刻）に付け替えて保存先へ移し、M-I01 を出す。

RecordingManager の細かい決めごと（2026-12-07 製造時に追加）:

- 同じ秒の名前が既にあれば `_2`、`_3` を付ける。既存のファイルは上書きしない
- 書き込み中のファイル（すぐ再接続して次の接続を録画中）は移さず、次の確定で移す
- 保存できなかった録画は作業フォルダに残し、次の確定でもう一度試す（M-E05）
- 録画付きで起動する前に、作業フォルダに残っている録画（落ちたときなど）を保存先へ逃がす。名前はファイルの作成時刻から付ける。uxplay.exe は番号を 1 から振り直すため、逃がさないと上書きされる

決定した案は外部設計書（5 章 S-01、4 章、8 章 M-W03）にも戻して反映する。

### 製造前の検証（スパイク）

GitHub Actions で作った全プラグイン入りの engine を自分の PC に置き、次を確かめて本書に反映する。

2026-12-07 に実施した（UxPlay `dcbeb072d537521037d9a3f99e9ce00cf0a93b71`、iPhone 15 / iOS 27、有線 LAN の Windows 11、Bonjour サービスを止めた状態）。

- [x] Windows で UxPlay 1.74 が Bonjour なしで iOS 27 から見え、`-p 38700` でつながる → OK（IPv4・IPv6 とも）
- [x] 接続・切断が TCP 接続表で判定できる（4 章） → OK。切断は映像が消えてから約 1.6 秒で検知、再接続も検知
- [x] エラー時の出力文言を集め、messages.json を作る（ポート使用中、d3d12 失敗） → 作成。ポート使用中は出力に出ないため起動前の点検に変更。d3d12 失敗は未観測（4 章）
- [x] パイプ越しで出力がすぐ届くか（パッチの要否） → 届く。パッチ不要
- [x] Ctrl+C で止めたときに `-mp4` のファイルが壊れずに閉じるか → 壊れない（約 0.7 秒で終了コード 0、moov あり）
- [x] S-04 を「×」で閉じたときの uxplay.exe の動き → 生き残り、接続だけ切れる（4 章）
- [x] 読み込まれた DLL を 4 場面で実測し runtime-files.txt を作る。合計容量を測る → 153 ファイル、179.8MB（9 章）

あわせて分かったこと: `-mp4` に絶対パスを渡すと壊れる（相対名 `rec` に変更、4 章）、初回起動は待ち受けまで約 15 秒（待ち時間を 30 秒に変更）、1080p 指定では `-h265` を付けても H.264 で届いた（C-06 は残す）。画質は遅延・カクつき・音ズレとも気にならなかった（利用者の感想）。

### 製造・単体テストの進め方

1. ビルド基盤: build.yml で engine を作れるところまで（検証にも使う）
2. 受信の制御: EngineArguments → EngineProcess → ConnectionMonitor → ReceiverController
3. 画面: S-01 → S-02 → S-03（テーマとアイコンを含む）
4. 周辺: 録画、ログ、多重起動、隠し要素
5. 配布: インストーラー、zip、release.yml
