using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuarkCookie
{
    internal class CheckBadge : Control
    {
        public CheckBadge()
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
            int s = Math.Min(Width, Height);
            using (var b = new SolidBrush(Theme.Success))
                g.FillEllipse(b, 0, 0, s - 1, s - 1);
            using (var p = new Pen(Color.White, Math.Max(2f, s / 11f)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                var pts = new[]
                {
                    new PointF(s * 0.28f, s * 0.52f),
                    new PointF(s * 0.44f, s * 0.68f),
                    new PointF(s * 0.73f, s * 0.36f)
                };
                g.DrawLines(p, pts);
            }
        }
    }

    internal class Dot : Control
    {
        public Color DotColor { get; set; } = Theme.SubText;
        private bool _on;

        public Dot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void SetColor(Color c) { DotColor = c; Invalidate(); }
        public void Pulse() { _on = !_on; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = 8;
            int x = (Width - s) / 2, y = (Height - s) / 2;
            using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, x, y, s, s);
        }
    }
}
