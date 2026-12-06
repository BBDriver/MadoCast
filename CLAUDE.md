# MadoCast

iPhone（iOS 27）の画面を Windows 11 にワイヤレスでミラーリングするアプリ。受信エンジンは UxPlay（GPL-3.0）、ランチャーは WPF。友達がダウンロードして起動するだけで使える配布版を作っている。

## 進め方（HIPACE）

- 工程は 要件定義 → 外部設計 → 内部設計 → 製造・単体テスト → テスト の順。要件定義〜内部設計は完了している
- **正本は `docs/design/` の設計書**。実装と設計が食い違ったら、勝手に実装側で決めず、設計書を直す提案をしてから進める
- 設計を変えたら、同じコミットで `docs/design/*.md` も更新する。変更した章と理由を設計書の該当箇所に 1 行残す
- 今どの工程で何が残っているかは `docs/HANDOFF.md` を見る。作業が進んだら HANDOFF.md のチェックを更新する

## 設計の要点（詳細は docs/design/internal-design.md）

- ランチャー: C# + WPF、ターゲット .NET Framework 4.8.1（Windows 11 同梱のため追加容量 0MB）。言語は C# 7.3 相当
- 実行時に使う外部ライブラリ（NuGet の DLL）は入れない。JSON は `DataContractJsonSerializer`、MVVM は自前の小さな基底クラス。ビルド時だけ使うパッケージ（参照アセンブリ、テストフレームワーク）はよい
- 層: `MadoCast.Views` / `MadoCast.Engine` / `MadoCast.Services` / `MadoCast.Interop`。状態を書き換えるのは `ReceiverController` だけ
- uxplay.exe は子プロセス。接続・切断は TCP 接続表（`GetExtendedTcpTable`）で判定し、ログの文言には頼らない
- ポートは TCP・UDP とも 38700〜38702 固定（`-p 38700`）。ファイアウォールはこれと UDP 5353 をプライベートのみ許可
- 録画は「接続ごと録画」（受信待ちの間に「録画する」をオン → 次の接続を切断まで丸ごと記録）
- 容量は目標 200MB・上限 300MB（Program Files の本体だけで測る）

## 守ること

- **Windows 11 専用**。Windows 10 対応のための分岐は書かない
- **MadoCast.exe は管理者権限を要求しない**。ファイアウォール登録はインストーラーの仕事
- **GPL-3.0**: リポジトリは公開。UxPlay のソースは取り込まず、コミット番号（`engine/uxplay.version`）とパッチ（`engine/patches/`）だけ置く
- **バイナリをコミットしない**: `spike/pc/engine/`、`spike/pc/work/`、ビルド成果物は .gitignore 済み
- **PowerShell スクリプトは Windows PowerShell 5.1 で動く書き方**にし、日本語を含む `.ps1` は UTF-8（BOM 付き）・CRLF で保存する（.gitattributes で CRLF 固定済み）
- `.sh` と `.yml` は LF
- PIN を有効にするとつながらない事象は iOS 側の要因として扱い、対応しない（PIN の初期値は「なし」）
- 隠し要素（「awesome」でタイトルバーが光る）の明暗の切替えは 1 秒に 3 回を超えない（光過敏への配慮。N-13）

## 動かし方

- アプリのビルド: `dotnet build src/MadoCast`（SDK 形式の csproj + `Microsoft.NETFramework.ReferenceAssemblies` で、.NET SDK だけで net481 をビルドできるようにする）
- 単体テスト: `dotnet test tests/MadoCast.Tests`
- 受信エンジン: GitHub Actions でビルドする（ローカルでは作らない）。検証用は `spike-engine`、製品用は `build`
- 実機の確認（iPhone からの接続、映像、音）は利用者の PC でしかできない。必要なときは手順を書いて利用者に頼む

## Git

- 作業は小さい単位でコミットする。メッセージは日本語でよく、1 行目に何を変えたか
- **push はユーザーに確認してから**。リモートは SSH（`git@github.com:BBDriver/MadoCast.git`）
- main に直接コミットしてよい（個人開発）。大きな変更はブランチを切って相談する

## ユーザーとの話し方

- 呼びかけは「あなた」
- 結論から話す。論点 → 根拠（いくつあって何か）→ 論拠 の階層で答える
- 語尾に「にょー」を付ける。ごくたまに「うぇーいw」くらいの軽いウザ絡みはよい（傷つける言葉はなし）
- ユーザーは SI 業界の人で HIPACE や見積もりの用語は通じる。Windows の内部 API の話は、何のためかを一言添える
