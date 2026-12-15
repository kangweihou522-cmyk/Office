using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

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
            Check(store.AddCategory("销售") == category, "categories are trimmed and unique per parent");
            var year = store.AddCategory("2026", category);
            var team = store.AddCategory("团队", year);
            var otherTeam = store.AddCategory("团队", category);
            Check(team != otherTeam && store.AddCategory("团队", year) == team, "same name can be reused in separate branches");
            var tree = new CategoryTree(store.Read().Categories);
            Check(tree.Path(team) == "销售  /  2026  /  团队" && tree.Contains(team, category) &&
                !tree.Contains(otherTeam, year), "category paths and descendant filtering work");
            var catalogAtStart = store.Read();
            Check(Enum.GetValues<AssetKind>().All(kind => catalogAtStart.Categories.Any(node =>
                node.Parent == CategoryPresets.ForKind(catalogAtStart, kind))) &&
                catalogAtStart.Categories.Count > 250, "all eight asset types have an extensive starter catalog");
            var asset = Save(store, "五个对象", AssetKind.Group, category);
            store.Edit(asset.Id, item =>
            {
                item.Name = "销售百分比";
                item.Tags = "百分比,业绩";
                item.Starred = true;
                item.CategoryId = team;
            });
            var reopened = new LibraryStore(libraryPath);
            var group = reopened.Read().Assets.Single();
            Check(group.Name == "销售百分比" && group.Starred && group.Tags == "百分比,业绩" &&
                group.CategoryId == team, "name, tags, category and star persist on reopen");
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
            Save(restored, "旧素材", AssetKind.Shape, Category.Unsorted);
            restored.Restore(archivePath);
            var catalog = restored.Read();
            Check(catalog.Assets.Count == 7 && catalog.Assets.All(a => a.Name != "旧素材") &&
                catalog.Categories.Any(node => node.Id == category), "backup replaces destination with archived catalog");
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

            Check(new CategoryTree(catalog.Categories).Path(catalog.Assets.Single(a => a.Id == asset.Id).CategoryId) ==
                "销售  /  2026  /  团队", "backup and restore preserve nested categories");

            var invalidTree = new Catalog();
            var cycle = Guid.NewGuid();
            invalidTree.Categories.Add(new Category { Id = cycle, Parent = cycle, Name = "环" });
            Expect<InvalidDataException>(() => CategoryTree.Validate(invalidTree.Categories), "cyclic category records are rejected");
            VerifyLegacy(folder.Path);
            VerifyRibbonMenus();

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
                Name = "保存失败", CategoryId = category, Kind = AssetKind.Group
            }, (file, _) => File.WriteAllText(file, "missing preview")), "incomplete capture does not commit");
            Check(store.Read().Assets.Count == catalog.Assets.Count, "failed capture leaves catalog intact");
            return 0;
        }

        private static void VerifyLegacy(string folder)
        {
            var library = Path.Combine(folder, "legacy");
            Directory.CreateDirectory(library);
            var assetId = Guid.NewGuid();
            var id = assetId.ToString("N");
            var json = $$"""
                {"Schema":1,"Categories":["未分类","组图","图标 / 地图"],"Assets":[
                  {"Id":"{{assetId}}","Name":"旧版组图","Category":"组图","Kind":2,"Extension":".pptx","Starred":true,"Tags":"地图","Version":1}]}
                """;
            File.WriteAllText(Path.Combine(library, "catalog.json"), json);
            var store = new LibraryStore(library);
            var upgraded = store.Read();
            var group = upgraded.Assets.Single();
            Check(group.Id == assetId && group.Starred && group.Tags == "地图" && upgraded.Schema == 2 &&
                group.CategoryId == CategoryPresets.ForKind(upgraded, AssetKind.Group) &&
                upgraded.Categories.Count(node => node.Name == "组图" && node.Parent == null) == 1 &&
                upgraded.Categories.Any(node => node.Name == "图标 / 地图" && node.Parent == null),
                "version 1 migration preserves assets and merges matching preset roots without splitting names");
            Check(store.Read().Assets.Single().CategoryId == group.CategoryId, "migration IDs are stable between reads");

            var backup = Path.Combine(folder, "legacy.zip");
            using (var zip = ZipFile.Open(backup, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(zip.CreateEntry("catalog.json").Open())) writer.Write(json);
                using (var writer = new StreamWriter(zip.CreateEntry(id + "/asset.pptx").Open())) writer.Write("original");
                using (var writer = new StreamWriter(zip.CreateEntry(id + "/preview.png").Open())) writer.Write("png");
            }
            store.Restore(backup);
            var restored = store.Read().Assets.Single();
            Check(restored.CategoryId == group.CategoryId &&
                File.ReadAllText(store.CopyPayload(restored, library)) == "original", "version 1 backup restores into version 2");
        }

        private static void VerifyRibbonMenus()
        {
            var xml = RibbonMenus.Create();
            var ns = RibbonMenus.Namespace;
            var targets = xml.Elements(ns + "contextMenu").Select(menu => (string)menu.Attribute("idMso")).ToArray();
            Check(targets.Contains("ContextMenuObjectsGroup") && targets.Contains("ContextMenuShape") &&
                targets.Contains("ContextMenuGraphic") && targets.Contains("ContextMenuPicture"), "object and mixed-selection menus are targeted");
            var ids = xml.Descendants().Attributes("id").Select(id => id.Value).ToArray();
            Check(ids.Length == ids.Distinct().Count() &&
                xml.Elements().All(menu => menu.Descendants(ns + "button").Any(b => (string)b.Attribute("onAction") == "OnCaptureGroup") &&
                    menu.Descendants(ns + "button").Any(b => (string)b.Attribute("onAction") == "OnAddToTemplate")),
                "context menus preserve collection and template commands with unique IDs");
        }

        private static Asset Save(LibraryStore store, string name, AssetKind kind, Guid category,
            Guid previous = default, int layout = 0, string ext = ".pptx")
        {
            var asset = new Asset
            {
                Name = name, Kind = kind, CategoryId = category, Previous = previous, LayoutIndex = layout, Extension = ext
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
