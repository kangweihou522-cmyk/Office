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
        [DataMember(Name = "Category", EmitDefaultValue = false)] public string LegacyCategory { get; set; }
        [DataMember] public Guid CategoryId { get; set; } = Category.Unsorted;
        [DataMember] public string Tags { get; set; } = "";
        [DataMember] public AssetKind Kind { get; set; }
        [DataMember] public string Extension { get; set; } = ".pptx";
        [DataMember] public bool Starred { get; set; }
        [DataMember(EmitDefaultValue = false)] public bool BuiltIn { get; set; }
        [DataMember] public int LayoutIndex { get; set; }
        [DataMember] public int Version { get; set; } = 1;
        [DataMember] public Guid Previous { get; set; }
    }

    [DataContract]
    internal sealed class Catalog
    {
        [DataMember] public int Schema { get; set; } = 2;
        [DataMember(EmitDefaultValue = false)] public int StarterEdition { get; set; }
        [DataMember(Name = "Categories", EmitDefaultValue = false)] public List<string> LegacyCategories { get; set; }
        [DataMember(Name = "CategoryTree")] public List<Category> Categories { get; set; } =
            new List<Category> { new Category { Id = Category.Unsorted, Name = "未分类" } };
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

        public string GetFolder()
        {
            using (Lock()) Directory.CreateDirectory(root);
            return root;
        }

        public void Delete(Guid id)
        {
            using (Lock())
            {
                var catalog = Load(root);
                var asset = catalog.Assets.Single(a => a.Id == id);
                if (catalog.Assets.Any(a => a.Previous == id))
                    throw new InvalidOperationException("此模板有后续版本。请先删除后续版本。");
                catalog.Assets.Remove(asset);
                WriteIndex(catalog, root);
                TemporaryFolder.Clean(AssetPath(root, asset));
            }
        }

        public Guid AddCategory(string name, Guid? parent = null)
        {
            name = Required(name);
            using (Lock())
            {
                var catalog = Load(root);
                if (parent.HasValue && catalog.Categories.All(x => x.Id != parent.Value))
                    throw new InvalidDataException("上级分类不存在。");
                var existing = catalog.Categories.FirstOrDefault(x =>
                    x.Parent == parent && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (existing != null) return existing.Id;
                var category = new Category { Id = Guid.NewGuid(), Name = name, Parent = parent };
                catalog.Categories.Add(category);
                WriteIndex(catalog, root);
                return category.Id;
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
            // Keep the old directory on the same volume until the replacement is in place.
            using (var staged = new TemporaryFolder(Path.GetDirectoryName(root)))
            using (var zip = ZipFile.OpenRead(file))
            {
                var catalog = Unpack(zip, staged.Path);
                WriteIndex(catalog, staged.Path);
                using (Lock())
                {
                    var previous = root + ".previous";
                    TemporaryFolder.Clean(previous);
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

        public int MergeBackup(string file)
        {
            using (var zip = ZipFile.OpenRead(file)) return Merge(zip, 0);
        }

        public int InstallStarter(int edition, Func<Stream> openPackage)
        {
            using (Lock()) if (Load(root).StarterEdition >= edition) return 0;
            using (var stream = openPackage())
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                return Merge(zip, edition);
        }

        private int Merge(ZipArchive zip, int starterEdition)
        {
            using (var staged = new TemporaryFolder(Path.GetDirectoryName(root)))
            {
                var incoming = Unpack(zip, staged.Path);
                using (Lock())
                {
                    var current = Load(root);
                    if (starterEdition > 0 && current.StarterEdition >= starterEdition) return 0;
                    var categories = MergeCategories(current.Categories, incoming.Categories);
                    var additions = MergeAssets(current.Assets, incoming.Assets, categories);
                    current.StarterEdition = Math.Max(current.StarterEdition, Math.Max(incoming.StarterEdition, starterEdition));
                    Validate(current);

                    var moved = new List<string>();
                    try
                    {
                        Directory.CreateDirectory(root);
                        foreach (var asset in additions)
                        {
                            var destination = AssetPath(root, asset);
                            // An unindexed folder can remain after a process stops during an earlier import.
                            TemporaryFolder.Clean(destination);
                            Directory.Move(AssetPath(staged.Path, asset), destination);
                            moved.Add(destination);
                        }
                        WriteIndex(current, root);
                    }
                    catch
                    {
                        foreach (var path in moved) TemporaryFolder.Clean(path);
                        throw;
                    }
                    return additions.Count;
                }
            }
        }

        private static Dictionary<Guid, Guid> MergeCategories(List<Category> current, List<Category> incoming)
        {
            var map = new Dictionary<Guid, Guid>();
            var present = new HashSet<Guid>(current.Select(category => category.Id));
            var siblings = current.ToLookup(category => category.Parent ?? Guid.Empty)
                .ToDictionary(group => group.Key, group => group.ToDictionary(category => category.Name,
                    StringComparer.OrdinalIgnoreCase));
            var tree = incoming.ToLookup(category => category.Parent ?? Guid.Empty);
            var pending = new Queue<Category>(tree[Guid.Empty]);
            while (pending.Count > 0)
            {
                var category = pending.Dequeue();
                var parent = category.Parent.HasValue ? map[category.Parent.Value] : Guid.Empty;
                if (!siblings.TryGetValue(parent, out var names))
                    siblings[parent] = names = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
                if (!names.TryGetValue(category.Name, out var merged))
                {
                    var id = present.Add(category.Id) ? category.Id : Guid.NewGuid();
                    present.Add(id);
                    merged = new Category { Id = id, Name = category.Name, Parent = parent == Guid.Empty ? (Guid?)null : parent };
                    current.Add(merged);
                    names.Add(merged.Name, merged);
                }
                map.Add(category.Id, merged.Id);
                foreach (var child in tree[category.Id]) pending.Enqueue(child);
            }
            return map;
        }

        private static List<Asset> MergeAssets(List<Asset> current, List<Asset> incoming, Dictionary<Guid, Guid> categories)
        {
            var known = current.ToDictionary(asset => asset.Id);
            var families = new Dictionary<Guid, Guid>();
            var latest = new Dictionary<Guid, int>();
            foreach (var asset in current.Where(asset => asset.Kind == AssetKind.Template))
            {
                var family = asset.Previous == Guid.Empty ? asset.Id : families[asset.Previous];
                families.Add(asset.Id, family);
                latest.TryGetValue(family, out var version);
                latest[family] = Math.Max(version, asset.Version);
            }

            var additions = new List<Asset>();
            foreach (var asset in incoming)
            {
                if (known.TryGetValue(asset.Id, out var local))
                {
                    if (local.Kind != asset.Kind || local.Extension != asset.Extension || local.Previous != asset.Previous)
                        throw new InvalidDataException("导入包与本地素材的记录冲突。");
                    continue;
                }

                asset.CategoryId = categories[asset.CategoryId];
                if (asset.Kind == AssetKind.Template)
                {
                    var family = asset.Previous == Guid.Empty ? asset.Id : families[asset.Previous];
                    if (latest.TryGetValue(family, out var version) && asset.Version <= version)
                        asset.Version = checked(version + 1);
                    families.Add(asset.Id, family);
                    latest[family] = asset.Version;
                }
                current.Add(asset);
                known.Add(asset.Id, asset);
                additions.Add(asset);
            }
            return additions;
        }

        private static Catalog Unpack(ZipArchive zip, string staging)
        {
            var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
            if (!entries.TryGetValue(IndexName, out var index) || index.Length > 10 * 1024 * 1024)
                throw new InvalidDataException("素材库索引无效或超过 10 MB。");
            Catalog catalog;
            using (var reader = index.Open()) catalog = (Catalog)Serializer().ReadObject(reader);
            Validate(catalog);
            var packed = PackedParts.Read(entries, catalog);
            if (packed == null && entries.Count != checked(1 + 2 * catalog.Assets.Count))
                throw new InvalidDataException("素材包中的文件与索引不符。");
            foreach (var asset in catalog.Assets)
            {
                var id = asset.Id.ToString("N");
                var folder = AssetPath(staging, asset);
                Directory.CreateDirectory(folder);
                var payload = DataPath(folder, asset);
                if (packed == null || !packed.Expand(id, payload))
                    Extract(entries, id + "/asset" + asset.Extension, payload);
                Extract(entries, id + "/preview.png", PreviewPath(folder, asset));
            }
            return catalog;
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
                FileStream handle;
                try { handle = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (attempt < 20) { Thread.Sleep(50); continue; }
                try
                {
                    var previous = root + ".previous";
                    if (!Directory.Exists(root) && Directory.Exists(previous)) Directory.Move(previous, root);
                    return handle;
                }
                catch
                {
                    handle.Dispose();
                    throw;
                }
            }
        }

        private static Catalog Load(string path)
        {
            var index = Path.Combine(path, IndexName);
            if (!File.Exists(index))
            {
                var catalog = new Catalog();
                CategoryPresets.AddTo(catalog);
                return catalog;
            }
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

        private static string Required(string value)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("请输入名称。");
            return value;
        }

        private static void Validate(Catalog catalog)
        {
            CategoryTree.Upgrade(catalog);
            if (catalog.Schema != 2 || catalog.StarterEdition < 0)
                throw new InvalidDataException("此版本无法读取该素材库。");
            var categoryIds = CategoryTree.Validate(catalog.Categories);
            var ids = new Dictionary<Guid, Asset>();
            foreach (var asset in catalog.Assets)
            {
                if (asset == null || asset.Id == Guid.Empty || ids.ContainsKey(asset.Id) ||
                    !Enum.IsDefined(typeof(AssetKind), asset.Kind) ||
                    string.IsNullOrWhiteSpace(asset.Name) || !categoryIds.Contains(asset.CategoryId) ||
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
