using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace IconShapes
{
    [DataContract]
    internal sealed class Category
    {
        public static readonly Guid Unsorted = new Guid("b7196a39-cfc6-46d1-be18-e7e53e5d9512");

        [DataMember] public Guid Id { get; set; }
        [DataMember] public Guid? Parent { get; set; }
        [DataMember] public string Name { get; set; }
    }

    internal sealed class CategoryTree
    {
        private readonly Dictionary<Guid, Category> categories;

        public CategoryTree(IEnumerable<Category> nodes) => categories = nodes.ToDictionary(node => node.Id);

        public string Path(Guid id)
        {
            var parts = new Stack<string>();
            var current = categories[id];
            while (true)
            {
                parts.Push(current.Name);
                if (!current.Parent.HasValue) return string.Join("  /  ", parts);
                current = categories[current.Parent.Value];
            }
        }

        public bool Contains(Guid child, Guid? ancestor)
        {
            if (!ancestor.HasValue) return true;
            for (Guid? current = child; current.HasValue; current = categories[current.Value].Parent)
                if (current == ancestor) return true;
            return false;
        }

        public static void Upgrade(Catalog catalog)
        {
            if (catalog == null || catalog.Assets == null)
                throw Invalid();
            if (catalog.Schema != 1) return;

            var names = catalog.LegacyCategories;
            if (names == null || !names.Contains("未分类") || names.Any(string.IsNullOrWhiteSpace) ||
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
                throw Invalid();

            // Stable IDs keep two open PowerPoint windows in agreement before the first write.
            var byName = names.ToDictionary(name => name, name => new Category
            {
                Name = name, Id = name == "未分类" ? Category.Unsorted : StableId("legacy:" + name)
            }, StringComparer.OrdinalIgnoreCase);
            foreach (var asset in catalog.Assets)
            {
                if (asset == null || asset.LegacyCategory == null || !byName.TryGetValue(asset.LegacyCategory, out var node))
                    throw Invalid();
                asset.CategoryId = node.Id;
                asset.LegacyCategory = null;
            }
            catalog.Categories = byName.Values.ToList();
            catalog.LegacyCategories = null;
            catalog.Schema = 2;
            CategoryPresets.AddTo(catalog);
        }

        public static HashSet<Guid> Validate(List<Category> nodes)
        {
            if (nodes == null || nodes.Any(n => n == null || n.Id == Guid.Empty || string.IsNullOrWhiteSpace(n.Name)) ||
                nodes.Select(n => n.Id).Distinct().Count() != nodes.Count ||
                nodes.GroupBy(n => n.Parent).Any(g =>
                    g.Select(n => n.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != g.Count()))
                throw Invalid();

            var byId = nodes.ToDictionary(n => n.Id);
            if (!byId.TryGetValue(Category.Unsorted, out var unsorted) || unsorted.Parent.HasValue)
                throw Invalid();

            // Resolve parents iteratively to reject orphan nodes and cycles before using them.
            var verified = new HashSet<Guid>();
            foreach (var node in nodes)
            {
                var chain = new HashSet<Guid>();
                for (Guid? id = node.Id; id.HasValue && !verified.Contains(id.Value); id = byId[id.Value].Parent)
                    if (!byId.ContainsKey(id.Value) || !chain.Add(id.Value)) throw Invalid();
                verified.UnionWith(chain);
            }
            return verified;
        }

        internal static Guid StableId(string name)
        {
            using (var sha = SHA256.Create())
                return new Guid(sha.ComputeHash(Encoding.UTF8.GetBytes("IconShapes.Category.v1/" + name))
                    .Take(16).ToArray());
        }

        private static InvalidDataException Invalid() => new InvalidDataException("素材库的分类索引无效。");
    }
}
