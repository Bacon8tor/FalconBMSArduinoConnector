using MetroFramework;
using MetroFramework.Controls;
using System.Drawing;
using System.Windows.Forms;

namespace FalconBMSArduinoConnector.Controls
{
    /// <summary>
    /// A caption/value pair for the instrument tabs. Not a control - just a holder over two
    /// MetroLabels with a dirty-check, so the 50 ms update loop only touches labels whose
    /// formatted text actually changed.
    /// </summary>
    internal sealed class DataValueRow
    {
        public const string Blank = "---";

        private string _last = Blank;

        public MetroLabel Caption { get; private set; }
        public MetroLabel Value { get; private set; }

        public DataValueRow(string caption, MetroThemeStyle theme)
        {
            Caption = new MetroLabel
            {
                Text = caption,
                AutoSize = true,
                Theme = theme,
                Margin = new Padding(3, 2, 10, 2)
            };

            // AutoSize = false is load-bearing. An AutoSize label whose Text changes forces a
            // TableLayoutPanel measure pass on every tick; a fixed-width right-aligned label
            // only repaints, which is why the update loop needs no SuspendLayout.
            Value = new MetroLabel
            {
                Text = Blank,
                AutoSize = false,
                Width = 96,
                Height = 19,
                TextAlign = ContentAlignment.MiddleRight,
                Theme = theme,
                Margin = new Padding(0, 2, 24, 2)
            };
        }

        public void Set(string text)
        {
            if (text == _last) return;
            _last = text;
            Value.Text = text;
        }

        public void Reset()
        {
            Set(Blank);
        }
    }
}
