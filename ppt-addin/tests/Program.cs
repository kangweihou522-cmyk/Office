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
            VerifyPortableLibrary(folder.Path);
            VerifyCuratedLibrary(folder.Path);
            VerifyTemplateMerge(folder.Path);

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

        private static void VerifyCuratedLibrary(string folder)
        {
            var starter = Path.Combine(AppContext.BaseDirectory, "StarterLibrary.zip");
            var curated = Path.Combine(AppContext.BaseDirectory, "CuratedLibrary.zip");
            var clean = new LibraryStore(Path.Combine(folder, "curated-clean"));
            clean.InstallStarter(1, () => File.OpenRead(starter));
            var total = clean.InstallStarter(2, () => File.OpenRead(curated));
            var items = clean.Read();
            Check(total > 1500 && items.Assets.Count == total + 370 && items.StarterEdition == 2,
                "clean installation carries both libraries");
            Check(items.Assets.Any(a => a.Tags.Contains("模板精选") && a.Kind == AssetKind.Icon && a.Extension == ".pptx") &&
                items.Assets.Any(a => a.Tags.Contains("模板精选") && a.Kind == AssetKind.Group) &&
                items.Categories.Any(category => category.Name == "太空天体" || category.Name == "教育校园"),
                "curated icons and diagram groups use explicit category branches");

            var existing = new LibraryStore(Path.Combine(folder, "curated-upgrade"));
            existing.InstallStarter(1, () => File.OpenRead(starter));
            var preserved = Save(existing, "用户已有组图", AssetKind.Group, Category.Unsorted);
            existing.Edit(preserved.Id, asset => { asset.Starred = true; asset.Tags = "迁移测试"; });
            Check(existing.InstallStarter(2, () => File.OpenRead(curated)) == total &&
                existing.Read().Assets.Single(a => a.Id == preserved.Id).Starred &&
                existing.Read().Assets.Count == total + 371,
                "upgrading adds the new edition and keeps previously collected items");
            Check(existing.InstallStarter(2, () => throw new Exception("already installed")) == 0,
                "curated edition is installed only once");

            var expanded = Path.Combine(AppContext.BaseDirectory, "ScienceLibrary.zip");
            var newCount = existing.InstallStarter(3, () => File.OpenRead(expanded));
            var library = existing.Read();
            var tree = new CategoryTree(library.Categories);
            var icons = library.Assets.Where(asset => asset.Tags.Contains("扩充图标")).ToArray();
            var counts = icons.GroupBy(asset => tree.Path(asset.CategoryId).Split('/')[1].Trim())
                .ToDictionary(group => group.Key, group => group.Count());
            Check(icons.Length == newCount && newCount > 800 &&
                icons.All(asset => asset.Kind == AssetKind.Icon && asset.Extension == ".svg"),
                "the new edition installs the complete vector icon expansion");
            Check(counts.TryGetValue("日常物品", out var daily) && daily >= 200 &&
                counts.TryGetValue("国旗与地区旗帜", out var flags) && flags >= 195 &&
                new[] { "细胞学", "组织学", "饲料科学", "生物学", "生信", "医学", "动物科学" }.All(counts.ContainsKey),
                "the expansion includes national flags, distinct daily items and all seven scientific fields");
            Check(library.StarterEdition == 3 && library.Assets.Count == total + 371 + newCount &&
                existing.InstallStarter(3, () => throw new Exception("already installed")) == 0 &&
                library.Assets.Single(a => a.Id == preserved.Id).Starred,
                "the upgrade preserves the earlier editions and retained collections without duplicating icons");
        }

        private static void VerifyPortableLibrary(string folder)
        {
            var package = Path.Combine(AppContext.BaseDirectory, "StarterLibrary.zip");
            var first = new LibraryStore(Path.Combine(folder, "device-a"));
            var target = new LibraryStore(Path.Combine(folder, "device-b"));
            var personalCategory = first.AddCategory("内部工作", first.AddCategory("项目存档"));
            var personal = Save(first, "我的收藏", AssetKind.Group, personalCategory);
            var added = first.InstallStarter(1, () => File.OpenRead(package));
            var stocked = first.Read();
            Check(added == 370 && stocked.Assets.Count(a => a.BuiltIn) == 370 &&
                stocked.Assets.Where(a => a.BuiltIn).Select(a => a.Kind).Distinct().Count() == 8,
                "all starter payloads install alongside personal items across eight asset types");
            Check(stocked.Assets.Count(a => a.BuiltIn && a.Extension == ".svg") == 270,
                "starter catalog includes 270 vector SVG icons");
            Check(stocked.Assets.Single(a => a.Id == personal.Id).Name == "我的收藏" &&
                Directory.Exists(first.GetFolder()), "installation keeps the existing library and exposes its folder");

            var starter = stocked.Assets.First(a => a.BuiltIn);
            first.Edit(starter.Id, item => { item.Starred = true; item.Tags += ",标星案例"; });
            first.Edit(personal.Id, item => { item.Starred = true; item.Tags = "个人,重要"; });
            var download = Path.Combine(folder, "portable.zip");
            first.Backup(download);
            var existingCategory = target.AddCategory("内部工作", target.AddCategory("项目存档"));
            Check(existingCategory != personalCategory, "independent devices have distinct custom category identities");
            var local = Save(target, "本机新增", AssetKind.Shape, existingCategory);
            target.InstallStarter(1, () => File.OpenRead(package));
            target.Edit(starter.Id, item => { item.Name = "本机已重命名"; item.Starred = true; });
            Check(target.MergeBackup(download) == 1, "merging two devices imports new assets without duplicating the starter library");
            var merged = target.Read();
            Check(merged.Assets.Single(a => a.Id == personal.Id).CategoryId == existingCategory &&
                merged.Assets.Single(a => a.Id == personal.Id).Starred &&
                merged.Assets.Single(a => a.Id == personal.Id).Tags == "个人,重要" &&
                merged.Assets.Any(a => a.Id == local.Id) &&
                merged.Assets.Single(a => a.Id == starter.Id).Name == "本机已重命名",
                "merge remaps matching category paths and preserves local metadata and assets");
            Check(target.MergeBackup(download) == 0, "reimporting the same archive is idempotent");

            target.Restore(download);
            var replaced = target.Read();
            Check(replaced.Assets.Count == stocked.Assets.Count && !replaced.Assets.Any(a => a.Id == local.Id) &&
                replaced.Assets.Single(a => a.Id == starter.Id).Tags.EndsWith("标星案例") &&
                new CategoryTree(replaced.Categories).Path(personalCategory) == "项目存档  /  内部工作",
                "replacement imports the library exactly, including stars, tags and nested folders");
            using (var copy = new TemporaryFolder())
            {
                Check(File.ReadAllText(target.CopyPayload(personal, copy.Path)) == "我的收藏" &&
                    target.ReadPreview(starter).Length > 100, "portable packages carry both asset payloads and previews");
            }
            target.Delete(starter.Id);
            Check(target.InstallStarter(1, () => throw new Exception("starter reopened after installation")) == 0 &&
                !target.Read().Assets.Any(a => a.Id == starter.Id),
                "deleted starter assets remain deleted on restart");

            var recovering = Path.Combine(folder, "device-b");
            Directory.Move(recovering, recovering + ".previous");
            Check(target.Read().Assets.Any(a => a.Id == personal.Id) && Directory.Exists(recovering),
                "interrupted replacement restores the previous library on the next open");
        }

        private static void VerifyTemplateMerge(string folder)
        {
            var source = new LibraryStore(Path.Combine(folder, "branches-source"));
            var dest = new LibraryStore(Path.Combine(folder, "branches-dest"));
            var root = Save(source, "月报", AssetKind.Template, Category.Unsorted);
            var file = Path.Combine(folder, "branches.zip");
            source.Backup(file);
            dest.Restore(file);
            var left = Save(source, "来自电脑 A", AssetKind.Template, Category.Unsorted, root.Id);
            var right = Save(dest, "来自电脑 B", AssetKind.Template, Category.Unsorted, root.Id);
            source.Backup(file);
            Check(dest.MergeBackup(file) == 1, "template branches transfer as separate editable versions");
            var merged = dest.Read();
            Check(merged.Assets.Single(a => a.Id == left.Id).Version == 3 &&
                merged.Assets.Single(a => a.Id == right.Id).Version == 2,
                "conflicting version numbers are resolved without overwriting either file");
            Expect<InvalidOperationException>(() => dest.Delete(root.Id), "a template parent with versions cannot be deleted");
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
