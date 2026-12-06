using System;
using System.IO;
using MadoCast.Services;
using MadoCast.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.ViewModels
{
    /// <summary>S-02 設定画面（外部設計 5・6 章、M-W05）。</summary>
    [TestClass]
    public class SettingsViewModelTests
    {
        private AppSettings _current;
        private SettingsViewModel _vm;
        private bool? _closedWith;
        private int _asked;
        private UnsavedChoice _answer;
        private int _writeChecks;

        [TestInitialize]
        public void Setup()
        {
            _current = new AppSettings();
            Create();
        }

        private void Create()
        {
            _closedWith = null;
            _vm = new SettingsViewModel(_current, folder =>
            {
                _writeChecks++;
                return true;
            });
            _vm.CloseRequested += (s, saved) => _closedWith = saved;
            _vm.AskUnsaved = () =>
            {
                _asked++;
                return _answer;
            };
        }

        [TestMethod]
        public void Opens_WithCurrentValues()
        {
            _current.ReceiverName = "Living PC";
            _current.PinMode = PinMode.Fixed;
            _current.FrameRate = 30;
            _current.Resolution = VideoResolution.Hd720;
            _current.VideoSink = VideoSink.D3D11;
            _current.AudioEnabled = false;
            Create();

            Assert.AreEqual("Living PC", _vm.ReceiverName);
            Assert.IsTrue(_vm.IsPinFixed);
            Assert.IsTrue(_vm.IsFixedPinEnabled);
            Assert.IsTrue(_vm.Is30Fps);
            Assert.IsFalse(_vm.Is60Fps);
            Assert.IsTrue(_vm.Is720);
            Assert.IsTrue(_vm.IsSinkD3D11);
            Assert.IsFalse(_vm.AudioEnabled);
            Assert.AreEqual(@"ビデオ\MadoCast", _vm.RecordingFolderText);
            Assert.IsFalse(_vm.IsDirty);
            Assert.IsFalse(_vm.HasErrors);
        }

        [TestMethod]
        public void Save_ReturnsEditedCopyAndLeavesCurrentUntouched()
        {
            _vm.ReceiverName = "Living PC";
            _vm.IsPinRandom = true;
            _vm.Is30Fps = true;
            _vm.Is720 = true;
            _vm.UseH265 = true;
            _vm.IsSinkD3D12 = true;
            _vm.AudioEnabled = false;

            _vm.SaveCommand.Execute(null);

            Assert.AreEqual(true, _closedWith);
            var r = _vm.Result;
            Assert.AreEqual("Living PC", r.ReceiverName);
            Assert.AreEqual(PinMode.Random, r.PinMode);
            Assert.AreEqual(30, r.FrameRate);
            Assert.AreEqual(VideoResolution.Hd720, r.Resolution);
            Assert.IsTrue(r.UseH265);
            Assert.AreEqual(VideoSink.D3D12, r.VideoSink);
            Assert.IsFalse(r.AudioEnabled);
            Assert.AreEqual(AppSettings.DefaultReceiverName, _current.ReceiverName, "保存するまで元の設定は変えない");
            Assert.IsTrue(_vm.ConfirmClose(), "保存後は聞かずに閉じる");
            Assert.AreEqual(0, _asked);
        }

        [TestMethod]
        public void InvalidInput_ShowsReasonAndDisablesSave()
        {
            _vm.ReceiverName = "-Mado";

            Assert.AreEqual("受信名の先頭にハイフンは使えません。", _vm.ReceiverNameError);
            Assert.IsTrue(_vm.HasErrors);
            Assert.IsFalse(_vm.SaveCommand.CanExecute(null));

            _vm.ReceiverName = "Mado";

            Assert.IsNull(_vm.ReceiverNameError);
            Assert.IsTrue(_vm.SaveCommand.CanExecute(null));
        }

        [TestMethod]
        public void FixedPin_CheckedOnlyWhenFixed()
        {
            _vm.FixedPin = "0000";
            Assert.IsNull(_vm.FixedPinError, "「なし」のときは C-03 を見ない");
            Assert.IsFalse(_vm.IsFixedPinEnabled);

            _vm.IsPinFixed = true;

            Assert.IsTrue(_vm.IsFixedPinEnabled);
            Assert.AreEqual("0001〜9999 の数字 4 桁にしてください。", _vm.FixedPinError);
            Assert.IsFalse(_vm.SaveCommand.CanExecute(null));
        }

        [TestMethod]
        public void ChooseFolder_SetsFolderAndChecksIt()
        {
            string asked = null;
            var picked = Path.GetTempPath();
            _vm.PickFolder = start =>
            {
                asked = start;
                return picked;
            };

            _vm.ChooseFolderCommand.Execute(null);

            StringAssert.EndsWith(asked, "MadoCast", "初期値なら ビデオ\\MadoCast から開く");
            Assert.AreEqual(picked, _vm.RecordingFolder);
            Assert.AreEqual(picked, _vm.RecordingFolderText);
            Assert.IsNull(_vm.RecordingFolderError);
            Assert.IsTrue(_vm.IsDirty);
        }

        [TestMethod]
        public void ChooseFolder_CancelKeepsFolder()
        {
            _vm.PickFolder = start => null;

            _vm.ChooseFolderCommand.Execute(null);

            Assert.AreEqual("", _vm.RecordingFolder);
            Assert.IsFalse(_vm.IsDirty);
        }

        [TestMethod]
        public void FolderWriteCheck_RunsOnlyWhenFolderChanges()
        {
            var before = _writeChecks;
            _vm.PickFolder = start => Path.GetTempPath();
            _vm.ChooseFolderCommand.Execute(null);
            var afterPick = _writeChecks;

            _vm.ReceiverName = "A";
            _vm.ReceiverName = "AB";

            Assert.AreEqual(before + 1, afterPick);
            Assert.AreEqual(afterPick, _writeChecks, "受信名を打つたびに書き込みを試さない");
        }

        [TestMethod]
        public void Reset_RestoresDefaultsWithoutSaving()
        {
            _current.ReceiverName = "Living PC";
            _current.UseH265 = true;
            _current.RecordingFolder = Path.GetTempPath();
            Create();

            _vm.ResetCommand.Execute(null);

            Assert.AreEqual(AppSettings.DefaultReceiverName, _vm.ReceiverName);
            Assert.IsFalse(_vm.UseH265);
            Assert.AreEqual("", _vm.RecordingFolder);
            Assert.IsTrue(_vm.IsDirty);
            Assert.IsNull(_closedWith, "保存するまで閉じない");
            Assert.AreEqual("Living PC", _current.ReceiverName);
        }

        // ------------------------------------------------ M-W05

        [TestMethod]
        public void Close_NotDirty_DoesNotAsk()
        {
            Assert.IsTrue(_vm.ConfirmClose());
            Assert.AreEqual(0, _asked);
            Assert.IsNull(_vm.Result);
        }

        [TestMethod]
        public void Close_ChangedBackToOriginal_DoesNotAsk()
        {
            _vm.ReceiverName = "X";
            _vm.ReceiverName = AppSettings.DefaultReceiverName;

            Assert.IsTrue(_vm.ConfirmClose());
            Assert.AreEqual(0, _asked);
        }

        [TestMethod]
        public void Close_Dirty_SaveAndClose()
        {
            _vm.ReceiverName = "Living PC";
            _answer = UnsavedChoice.Save;

            Assert.IsTrue(_vm.ConfirmClose());
            Assert.AreEqual(1, _asked);
            Assert.AreEqual("Living PC", _vm.Result.ReceiverName);
        }

        [TestMethod]
        public void Close_Dirty_Discard()
        {
            _vm.ReceiverName = "Living PC";
            _answer = UnsavedChoice.Discard;

            Assert.IsTrue(_vm.ConfirmClose());
            Assert.IsNull(_vm.Result);
        }

        [TestMethod]
        public void Close_Dirty_Cancel_StaysOpen()
        {
            _vm.ReceiverName = "Living PC";
            _answer = UnsavedChoice.Cancel;

            Assert.IsFalse(_vm.ConfirmClose());
            Assert.IsNull(_vm.Result);
        }

        [TestMethod]
        public void Close_Dirty_SaveWithErrors_StaysOpen()
        {
            _vm.ReceiverName = "";
            _answer = UnsavedChoice.Save;

            Assert.IsFalse(_vm.ConfirmClose(), "入力に誤りがあれば保存せず、画面に残って理由を見せる");
            Assert.IsNull(_vm.Result);
        }

        [TestMethod]
        public void CancelButton_RequestsCloseWithoutSaving()
        {
            _vm.CancelCommand.Execute(null);

            Assert.AreEqual(false, _closedWith);
        }

        [TestMethod]
        public void LogFolderButton_RaisesRequest()
        {
            var raised = false;
            _vm.LogFolderRequested += (s, e) => raised = true;

            _vm.OpenLogFolderCommand.Execute(null);

            Assert.IsTrue(raised);
        }
    }
}
