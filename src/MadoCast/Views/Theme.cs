using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using MadoCast.Interop;
using Microsoft.Win32;

namespace MadoCast.Views
{
    /// <summary>
    /// Windows の「アプリ モード」（ライト/ダーク）に追従する（外部設計 3 章、内部設計 2 章）。
    /// 配色辞書（Themes/Light.xaml・Dark.xaml）を差し替え、タイトルバーは DWM でダークに合わせる。
    /// </summary>
    internal static class Theme
    {
        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private static readonly Uri LightUri = new Uri("pack://application:,,,/MadoCast;component/Themes/Light.xaml");
        private static readonly Uri DarkUri = new Uri("pack://application:,,,/MadoCast;component/Themes/Dark.xaml");

        private static readonly List<Window> Windows = new List<Window>();
        private static Application _app;
        private static ResourceDictionary _colors;

        public static bool IsDark { get; private set; }

        /// <summary>開いている画面（S-01〜S-03 とダイアログ）。隠し要素もこの一覧を使う。</summary>
        public static IReadOnlyList<Window> OpenWindows
        {
            get { return Windows; }
        }

        public static event EventHandler WindowOpened;

        public static void Initialize(Application app)
        {
            _app = app;
            Apply(ReadIsDark());
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }

        public static void Shutdown()
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }

        /// <summary>画面のコンストラクターで呼ぶ。ハンドルができたらタイトルバーを今のテーマに合わせる。</summary>
        public static void Attach(Window window)
        {
            window.SourceInitialized += (s, e) =>
            {
                Windows.Add(window);
                ApplyTitleBar(window);
                WindowOpened?.Invoke(window, EventArgs.Empty);
            };
            window.Closed += (s, e) => Windows.Remove(window);
        }

        /// <summary>レジストリの AppsUseLightTheme が 0 ならダーク。値が無ければライト。</summary>
        public static bool ReadIsDark()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
            {
                var value = key?.GetValue("AppsUseLightTheme");
                return value is int i && i == 0;
            }
        }

        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // テーマの切替えは General で届く。SystemEvents は別スレッドから呼ぶことがある
            if (e.Category != UserPreferenceCategory.General || _app == null) return;
            _app.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dark = ReadIsDark();
                if (dark != IsDark) Apply(dark);
            }));
        }

        private static void Apply(bool dark)
        {
            IsDark = dark;
            var next = new ResourceDictionary { Source = dark ? DarkUri : LightUri };
            var merged = _app.Resources.MergedDictionaries;
            if (_colors != null) merged.Remove(_colors);
            merged.Insert(0, next);
            _colors = next;
            foreach (var w in Windows) ApplyTitleBar(w);
        }

        private static void ApplyTitleBar(Window window)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero) Dwm.SetInt(hwnd, Dwm.UseImmersiveDarkMode, IsDark ? 1 : 0);
        }
    }
}
