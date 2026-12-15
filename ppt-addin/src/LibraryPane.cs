using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private readonly TextBox search = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, AccessibleName = "按名称或标签搜索" };
        private readonly ComboBox kinds = new ComboBox
        {
            Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat, AccessibleName = "素材类型", DropDownWidth = 170
        };
        private readonly Button category = PaneStyle.Button("▾  全部分类");
        private readonly CategoryFilter categoryFilter = new CategoryFilter();
        private readonly Panel categoryPanel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        private readonly TableLayoutPanel panel;
        private readonly Button all = PaneStyle.Button("全部素材");
        private readonly Button stars = PaneStyle.Button("★  已标星");
        private const int PageSize = 30;
        private enum Scope { All, BuiltIn, Starred }

        private readonly Button builtIn = PaneStyle.Button("内置素材");
        private readonly Button back = PaneStyle.Button("‹");
        private readonly Button next = PaneStyle.Button("›");
        private readonly Label pageNumber = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = PaneStyle.Hint };
        private readonly Button clear = PaneStyle.Button("清除筛选");
        private readonly Label count = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = PaneStyle.Hint };
        private readonly Label emptyText = new Label { Dock = DockStyle.Top, Height = 64, TextAlign = ContentAlignment.MiddleCenter, ForeColor = PaneStyle.Hint };
        private readonly Panel empty = new Panel { Dock = DockStyle.Fill };
        private readonly FlowLayoutPanel cards = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Margin = Padding.Empty
        };
        private readonly ToolTip tips = new ToolTip();
        private readonly Timer searchDelay = new Timer { Interval = 120 };
        private readonly ContextMenuStrip actions = new ContextMenuStrip();
        private readonly ContextMenuStrip libraryActions = new ContextMenuStrip();
        private readonly Image searchIcon = Glyphs.Create(Glyph.Search, PaneStyle.Hint, 16);
        private readonly Image moreIcon = Glyphs.Create(Glyph.More, PaneStyle.Hint, 18);
        private readonly Image plusIcon = Glyphs.Create(Glyph.Plus, PaneStyle.Accent, 16);
        private readonly Font headingFont;
        private readonly Font bodyFont;
        private LibraryStore store;
        private Action<Action> run;
        private Action<Asset, bool> use;
        private Action<Guid?> import;
        private Action changed;
        private Action<int> resize;
        private int page;
        private Catalog catalog;
        private CategoryTree tree;
        private Guid? activeCategory;
        private Scope scope;
        private bool updating;
        private bool categoryOpen;
        private bool measuring;
        private const int CategoryRow = 4;

        public LibraryPane()
        {
            // Office sizes this ActiveX control itself. WinForms DPI autoscaling
            // can shrink its absolute rows a second time inside the task pane.
            AutoScaleMode = AutoScaleMode.None;
            bodyFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f);
            headingFont = new Font(bodyFont.FontFamily, 14f, FontStyle.Bold);
            Font = bodyFont;
            BackColor = PaneStyle.Surface;
            ForeColor = PaneStyle.Ink;
            panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(12, 8, 12, 8)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var height in new[] { 43, 41, 36, 42, 0, 28 })
                panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var pagination = Pagination();
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            panel.Controls.Add(Header(), 0, 0);
            panel.Controls.Add(SearchBar(), 0, 1);
            panel.Controls.Add(ScopeBar(), 0, 2);
            panel.Controls.Add(Filters(), 0, 3);
            categoryPanel.BackColor = Color.White;
            categoryPanel.Padding = new Padding(1, 1, 1, 4);
            categoryPanel.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, categoryPanel.ClientRectangle,
                PaneStyle.Edge, ButtonBorderStyle.Solid);
            categoryPanel.Controls.Add(categoryFilter);
            categoryPanel.Visible = false;
            panel.Controls.Add(categoryPanel, 0, CategoryRow);
            panel.Controls.Add(count, 0, 5);
            var results = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var emptyActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, FlowDirection = FlowDirection.LeftToRight };
            clear.AutoSize = true;
            clear.Click += (_, __) => ResetFilters();
            emptyActions.Controls.Add(clear);
            empty.Controls.Add(emptyActions);
            empty.Controls.Add(emptyText);
            results.Controls.Add(cards);
            results.Controls.Add(empty);
            panel.Controls.Add(results, 0, 6);
            panel.Controls.Add(pagination, 0, 7);
            Controls.Add(panel);
            panel.Layout += (_, __) => MeasureRows();

            kinds.Items.Add("全部类型");
            foreach (AssetKind kind in Enum.GetValues(typeof(AssetKind))) kinds.Items.Add(Prompts.KindName(kind));
            kinds.SelectedIndex = 0;
            kinds.SelectedIndexChanged += (_, __) => ChangeKind();
            category.Click += (_, __) => SetCategoryOpen(!categoryOpen);
            categoryFilter.CategorySelected += ApplyCategory;
            categoryFilter.CloseRequested += () =>
            {
                SetCategoryOpen(false);
                category.Focus();
            };
            all.Click += (_, __) => SetScope(Scope.All);
            builtIn.Click += (_, __) => SetScope(Scope.BuiltIn);
            stars.Click += (_, __) => SetScope(Scope.Starred);
            search.TextChanged += (_, __) => { searchDelay.Stop(); searchDelay.Start(); };
            searchDelay.Tick += (_, __) => { searchDelay.Stop(); UpdateCards(); };
            cards.SizeChanged += (_, __) => LayoutCards();
            SetScope(Scope.All);
            MeasureRows();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            MeasureRows();
        }

        private void MeasureRows()
        {
            if (panel == null || panel.RowStyles.Count <= CategoryRow + 1 || measuring) return;
            // ActiveX hosts can resize the controls directly. Recompute the rows
            // from the live font so their labels keep enough height to draw.
            var textHeight = TextRenderer.MeasureText("筛选分类", Font).Height;
            var headingHeight = TextRenderer.MeasureText("素材库", headingFont).Height;
            var target = new[]
            {
                Math.Max(41, headingHeight + 14), Math.Max(36, textHeight + 14),
                Math.Max(34, textHeight + 12), Math.Max(36, textHeight + 14),
                categoryOpen ? Math.Min(240, Math.Max(100, ClientSize.Height / 3)) : 0,
                Math.Max(25, textHeight + 7)
            };
            if (target.Select((height, index) => panel.RowStyles[index].Height == height).All(match => match))
                return;
            measuring = true;
            panel.SuspendLayout();
            try
            {
                for (var index = 0; index < target.Length; index++)
                    if (panel.RowStyles[index].Height != target[index])
                        panel.RowStyles[index].Height = target[index];
            }
            finally
            {
                panel.ResumeLayout(true);
                measuring = false;
            }
        }

        internal Guid? ActiveCategory => activeCategory;

        internal void Initialize(LibraryStore library, Action<Action> runAction, Action<Asset, bool> useAsset,
            Action<Guid?> importAsset, Action refresh, Action<int> resizePane)
        {
            store = library;
            run = runAction;
            use = useAsset;
            import = importAsset;
            changed = refresh;
            resize = resizePane;
        }

        private Control Header()
        {
            var bar = Row();
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 65));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
            var title = new Label
            {
                Text = "素材库", Font = headingFont, Dock = DockStyle.Fill,
                Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft
            };
            var add = PaneStyle.Button("导入", true);
            add.Dock = DockStyle.Fill;
            add.Margin = new Padding(0, 4, 0, 5);
            add.AccessibleName = "导入素材文件";
            add.Click += (_, __) => run?.Invoke(() => import(activeCategory));
            var manage = PaneStyle.Button("");
            manage.Image = moreIcon;
            manage.Dock = DockStyle.Fill;
            manage.Margin = new Padding(5, 4, 0, 5);
            manage.AccessibleName = "素材库管理";
            tips.SetToolTip(manage, "素材库管理");
            libraryActions.Items.Add("查看模板精选", null, (_, __) => ResetFilters("模板精选"));
            libraryActions.Items.Add("查看新增图标", null, (_, __) => ResetFilters("扩充图标"));
            libraryActions.Items.Add(new ToolStripSeparator());
            libraryActions.Items.Add("打开素材文件夹", null, (_, __) => ShowFolder());
            libraryActions.Items.Add("导出整库 ZIP…", null, (_, __) => Backup());
            libraryActions.Items.Add("导入整库并合并…", null, (_, __) => ImportLibrary(false));
            libraryActions.Items.Add("从 ZIP 替换整库…", null, (_, __) => ImportLibrary(true));
            libraryActions.Items.Add(new ToolStripSeparator());
            libraryActions.Items.Add("新建分类…", null, (_, __) => NewCategory());
            var width = new ToolStripMenuItem("窗格宽度");
            width.DropDownItems.Add("标准宽度", null, (_, __) => run?.Invoke(() => resize(400)));
            width.DropDownItems.Add("宽版", null, (_, __) => run?.Invoke(() => resize(540)));
            width.DropDownItems.Add("浮动窗格", null, (_, __) => run?.Invoke(() => resize(0)));
            libraryActions.Items.Add(width);
            manage.Click += (_, __) => libraryActions.Show(manage, new Point(0, manage.Height));
            bar.Controls.Add(title, 0, 0);
            bar.Controls.Add(add, 1, 0);
            bar.Controls.Add(manage, 2, 0);
            return bar;
        }

        private Control SearchBar()
        {
            var bar = Row();
            bar.Margin = new Padding(0, 2, 0, 5);
            bar.Padding = new Padding(3, 1, 3, 1);
            bar.BackColor = Color.White;
            bar.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
            bar.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, bar.ClientRectangle,
                search.Focused ? PaneStyle.Accent : PaneStyle.Edge, ButtonBorderStyle.Solid);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 25));
            var icon = new PictureBox { Image = searchIcon, SizeMode = PictureBoxSizeMode.CenterImage, Dock = DockStyle.Fill, Margin = Padding.Empty };
            icon.Click += (_, __) => search.Focus();
            var input = new Panel { Dock = DockStyle.Fill, Margin = new Padding(1, 0, 0, 0) };
            var placeholder = new Label
            {
                Text = "搜索名称或标签", Dock = DockStyle.Fill, ForeColor = PaneStyle.Hint,
                BackColor = Color.White, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft
            };
            input.SizeChanged += (_, __) => input.Padding = new Padding(0,
                Math.Max(0, (input.ClientSize.Height - search.PreferredHeight) / 2), 0, 0);
            input.Controls.Add(search);
            input.Controls.Add(placeholder);
            placeholder.BringToFront();
            placeholder.Click += (_, __) => search.Focus();
            var erase = PaneStyle.Button("×");
            erase.AccessibleName = "清除搜索";
            erase.Margin = Padding.Empty;
            erase.Dock = DockStyle.Fill;
            PaneStyle.SetButton(erase, Color.White, PaneStyle.Hint, Color.White);
            erase.Click += (_, __) => { search.Clear(); search.Focus(); };
            void Sync()
            {
                placeholder.Visible = !search.Focused && search.TextLength == 0;
                if (placeholder.Visible) placeholder.BringToFront();
                erase.Visible = search.TextLength != 0;
                bar.Invalidate();
            }
            search.GotFocus += (_, __) => Sync();
            search.LostFocus += (_, __) => Sync();
            search.TextChanged += (_, __) => Sync();
            search.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Escape || search.TextLength == 0) return;
                search.Clear();
                e.SuppressKeyPress = true;
            };
            bar.Controls.Add(icon, 0, 0);
            bar.Controls.Add(input, 1, 0);
            bar.Controls.Add(erase, 2, 0);
            Sync();
            return bar;
        }

        private Control ScopeBar()
        {
            var bar = Row();
            var buttons = new[] { all, builtIn, stars };
            stars.Text = "已标星";
            for (var index = 0; index < buttons.Length; index++)
            {
                var button = buttons[index];
                button.Dock = DockStyle.Fill;
                button.Margin = new Padding(index == 0 ? 0 : 3, 0, index == 2 ? 0 : 3, 3);
                bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / buttons.Length));
                bar.Controls.Add(button, index, 0);
            }
            return bar;
        }

        private Control Pagination()
        {
            var row = Row();
            row.AutoSize = true;
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            back.Dock = next.Dock = DockStyle.Fill;
            back.AccessibleName = "上一页";
            next.AccessibleName = "下一页";
            back.Click += (_, __) => { page--; UpdateCards(keepPage: true); };
            next.Click += (_, __) => { page++; UpdateCards(keepPage: true); };
            row.Controls.Add(back, 0, 0);
            row.Controls.Add(pageNumber, 1, 0);
            row.Controls.Add(next, 2, 0);
            row.Visible = false;
            return row;
        }

        private Control Filters()
        {
            var bar = Row();
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
            var picker = new Panel { BackColor = Color.White, Dock = DockStyle.Fill, Margin = new Padding(0, 5, 4, 4) };
            picker.Padding = new Padding(4, 5, 3, 0);
            picker.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, picker.ClientRectangle, PaneStyle.Edge, ButtonBorderStyle.Solid);
            kinds.Margin = Padding.Empty;
            picker.Controls.Add(kinds);
            category.Dock = DockStyle.Fill;
            category.Margin = new Padding(1, 3, 1, 3);
            category.TextAlign = ContentAlignment.MiddleLeft;
            category.AccessibleName = "按多级分类筛选";
            var add = PaneStyle.Button("");
            add.Image = plusIcon;
            add.Dock = DockStyle.Fill;
            add.Margin = new Padding(4, 5, 0, 4);
            add.AccessibleName = "新建分类";
            tips.SetToolTip(add, "新建分类，可选择上级");
            add.Click += (_, __) => NewCategory();
            bar.Controls.Add(picker, 0, 0);
            bar.Controls.Add(category, 1, 0);
            bar.Controls.Add(add, 2, 0);
            return bar;
        }

        private static TableLayoutPanel Row() => new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 1, Margin = Padding.Empty,
            RowStyles = { new RowStyle(SizeType.Percent, 100) }
        };

        private void SetScope(Scope selected)
        {
            scope = selected;
            StyleScope(all, selected == Scope.All);
            StyleScope(builtIn, selected == Scope.BuiltIn);
            StyleScope(stars, selected == Scope.Starred);
            UpdateCards();
        }

        private static void StyleScope(Button button, bool selected)
        {
            PaneStyle.SetButton(button, selected ? PaneStyle.AccentWash : Color.White,
                selected ? PaneStyle.Accent : PaneStyle.Ink, selected ? PaneStyle.Accent : PaneStyle.Edge);
        }

        internal void RefreshLibrary()
        {
            catalog = store.Read();
            tree = new CategoryTree(catalog.Categories);
            if (activeCategory.HasValue && catalog.Categories.All(node => node.Id != activeCategory.Value))
                activeCategory = null;
            RefreshCategoryFilter();
            UpdateCategoryLabel();
            UpdateCards(keepPage: true, preserveScroll: true);
        }

        private AssetKind? SelectedKind => kinds.SelectedIndex > 0 ? (AssetKind?)(kinds.SelectedIndex - 1) : null;

        private void UpdateCategoryLabel()
        {
            var selected = catalog?.Categories.FirstOrDefault(item => item.Id == activeCategory);
            var name = selected?.Name ?? "全部分类";
            category.Text = (categoryOpen ? "▴  " : "▾  ") + name;
            category.AccessibleName = "按多级分类筛选，当前为" + name;
            StyleScope(category, selected != null || categoryOpen);
            tips.SetToolTip(category, selected == null ? "展开分类筛选" : tree.Path(selected.Id));
        }

        private void SetCategoryOpen(bool open)
        {
            if (catalog == null || categoryOpen == open) return;
            categoryOpen = open;
            categoryPanel.Visible = open;
            RefreshCategoryFilter();
            UpdateCategoryLabel();
            MeasureRows();
            if (open) categoryFilter.Focus();
        }

        private void RefreshCategoryFilter()
        {
            if (categoryOpen)
                categoryFilter.Populate(catalog, activeCategory, SelectedKind);
        }

        private void ChangeKind()
        {
            if (updating || catalog == null) return;
            var kind = SelectedKind;
            if (activeCategory.HasValue && kind.HasValue &&
                !catalog.Assets.Any(asset => asset.Kind == kind.Value && tree.Contains(asset.CategoryId, activeCategory)))
                activeCategory = null;
            RefreshCategoryFilter();
            UpdateCategoryLabel();
            UpdateCards();
        }

        private void ApplyCategory(Guid? selected)
        {
            if (activeCategory == selected) return;
            activeCategory = selected;
            UpdateCategoryLabel();
            UpdateCards();
        }

        private void ResetFilters(string builtInQuery = null)
        {
            updating = true;
            try
            {
                search.Text = builtInQuery ?? "";
                searchDelay.Stop();
                activeCategory = null;
                SetCategoryOpen(false);
                kinds.SelectedIndex = 0;
                SetScope(builtInQuery == null ? Scope.All : Scope.BuiltIn);
                UpdateCategoryLabel();
            }
            finally { updating = false; }
            UpdateCards();
        }

        private void UpdateCards(bool keepPage = false, bool preserveScroll = false)
        {
            if (updating || catalog == null) return;
            var query = search.Text.Trim();
            var kind = kinds.SelectedIndex - 1;
            var visible = catalog.Assets.Where(asset =>
                (scope != Scope.Starred || asset.Starred) &&
                (scope != Scope.BuiltIn || asset.BuiltIn) &&
                (kind < 0 || (int)asset.Kind == kind) &&
                tree.Contains(asset.CategoryId, activeCategory) &&
                (Matches(asset.Name, query) || Matches(asset.Tags, query)))
                .OrderByDescending(asset => asset.Starred).ThenBy(asset => asset.BuiltIn)
                .ThenBy(asset => asset.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(asset => asset.Version).ToArray();

            var pageCount = Math.Max(1, (visible.Length + PageSize - 1) / PageSize);
            page = keepPage ? Math.Max(0, Math.Min(page, pageCount - 1)) : 0;
            pageNumber.Text = (page + 1) + " / " + pageCount;
            back.Enabled = page > 0;
            next.Enabled = page + 1 < pageCount;
            pageNumber.Parent.Visible = pageCount > 1;
            var previousOffset = preserveScroll ? -cards.AutoScrollPosition.Y : 0;
            cards.SuspendLayout();
            try
            {
                foreach (var card in cards.Controls.Cast<Control>().ToArray())
                {
                    card.Dispose();
                }
                foreach (var asset in visible.Skip(page * PageSize).Take(PageSize))
                {
                    var card = new AssetCard(asset, tree.Path(asset.CategoryId), Thumbnail(asset), tips,
                        () => run(() => use(asset, false)), () => ToggleStar(asset), (source, point) => ShowActions(asset, source, point));
                    cards.Controls.Add(card);
                }
            }
            finally { cards.ResumeLayout(false); }

            count.Text = visible.Length + " 项素材";
            var filtered = scope != Scope.All || activeCategory.HasValue || kind >= 0 || query.Length > 0;
            emptyText.Text = filtered ? "没有符合条件的素材。" : "框选幻灯片对象，右键选择「收藏所选」。";
            clear.Visible = filtered;
            bool hasResults = visible.Length > 0;
            cards.Visible = hasResults;
            empty.Visible = !hasResults;
            if (hasResults) cards.BringToFront();
            else empty.BringToFront();
            LayoutCards();
            cards.AutoScrollPosition = new Point(0, previousOffset);
        }

        private void LayoutCards()
        {
            if (!cards.Visible || cards.Controls.Count == 0) return;
            var available = cards.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            var minWidth = TextRenderer.MeasureText("全部素材星标组图", Font).Width + 28;
            var columns = Math.Max(1, Math.Min(4, available / minWidth));
            cards.SuspendLayout();
            try
            {
                foreach (Control card in cards.Controls)
                    card.Width = Math.Max(1, available / columns - card.Margin.Horizontal);
            }
            finally { cards.ResumeLayout(true); }
        }

        private Bitmap Thumbnail(Asset asset)
        {
            var result = new Bitmap(256, 160);
            using (var graphics = Graphics.FromImage(result))
            {
                graphics.Clear(PaneStyle.Surface);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                try
                {
                    using (var memory = new MemoryStream(store.ReadPreview(asset)))
                    using (var image = Image.FromStream(memory))
                    {
                        var scale = Math.Min(240f / image.Width, 148f / image.Height);
                        var width = image.Width * scale;
                        var height = image.Height * scale;
                        graphics.DrawImage(image, (256 - width) / 2, (160 - height) / 2, width, height);
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
            }
            return result;
        }

        private static bool Matches(string text, string query) =>
            (text ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;

        private void ShowActions(Asset asset, Control source, Point point)
        {
            foreach (var item in actions.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
            actions.Items.Add(asset.Kind == AssetKind.Master || asset.Kind == AssetKind.Template ? "用此素材新建 PPT" : "使用素材",
                null, (_, __) => run(() => use(asset, false)));
            if (asset.Kind == AssetKind.Master)
                actions.Items.Add("导入母版到当前 PPT", null, (_, __) => run(() => use(asset, true)));
            actions.Items.Add("名称、分类与标签…", null, (_, __) => Edit(asset));
            actions.Items.Add(asset.Starred ? "取消标星" : "标星", null, (_, __) => ToggleStar(asset));
            actions.Items.Add(new ToolStripSeparator());
            actions.Items.Add("删除素材…", null, (_, __) => Delete(asset));
            actions.Show(source, point);
        }

        private void Edit(Asset asset) => run(() =>
        {
            var details = Prompts.AssetDetails(store, asset.Kind, asset.Name, asset.CategoryId, asset.Tags);
            if (details == null) return;
            store.Edit(asset.Id, item =>
            {
                item.Name = details.Name;
                item.CategoryId = details.CategoryId;
                item.Tags = details.Tags;
            });
            changed();
        });

        private void ToggleStar(Asset asset) => run(() =>
        {
            store.Edit(asset.Id, item => item.Starred = !item.Starred);
            changed();
        });

        private void NewCategory() => run?.Invoke(() =>
        {
            var parent = activeCategory;
            if (!parent.HasValue && kinds.SelectedIndex > 0)
                parent = CategoryPresets.ForKind(catalog, (AssetKind)(kinds.SelectedIndex - 1));
            var created = Prompts.CreateCategory(store, parent, this);
            if (!created.HasValue) return;
            activeCategory = created.Value;
            changed();
        });

        private void ShowFolder() => run?.Invoke(() =>
        {
            using (Process.Start(new ProcessStartInfo { FileName = store.GetFolder(), UseShellExecute = true })) { }
        });

        private void Delete(Asset asset) => run(() =>
        {
            if (MessageBox.Show(this, "删除「" + Prompts.DisplayName(asset) + "」？", "删除素材",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            store.Delete(asset.Id);
            changed();
        });

        private void Backup() => run?.Invoke(() =>
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "导出整库 ZIP", Filter = "素材库 ZIP|*.zip",
                FileName = "图标形状系列-" + DateTime.Today.ToString("yyyyMMdd") + ".zip"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                store.Backup(dialog.FileName);
                MessageBox.Show(this, "整库 ZIP 已保存。可在另一台电脑通过「导入整库并合并」打开。",
                    "导出完成");
            }
        });

        private void ImportLibrary(bool replace) => run?.Invoke(() =>
        {
            using (var dialog = new OpenFileDialog
            {
                Title = replace ? "从 ZIP 替换整库" : "导入整库并合并", Filter = "素材库 ZIP|*.zip"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (replace)
                {
                    if (MessageBox.Show(this, "此操作会用 ZIP 中的内容替换当前素材库。要继续吗？", "替换整库",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                    store.Restore(dialog.FileName);
                    changed();
                    MessageBox.Show(this, "已恢复 ZIP 中的素材库。", "导入完成");
                }
                else
                {
                    var added = store.MergeBackup(dialog.FileName);
                    changed();
                    MessageBox.Show(this, "新增 " + added + " 项素材。同一素材保留此电脑上的资料和星标。",
                        "导入完成");
                }
            }
        });

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            searchDelay.Dispose();
            actions.Dispose();
            libraryActions.Dispose();
            tips.Dispose();
            searchIcon.Dispose();
            moreIcon.Dispose();
            plusIcon.Dispose();
            headingFont.Dispose();
            bodyFont.Dispose();
        }
    }
}
