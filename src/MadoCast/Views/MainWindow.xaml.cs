using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using MadoCast.Interop;
using MadoCast.Services;
using MadoCast.ViewModels;

namespace MadoCast.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly Action<string> _log;
        private bool _closeConfirmed;
        private bool _closing;

        public MainWindow(MainViewModel viewModel, Action<string> log, WindowPosition? savedPosition = null)
        {
            InitializeComponent();
            Theme.Attach(this);
            _viewModel = viewModel;
            _log = log ?? (_ => { });
            DataContext = viewModel;
            viewModel.ShowFileRequested += (s, path) => ShowInExplorer(path);

            // 位置はピクセルで自分で決める（前回の位置か、主ディスプレイの中央。内部設計 6 章）
            WindowStartupLocation = WindowStartupLocation.Manual;
            SourceInitialized += (s, e) => PlaceAtStart(savedPosition);
            LocationChanged += (s, e) => RememberPosition();
        }

        /// <summary>最後に「元のサイズ」で置かれていた位置。終了時に settings.json に書く。</summary>
        public WindowPosition? LastPosition { get; private set; }

        /// <summary>2 つ目の MadoCast から呼ばれたとき（M-W04）。最小化を戻して前に出す。</summary>
        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
        }

        private void PlaceAtStart(WindowPosition? saved)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            User32.RECT rect;
            if (!User32.GetWindowRect(hwnd, out rect)) return;
            var areas = User32.WorkAreas().Select(ToPixelRect).ToList();
            var at = WindowPlacement.Decide(saved, rect.Right - rect.Left, rect.Bottom - rect.Top, areas, ToPixelRect(User32.PrimaryWorkArea()));
            User32.MoveWindow(hwnd, at.Left, at.Top);
            if (saved != null && (saved.Value.Left != at.Left || saved.Value.Top != at.Top))
            {
                _log("前回の位置が画面の外のため、主ディスプレイの中央に開く");
            }
            RememberPosition();
        }

        private void RememberPosition()
        {
            if (WindowState != WindowState.Normal) return;
            var hwnd = new WindowInteropHelper(this).Handle;
            User32.RECT rect;
            if (hwnd != IntPtr.Zero && User32.GetWindowRect(hwnd, out rect)) LastPosition = new WindowPosition(rect.Left, rect.Top);
        }

        private static PixelRect ToPixelRect(User32.RECT r)
        {
            return new PixelRect(r.Left, r.Top, r.Right, r.Bottom);
        }

        /// <summary>「×」で閉じると受信も止めて終了する（常駐しない）。録画中は M-W03 で確かめる。</summary>
        protected override async void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_closeConfirmed || e.Cancel) return;

            e.Cancel = true;
            if (_closing) return;
            _closing = true;
            try
            {
                if (await _viewModel.CloseAsync())
                {
                    _closeConfirmed = true;
                    // Closing の最中（同期で終わったとき）に Close は呼べないので、抜けてから閉じ直す
                    _ = Dispatcher.BeginInvoke(new Action(Close));
                }
            }
            finally
            {
                _closing = false;
            }
        }

        /// <summary>M-I01 の「フォルダを開く」。保存したファイルを選んだ状態でエクスプローラーを開く。</summary>
        private void ShowInExplorer(string path)
        {
            try
            {
                var args = File.Exists(path) ? "/select,\"" + path + "\"" : "\"" + Path.GetDirectoryName(path) + "\"";
                Process.Start("explorer.exe", args);
            }
            catch (Exception ex)
            {
                _log("フォルダを開けなかった: " + ex.Message);
            }
        }
    }
}
