using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IconShapes
{
    [ComVisible(true)]
    [Guid(RegistrationIds.PaneGuid)]
    [ProgId(RegistrationIds.PaneProgId)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class LibraryPane : UserControl
    {
        private readonly TextBox search = new TextBox { Dock = DockStyle.Fill, AccessibleName = "按名称或标签搜索" };
        private readonly ComboBox kinds = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "素材类型" };
        private readonly ComboBox categories = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "分类筛选" };
        private readonly ListView tiles = new ListView
        {
            Dock = DockStyle.Fill, View = View.LargeIcon, MultiSelect = false, ShowItemToolTips = true,
            AccessibleName = "素材。单击或按 Enter 使用。"
        };
        private readonly ContextMenuStrip actions = new ContextMenuStrip();
        private readonly Label count = new Label { Dock = DockStyle.Fill, AutoSize = true };
        private LibraryStore store;
        private Action<Action> run;
        private Action<Asset, bool> use;
        private Action changed;
        private Catalog catalog;
        private bool refreshing;

        public LibraryPane()
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, Padding = new Padding(8)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (var row = 0; row < 6; row++)
                panel.RowStyles.Add(new RowStyle(row == 4 ? SizeType.Percent : SizeType.AutoSize, 100));

            AddFullRow(panel, new Label { Text = "按名称或标签搜索", AutoSize = true }, 0);
            AddFullRow(panel, search, 1);
            panel.Controls.Add(kinds, 0, 2);
            panel.Controls.Add(categories, 1, 2);
            AddFullRow(panel, Toolbar(), 3);
            AddFullRow(panel, tiles, 4);
            AddFullRow(panel, count, 5);
            Controls.Add(panel);

            kinds.Items.Add("全部类型");
            foreach (AssetKind kind in Enum.GetValues(typeof(AssetKind))) kinds.Items.Add(Prompts.KindName(kind));
            kinds.SelectedIndex = 0;
            search.TextChanged += (_, __) => UpdateTiles();
            kinds.SelectedIndexChanged += (_, __) => UpdateTiles();
            categories.SelectedIndexChanged += (_, __) => UpdateTiles();
            tiles.ItemActivate += (_, __) => UseSelected();
            tiles.Activation = ItemActivation.OneClick;
            tiles.ContextMenuStrip = actions;
            actions.Opening += (_, e) =>
            {
                actions.Items.Clear();
                if (Selected == null) { e.Cancel = true; return; }
                if (Selected.Kind == AssetKind.Master)
                    actions.Items.Add("导入母版到当前 PPT", null, (_, __) => UseSelected(true));
                actions.Items.Add("重命名、移动分类或编辑标签", null, (_, __) => EditSelected());
                actions.Items.Add(Selected.Starred ? "取消标星" : "标星", null, (_, __) => ToggleStar());
            };
        }

        internal void Initialize(LibraryStore library, Action<Action> runAction, Action<Asset, bool> useAsset, Action refresh)
        {
            store = library;
            run = runAction;
            use = useAsset;
            changed = refresh;
        }

        private static void AddFullRow(TableLayoutPanel panel, Control control, int row)
        {
            panel.Controls.Add(control, 0, row);
            panel.SetColumnSpan(control, 2);
        }

        private Control Toolbar()
        {
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(0, 3, 0, 3) };
            AddButton(buttons, "新分类", NewCategory);
            AddButton(buttons, "备份", Backup);
            AddButton(buttons, "恢复", Restore);
            return buttons;
        }

        private static void AddButton(Control container, string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_, __) => action();
            container.Controls.Add(button);
        }

        internal void RefreshLibrary()
        {
            catalog = store.Read();
            var selected = categories.SelectedIndex > 0 ? (string)categories.SelectedItem : null;
            refreshing = true;
            try
            {
                categories.Items.Clear();
                categories.Items.Add("全部分类");
                foreach (var category in catalog.Categories.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                    categories.Items.Add(category);
                categories.SelectedIndex = selected != null && categories.Items.Contains(selected)
                    ? categories.Items.IndexOf(selected) : 0;
            }
            finally { refreshing = false; }
            UpdateTiles();
        }

        private void UpdateTiles()
        {
            if (refreshing || catalog == null) return;
            var query = search.Text.Trim();
            var kind = kinds.SelectedIndex - 1;
            var category = categories.SelectedIndex > 0 ? (string)categories.SelectedItem : null;
            var visible = catalog.Assets.Where(a =>
                (kind < 0 || (int)a.Kind == kind) &&
                (category == null || a.Category == category) &&
                (Contains(a.Name, query) || Contains(a.Tags, query)))
                .OrderByDescending(a => a.Starred).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(a => a.Version).ToArray();

            var current = Selected?.Id;
            var images = new ImageList { ImageSize = new Size(96, 64), ColorDepth = ColorDepth.Depth32Bit };
            var previousImages = tiles.LargeImageList;
            tiles.BeginUpdate();
            try
            {
                tiles.Items.Clear();
                tiles.LargeImageList = images;
                foreach (var asset in visible)
                {
                    var item = new ListViewItem((asset.Starred ? "★ " : "") + Prompts.DisplayName(asset))
                    {
                        Tag = asset,
                        ToolTipText = Prompts.DisplayName(asset) + "\n" + Prompts.KindName(asset.Kind) + " · " + asset.Category +
                            (string.IsNullOrEmpty(asset.Tags) ? "" : "\n" + asset.Tags)
                    };
                    using (var frame = Thumbnail(asset))
                    {
                        images.Images.Add(frame);
                        // ImageList copies the bitmap when its handle is created.
                        _ = images.Handle;
                    }
                    item.ImageIndex = images.Images.Count - 1;
                    tiles.Items.Add(item);
                    if (asset.Id == current) item.Selected = true;
                }
            }
            finally
            {
                tiles.EndUpdate();
                previousImages?.Dispose();
            }
            count.Text = visible.Length == 0 ? "没有符合条件的素材" : visible.Length + " 项素材 · 单击使用，右键管理";
        }

        private Bitmap Thumbnail(Asset asset)
        {
            var frame = new Bitmap(96, 64);
            using (var graphics = Graphics.FromImage(frame))
            {
                graphics.Clear(Color.WhiteSmoke);
                try
                {
                    using (var memory = new MemoryStream(store.ReadPreview(asset)))
                    using (var image = Image.FromStream(memory))
                    {
                        var scale = Math.Min(92f / image.Width, 60f / image.Height);
                        var width = image.Width * scale;
                        var height = image.Height * scale;
                        graphics.DrawImage(image, (96 - width) / 2, (64 - height) / 2, width, height);
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
            }
            return frame;
        }

        private static bool Contains(string text, string query) =>
            (text ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;

        private Asset Selected => tiles.SelectedItems.Count == 0 ? null : tiles.SelectedItems[0].Tag as Asset;

        private void UseSelected(bool importMaster = false)
        {
            var asset = Selected;
            if (asset != null) run(() => use(asset, importMaster));
        }

        private void EditSelected() => run(() =>
        {
            var asset = Selected;
            if (asset == null) return;
            var details = Prompts.AssetDetails(store, asset.Kind, asset.Name, asset.Category, asset.Tags);
            if (details == null) return;
            store.Edit(asset.Id, item =>
            {
                item.Name = details.Name;
                item.Category = details.Category;
                item.Tags = details.Tags;
            });
            changed();
        });

        private void ToggleStar() => run(() =>
        {
            var asset = Selected;
            if (asset == null) return;
            store.Edit(asset.Id, item => item.Starred = !item.Starred);
            changed();
        });

        private void NewCategory() => run(() =>
        {
            var name = Prompts.CategoryName();
            if (name == null) return;
            var category = store.AddCategory(name);
            changed();
            categories.SelectedItem = category;
        });

        private void Backup() => run(() =>
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "备份整个素材库", Filter = "素材库备份|*.zip",
                FileName = "图标形状系列-" + DateTime.Today.ToString("yyyyMMdd") + ".zip"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                store.Backup(dialog.FileName);
                MessageBox.Show(this, "素材库备份已保存。", "图标形状系列");
            }
        });

        private void Restore() => run(() =>
        {
            using (var dialog = new OpenFileDialog { Title = "恢复素材库", Filter = "素材库备份|*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (MessageBox.Show(this, "恢复会替换当前素材库。要继续吗？", "恢复素材库",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                store.Restore(dialog.FileName);
                changed();
            }
        });

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                actions.Dispose();
                tiles.LargeImageList?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
