using MetroFramework;
using MetroFramework.Drawing;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FalconBMSArduinoConnector.Controls
{
    /// <summary>
    /// A read-only lamp: a coloured dot plus a caption. Derives from <see cref="Control"/>
    /// rather than UserControl because the Data panel hosts 150+ of these and a
    /// ContainerControl's layout/validation machinery is dead weight at that count.
    /// </summary>
    internal sealed class LedIndicator : Control
    {
        public static readonly Color CautionRed = Color.FromArgb(255, 59, 48);
        public static readonly Color AdvisoryAmber = Color.FromArgb(255, 174, 0);
        public static readonly Color StateGreen = Color.FromArgb(76, 217, 100);

        public const int DefaultWidth = 158;
        public const int DefaultHeight = 18;

        private bool _on;
        private MetroThemeStyle _theme = MetroThemeStyle.Dark;
        private Color _onColor = CautionRed;

        public LedIndicator()
        {
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Size = new Size(DefaultWidth, DefaultHeight);
            Margin = new Padding(2, 1, 2, 1);
            // BackColor is deliberately left inherited. Color.Transparent +
            // SupportsTransparentBackColor would force a parent repaint behind every
            // one of 150 lamps and flicker while scrolling.
        }

        /// <summary>Lit state. Only invalidates on an actual transition, so a steady lamp costs nothing.</summary>
        public bool On
        {
            get { return _on; }
            set
            {
                if (_on == value) return;
                _on = value;
                Invalidate();
            }
        }

        /// <summary>Colour when lit: red for cautions, amber for advisories/blink, green for state.</summary>
        public Color OnColor
        {
            get { return _onColor; }
            set
            {
                if (_onColor == value) return;
                _onColor = value;
                if (_on) Invalidate();
            }
        }

        /// <summary>
        /// Named "Theme" so <c>ApplyThemeToControls</c>'s reflection walker finds it.
        /// There is deliberately no "Style" property: a MetroColorStyle accent would tint
        /// the lamp, and a caution lamp has to stay red whatever accent the user picked.
        /// </summary>
        public MetroThemeStyle Theme
        {
            get { return _theme; }
            set
            {
                if (_theme == value) return;
                _theme = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            bool dark = _theme == MetroThemeStyle.Dark;

            int d = System.Math.Min(Height - 4, 12);
            var dot = new Rectangle(2, (Height - d) / 2, d, d);

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = _on
                ? _onColor
                : (dark ? Color.FromArgb(48, 48, 48) : Color.FromArgb(205, 205, 205));
            using (var b = new SolidBrush(fill))
                e.Graphics.FillEllipse(b, dot);
            using (var p = new Pen(dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(150, 150, 150)))
                e.Graphics.DrawEllipse(p, dot);
            e.Graphics.SmoothingMode = SmoothingMode.Default;

            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                new Rectangle(dot.Right + 6, 0, Width - dot.Right - 6, Height),
                MetroPaint.ForeColor.Label.Normal(_theme),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Clear to the theme colour rather than Parent.BackColor: the parent is usually a
            // plain FlowLayoutPanel, whose BackColor stays SystemColors.Control regardless of
            // theme, which would paint a light patch behind every lamp in dark mode.
            e.Graphics.Clear(MetroPaint.BackColor.Form(_theme));
        }
    }
}
