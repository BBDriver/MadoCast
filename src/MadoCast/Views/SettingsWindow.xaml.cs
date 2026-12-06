using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using MadoCast.Interop;
using MadoCast.ViewModels;

namespace MadoCast.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly SettingsViewModel _viewModel;

        public SettingsWindow(SettingsViewModel viewModel)
        {
            InitializeComponent();
            Theme.Attach(this);
            _viewModel = viewModel;
            DataContext = viewModel;

            viewModel.PickFolder = PickFolder;
            viewModel.AskUnsaved = AskUnsaved;
            viewModel.CloseRequested += (s, saved) => Close();
            Loaded += (s, e) => ReceiverNameBox.Focus();
        }

        /// <summary>「×」・Esc・「キャンセル」はすべてここを通る。未保存なら M-W05。</summary>
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !_viewModel.ConfirmClose()) e.Cancel = true;
        }

        private string PickFolder(string current)
        {
            var start = System.IO.Directory.Exists(current) ? current : System.IO.Path.GetDirectoryName(current);
            return FolderPicker.Show(new WindowInteropHelper(this).Handle, "録画の保存先を選んでください", start);
        }

        private UnsavedChoice AskUnsaved()
        {
            var answer = MessageDialog.Show(this, MessageTexts.W05Unsaved,
                new[] { MessageTexts.W05SaveAndClose, MessageTexts.W05CloseWithoutSaving, MessageTexts.W05Cancel }, 0, 2);
            switch (answer)
            {
                case 0: return UnsavedChoice.Save;
                case 1: return UnsavedChoice.Discard;
                default: return UnsavedChoice.Cancel;
            }
        }
    }
}
