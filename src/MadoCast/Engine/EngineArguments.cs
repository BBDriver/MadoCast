using System;
using System.Collections.Generic;
using System.Globalization;
using MadoCast.Services;

namespace MadoCast.Engine
{
    /// <summary>
    /// 設定から uxplay.exe の起動引数を組み立てる（内部設計 4 章「起動引数の対応表」）。
    /// OS に触れない純粋な関数で、単体テストの中心。
    /// </summary>
    public static class EngineArguments
    {
        /// <summary>受信に使うポートの先頭。TCP・UDP とも 38700〜38702 を使う。</summary>
        public const int BasePort = 38700;

        /// <summary>
        /// 録画ファイルの接頭辞。作業フォルダからの相対名だけを渡す。
        /// UxPlay は録画先を GStreamer の文字列に埋め込むため、絶対パスの「\」や空白が壊れる（内部設計 4 章）。
        /// 書かれるファイルは「作業フォルダ\rec.番号.形式.mp4」。
        /// </summary>
        public const string RecordingPrefix = "rec";

        /// <param name="settings">設定 9 項目。</param>
        /// <param name="sink">実際に使う出力方式。Auto は呼び出し側で D3D12 か D3D11 に決めてから渡す。</param>
        /// <param name="record">「録画する」がオンか。</param>
        /// <param name="rcFilePath">空の uxplayrc の絶対パス（利用者の ~/.uxplayrc に引きずられないため）。</param>
        /// <param name="sessionPin">
        /// PIN の方式が「毎回ランダム」のときに使う、今回の起動の PIN（NewSessionPin で作る）。
        /// UxPlay に値なしの -pin を渡すと、PIN は接続の瞬間に決まり文字の絵で出力されるだけで、受信待ちの間に表示できないため、
        /// MadoCast が起動のたびに決めて渡す（2026-12-07 製造時に変更）。
        /// </param>
        public static string[] Build(AppSettings settings, VideoSink sink, bool record, string rcFilePath, string sessionPin = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrEmpty(rcFilePath)) throw new ArgumentException("uxplayrc のパスがありません。", nameof(rcFilePath));

            var args = new List<string>();

            // -rc は必ず先頭（UxPlay は他の引数より先にこれを読む）
            args.Add("-rc");
            args.Add(rcFilePath);

            // C-01 受信名。@PC名 を付けない
            args.Add("-n");
            args.Add(CheckReceiverName(settings.ReceiverName));
            args.Add("-nh");

            // C-02 / C-03 PIN
            switch (settings.PinMode)
            {
                case PinMode.None:
                    break;
                case PinMode.Random:
                    args.Add("-pin");
                    args.Add(CheckFixedPin(sessionPin));
                    break;
                case PinMode.Fixed:
                    args.Add("-pin");
                    args.Add(CheckFixedPin(settings.FixedPin));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(settings), settings.PinMode, "PIN の方式が不正です。");
            }

            // C-04 フレームレート（UxPlay の既定は 30 なので常に明示）
            var fps = CheckFrameRate(settings.FrameRate);
            args.Add("-fps");
            args.Add(fps.ToString(CultureInfo.InvariantCulture));

            // C-05 解像度。@ の後ろは C-04 と同じ値
            args.Add("-s");
            args.Add(ResolutionText(settings.Resolution) + "@" + fps.ToString(CultureInfo.InvariantCulture));

            // C-06 H.265。解像度は C-05 を明示しているので 4K にはならない
            if (settings.UseH265)
            {
                args.Add("-h265");
            }

            // C-07 映像の出力方式
            args.Add("-vs");
            args.Add(SinkName(sink));

            // C-08 音声
            args.Add("-as");
            args.Add(settings.AudioEnabled ? "wasapisink" : "0");

            // 録画（接続ごと録画）
            if (record)
            {
                args.Add("-mp4");
                args.Add(RecordingPrefix);
            }

            // 固定: ポートと映像の同期
            args.Add("-p");
            args.Add(BasePort.ToString(CultureInfo.InvariantCulture));
            args.Add("-vsync");
            args.Add("no");

            return args.ToArray();
        }

        /// <summary>「毎回ランダム」の PIN を作る（0001〜9999）。</summary>
        public static string NewSessionPin(Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            return random.Next(1, 10000).ToString("D4", CultureInfo.InvariantCulture);
        }

        /// <summary>今回の起動で表示する PIN。PIN なしなら null。</summary>
        public static string DisplayPin(AppSettings settings, string sessionPin)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            switch (settings.PinMode)
            {
                case PinMode.Random: return sessionPin;
                case PinMode.Fixed: return settings.FixedPin;
                default: return null;
            }
        }

        private static string CheckReceiverName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("受信名が空です。");
            }
            // UxPlay は「-」で始まる値を「値が無い」とみなして起動に失敗する
            if (name[0] == '-')
            {
                throw new ArgumentException("受信名を「-」で始めることはできません。");
            }
            return name;
        }

        private static string CheckFixedPin(string pin)
        {
            // UxPlay の範囲は 0001〜9999（0000 は起動に失敗する）
            if (pin == null || pin.Length != 4 || pin == "0000")
            {
                throw new ArgumentException("固定 PIN は 0001〜9999 の数字 4 桁です。");
            }
            foreach (var c in pin)
            {
                if (c < '0' || c > '9')
                {
                    throw new ArgumentException("固定 PIN は 0001〜9999 の数字 4 桁です。");
                }
            }
            return pin;
        }

        private static int CheckFrameRate(int fps)
        {
            if (fps != 60 && fps != 30)
            {
                throw new ArgumentOutOfRangeException(nameof(fps), fps, "フレームレートは 60 か 30 です。");
            }
            return fps;
        }

        private static string ResolutionText(VideoResolution resolution)
        {
            switch (resolution)
            {
                case VideoResolution.FullHd1080: return "1920x1080";
                case VideoResolution.Hd720: return "1280x720";
                default: throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "解像度が不正です。");
            }
        }

        private static string SinkName(VideoSink sink)
        {
            switch (sink)
            {
                case VideoSink.D3D12: return "d3d12videosink";
                case VideoSink.D3D11: return "d3d11videosink";
                case VideoSink.Auto:
                    throw new ArgumentException("出力方式「自動」は、起動前に D3D12 か D3D11 に決めてから渡してください。", nameof(sink));
                default:
                    throw new ArgumentOutOfRangeException(nameof(sink), sink, "出力方式が不正です。");
            }
        }
    }
}
