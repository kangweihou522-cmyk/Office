using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IconShapes
{
    internal static class Prompts
    {
        public static string KindName(AssetKind kind)
        {
            switch (kind)
            {
                case AssetKind.Icon: return "图标";
                case AssetKind.Shape: return "形状";
                case AssetKind.Group: return "组图";
                case AssetKind.Slide: return "整页";
                case AssetKind.Layout: return "版式";
                case AssetKind.Master: return "母版";
                case AssetKind.Background: return "背景";
                default: return "模板";
            }
        }

        public static string DisplayName(Asset asset) =>
            asset.Kind == AssetKind.Template ? asset.Name + " · v" + asset.Version : asset.Name;

        public static Asset AssetDetails(LibraryStore store, AssetKind kind, string initialName,
            string initialCategory = null, string initialTags = "")
        {
            using (var form = Dialog(KindName(kind) + "素材", out var panel))
            {
                var name = new TextBox { Text = initialName ?? "", MaxLength = 120, Dock = DockStyle.Fill };
                var category = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill
                };
                category.Items.AddRange(store.Read().Categories.Cast<object>().ToArray());
                category.SelectedItem = initialCategory ?? "未分类";
                var tags = new TextBox { Text = initialTags ?? "", MaxLength = 400, Dock = DockStyle.Fill };
                var add = new Button { Text = "新建分类", AutoSize = true };
                add.Click += (_, __) =>
                {
                    var value = CategoryName(form);
                    if (value == null) return;
                    try
                    {
                        value = store.AddCategory(value);
                        if (!category.Items.Contains(value)) category.Items.Add(value);
                        category.SelectedItem = value;
                    }
                    catch (System.Exception ex)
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
                return new Asset
                {
                    Name = name.Text.Trim(), Category = (string)category.SelectedItem,
                    Tags = tags.Text.Trim(), Kind = kind
                };
            }
        }

        public static string CategoryName(IWin32Window owner = null)
        {
            using (var form = Dialog("新建分类", out var panel))
            {
                var field = new TextBox { Dock = DockStyle.Fill, MaxLength = 80 };
                AddField(panel, "分类名称", field);
                AddButtons(form, panel, "创建", out var ok);
                ok.Enabled = false;
                field.TextChanged += (_, __) => ok.Enabled = !string.IsNullOrWhiteSpace(field.Text);
                return form.ShowDialog(owner) == DialogResult.OK ? field.Text.Trim() : null;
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
