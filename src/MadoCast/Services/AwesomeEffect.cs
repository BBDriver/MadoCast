using System;

namespace MadoCast.Services
{
    /// <summary>
    /// 隠し要素 F-18 のキー判定（外部設計 9 章、内部設計 8 章）。a-w-e-s-o-m-e を続けて押すとオン/オフ。
    /// 時刻を渡す純粋なクラス。入力欄にフォーカスがあるときは画面側が渡さない。
    /// </summary>
    public sealed class AwesomeKeys
    {
        public const string Word = "awesome";
        public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(2);

        private int _matched;
        private TimeSpan _last;

        /// <summary>
        /// 押されたキーを 1 つ渡す。英字以外のキーは null。7 文字そろったら true（呼んだ側でオン/オフを切り替える）。
        /// </summary>
        public bool Feed(char? key, TimeSpan now)
        {
            if (_matched > 0 && now - _last > MaxGap) _matched = 0;
            _last = now;

            var c = key.HasValue ? char.ToLowerInvariant(key.Value) : '\0';
            if (c == Word[_matched])
            {
                _matched++;
            }
            else
            {
                // 違うキーで最初から。そのキーが a なら 1 文字目として数える（「aawesome」も通る）
                _matched = c == Word[0] ? 1 : 0;
            }

            if (_matched < Word.Length) return false;
            _matched = 0;
            return true;
        }

        /// <summary>入力欄に移ったときなど、数えている途中を捨てる。</summary>
        public void Reset()
        {
            _matched = 0;
        }
    }

    /// <summary>ある時刻のタイトルバーの色。色は COLORREF（0x00BBGGRR）。</summary>
    public struct AwesomeColors
    {
        public double Hue { get; set; }
        public bool IsBright { get; set; }
        public int Caption { get; set; }
        public int Text { get; set; }
    }

    /// <summary>
    /// 光らせ方（内部設計 8 章）。色相は 1 秒で 1 周、彩度 90%、明るさは 100% と 45% を切り替える。
    /// 明暗の切替えは 1 秒に 3 回を超えない（光過敏への配慮。N-13）。この値はここでだけ決める。
    /// </summary>
    public static class AwesomePalette
    {
        /// <summary>明暗の切替えの回数（1 秒あたり）。明・暗それぞれ 1/3 秒ずつ続く。3 を超えてはいけない（N-13）。</summary>
        public const int BrightnessSwitchesPerSecond = 3;

        public const double Saturation = 0.90;
        public const double BrightValue = 1.00;
        public const double DimValue = 0.45;

        public static AwesomeColors At(TimeSpan elapsed)
        {
            var seconds = Math.Max(0, elapsed.TotalSeconds);
            var hue = (seconds - Math.Floor(seconds)) * 360.0;
            var bright = (long)Math.Floor(seconds * BrightnessSwitchesPerSecond) % 2 == 0;

            byte r, g, b;
            FromHsv(hue, Saturation, bright ? BrightValue : DimValue, out r, out g, out b);
            var luma = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            return new AwesomeColors
            {
                Hue = hue,
                IsBright = bright,
                Caption = ToColorRef(r, g, b),
                // 明るい背景には黒、暗い背景には白でタイトルを読めるようにする
                Text = luma > 0.6 ? ToColorRef(0, 0, 0) : ToColorRef(255, 255, 255),
            };
        }

        public static int ToColorRef(byte r, byte g, byte b)
        {
            return r | (g << 8) | (b << 16);
        }

        public static void FromHsv(double hue, double s, double v, out byte r, out byte g, out byte b)
        {
            var h = (hue % 360 + 360) % 360 / 60.0;
            var c = v * s;
            var x = c * (1 - Math.Abs(h % 2 - 1));
            var m = v - c;
            double rr, gg, bb;
            if (h < 1) { rr = c; gg = x; bb = 0; }
            else if (h < 2) { rr = x; gg = c; bb = 0; }
            else if (h < 3) { rr = 0; gg = c; bb = x; }
            else if (h < 4) { rr = 0; gg = x; bb = c; }
            else if (h < 5) { rr = x; gg = 0; bb = c; }
            else { rr = c; gg = 0; bb = x; }
            r = (byte)Math.Round((rr + m) * 255);
            g = (byte)Math.Round((gg + m) * 255);
            b = (byte)Math.Round((bb + m) * 255);
        }
    }
}
