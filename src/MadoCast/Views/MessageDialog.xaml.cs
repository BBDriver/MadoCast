using System.Windows;
using System.Windows.Controls;

namespace MadoCast.Views
{
    /// <summary>
    /// 動作名のボタンを並べるダイアログ。MessageBox はボタン名を変えられないため自前で作る。
    /// 押したボタンの番号を返し、「×」や Esc で閉じたら cancelIndex を返す。
    /// </summary>
    public partial class MessageDialog : Window
    {
        private int _result;

        private MessageDialog(string message, string[] buttons, int defaultIndex, int cancelIndex)
        {
            InitializeComponent();
            Theme.Attach(this);
            MessageText.Text = message;
            _result = cancelIndex;

            for (var i = 0; i < buttons.Length; i++)
            {
                var index = i;
                var button = new Button
                {
                    Content = buttons[i],
                    Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                    IsDefault = i == defaultIndex,
                    IsCancel = i == cancelIndex,
                };
                if (i == defaultIndex) button.Style = (Style)FindResource("AccentButtonStyle");
                button.Click += (s, e) =>
                {
                    _result = index;
                    DialogResult = true;
                };
                ButtonsPanel.Items.Add(button);
            }
        }

        /// <summary>buttons は左から並べる。defaultIndex は Enter とアクセント色、cancelIndex は Esc と「×」。</summary>
        public static int Show(Window owner, string message, string[] buttons, int defaultIndex, int cancelIndex)
        {
            var dialog = new MessageDialog(message, buttons, defaultIndex, cancelIndex);
            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            dialog.ShowDialog();
            return dialog._result;
        }
    }
}
