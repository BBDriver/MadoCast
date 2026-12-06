using System;
using System.Runtime.InteropServices;
using MadoCast.Engine;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class CommandLineTests
    {
        [TestMethod]
        public void SimpleArgs_AreNotQuoted()
        {
            Assert.AreEqual("-n MadoCast -nh", CommandLine.Join(new[] { "-n", "MadoCast", "-nh" }));
        }

        [TestMethod]
        public void ArgWithSpace_IsQuoted()
        {
            Assert.AreEqual(@"-rc ""C:\Program Files\MadoCast\engine\uxplayrc""",
                CommandLine.Join(new[] { "-rc", @"C:\Program Files\MadoCast\engine\uxplayrc" }));
        }

        /// <summary>
        /// Windows 自身の分解関数で元の配列に戻ることを確かめる。
        /// uxplay.exe（MinGW の C ランタイム）も同じ規則で分解する。
        /// </summary>
        [DataTestMethod]
        [DataRow(new[] { "plain" })]
        [DataRow(new[] { "with space", "x" })]
        [DataRow(new[] { "" , "empty-before"})]
        [DataRow(new[] { @"C:\Program Files\MadoCast\" })]
        [DataRow(new[] { @"C:\path with\trailing\\" })]
        [DataRow(new[] { "say \"hi\"" })]
        [DataRow(new[] { @"back\""quote" })]
        [DataRow(new[] { @"a\\b", @"\\server\share" })]
        [DataRow(new[] { "tab\there" })]
        [DataRow(new[] { "日本語 の 名前" })]
        public void Join_RoundTripsThroughCommandLineToArgvW(string[] args)
        {
            CollectionAssert.AreEqual(args, Split(CommandLine.Join(args)));
        }

        [TestMethod]
        public void EngineArguments_RoundTrip()
        {
            var s = new AppSettings { ReceiverName = "My iPhone Room", PinMode = PinMode.Fixed, FixedPin = "1234" };
            var args = EngineArguments.Build(s, VideoSink.D3D12, true, @"C:\Users\山田 太郎\AppData\Local\MadoCast\uxplayrc");

            CollectionAssert.AreEqual(args, Split(CommandLine.Join(args)));
        }

        private static string[] Split(string commandLine)
        {
            // 先頭はプログラム名として特別に扱われるため、ダミーを付けてから外す
            var argv = CommandLineToArgvW("uxplay.exe " + commandLine, out var argc);
            if (argv == IntPtr.Zero) throw new InvalidOperationException("CommandLineToArgvW failed");
            try
            {
                var result = new string[argc - 1];
                for (var i = 1; i < argc; i++)
                {
                    result[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
                }
                return result;
            }
            finally
            {
                LocalFree(argv);
            }
        }

        [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
