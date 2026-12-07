using System;
using System.Collections.Generic;
using System.Linq;

namespace MadoCast.Services
{
    /// <summary>画面上の長方形（ピクセル。右・下は含まない）。</summary>
    public struct PixelRect
    {
        public PixelRect(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }

        public int Width
        {
            get { return Right - Left; }
        }

        public int Height
        {
            get { return Bottom - Top; }
        }
    }

    /// <summary>
    /// メイン画面を開く位置（内部設計 6 章）。前回の位置が今のモニターのどれにも見えなければ主ディスプレイの中央。
    /// 位置はピクセルで覚える（モニターごとに拡大率が違っても、どのモニターに出すかがぶれない）。
    /// </summary>
    public static class WindowPlacement
    {
        /// <summary>タイトルバーとみなす高さ。ここが掴めればウィンドウを動かせる。</summary>
        public const int TitleHeight = 32;

        /// <summary>タイトルバーがこれだけ見えていれば「画面の中」とする。</summary>
        public const int MinVisibleWidth = 64;
        public const int MinVisibleHeight = 16;

        /// <summary>前回の位置（左上）と今の大きさで、タイトルバーがどこかのモニターの作業領域に十分見えるか。</summary>
        public static bool IsReachable(WindowPosition position, int width, int height, IEnumerable<PixelRect> workAreas)
        {
            var title = new PixelRect(position.Left, position.Top, position.Left + width, position.Top + Math.Min(TitleHeight, height));
            var needW = Math.Min(MinVisibleWidth, title.Width);
            var needH = Math.Min(MinVisibleHeight, title.Height);
            return (workAreas ?? Enumerable.Empty<PixelRect>()).Any(a =>
            {
                var w = Math.Min(title.Right, a.Right) - Math.Max(title.Left, a.Left);
                var h = Math.Min(title.Bottom, a.Bottom) - Math.Max(title.Top, a.Top);
                return w >= needW && h >= needH;
            });
        }

        /// <summary>作業領域の中央に置くときの左上。</summary>
        public static WindowPosition CenterIn(PixelRect area, int width, int height)
        {
            return new WindowPosition(area.Left + (area.Width - width) / 2, area.Top + Math.Max(0, (area.Height - height) / 2));
        }

        /// <summary>開く位置を決める。</summary>
        public static WindowPosition Decide(WindowPosition? saved, int width, int height, IEnumerable<PixelRect> workAreas, PixelRect primary)
        {
            if (saved != null && IsReachable(saved.Value, width, height, workAreas)) return saved.Value;
            return CenterIn(primary, width, height);
        }
    }
}
