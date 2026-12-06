using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using MadoCast.ViewModels;

namespace MadoCast.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly Action<string> _log;
        private bool _closeConfirmed;
        private bool _closing;

        public MainWindow(MainViewModel viewModel, Action<string> log)
        {
            InitializeComponent();
            Theme.Attach(this);
            _viewModel = viewModel;
            _log = log ?? (_ => { });
            DataContext = viewModel;
            viewModel.ShowFileRequested += (s, path) => ShowInExplorer(path);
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
