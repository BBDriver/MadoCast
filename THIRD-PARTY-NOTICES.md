# 同梱しているソフトウェア

MadoCast は GNU General Public License version 3（GPL-3.0）で配布しています。全文は [LICENSE](LICENSE) にあります。

MadoCast の配布物（インストーラーと zip）には、MadoCast 本体のほかに次のソフトウェアを `engine` フォルダに同梱しています。

## UxPlay（受信エンジン）

- 用途: iPhone からの画面ミラーリング（AirPlay）を受信する `engine\bin\uxplay.exe`
- ライセンス: GPL-3.0
- ソース: https://github.com/FDH2/UxPlay
- 使っている版: このリポジトリの [`engine/uxplay.version`](engine/uxplay.version) に書いたコミット。MadoCast から当てている変更は [`engine/patches/`](engine/patches/) にあります（無ければ変更なし）

## MSYS2 UCRT64 のパッケージ（GStreamer、FFmpeg など）

- 用途: 映像・音声の復号と表示（GStreamer とそのプラグイン、FFmpeg の libav）、暗号（OpenSSL）、ほかにそれらが使う DLL
- 入手元: MSYS2 の UCRT64 パッケージをそのまま使っています（MadoCast 側では変更していません）
- ライセンス: パッケージごとに異なります（LGPL-2.1 以降、GPL、Apache-2.0、MIT、BSD など）。配布物の `THIRD-PARTY-NOTICES.md` の末尾に、同梱したパッケージの名前・版・ライセンスの一覧をビルド時に書き足しています
- ソース: MSYS2 のビルド定義は https://github.com/msys2/MINGW-packages 、各版のソース一式は https://repo.msys2.org/mingw/sources/ から入手できます

同梱するファイルは、実際に読み込まれるものを測った一覧（[`engine/runtime-files.txt`](engine/runtime-files.txt)）で決めています。

## 同梱していないもの

- .NET Framework 4.8.1（Windows 11 に入っているものを使います）
- MadoCast 本体は、実行時に外部のライブラリを使っていません
