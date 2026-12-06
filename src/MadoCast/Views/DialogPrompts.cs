using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using MadoCast.Engine;

namespace MadoCast.Views
{
    /// <summary>IUserPrompts のアプリ側の実装（M-W01〜M-W03）。</summary>
    internal sealed class DialogPrompts : IUserPrompts
    {
        /// <summary>D-02 と同じく、Windows の「ネットワークの状態」を開く（内部設計 7 章）。</summary>
        public const string NetworkSettingsUri = "ms-settings:network-status";

        private readonly Func<Window> _owner;
        private readonly Action<string> _log;

        public DialogPrompts(Func<Window> owner, Action<string> log)
        {
            _owner = owner;
            _log = log ?? (_ => { });
        }

        public void ShowNoNetwork()
        {
            MessageDialog.Show(_owner(), MessageTexts.W02NoNetwork, new[] { MessageTexts.W02Close }, 0, 0);
        }

        public Task<bool> ConfirmPublicNetworkAsync()
        {
            var answer = MessageDialog.Show(_owner(), MessageTexts.W01PublicNetwork,
                new[] { MessageTexts.W01OpenSettings, MessageTexts.W01StartAnyway }, 0, -1);
            if (answer == 0) OpenNetworkSettings(_log);
            return Task.FromResult(answer == 1);
        }

        public Task<bool> ConfirmStopRecordingAsync()
        {
            var answer = MessageDialog.Show(_owner(), MessageTexts.W03StopRecording,
                new[] { MessageTexts.W03SaveAndStop, MessageTexts.W03Cancel }, 0, 1);
            return Task.FromResult(answer == 0);
        }

        public static void OpenNetworkSettings(Action<string> log)
        {
            try
            {
                Process.Start(new ProcessStartInfo(NetworkSettingsUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                log?.Invoke("ネットワークの設定を開けなかった: " + ex.Message);
            }
        }
    }
}
