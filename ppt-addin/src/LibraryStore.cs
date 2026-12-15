using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace IconShapes
{
    [DataContract]
    internal enum AssetKind
    {
        [EnumMember] Icon, [EnumMember] Shape, [EnumMember] Group, [EnumMember] Slide,
        [EnumMember] Layout, [EnumMember] Master, [EnumMember] Background, [EnumMember] Template
    }

    [DataContract]
    internal sealed class Asset
    {
        [DataMember] public Guid Id { get; set; } = Guid.NewGuid();
        [DataMember] public string Name { get; set; }
        [DataMember] public string Category { get; set; }
        [DataMember] public string Tags { get; set; } = "";
        [DataMember] public AssetKind Kind { get; set; }
        [DataMember] public string Extension { get; set; } = ".pptx";
        [DataMember] public bool Starred { get; set; }
        [DataMember] public int LayoutIndex { get; set; }
        [DataMember] public int Version { get; set; } = 1;
        [DataMember] public Guid Previous { get; set; }
    }

    [DataContract]
    internal sealed class Catalog
    {
        [DataMember] public int Schema { get; set; } = 1;
        [DataMember] public List<string> Categories { get; set; } = new List<string> { "未分类" };
        [DataMember] public List<Asset> Assets { get; set; } = new List<Asset>();
    }

    internal sealed class LibraryStore
    {
        private const string IndexName = "catalog.json";
        private readonly string root;
        private readonly string lockPath;

        public LibraryStore(string path)
        {
            root = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(root));
            lockPath = root + ".lock";
        }

        public static LibraryStore ForCurrentUser()
        {
            return new LibraryStore(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "IconShapes", "library"));
        }

        public Catalog Read()
        {
            using (Lock()) return Load(root);
        }

        public string AddCategory(string name)
        {
            name = Required(name);
            using (Lock())
            {
                var catalog = Load(root);
                var existing = catalog.Categories.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (existing != null) return existing;
                catalog.Categories.Add(name);
                WriteIndex(catalog, root);
                return name;
            }
        }

        public void Add(Asset asset, Action<string, string> write)
        {
            using (var staged = new TemporaryFolder())
            {
                var payload = DataPath(staged.Path, asset);
                var thumbnail = PreviewPath(staged.Path, asset);
                write(payload, thumbnail);
                if (!File.Exists(payload) || !File.Exists(thumbnail))
                    throw new IOException("素材文件或缩略图生成失败。");
                using (Lock())
                {
                    var catalog = Load(root);
                    asset.Category = CanonicalCategory(catalog, asset.Category);
                    if (asset.Previous != Guid.Empty)
                    {
                        var previous = catalog.Assets.Single(a => a.Id == asset.Previous && a.Kind == AssetKind.Template);
                        var latest = catalog.Assets.Where(a => a.Kind == AssetKind.Template &&
                            GetTemplateRoot(catalog, a) == GetTemplateRoot(catalog, previous)).Max(a => a.Version);
                        asset.Version = checked(latest + 1);
                    }
                    catalog.Assets.Add(asset);
                    Validate(catalog);
                    Directory.CreateDirectory(root);
                    var target = AssetPath(root, asset);
                    Directory.CreateDirectory(target);
                    try
                    {
                        File.Move(payload, DataPath(target, asset));
                        File.Move(thumbnail, PreviewPath(target, asset));
                        WriteIndex(catalog, root);
                    }
                    catch
                    {
                        Directory.Delete(target, true);
                        throw;
                    }
                }
            }
        }

        public void Edit(Guid id, Action<Asset> edit)
        {
            using (Lock())
            {
                var catalog = Load(root);
                var asset = catalog.Assets.Single(a => a.Id == id);
                edit(asset);
                asset.Category = CanonicalCategory(catalog, asset.Category);
                Validate(catalog);
                WriteIndex(catalog, root);
            }
        }

        public string CopyPayload(Asset asset, string folder)
        {
            using (Lock())
            {
                var destination = DataPath(folder, asset);
                File.Copy(DataPath(AssetPath(root, asset), asset), destination);
                return destination;
            }
        }

        public byte[] ReadPreview(Asset asset)
        {
            using (Lock()) return File.ReadAllBytes(PreviewPath(AssetPath(root, asset), asset));
        }

        public void Backup(string destination)
        {
            var fullPath = Path.GetFullPath(destination);
            if (fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("请将备份保存到素材库目录之外。");
            var pending = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (Lock())
                using (var file = File.Create(pending))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    var catalog = Load(root);
                    using (var index = zip.CreateEntry(IndexName).Open())
                        Serializer().WriteObject(index, catalog);
                    foreach (var asset in catalog.Assets)
                    {
                        var id = asset.Id.ToString("N");
                        var folder = AssetPath(root, asset);
                        zip.CreateEntryFromFile(DataPath(folder, asset), id + "/asset" + asset.Extension);
                        zip.CreateEntryFromFile(PreviewPath(folder, asset), id + "/preview.png");
                    }
                }
                if (File.Exists(fullPath)) File.Replace(pending, fullPath, null);
                else File.Move(pending, fullPath);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        public void Restore(string file)
        {
            // Stage next to the live library so the swap stays on the same volume.
            using (var staged = new TemporaryFolder(Path.GetDirectoryName(root)))
            using (var zip = ZipFile.OpenRead(file))
            {
                var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
                if (!entries.TryGetValue(IndexName, out var index) || index.Length > 10 * 1024 * 1024)
                    throw new InvalidDataException("备份索引无效或超过 10 MB。");
                Catalog catalog;
                using (var reader = index.Open()) catalog = (Catalog)Serializer().ReadObject(reader);
                Validate(catalog);
                if (entries.Count != checked(1 + 2 * catalog.Assets.Count))
                    throw new InvalidDataException("备份中的文件与索引不符。");
                foreach (var asset in catalog.Assets)
                {
                    var id = asset.Id.ToString("N");
                    var folder = AssetPath(staged.Path, asset);
                    Directory.CreateDirectory(folder);
                    Extract(entries, id + "/asset" + asset.Extension, DataPath(folder, asset));
                    Extract(entries, id + "/preview.png", PreviewPath(folder, asset));
                }
                WriteIndex(catalog, staged.Path);
                using (Lock())
                {
                    var previous = root + ".previous-" + Guid.NewGuid().ToString("N");
                    if (Directory.Exists(root)) Directory.Move(root, previous);
                    try { Directory.Move(staged.Path, root); }
                    catch
                    {
                        if (Directory.Exists(previous)) Directory.Move(previous, root);
                        throw;
                    }
                    TemporaryFolder.Clean(previous);
                }
            }
        }

        private static void Extract(Dictionary<string, ZipArchiveEntry> entries, string name, string output)
        {
            if (!entries.TryGetValue(name, out var entry) || entry.Length <= 0)
                throw new InvalidDataException("缺少素材文件：" + name);
            entry.ExtractToFile(output);
        }

        private FileStream Lock()
        {
            for (var attempt = 0; ; attempt++)
            {
                try { return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (attempt < 20) { Thread.Sleep(50); }
            }
        }

        private static Catalog Load(string path)
        {
            var index = Path.Combine(path, IndexName);
            if (!File.Exists(index)) return new Catalog();
            using (var file = File.OpenRead(index))
            {
                var catalog = (Catalog)Serializer().ReadObject(file);
                Validate(catalog);
                return catalog;
            }
        }

        private static void WriteIndex(Catalog catalog, string path)
        {
            Directory.CreateDirectory(path);
            var index = Path.Combine(path, IndexName);
            var pending = index + ".tmp";
            try
            {
                using (var file = File.Create(pending))
                {
                    Serializer().WriteObject(file, catalog);
                    file.Flush(true);
                }
                if (File.Exists(index)) File.Replace(pending, index, null);
                else File.Move(pending, index);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        private static DataContractJsonSerializer Serializer() => new DataContractJsonSerializer(typeof(Catalog));
        private static string AssetPath(string path, Asset asset) => Path.Combine(path, asset.Id.ToString("N"));
        private static string DataPath(string path, Asset asset) => Path.Combine(path, "asset" + asset.Extension);
        private static string PreviewPath(string path, Asset asset) => Path.Combine(path, "preview.png");

        private static Guid GetTemplateRoot(Catalog catalog, Asset asset)
        {
            while (asset.Previous != Guid.Empty) asset = catalog.Assets.Single(a => a.Id == asset.Previous);
            return asset.Id;
        }

        private static string CanonicalCategory(Catalog catalog, string value)
        {
            value = Required(value);
            return catalog.Categories.FirstOrDefault(x => x.Equals(value, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("分类不存在。");
        }

        private static string Required(string value)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("请输入名称。");
            return value;
        }

        private static void Validate(Catalog catalog)
        {
            if (catalog?.Schema != 1 || catalog.Categories == null || catalog.Assets == null ||
                !catalog.Categories.Contains("未分类") ||
                catalog.Categories.Any(string.IsNullOrWhiteSpace) ||
                catalog.Categories.Distinct(StringComparer.OrdinalIgnoreCase).Count() != catalog.Categories.Count)
                throw new InvalidDataException("素材库索引无效。");
            var ids = new Dictionary<Guid, Asset>();
            foreach (var asset in catalog.Assets)
            {
                if (asset == null || asset.Id == Guid.Empty || ids.ContainsKey(asset.Id) ||
                    !Enum.IsDefined(typeof(AssetKind), asset.Kind) ||
                    string.IsNullOrWhiteSpace(asset.Name) || !catalog.Categories.Contains(asset.Category) ||
                    !ValidExtension(asset) || asset.Version < 1 ||
                    (asset.Kind == AssetKind.Layout && asset.LayoutIndex < 1) ||
                    (asset.Previous != Guid.Empty && (asset.Kind != AssetKind.Template ||
                        !ids.TryGetValue(asset.Previous, out var previous) ||
                        previous.Kind != AssetKind.Template || previous.Version >= asset.Version)))
                    throw new InvalidDataException("素材库中存在无效记录。");
                ids.Add(asset.Id, asset);
            }
        }

        private static bool ValidExtension(Asset asset)
        {
            if (asset.Kind == AssetKind.Background) return asset.Extension == ".png";
            if (asset.Kind == AssetKind.Icon && (asset.Extension == ".svg" || asset.Extension == ".png")) return true;
            return asset.Extension == ".pptx";
        }
    }

    internal sealed class TemporaryFolder : IDisposable
    {
        public TemporaryFolder(string parent = null)
        {
            Path = System.IO.Path.Combine(parent ?? System.IO.Path.GetTempPath(), "IconShapes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Path { get; }
        public void Dispose() => Clean(Path);
        internal static void Clean(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
