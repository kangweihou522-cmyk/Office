using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace IconShapes
{
    // Compact installation bundles share identical Open XML parts. The store
    // reconstructs a self-contained PPTX for each item before merging it.
    internal sealed class PackedParts
    {
        [DataContract]
        private sealed class Part
        {
            [DataMember] public string Name { get; set; }
            [DataMember] public string Hash { get; set; }
        }

        private const string Manifest = "packed-parts.json";
        private readonly Dictionary<string, Part[]> entriesByAsset;
        private readonly Dictionary<string, ZipArchiveEntry> entries;
        private readonly HashSet<string> verified = new HashSet<string>(StringComparer.Ordinal);

        private PackedParts(Dictionary<string, Part[]> manifest, Dictionary<string, ZipArchiveEntry> entries)
        {
            entriesByAsset = manifest;
            this.entries = entries;
        }

        public static PackedParts Read(Dictionary<string, ZipArchiveEntry> entries, Catalog catalog)
        {
            if (!entries.TryGetValue(Manifest, out var manifest)) return null;
            if (manifest.Length > 32 * 1024 * 1024) throw new InvalidDataException("模板精选索引超过 32 MB。");

            var serializer = new DataContractJsonSerializer(typeof(Dictionary<string, Part[]>),
                new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
            Dictionary<string, Part[]> records;
            using (var file = manifest.Open()) records = (Dictionary<string, Part[]>)serializer.ReadObject(file);
            if (records == null) throw new InvalidDataException("模板精选索引无效。");

            var used = new HashSet<string>(StringComparer.Ordinal) { "catalog.json", Manifest };
            var known = new HashSet<string>(catalog.Assets.Select(asset => asset.Id.ToString("N")), StringComparer.Ordinal);
            if (records.Keys.Any(key => !known.Contains(key))) throw new InvalidDataException("模板精选索引引用了未知素材。");

            foreach (var asset in catalog.Assets)
            {
                var id = asset.Id.ToString("N");
                used.Add(id + "/preview.png");
                if (!records.TryGetValue(id, out var parts))
                {
                    used.Add(id + "/asset" + asset.Extension);
                    continue;
                }
                if (asset.Extension != ".pptx" || parts == null || parts.Length == 0)
                    throw new InvalidDataException("模板精选的 PPTX 部件记录无效。");

                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var part in parts)
                {
                    if (part == null || !IsPartName(part.Name) || !IsDigest(part.Hash) || !names.Add(part.Name))
                        throw new InvalidDataException("模板精选包含无效或重复的 PPTX 部件。");
                    used.Add("parts/" + part.Hash);
                }
                if (!names.Contains("[Content_Types].xml") || !names.Contains("ppt/presentation.xml"))
                    throw new InvalidDataException("模板精选的 PPTX 清单不完整。");
            }

            if (!used.SetEquals(entries.Keys)) throw new InvalidDataException("模板精选中的文件和索引不符。");
            return new PackedParts(records, entries);
        }

        private static bool IsDigest(string value) => value != null && value.Length == 64 &&
            value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        private static bool IsPartName(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOfAny(new[] { ':', '\\', '\0' }) >= 0) return false;
            return value.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != "..");
        }

        public bool Expand(string id, string file)
        {
            if (!entriesByAsset.TryGetValue(id, out var parts)) return false;
            using (var output = File.Create(file))
            using (var deck = new ZipArchive(output, ZipArchiveMode.Create))
            {
                foreach (var part in parts)
                {
                    var source = entries["parts/" + part.Hash];
                    if (verified.Add(part.Hash)) VerifyPart(source, part.Hash);
                    using (var input = source.Open())
                    using (var item = deck.CreateEntry(part.Name, CompressionLevel.Fastest).Open())
                        input.CopyTo(item);
                }
            }
            return true;
        }

        private static void VerifyPart(ZipArchiveEntry entry, string expected)
        {
            using (var hash = SHA256.Create())
            using (var stream = entry.Open())
            {
                var actual = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                if (expected != actual) throw new InvalidDataException("模板精选的文件校验失败。");
            }
        }
    }
}
