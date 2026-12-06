# MadoCast 製造前検証キット

内部設計書 12 章の「製造前の検証（スパイク）」7 項目を確かめるための一式。
GitHub Actions で検証用 engine を作り、自分の PC と iPhone（iOS 27）で 5 つのシナリオを流す。所要時間はおよそ 1 時間。

## 中身

| 場所 | 置き先 | 役割 |
|---|---|---|
| `.github/workflows/spike-engine.yml` | MadoCast リポジトリ | UxPlay をビルドし、全プラグイン入りの engine を成果物にする |
| `spike/collect-engine.sh` | MadoCast リポジトリ | engine に入れる DLL を依存関係からたどって集める |
| `spike/pc/*.ps1` | 自分の PC | 起動・記録・停止・集計のスクリプト |

## 1. 検証用 engine を作る（GitHub）

1. ワークフローは `.github/workflows/spike-engine.yml` に置いてある。main に push 済みであることを確かめる
2. GitHub の Actions タブ → `spike-engine` → Run workflow（`uxplay_ref` は `master` のまま）
3. 終わったら成果物 `madocast-spike-engine` をダウンロードする
4. 実行ログの「Fetch UxPlay」に出る UxPlay のコミット番号を控える（製品版はこの番号で固定する）

ビルドが失敗したら、そのログを貼ってもらえれば直す。

## 2. PC の準備

1. リポジトリの `spike\pc` の中に `engine` フォルダを作り、成果物の zip を展開する
   （`spike\pc\engine\bin\uxplay.exe` があれば OK。`engine` と `work` は .gitignore 済みで commit されない）
2. スクリプトのブロックを外す（PowerShell で）
   ```powershell
   Get-ChildItem .\spike\pc -Recurse | Unblock-File
   ```
3. 管理者の PowerShell でファイアウォールの許可を入れる（製品版と同じ中身）
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\spike\pc\Add-SpikeFirewall.ps1
   ```
4. 前提を確認する
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\spike\pc\Check-Network.ps1
   ```
   ネットワークが Private、予約ポートとの重なりなし、を確かめる

以降のコマンドはリポジトリのフォルダから見た相対パスで書いている。シナリオは普通の PowerShell で `spike\pc` に移動して実行する。
初回起動で Windows のファイアウォール確認画面が出たら「キャンセル」する（3 で入れたルールだけでつながるかを見るため）。

## 3. シナリオ（5 つ）

どれも、起動したら iPhone のコントロールセンター →「画面ミラーリング」→「MadoCast-Spike」を選ぶ。
映ったら 20 秒ほど画面を動かす（動画を流すと音声も確かめられる）。接続して 10 秒後に DLL が自動で記録される。

| # | コマンド | やること |
|---|---|---|
| S1 | `powershell -ExecutionPolicy Bypass -File .\Start-Spike.ps1 -Scenario s1-d3d12` | 映る・音が出るのを見る → iPhone 側で「ミラーリングを停止」→ もう一度つなぐ → `Q` で止める |
| S2 | `... -Scenario s2-h265 -H265` | 映るか見る → `Q` で止める |
| S3 | `... -Scenario s3-d3d11 -Sink d3d11` | 映るか見る → `Q` で止める |
| S4 | `... -Scenario s4-record -Record` | 30 秒ほど映す → `Q` で止める（録画中に Ctrl+C で止めたとき mp4 が壊れないか） |
| S5 | `... -Scenario s5-close` | 映っている映像ウィンドウを「×」で閉じる → 30 秒待つ → 動いていれば `Q` で止める |

最後に集計する。

```powershell
powershell -ExecutionPolicy Bypass -File .\Summarize-Spike.ps1
```

## 4. 送ってほしいもの

`spike\pc\work` フォルダを zip にして送ってほしい（中身はログ・DLL 一覧・集計。録画の mp4 は大きいので `work\rec` は外してよい）。
見る点は下の表のとおりで、ログから読み取って内部設計書に反映する。

| # | 検証項目（内部設計書 12 章） | 見るところ |
|---|---|---|
| 1 | Bonjour なしで iOS 27 から見え、`-p 38700` でつながる | iPhone に MadoCast-Spike が出たか、S1 の events.log の「接続 検知」 |
| 2 | 接続・切断が TCP 接続表で判定できる | S1 の events.log で、iPhone 側の操作と「接続 検知」「切断 検知」の時刻が合うか |
| 3 | エラー時の出力文言（messages.json の材料） | 各 uxplay.log。わざとエラーを出すなら S1 を 2 つ同時に起動する（2 つ目がポート使用中になる） |
| 4 | パイプ越しで出力がすぐ届くか | events.log 末尾の「判定」と、uxplay.log の行の時刻 |
| 5 | Ctrl+C で止めたとき mp4 が壊れないか | S4 の events.log の「moov=True」 |
| 6 | S-04 を「×」で閉じたときの動き | S5 の events.log（ウィンドウ数の変化のあと、uxplay.exe が終了したか・切断になったか） |
| 7 | DLL の実測と合計容量 | `work\runtime-files.txt` と `work\spike-summary.txt` |

あわせて、iPhone で見た感じ（遅延、カクつき、音ズレ、H.265 で映ったか）を一言ずつ教えてほしい。

## 5. 片付け

```powershell
powershell -ExecutionPolicy Bypass -File .\spike\pc\Remove-SpikeFirewall.ps1   # 管理者で
```

そのあと `spike\pc\engine` と `spike\pc\work` は消してよい。`work\engine-home` には UxPlay が作るファイルが入るだけで、PC のほかの場所には何も残らない。
