using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace IconShapes
{
    internal static class Program
    {
        private static int Main()
        {
            using var folder = new TemporaryFolder();
            var libraryPath = Path.Combine(folder.Path, "library");
            var store = new LibraryStore(libraryPath);

            Check(store.Read().Assets.Count == 0, "new library is empty");
            var category = store.AddCategory(" 销售 ");
            Check(category == "销售" && store.AddCategory("销售") == category, "categories are trimmed and unique");
            var asset = Save(store, "五个对象", AssetKind.Group, category);
            store.Edit(asset.Id, item =>
            {
                item.Name = "销售百分比";
                item.Tags = "百分比,业绩";
                item.Starred = true;
                item.Category = "未分类";
            });
            var reopened = new LibraryStore(libraryPath);
            var group = reopened.Read().Assets.Single();
            Check(group.Name == "销售百分比" && group.Starred && group.Tags == "百分比,业绩" &&
                group.Category == "未分类", "name, tags, category and star persist on reopen");
            Check(File.ReadAllText(reopened.CopyPayload(group, folder.Path)) == "五个对象", "payload matches saved bytes");

            var first = Save(store, "月报", AssetKind.Template, category);
            var second = Save(store, "月报更新", AssetKind.Template, category, first.Id);
            var third = Save(store, "月报分支", AssetKind.Template, category, first.Id);
            Check(first.Version == 1 && second.Version == 2 && third.Version == 3,
                "versions are immutable and increasing even when created from an older version");

            var layout = Save(store, "左右分栏", AssetKind.Layout, category, layout: 3);
            var background = Save(store, "渐变", AssetKind.Background, category, ext: ".png");
            var svg = Save(store, "图标", AssetKind.Icon, category, ext: ".svg");
            var archivePath = Path.Combine(folder.Path, "backup.zip");
            store.Backup(archivePath);
            store.Backup(archivePath);
            var restored = new LibraryStore(Path.Combine(folder.Path, "restored"));
            Save(restored, "旧素材", AssetKind.Shape, "未分类");
            restored.Restore(archivePath);
            var catalog = restored.Read();
            Check(catalog.Assets.Count == 7 && catalog.Assets.All(a => a.Name != "旧素材") &&
                catalog.Categories.Contains(category), "backup replaces destination with archived catalog");
            Check(catalog.Assets.Single(a => a.Id == layout.Id).LayoutIndex == 3 &&
                catalog.Assets.Single(a => a.Id == background.Id).Extension == ".png" &&
                catalog.Assets.Single(a => a.Id == svg.Id).Extension == ".svg",
                "layout index and image formats survive recovery");
            foreach (var item in catalog.Assets)
            {
                using var copy = new TemporaryFolder();
                Check(File.Exists(restored.CopyPayload(item, copy.Path)) && restored.ReadPreview(item).Length == 3,
                    "restored payload and preview exist for " + item.Name);
            }

            var unsafeArchive = Path.Combine(folder.Path, "bad.zip");
            File.Copy(archivePath, unsafeArchive);
            using (var zip = ZipFile.Open(unsafeArchive, ZipArchiveMode.Update))
            {
                zip.Entries.First(e => e.FullName.EndsWith("/preview.png", StringComparison.Ordinal)).Delete();
                zip.CreateEntry("../outside.txt");
            }
            Expect<InvalidDataException>(() => restored.Restore(unsafeArchive), "reject mismatched and traversing archive entries");
            Check(restored.Read().Assets.Count == catalog.Assets.Count &&
                !File.Exists(Path.Combine(folder.Path, "outside.txt")), "rejected restore leaves current library intact");

            Expect<IOException>(() => store.Add(new Asset
            {
                Name = "保存失败", Category = category, Kind = AssetKind.Group
            }, (file, _) => File.WriteAllText(file, "missing preview")), "incomplete capture does not commit");
            Check(store.Read().Assets.Count == catalog.Assets.Count, "failed capture leaves catalog intact");
            return 0;
        }

        private static Asset Save(LibraryStore store, string name, AssetKind kind, string category,
            Guid previous = default, int layout = 0, string ext = ".pptx")
        {
            var asset = new Asset
            {
                Name = name, Kind = kind, Category = category, Previous = previous, LayoutIndex = layout, Extension = ext
            };
            store.Add(asset, (file, preview) =>
            {
                File.WriteAllText(file, name);
                File.WriteAllBytes(preview, new byte[] { 1, 2, 3 });
            });
            return asset;
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("FAILED: " + description);
            Console.WriteLine("PASS: " + description);
        }

        private static void Expect<T>(Action action, string description) where T : Exception
        {
            try { action(); }
            catch (T) { Check(true, description); return; }
            Check(false, description);
        }
    }
}
