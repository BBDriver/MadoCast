using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MadoCast.Interop;
using MadoCast.Services;

namespace MadoCast.Views
{
    /// <summary>
    /// 隠し要素 F-18 の画面側（内部設計 8 章）。S-01〜S-03 のキー入力を 1 か所で受け、
    /// 「awesome」でタイトルバーの色を DWM で 1 秒に約 30 回書き換える。タイトルバーは自分で描かない。
    /// </summary>
    internal static class AwesomeTitleBar
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(33);
        private static readonly AwesomeKeys Keys = new AwesomeKeys();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly Stopwatch Elapsed = new Stopwatch();

        private static DispatcherTimer _timer;
        private static Action<string> _log;
        private static bool _installed;

        public static bool IsOn { get; private set; }

        public static void Install(Action<string> log)
        {
            if (_installed) return;
            _installed = true;
            _log = log ?? (_ => { });
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown));
            Theme.WindowOpened += (s, e) =>
            {
                // オンの間に開いた画面も、表示時から光らせる
                var w = s as Window;
                if (IsOn && w != null && IsTarget(w)) Paint(w, AwesomePalette.At(Elapsed.Elapsed));
            };
        }

        /// <summary>対象は S-01〜S-03。確認ダイアログ（MessageDialog）は含めない（外部設計 9 章）。</summary>
        private static bool IsTarget(Window w)
        {
            return w is MainWindow || w is SettingsWindow || w is DiagnosticsWindow;
        }

        private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var window = sender as Window;
            if (window == null || !IsTarget(window)) return;

            if (IsTyping(Keyboard.FocusedElement))
            {
                // 受信名を「awesome」にしたい人の邪魔をしない
                Keys.Reset();
                return;
            }

            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifierOnly(key)) return;  // 大文字で打つ Shift などは数えない

            char? letter = null;
            var mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows);
            if (key >= Key.A && key <= Key.Z && mods == ModifierKeys.None) letter = (char)('a' + (key - Key.A));

            if (Keys.Feed(letter, Clock.Elapsed)) Toggle();
        }

        private static bool IsTyping(IInputElement focused)
        {
            if (focused is TextBoxBase || focused is PasswordBox) return true;
            var combo = focused as ComboBox;
            return combo != null && combo.IsEditable;
        }

        private static bool IsModifierOnly(Key key)
        {
            switch (key)
            {
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                case Key.RightAlt:
                case Key.LWin:
                case Key.RWin:
                case Key.CapsLock:
                    return true;
                default:
                    return false;
            }
        }

        public static void Toggle()
        {
            if (IsOn)
            {
                TurnOff();
            }
            else
            {
                TurnOn();
            }
        }

        private static void TurnOn()
        {
            IsOn = true;
            Elapsed.Restart();
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Interval };
                _timer.Tick += (s, e) => PaintAll();
            }
            _timer.Start();
            PaintAll();
            _log("隠し要素 オン");
        }

        private static void TurnOff()
        {
            IsOn = false;
            _timer?.Stop();
            Elapsed.Reset();
            foreach (var w in Targets())
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) continue;
                Dwm.SetInt(hwnd, Dwm.CaptionColor, Dwm.ColorDefault);
                Dwm.SetInt(hwnd, Dwm.TextColor, Dwm.ColorDefault);
            }
            _log("隠し要素 オフ");
        }

        private static void PaintAll()
        {
            var colors = AwesomePalette.At(Elapsed.Elapsed);
            foreach (var w in Targets()) Paint(w, colors);
        }

        private static void Paint(Window w, AwesomeColors colors)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            Dwm.SetInt(hwnd, Dwm.CaptionColor, colors.Caption);
            Dwm.SetInt(hwnd, Dwm.TextColor, colors.Text);
        }

        private static Window[] Targets()
        {
            return Theme.OpenWindows.Where(IsTarget).ToArray();
        }
    }
}
