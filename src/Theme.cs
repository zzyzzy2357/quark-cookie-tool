using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuarkCookie
{
    internal static class Theme
    {
        public static readonly Color Bg = ColorTranslator.FromHtml("#F4F5F7");
        public static readonly Color Card = Color.White;
        public static readonly Color Border = ColorTranslator.FromHtml("#E4E7EC");
        public static readonly Color Text = ColorTranslator.FromHtml("#1A1D21");
        public static readonly Color SubText = ColorTranslator.FromHtml("#8B919B");
        public static readonly Color Accent = ColorTranslator.FromHtml("#2F6BFF");
        public static readonly Color AccentHover = ColorTranslator.FromHtml("#4A80FF");
        public static readonly Color AccentPress = ColorTranslator.FromHtml("#2559DD");
        public static readonly Color Success = ColorTranslator.FromHtml("#12B76A");
        public static readonly Color SuccessBg = ColorTranslator.FromHtml("#ECFDF3");
        public static readonly Color Warn = ColorTranslator.FromHtml("#F79009");

        public static readonly Font FontTitle = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
        public static readonly Font FontMono = new Font("Consolas", 8.5f, FontStyle.Regular);

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class RoundPanel : Panel
    {
        public int Radius { get; set; } = 12;
        public Color FillColor { get; set; } = Theme.Card;
        public Color StrokeColor { get; set; } = Theme.Border;
        public bool ShowStroke { get; set; } = true;

        public RoundPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundRect(rect, Radius))
            {
                using (var b = new SolidBrush(FillColor)) g.FillPath(b, path);
                if (ShowStroke)
                    using (var p = new Pen(StrokeColor, 1f)) g.DrawPath(p, path);
            }
        }
    }

    internal class RoundedButton : Control
    {
        public int Radius { get; set; } = 10;
        public Color NormalColor { get; set; } = Theme.Accent;
        public Color HoverColor { get; set; } = Theme.AccentHover;
        public Color PressColor { get; set; } = Theme.AccentPress;
        public Color TextColor { get; set; } = Color.White;
        public Color DisabledBack { get; set; } = ColorTranslator.FromHtml("#E9EBEF");
        public Color DisabledText { get; set; } = ColorTranslator.FromHtml("#AEB4BD");

        private bool _hover, _press;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _press = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _press = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color back = Enabled ? (_press ? PressColor : (_hover ? HoverColor : NormalColor)) : DisabledBack;
            Color fore = Enabled ? TextColor : DisabledText;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundRect(rect, Radius))
            using (var b = new SolidBrush(back))
                g.FillPath(b, path);

            TextRenderer.DrawText(g, Text, Font, rect, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    internal class LinkLabel2 : Control
    {
        private bool _hover;
        public Color LinkColor { get; set; } = Theme.Accent;

        public LinkLabel2()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var color = _hover ? Theme.AccentHover : LinkColor;
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (_hover)
            {
                var sz = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
                int y = (Height + sz.Height) / 2 - 1;
                using (var p = new Pen(color, 1f))
                    e.Graphics.DrawLine(p, (Width - sz.Width) / 2, y, (Width + sz.Width) / 2, y);
            }
        }
    }

    internal class IconButton : Control
    {
        public enum Kind { Minimize, Close, Maximize, Restore }
        public Kind Mode { get; set; } = Kind.Close;

        private bool _hover;

        public IconButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (_hover)
            {
                using (var b = new SolidBrush(Mode == Kind.Close
                    ? ColorTranslator.FromHtml("#F04438") : ColorTranslator.FromHtml("#E9EBEF")))
                    g.FillEllipse(b, 0, 0, Width - 1, Height - 1);
            }
            Color fg = _hover && Mode == Kind.Close ? Color.White : Theme.SubText;
            using (var p = new Pen(fg, 1.4f))
            {
                if (Mode == Kind.Close)
                {
                    int m = 8;
                    g.DrawLine(p, m, m, Width - m - 1, Height - m - 1);
                    g.DrawLine(p, Width - m - 1, m, m, Height - m - 1);
                }
                else if (Mode == Kind.Maximize)
                {
                    int m = 8;
                    g.DrawRectangle(p, m, m, Width - m * 2 - 1, Height - m * 2 - 1);
                }
                else if (Mode == Kind.Restore)
                {
                    int m = 8, o = 3;
                    g.DrawRectangle(p, m, m + o, Width - m * 2 - 1 - o, Height - m * 2 - 1 - o);
                    g.DrawLine(p, m + o, m + o, m + o, m);
                    g.DrawLine(p, m + o, m, Width - m - 1, m);
                    g.DrawLine(p, Width - m - 1, m, Width - m - 1, m + o);
                }
                else
                {
                    int m = 8;
                    int y = Height / 2;
                    g.DrawLine(p, m, y, Width - m - 1, y);
                }
            }
        }
    }
}
