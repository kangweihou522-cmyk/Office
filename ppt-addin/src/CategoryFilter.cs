using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IconShapes
{
    internal sealed class CategoryFilter : TreeView
    {
        private readonly Dictionary<Guid, TreeNode> nodes = new Dictionary<Guid, TreeNode>();
        private bool loading;

        public CategoryFilter()
        {
            AccessibleName = "素材分类树";
            AccessibleDescription = "选择分类名称即可筛选，使用节点左侧的箭头展开子分类。";
            BorderStyle = BorderStyle.None;
            Dock = DockStyle.Fill;
            FullRowSelect = true;
            HideSelection = false;
            HotTracking = true;
            ShowLines = false;
        }

        public event Action<Guid?> CategorySelected;
        public event Action CloseRequested;

        public void Populate(Catalog catalog, Guid? selected, AssetKind? kind)
        {
            var expanded = new HashSet<Guid>(nodes.Where(item => item.Value.IsExpanded).Select(item => item.Key));
            var visible = VisibleBranches(catalog, selected, kind);
            loading = true;
            BeginUpdate();
            try
            {
                Nodes.Clear();
                nodes.Clear();
                var everything = Nodes.Add("全部分类");
                var included = catalog.Categories.Where(x => visible == null || visible.Contains(x.Id)).ToArray();
                foreach (var item in included)
                    nodes.Add(item.Id, new TreeNode(item.Name) { Tag = item.Id });
                foreach (var item in included)
                {
                    var destination = item.Parent.HasValue ? nodes[item.Parent.Value].Nodes : Nodes;
                    destination.Add(nodes[item.Id]);
                }

                foreach (var id in expanded)
                    if (nodes.TryGetValue(id, out var expandedNode)) expandedNode.Expand();

                if (selected.HasValue && nodes.TryGetValue(selected.Value, out var selectedNode))
                {
                    SelectedNode = selectedNode;
                    selectedNode.EnsureVisible();
                }
                else
                {
                    SelectedNode = everything;
                    if (kind.HasValue && nodes.TryGetValue(CategoryPresets.ForKind(catalog, kind.Value), out var typeRoot))
                        typeRoot.Expand();
                    everything.EnsureVisible();
                }
            }
            finally
            {
                EndUpdate();
                loading = false;
            }
        }

        private static HashSet<Guid> VisibleBranches(Catalog catalog, Guid? selected, AssetKind? kind)
        {
            if (!kind.HasValue) return null;

            var categories = catalog.Categories.ToDictionary(item => item.Id);
            var visible = new HashSet<Guid>();
            foreach (var asset in catalog.Assets)
                if (asset.Kind == kind.Value) AddBranch(asset.CategoryId);

            // A newly created empty category remains selectable while it is active.
            AddBranch(selected);
            return visible;

            void AddBranch(Guid? id)
            {
                while (id.HasValue && categories.TryGetValue(id.Value, out var item) && visible.Add(id.Value))
                    id = item.Parent;
            }
        }

        protected override void OnAfterSelect(TreeViewEventArgs e)
        {
            base.OnAfterSelect(e);
            if (!loading && e.Node != null) CategorySelected?.Invoke(e.Node.Tag as Guid?);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CloseRequested?.Invoke();
            }
            base.OnKeyDown(e);
        }
    }
}
