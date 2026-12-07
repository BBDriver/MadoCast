using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MadoCast.Services
{
    /// <summary>前回のメイン画面の位置（画面上のピクセル。左上の角）。</summary>
    public struct WindowPosition
    {
        public WindowPosition(int left, int top)
        {
            Left = left;
            Top = top;
        }

        public int Left { get; }
        public int Top { get; }
    }

    /// <summary>settings.json を読んだ結果。</summary>
    public sealed class SettingsLoadResult
    {
        public AppSettings Settings { get; set; }

        /// <summary>前回の位置。無ければ null（主ディスプレイの中央に開く）。</summary>
        public WindowPosition? Window { get; set; }

        /// <summary>ファイル全体が読めず、初期値で起動する（M-E06）。</summary>
        public bool WasBroken { get; set; }

        /// <summary>初期値に戻した項目の名前（ログ用）。</summary>
        public IReadOnlyList<string> ResetItems { get; set; }
    }

    /// <summary>
    /// settings.json の読み書き（内部設計 6 章）。版番号付きの JSON 1 ファイル。
    /// 読むときは項目ごとに確かめ、読めない・型が違う・入力チェックに反する項目だけ初期値に戻す。
    /// 項目ごとに扱うため、型付きの逆シリアル化ではなく JSON を XML として読む（.NET Framework 標準の JsonReaderWriterFactory）。
    /// </summary>
    public sealed class SettingsStore
    {
        public const int SchemaVersion = 1;
        private const string Resolution1080 = "1920x1080";
        private const string Resolution720 = "1280x720";

        private readonly string _path;

        public SettingsStore(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("保存先がありません。", nameof(path));
            _path = path;
        }

        /// <summary>%APPDATA%\MadoCast\settings.json。</summary>
        public static SettingsStore ForCurrentUser()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return new SettingsStore(Path.Combine(appData, "MadoCast", "settings.json"));
        }

        public string FilePath
        {
            get { return _path; }
        }

        public string BackupPath
        {
            get { return _path + ".bak"; }
        }

        /// <summary>読む。ファイルが無ければ初期値（初回の起動。M-E06 は出さない）。</summary>
        public SettingsLoadResult Load()
        {
            var result = new SettingsLoadResult { Settings = new AppSettings(), ResetItems = new string[0] };
            if (!File.Exists(_path)) return result;

            XElement root;
            try
            {
                var bytes = File.ReadAllBytes(_path);
                // メモ帳で保存し直すと BOM が付く。JSON の読み手は BOM を受けないので外す
                var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, start, bytes.Length - start, XmlDictionaryReaderQuotas.Max))
                {
                    root = XElement.Load(reader);
                }
                if (TypeOf(root) != "object") throw new FormatException("最上位がオブジェクトではない");
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException || ex is InvalidOperationException
                                       || ex is IOException || ex is UnauthorizedAccessException)
            {
                // 全体が読めない: 退避して初期値で起動する（内部設計 6 章、M-E06）
                Backup();
                result.WasBroken = true;
                return result;
            }

            var reset = new List<string>();
            var s = result.Settings;
            ReadItem(root, "receiverName", reset, e => ReadString(e, v => SettingsRules.ReceiverNameError(v) == null), v => s.ReceiverName = v);
            ReadItem(root, "pinMode", reset, e => ReadEnum<PinMode>(e), v => s.PinMode = v);
            ReadItem(root, "fixedPin", reset, e => ReadString(e, v => SettingsRules.FixedPinError(PinMode.Fixed, v) == null), v => s.FixedPin = v);
            ReadItem(root, "frameRate", reset, e => ReadInt(e, v => v == 60 || v == 30), v => s.FrameRate = v);
            ReadItem(root, "resolution", reset, ReadResolution, v => s.Resolution = v);
            ReadItem(root, "useH265", reset, ReadBool, v => s.UseH265 = v);
            ReadItem(root, "videoSink", reset, e => ReadEnum<VideoSink>(e), v => s.VideoSink = v);
            ReadItem(root, "audioEnabled", reset, ReadBool, v => s.AudioEnabled = v);
            // 保存先は「見つかるか」だけ見る（書き込めるかは録画のときに分かり、だめなら M-E05）
            ReadItem(root, "recordingFolder", reset, e => ReadString(e, v => SettingsRules.RecordingFolderError(v, null) == null), v => s.RecordingFolder = v);
            ReadItem(root, "window", reset, ReadWindow, v => result.Window = v);

            result.ResetItems = reset;
            return result;
        }

        /// <summary>書く。一時ファイルに書いてから置き換え、途中で落ちても壊れないようにする。</summary>
        public void Save(AppSettings settings, WindowPosition? window)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            Directory.CreateDirectory(Path.GetDirectoryName(_path));

            var tmp = _path + ".tmp";
            File.WriteAllBytes(tmp, Serialize(settings, window));
            if (File.Exists(_path))
            {
                File.Replace(tmp, _path, null);
            }
            else
            {
                File.Move(tmp, _path);
            }
        }

        /// <summary>settings.json の中身（UTF-8、BOM なし、字下げあり）。</summary>
        public static byte[] Serialize(AppSettings s, WindowPosition? window)
        {
            var root = new XElement("root", new XAttribute("type", "object"),
                Number("schemaVersion", SchemaVersion),
                Text("receiverName", s.ReceiverName),
                Text("pinMode", s.PinMode.ToString()),
                Text("fixedPin", s.FixedPin),
                Number("frameRate", s.FrameRate),
                Text("resolution", s.Resolution == VideoResolution.Hd720 ? Resolution720 : Resolution1080),
                Bool("useH265", s.UseH265),
                Text("videoSink", s.VideoSink.ToString()),
                Bool("audioEnabled", s.AudioEnabled),
                Text("recordingFolder", s.RecordingFolder ?? ""));
            if (window != null)
            {
                root.Add(new XElement("window", new XAttribute("type", "object"),
                    Number("left", window.Value.Left),
                    Number("top", window.Value.Top)));
            }

            using (var stream = new MemoryStream())
            {
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, new UTF8Encoding(false), false, true, "  "))
                {
                    root.WriteTo(writer);
                }
                return stream.ToArray();
            }
        }

        private void Backup()
        {
            try
            {
                File.Copy(_path, BackupPath, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // 退避できなくても起動は続ける（次の保存で上書きされる）
            }
        }

        // ---------------------------------------------------------------- 項目の読み取り

        /// <summary>項目が無ければ初期値のまま（版が上がって増えた項目など。ログにも残さない）。あって読めなければ初期値に戻して記録する。</summary>
        private static void ReadItem<T>(XElement root, string name, List<string> reset, Func<XElement, Maybe<T>> read, Action<T> apply)
        {
            var e = root.Element(name);
            if (e == null) return;
            var value = read(e);
            if (value.HasValue)
            {
                apply(value.Value);
            }
            else
            {
                reset.Add(name);
            }
        }

        private static Maybe<string> ReadString(XElement e, Func<string, bool> valid)
        {
            if (TypeOf(e) != "string") return Maybe<string>.None;
            return valid(e.Value) ? new Maybe<string>(e.Value) : Maybe<string>.None;
        }

        private static Maybe<int> ReadInt(XElement e, Func<int, bool> valid)
        {
            int v;
            if (TypeOf(e) != "number" || !int.TryParse(e.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) return Maybe<int>.None;
            return valid(v) ? new Maybe<int>(v) : Maybe<int>.None;
        }

        private static Maybe<bool> ReadBool(XElement e)
        {
            if (TypeOf(e) != "boolean") return Maybe<bool>.None;
            return new Maybe<bool>(e.Value == "true");
        }

        /// <summary>列挙は名前で保存する。大文字・小文字は区別する（数字だけの値も受けない）。</summary>
        private static Maybe<T> ReadEnum<T>(XElement e) where T : struct
        {
            if (TypeOf(e) != "string") return Maybe<T>.None;
            var name = Enum.GetNames(typeof(T)).FirstOrDefault(n => n == e.Value);
            return name == null ? Maybe<T>.None : new Maybe<T>((T)Enum.Parse(typeof(T), name));
        }

        private static Maybe<VideoResolution> ReadResolution(XElement e)
        {
            if (TypeOf(e) != "string") return Maybe<VideoResolution>.None;
            if (e.Value == Resolution1080) return new Maybe<VideoResolution>(VideoResolution.FullHd1080);
            if (e.Value == Resolution720) return new Maybe<VideoResolution>(VideoResolution.Hd720);
            return Maybe<VideoResolution>.None;
        }

        private static Maybe<WindowPosition?> ReadWindow(XElement e)
        {
            if (TypeOf(e) != "object") return Maybe<WindowPosition?>.None;
            var left = e.Element("left");
            var top = e.Element("top");
            if (left == null || top == null) return Maybe<WindowPosition?>.None;
            var l = ReadInt(left, v => true);
            var t = ReadInt(top, v => true);
            if (!l.HasValue || !t.HasValue) return Maybe<WindowPosition?>.None;
            return new Maybe<WindowPosition?>(new WindowPosition(l.Value, t.Value));
        }

        private static string TypeOf(XElement e)
        {
            return (string)e.Attribute("type") ?? "string";
        }

        private static XElement Text(string name, string value)
        {
            return new XElement(name, new XAttribute("type", "string"), value ?? "");
        }

        private static XElement Number(string name, int value)
        {
            return new XElement(name, new XAttribute("type", "number"), value.ToString(CultureInfo.InvariantCulture));
        }

        private static XElement Bool(string name, bool value)
        {
            return new XElement(name, new XAttribute("type", "boolean"), value ? "true" : "false");
        }

        private struct Maybe<T>
        {
            public static readonly Maybe<T> None = default(Maybe<T>);

            public Maybe(T value)
            {
                Value = value;
                HasValue = true;
            }

            public T Value { get; }
            public bool HasValue { get; }
        }
    }
}
