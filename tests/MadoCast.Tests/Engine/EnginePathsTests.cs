using System;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class EnginePathsTests
    {
        private static readonly EnginePaths Paths =
            new EnginePaths(@"C:\Program Files\MadoCast", @"C:\Users\taro\AppData\Local");

        [TestMethod]
        public void InstallPaths()
        {
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\bin\uxplay.exe", Paths.UxplayExe);
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\uxplayrc", Paths.RcFile);
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\lib\gstreamer-1.0", Paths.PluginDirectory);
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\libexec\gstreamer-1.0\gst-plugin-scanner.exe", Paths.PluginScanner);
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\messages.json", Paths.MessagesFile);
            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\manifest.json", Paths.ManifestFile);
        }

        [TestMethod]
        public void DataPaths()
        {
            Assert.AreEqual(@"C:\Users\taro\AppData\Local\MadoCast\engine-home", Paths.WorkDirectory);
            Assert.AreEqual(@"C:\Users\taro\AppData\Local\MadoCast\gst-registry.bin", Paths.RegistryFile);
            Assert.AreEqual(@"C:\Users\taro\AppData\Local\MadoCast\logs", Paths.LogDirectory);
        }

        [TestMethod]
        public void Environment_PinsGStreamerToBundledFiles()
        {
            var env = Paths.BuildEnvironment(@"C:\WINDOWS");

            Assert.AreEqual(@"C:\Program Files\MadoCast\engine\bin;C:\WINDOWS\System32;C:\WINDOWS", env["PATH"]);
            Assert.AreEqual(Paths.WorkDirectory, env["HOME"]);
            Assert.AreEqual(Paths.PluginDirectory, env["GST_PLUGIN_SYSTEM_PATH_1_0"]);
            Assert.AreEqual(Paths.PluginDirectory, env["GST_PLUGIN_PATH_1_0"]);
            Assert.AreEqual(Paths.PluginScanner, env["GST_PLUGIN_SCANNER"]);
            Assert.AreEqual(Paths.RegistryFile, env["GST_REGISTRY_1_0"]);
            Assert.AreEqual(6, env.Count);
        }

        [TestMethod]
        public void ForCurrentApp_UsesExeFolderWithoutTrailingSeparator()
        {
            var p = EnginePaths.ForCurrentApp();

            Assert.IsFalse(p.AppDirectory.EndsWith(@"\", StringComparison.Ordinal));
            StringAssert.EndsWith(p.UxplayExe, @"\engine\bin\uxplay.exe");
        }

        [DataTestMethod]
        [DataRow(null, @"C:\x")]
        [DataRow("", @"C:\x")]
        [DataRow(@"C:\x", null)]
        [DataRow(@"C:\x", "")]
        public void MissingDirectories_AreRejected(string app, string local)
        {
            Assert.ThrowsException<ArgumentException>(() => new EnginePaths(app, local));
        }
    }
}
