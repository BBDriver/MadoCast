using System;
using System.Runtime.InteropServices;
using System.Windows;
using MadoCast.ViewModels;

namespace MadoCast.Views
{
    public partial class DiagnosticsWindow : Window
    {
        public DiagnosticsWindow(DiagnosticsViewModel viewModel, Action<string> log)
        {
            InitializeComponent();
            Theme.Attach(this);
            DataContext = viewModel;

            viewModel.CloseRequested += (s, e) => Close();
            viewModel.NetworkSettingsRequested += (s, e) => DialogPrompts.OpenNetworkSettings(log);
            viewModel.CopyToClipboard = text =>
            {
                try
                {
                    Clipboard.SetText(text);
                }
                catch (COMException ex)
                {
                    // ほかのアプリがクリップボードを開いていると失敗することがある
                    log?.Invoke("クリップボードに入れられなかった: " + ex.Message);
                }
            };
            // 開くと自動で点検を始める（外部設計 5 章）
            ContentRendered += (s, e) => { var _ = viewModel.RunAsync(); };
        }
    }
}
