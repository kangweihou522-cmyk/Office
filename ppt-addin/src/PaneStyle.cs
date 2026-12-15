using System.Drawing;
using System.Windows.Forms;

namespace IconShapes
{
    internal static class PaneStyle
    {
        public static readonly Color Ink = Color.FromArgb(29, 43, 62);
        public static readonly Color Hint = Color.FromArgb(80, 98, 121);
        public static readonly Color Accent = Color.FromArgb(35, 88, 168);
        public static readonly Color AccentWash = Color.FromArgb(234, 242, 255);
        public static readonly Color Surface = Color.FromArgb(246, 248, 252);
        public static readonly Color Edge = Color.FromArgb(217, 225, 236);
        public static readonly Color Gold = Color.FromArgb(140, 79, 8);

        public static Button Button(string text, bool primary = false)
        {
            var button = new PaneButton
            {
                Text = text, AutoEllipsis = true, FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            SetButton(button, primary ? Accent : Color.White, primary ? Color.White : Ink,
                primary ? Accent : Edge);
            return button;
        }

        public static void SetButton(Button button, Color fill, Color text, Color border)
        {
            button.BackColor = fill;
            button.ForeColor = text;
            button.FlatAppearance.BorderSize = fill == border ? 0 : 1;
            button.FlatAppearance.BorderColor = border;
            button.FlatAppearance.MouseOverBackColor = fill == Accent ? Color.FromArgb(45, 101, 185) : AccentWash;
            button.FlatAppearance.MouseDownBackColor = fill == Accent ? Color.FromArgb(27, 71, 142) : Edge;
        }
    }

    internal sealed class PaneButton : Button
    {
        private bool hovered;
        private bool pressed;

        // Office's pane host can give even simple buttons tight bounds. Draw the
        // text with a single line and an explicit clipping rectangle.
        protected override void OnPaint(PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(Text))
            {
                base.OnPaint(e);
                return;
            }

            var fill = Enabled && pressed ? FlatAppearance.MouseDownBackColor :
                Enabled && hovered ? FlatAppearance.MouseOverBackColor : BackColor;
            e.Graphics.Clear(fill);
            if (FlatAppearance.BorderSize > 0)
                ControlPaint.DrawBorder(e.Graphics, ClientRectangle, FlatAppearance.BorderColor, ButtonBorderStyle.Solid);

            var textBounds = Rectangle.Inflate(ClientRectangle, -3, 0);
            var alignment = TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            var flags = alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds,
                Enabled ? ForeColor : SystemColors.GrayText, flags);
            if (Focused && ShowFocusCues && Width > 8 && Height > 8)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }

        protected override void OnMouseEnter(System.EventArgs e)
        {
            hovered = true;
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(System.EventArgs e)
        {
            hovered = false;
            pressed = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            pressed = e.Button == MouseButtons.Left;
            base.OnMouseDown(e);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            base.OnMouseUp(e);
            Invalidate();
        }
    }

    internal sealed class AssetCard : UserControl
    {
        private readonly Image preview;
        private readonly Image menuIcon;
        private readonly Font titleFont;

        public AssetCard(Asset asset, string category, Image thumbnail, ToolTip tips,
            System.Action use, System.Action star, System.Action<Control, Point> menu)
        {
            preview = thumbnail;
            menuIcon = Glyphs.Create(Glyph.More, PaneStyle.Hint, 16);
            BackColor = Color.White;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            Margin = new Padding(0, 0, 8, 8);
            Size = new Size(156, 166);
            AutoScaleMode = AutoScaleMode.None;

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(7),
                Margin = Padding.Empty
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 19));

            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 27));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 27));
            var kind = new Label
            {
                Text = Prompts.KindName(asset.Kind), ForeColor = PaneStyle.Accent,
                TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = Padding.Empty
            };
            actions.Controls.Add(kind, 0, 0);
            var starButton = ActionButton(asset.Starred ? "★" : "☆", asset.Starred ? "取消标星" : "标星");
            starButton.ForeColor = asset.Starred ? PaneStyle.Gold : PaneStyle.Hint;
            starButton.Click += (_, __) => star();
            actions.Controls.Add(starButton, 1, 0);
            var more = ActionButton("", "素材操作");
            more.Image = menuIcon;
            more.Click += (_, __) => menu(more, new Point(0, more.Height));
            actions.Controls.Add(more, 2, 0);
            tips.SetToolTip(starButton, starButton.AccessibleName);
            tips.SetToolTip(more, more.AccessibleName);

            var picture = PaneStyle.Button("");
            picture.BackgroundImage = preview;
            picture.BackgroundImageLayout = ImageLayout.Zoom;
            picture.Dock = DockStyle.Fill;
            picture.Margin = new Padding(0, 2, 0, 0);
            picture.AccessibleName = "使用 " + Prompts.DisplayName(asset);
            PaneStyle.SetButton(picture, PaneStyle.Surface, PaneStyle.Ink, PaneStyle.Edge);
            picture.Click += (_, __) => use();

            titleFont = new Font(Font, FontStyle.Bold);
            var title = new Label
            {
                Text = Prompts.DisplayName(asset), Font = titleFont, ForeColor = PaneStyle.Ink,
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill, Margin = Padding.Empty, Cursor = Cursors.Hand
            };
            title.Click += (_, __) => use();

            var metadata = new Label
            {
                Text = category, ForeColor = PaneStyle.Hint, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = Padding.Empty
            };
            tips.SetToolTip(picture, Prompts.DisplayName(asset) + "\n" + category +
                (string.IsNullOrWhiteSpace(asset.Tags) ? "" : "\n" + asset.Tags));
            tips.SetToolTip(title, Prompts.DisplayName(asset));
            tips.SetToolTip(metadata, category);

            content.Controls.Add(actions, 0, 0);
            content.Controls.Add(picture, 0, 1);
            content.Controls.Add(title, 0, 2);
            content.Controls.Add(metadata, 0, 3);
            Controls.Add(content);
            foreach (var control in new Control[] { this, content, picture, title, metadata, kind })
                control.MouseUp += (sender, e) =>
                {
                    if (e.Button == MouseButtons.Right) menu((Control)sender, e.Location);
                };
        }

        private static Button ActionButton(string text, string description)
        {
            var button = PaneStyle.Button(text);
            button.AccessibleName = description;
            button.Dock = DockStyle.Fill;
            button.Margin = Padding.Empty;
            PaneStyle.SetButton(button, Color.White, PaneStyle.Ink, Color.White);
            return button;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, PaneStyle.Edge, ButtonBorderStyle.Solid);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                preview?.Dispose();
                menuIcon.Dispose();
                titleFont.Dispose();
            }
        }
    }
}
