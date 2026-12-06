using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace MadoCast.Engine
{
    /// <summary>uxplay.exe の出力 1 行の分類（engine\messages.json の kind）。</summary>
    public enum OutputKind
    {
        /// <summary>どの規則にも当たらない。ログに残すだけ。</summary>
        None,

        /// <summary>知らせとして使う行（利用者が映像ウィンドウを閉じた、録画を開始・終了した など）。</summary>
        Info,

        /// <summary>映像を出せない。d3d12 なら d3d11 に切り替え、d3d11 なら M-E03。</summary>
        VideoOutputFailed,

        /// <summary>録画先に書けない。M-E05。</summary>
        RecordingFailed,

        /// <summary>同梱のプラグインなどが足りない。M-E01。</summary>
        EngineFilesMissing,
    }

    public sealed class OutputMatch
    {
        public static readonly OutputMatch NoMatch = new OutputMatch("", OutputKind.None);

        public OutputMatch(string ruleId, OutputKind kind)
        {
            RuleId = ruleId;
            Kind = kind;
        }

        /// <summary>messages.json の id（例: video-window-closed）。当たらなければ空。</summary>
        public string RuleId { get; }
        public OutputKind Kind { get; }
    }

    /// <summary>
    /// engine\messages.json の規則で、uxplay.exe の出力 1 行を分類する（内部設計 4 章）。
    /// 上から順に照合し、最初に一致した規則を使う。UxPlay を上げて文言が変わっても、JSON を直せばコードは変えずに済む。
    /// </summary>
    public sealed class OutputClassifier
    {
        private readonly IReadOnlyList<Rule> _rules;

        private OutputClassifier(IReadOnlyList<Rule> rules)
        {
            _rules = rules;
        }

        /// <summary>規則の数（ログ用）。</summary>
        public int RuleCount
        {
            get { return _rules.Count; }
        }

        public static OutputClassifier Load(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                return Load(stream);
            }
        }

        public static OutputClassifier Load(Stream json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));

            MessagesDocument doc;
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(MessagesDocument));
                doc = (MessagesDocument)serializer.ReadObject(json);
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("messages.json を読めません。", ex);
            }
            if (doc == null || doc.Rules == null)
            {
                throw new InvalidDataException("messages.json に rules がありません。");
            }

            var rules = new List<Rule>();
            foreach (var r in doc.Rules)
            {
                if (r == null || string.IsNullOrEmpty(r.Match)) continue;
                rules.Add(new Rule(r.Id ?? "", r.Match, ParseKind(r.Kind)));
            }
            return new OutputClassifier(rules);
        }

        public static OutputClassifier FromJson(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return Load(stream);
            }
        }

        public OutputMatch Classify(string line)
        {
            if (string.IsNullOrEmpty(line)) return OutputMatch.NoMatch;

            var rule = _rules.FirstOrDefault(r => line.IndexOf(r.Match, StringComparison.Ordinal) >= 0);
            return rule == null ? OutputMatch.NoMatch : new OutputMatch(rule.Id, rule.Kind);
        }

        private static OutputKind ParseKind(string kind)
        {
            switch (kind)
            {
                case "info": return OutputKind.Info;
                case "video-output-failed": return OutputKind.VideoOutputFailed;
                case "recording-failed": return OutputKind.RecordingFailed;
                case "engine-files-missing": return OutputKind.EngineFilesMissing;
                // 知らない種類は「知らせ」として扱い、エラーにはしない（新しい版の JSON を古いアプリが読んでも壊れない）
                default: return OutputKind.Info;
            }
        }

        private sealed class Rule
        {
            public Rule(string id, string match, OutputKind kind)
            {
                Id = id;
                Match = match;
                Kind = kind;
            }

            public string Id { get; }
            public string Match { get; }
            public OutputKind Kind { get; }
        }

        [DataContract]
        private sealed class MessagesDocument
        {
            [DataMember(Name = "schemaVersion")]
            public int SchemaVersion { get; set; }

            [DataMember(Name = "rules")]
            public List<RuleDocument> Rules { get; set; }
        }

        [DataContract]
        private sealed class RuleDocument
        {
            [DataMember(Name = "id")]
            public string Id { get; set; }

            [DataMember(Name = "match")]
            public string Match { get; set; }

            [DataMember(Name = "kind")]
            public string Kind { get; set; }
        }
    }
}
