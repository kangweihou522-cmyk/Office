using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IconShapes
{
    internal static class Prompts
    {
        public static string KindName(AssetKind kind) => CategoryPresets.Name(kind);

        public static string DisplayName(Asset asset) =>
            asset.Kind == AssetKind.Template ? asset.Name + " · v" + asset.Version : asset.Name;

        public static Asset AssetDetails(LibraryStore store, AssetKind kind, string initialName,
            Guid? initialCategory = null, string initialTags = "")
        {
            using (var form = Dialog(KindName(kind) + "素材", out var panel))
            {
                var name = new TextBox { Text = initialName ?? "", MaxLength = 120, Dock = DockStyle.Fill };
                var categoryId = initialCategory ?? CategoryPresets.ForKind(store.Read(), kind);
                var category = new Button { AutoEllipsis = true, Dock = DockStyle.Fill, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
                void ShowPath() => category.Text = new CategoryTree(store.Read().Categories).Path(categoryId);
                ShowPath();
                category.Click += (_, __) =>
                {
                    if (ChooseCategory(store.Read(), categoryId, "选择素材分类", null, form, out var selected))
                    {
                        categoryId = selected.Value;
                        ShowPath();
                    }
                };

                var tags = new TextBox { Text = initialTags ?? "", MaxLength = 400, Dock = DockStyle.Fill };
                var add = new Button { Text = "＋ 新建分类", AutoSize = true };
                add.Click += (_, __) =>
                {
                    try
                    {
                        var created = CreateCategory(store, categoryId, form);
                        if (!created.HasValue) return;
                        categoryId = created.Value;
                        ShowPath();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(form, ex.Message, "图标形状系列", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };

                AddField(panel, "名称", name);
                AddField(panel, "分类", category);
                panel.Controls.Add(add);
                AddField(panel, "标签（用逗号分隔）", tags);
                AddButtons(form, panel, "保存", out var ok);
                ok.Enabled = !string.IsNullOrWhiteSpace(name.Text);
                name.TextChanged += (_, __) => ok.Enabled = !string.IsNullOrWhiteSpace(name.Text);
                form.Shown += (_, __) => { name.Focus(); name.SelectAll(); };
                if (form.ShowDialog() != DialogResult.OK) return null;
                return new Asset { Name = name.Text.Trim(), CategoryId = categoryId, Tags = tags.Text.Trim(), Kind = kind };
            }
        }

        public static Guid? CreateCategory(LibraryStore store, Guid? preferredParent, IWin32Window owner)
        {
            using (var form = Dialog("新建分类", out var panel))
            {
                var parent = preferredParent;
                var tree = new CategoryTree(store.Read().Categories);
                var parentButton = new Button { AutoEllipsis = true, Dock = DockStyle.Fill, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
                void ShowParent() => parentButton.Text = parent.HasValue ? tree.Path(parent.Value) : "顶级分类";
                ShowParent();
                parentButton.Click += (_, __) =>
                {
                    var catalog = store.Read();
                    if (!ChooseCategory(catalog, parent, "选择上级分类", "顶级分类", form, out var selected)) return;
                    parent = selected;
                    tree = new CategoryTree(catalog.Categories);
                    ShowParent();
                };

                var field = new TextBox { Dock = DockStyle.Fill, MaxLength = 80 };
                AddField(panel, "上级分类", parentButton);
                AddField(panel, "分类名称", field);
                AddButtons(form, panel, "创建", out var ok);
                ok.Enabled = false;
                field.TextChanged += (_, __) => ok.Enabled = !string.IsNullOrWhiteSpace(field.Text);
                form.Shown += (_, __) => field.Focus();
                return form.ShowDialog(owner) == DialogResult.OK ? store.AddCategory(field.Text, parent) : (Guid?)null;
            }
        }

        public static bool ChooseCategory(Catalog catalog, Guid? current, string title, string rootLabel,
            IWin32Window owner, out Guid? choice)
        {
            using (var form = Dialog(title, out var panel))
            {
                var view = new TreeView
                {
                    Dock = DockStyle.Fill, Height = 310, FullRowSelect = true, ShowLines = false,
                    HideSelection = false, AccessibleName = title
                };
                var nodes = catalog.Categories.ToDictionary(item => item.Id, item =>
                    new TreeNode(item.Name) { Tag = item.Id });
                TreeNode any = null;
                if (rootLabel != null)
                {
                    any = new TreeNode(rootLabel);
                    view.Nodes.Add(any);
                }
                foreach (var item in catalog.Categories)
                {
                    var list = item.Parent.HasValue ? nodes[item.Parent.Value].Nodes : view.Nodes;
                    list.Add(nodes[item.Id]);
                }
                panel.Controls.Add(view);
                AddButtons(form, panel, "选择", out var ok);
                var node = current.HasValue && nodes.TryGetValue(current.Value, out var active)
                    ? active : any ?? nodes[Category.Unsorted];
                view.SelectedNode = node;
                form.Shown += (_, __) =>
                {
                    node.Expand();
                    node.EnsureVisible();
                    view.Focus();
                };
                view.NodeMouseDoubleClick += (_, e) =>
                {
                    if (e.Node.Nodes.Count == 0) ok.PerformClick();
                };
                Guid? selected = null;
                ok.DialogResult = DialogResult.None;
                ok.Click += (_, __) =>
                {
                    selected = view.SelectedNode?.Tag as Guid?;
                    form.DialogResult = DialogResult.OK;
                };
                var accepted = form.ShowDialog(owner) == DialogResult.OK;
                choice = selected;
                return accepted;
            }
        }

        public static int Choose(string title, IReadOnlyList<string> options)
        {
            if (options.Count == 0) return -1;
            using (var form = Dialog(title, out var panel))
            {
                var list = new ListBox { Dock = DockStyle.Fill, Height = 210, HorizontalScrollbar = true };
                list.Items.AddRange(options.Cast<object>().ToArray());
                list.SelectedIndex = 0;
                panel.Controls.Add(list);
                AddButtons(form, panel, "确定", out _);
                return form.ShowDialog() == DialogResult.OK ? list.SelectedIndex : -1;
            }
        }

        private static Form Dialog(string title, out TableLayoutPanel panel)
        {
            var form = new Form
            {
                Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, ShowInTaskbar = false, MinimizeBox = false,
                MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen, AutoScaleMode = AutoScaleMode.Dpi
            };
            panel = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
                Padding = new Padding(14), MinimumSize = new Size(365, 0), Dock = DockStyle.Fill
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            form.Controls.Add(panel);
            return form;
        }

        private static void AddField(TableLayoutPanel panel, string label, Control input)
        {
            panel.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 9, 3, 2) });
            panel.Controls.Add(input);
        }

        private static void AddButtons(Form form, TableLayoutPanel panel, string label, out Button ok)
        {
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
                Margin = new Padding(0, 10, 0, 0)
            };
            ok = new Button { Text = label, DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            panel.Controls.Add(buttons);
            form.AcceptButton = ok;
            form.CancelButton = cancel;
        }
    }
}
