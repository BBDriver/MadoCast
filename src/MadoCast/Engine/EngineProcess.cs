using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MadoCast.Interop;

namespace MadoCast.Engine
{
    /// <summary>
    /// uxplay.exe を「コンソールを出さない子プロセス」として起動し、出力を 1 行ずつ渡し、
    /// Ctrl+C → 強制終了の順で止める（内部設計 4 章）。
    /// </summary>
    public sealed class EngineProcess : IEngineProcess
    {
        /// <summary>内部設計 4 章: 5 秒で終わらなければ強制終了。</summary>
        public static readonly TimeSpan DefaultStopTimeout = TimeSpan.FromSeconds(5);

        // AttachConsole と「Ctrl+C を無視する」設定はプロセス全体に効くので、同時に 1 つしか送らない
        private static readonly object ConsoleLock = new object();

        private Process _process;
        private int _stopRequested;
        private int _exitedRaised;

        public event EventHandler<EngineOutputEventArgs> OutputReceived;
        public event EventHandler<EngineExitedEventArgs> Exited;

        public int ProcessId { get; private set; }

        public bool HasExited
        {
            get { return _process == null || _process.HasExited; }
        }

        public void Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory, IDictionary<string, string> environment)
        {
            if (_process != null) throw new InvalidOperationException("EngineProcess は 1 回しか起動できません。");
            if (string.IsNullOrEmpty(fileName)) throw new ArgumentException("起動するファイルがありません。", nameof(fileName));

            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = CommandLine.Join(arguments ?? new string[0]),
                WorkingDirectory = workingDirectory ?? "",
                UseShellExecute = false,
                // 見えないコンソールを持たせる（Ctrl+C を送る先になる）
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            if (environment != null)
            {
                foreach (var pair in environment)
                {
                    psi.EnvironmentVariables[pair.Key] = pair.Value;
                }
            }

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.OutputDataReceived += (s, e) => OnOutput(e.Data, false);
            process.ErrorDataReceived += (s, e) => OnOutput(e.Data, true);
            process.Exited += OnProcessExited;

            _process = process;
            process.Start();
            ProcessId = process.Id;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        public async Task<StopResult> StopAsync(TimeSpan timeout)
        {
            var process = _process;
            if (process == null || process.HasExited)
            {
                return StopResult.AlreadyExited;
            }
            Interlocked.Exchange(ref _stopRequested, 1);

            var exited = await Task.Run(() => SendCtrlCAndWait(process, timeout)).ConfigureAwait(false);
            if (exited)
            {
                return StopResult.Graceful;
            }

            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
                // 強制終了の直前に自分で終わった
                return StopResult.Graceful;
            }
            catch (Win32Exception)
            {
                // 終了処理中で Kill できない。終わるのを待つ
            }
            await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
            return StopResult.Killed;
        }

        public void Dispose()
        {
            var process = _process;
            if (process == null) return;
            try
            {
                if (!process.HasExited)
                {
                    Interlocked.Exchange(ref _stopRequested, 1);
                    process.Kill();
                    process.WaitForExit(2000);
                }
            }
            catch (InvalidOperationException)
            {
            }
            catch (Win32Exception)
            {
            }
            process.Dispose();
        }

        /// <summary>
        /// uxplay.exe のコンソールにつなぎ、自分は Ctrl+C を無視する設定にしてから Ctrl+C を送る。
        /// 無視の設定は子プロセスに引き継がれるため、相手が終わる（または時間切れ）まで待ってから必ず元に戻す。
        /// </summary>
        private static bool SendCtrlCAndWait(Process process, TimeSpan timeout)
        {
            lock (ConsoleLock)
            {
                var ignoring = false;
                try
                {
                    // MadoCast.exe は元からコンソールを持たないが、念のため手放してからつなぐ
                    Kernel32.FreeConsole();
                    if (!Kernel32.AttachConsole((uint)process.Id))
                    {
                        // 既に終わった、またはコンソールが無い
                        return process.WaitForExit(0);
                    }
                    ignoring = Kernel32.SetConsoleCtrlHandler(IntPtr.Zero, true);
                    Kernel32.GenerateConsoleCtrlEvent(Kernel32.CtrlCEvent, 0);
                    Kernel32.FreeConsole();
                    return process.WaitForExit((int)timeout.TotalMilliseconds);
                }
                finally
                {
                    if (ignoring)
                    {
                        Kernel32.SetConsoleCtrlHandler(IntPtr.Zero, false);
                    }
                }
            }
        }

        private void OnOutput(string line, bool isError)
        {
            // null は出力の終わり
            if (line == null) return;
            OutputReceived?.Invoke(this, new EngineOutputEventArgs(line, isError));
        }

        private void OnProcessExited(object sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _exitedRaised, 1) != 0) return;

            var process = (Process)sender;
            // 引数なしの WaitForExit は、非同期で読んでいる出力を最後まで読み終えるまで待つ
            process.WaitForExit();
            Exited?.Invoke(this, new EngineExitedEventArgs(process.ExitCode, Volatile.Read(ref _stopRequested) != 0));
        }
    }
}
