using F4SharedMem;
using F4SharedMem.Headers;
using FalconBMSArduinoConnector.Controls;
using MetroFramework;
using MetroFramework.Controls;
using MetroFramework.Drawing;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FalconBMSArduinoConnector.UI
{
    /// <summary>
    /// Generates every Data tab from the catalogs. Nothing here is hand-placed, so adding a
    /// field means adding a catalog entry rather than dragging a control onto the designer.
    /// </summary>
    internal sealed class DataPanelBuilder
    {
        private readonly MetroThemeStyle _theme;
        private readonly Font _dedFont;
        private readonly List<IDataView> _views = new List<IDataView>();

        /// <summary>Every view built, so the update loop can blank them all when BMS exits.</summary>
        public IList<IDataView> Views { get { return _views; } }

        public DataPanelBuilder(MetroThemeStyle theme, Font dedFont)
        {
            _theme = theme;
            _dedFont = dedFont;
        }

        /// <summary>Clears the tab control and rebuilds all ten pages.</summary>
        public void Build(MetroTabControl tabs)
        {
            tabs.SuspendLayout();
            try
            {
                tabs.TabPages.Clear();
                _views.Clear();

                AddLampPage(tabs, "Caution", FlagSource.LightBits, "Caution Panel / Warning Lights");
                AddLampPage(tabs, "Lights 2", FlagSource.LightBits2, "Threat Warning, EWS, ECM and Caution");
                AddLampPage(tabs, "Lights 3", FlagSource.LightBits3, "Electrical, FLCS, Gear and Weight-on-Wheels");
                AddBlinkEcmPage(tabs);
                AddEnginePage(tabs);
                AddFuelPage(tabs);
                AddFlightPage(tabs);
                AddNavPage(tabs);
                AddDisplayPage(tabs);
                AddSimPage(tabs);
            }
            finally
            {
                tabs.ResumeLayout(false);
                tabs.PerformLayout();
            }
        }

        // --- Page builders --------------------------------------------------------------

        private void AddLampPage(MetroTabControl tabs, string title, FlagSource source, string header)
        {
            TableLayoutPanel stack;
            NewPage(tabs, title, out stack);
            AddSection(stack, header);
            _views.Add(BuildLedGrid(stack, source));
        }

        private void AddBlinkEcmPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Blink / ECM", out stack);

            AddSection(stack, "Blinking Lamps");
            var parts = new List<IDataView> { BuildLedGrid(stack, FlagSource.BlinkBits) };

            AddSection(stack, "ECM Programs");
            parts.Add(BuildEcmGrid(stack));

            AddSection(stack, "ECM Status");
            parts.Add(BuildValueGrid(stack, DataFieldCatalog.Countermeasures()));

            _views.Add(new CompositeView(parts));
        }

        private void AddEnginePage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Engine", out stack);
            AddSection(stack, "Engine Instruments");
            _views.Add(BuildValueGrid(stack, DataFieldCatalog.Engine()));
        }

        private void AddFuelPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Fuel", out stack);
            AddSection(stack, "Fuel Quantities");
            _views.Add(BuildValueGrid(stack, DataFieldCatalog.Fuel()));
        }

        private void AddFlightPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Flight", out stack);

            AddSection(stack, "Air Data");
            var parts = new List<IDataView> { BuildValueGrid(stack, DataFieldCatalog.Flight()) };

            AddSection(stack, "Control Surfaces and Hydraulics");
            parts.Add(BuildValueGrid(stack, DataFieldCatalog.Surfaces()));

            _views.Add(new CompositeView(parts));
        }

        private void AddNavPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Nav", out stack);

            AddSection(stack, "Navigation");
            var parts = new List<IDataView> { BuildValueGrid(stack, DataFieldCatalog.Navigation()) };

            AddSection(stack, "Radios and IFF");
            parts.Add(BuildValueGrid(stack, DataFieldCatalog.Radios()));

            AddSection(stack, "HSI / ADI Flags");
            parts.Add(BuildLedGrid(stack, FlagSource.HsiBits));

            _views.Add(new CompositeView(parts));
        }

        private void AddDisplayPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "DED / PFL", out stack);

            AddSection(stack, "DED");
            Label[] ded = BuildDisplayBlock(stack);

            AddSection(stack, "PFL");
            Label[] pfl = BuildDisplayBlock(stack);

            _views.Add(new DisplayLinesView(ded, pfl));
        }

        private void AddSimPage(MetroTabControl tabs)
        {
            TableLayoutPanel stack;
            NewPage(tabs, "Sim / Power", out stack);

            AddSection(stack, "Cockpit Lighting");
            var parts = new List<IDataView> { BuildValueGrid(stack, DataFieldCatalog.Switches()) };

            AddSection(stack, "Simulation State");
            parts.Add(BuildSimStatusGrid(stack));

            AddSection(stack, "Electrical Buses");
            parts.Add(BuildLedGrid(stack, FlagSource.PowerBits));

            AddSection(stack, "FLCC / Misc");
            parts.Add(BuildLedGrid(stack, FlagSource.MiscBits));

            AddSection(stack, "Altimeter");
            parts.Add(BuildLedGrid(stack, FlagSource.AltBits));

            AddSection(stack, "Voice Warnings (Bitching Betty)");
            parts.Add(BuildLedGrid(stack, FlagSource.BettyBits));

            _views.Add(new CompositeView(parts));
        }

        // --- Block builders -------------------------------------------------------------

        private LedGridView BuildLedGrid(TableLayoutPanel stack, FlagSource source)
        {
            var flags = FlagCatalog.For(source);
            var flow = NewFlow();
            var leds = new List<LedIndicator>(flags.Count);

            foreach (var flag in flags)
            {
                var led = NewLed(flag.DisplayName, ColorFor(flag.Role));
                leds.Add(led);
                flow.Controls.Add(led);
            }

            stack.Controls.Add(flow);
            return new LedGridView(source, flags, leds);
        }

        private EcmView BuildEcmGrid(TableLayoutPanel stack)
        {
            var names = Enum.GetNames(typeof(EcmBits));
            var masks = new uint[names.Length];
            var labels = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                masks[i] = Convert.ToUInt32(Enum.Parse(typeof(EcmBits), names[i]));
                labels[i] = names[i].Replace("ECM_", string.Empty).Replace('_', ' ');
            }

            var leds = new LedIndicator[5][];
            for (int p = 0; p < 5; p++)
            {
                AddSubHeader(stack, "Program " + (p + 1));
                var flow = NewFlow();
                leds[p] = new LedIndicator[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    leds[p][i] = NewLed(labels[i], LedIndicator.AdvisoryAmber);
                    flow.Controls.Add(leds[p][i]);
                }
                stack.Controls.Add(flow);
            }

            return new EcmView(masks, leds);
        }

        private ValueGridView BuildValueGrid(TableLayoutPanel stack, DataField[] fields)
        {
            // Four columns = two caption/value pairs per row, so instrument tabs stay compact.
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                GrowStyle = TableLayoutPanelGrowStyle.AddRows,
                Margin = new Padding(4, 0, 0, 12),
                BackColor = MetroPaint.BackColor.Form(_theme),   // plain container: no Theme property to inherit
            };
            for (int i = 0; i < 4; i++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var rows = new List<DataValueRow>(fields.Length);
            foreach (var field in fields)
            {
                var row = new DataValueRow(field.Caption, _theme);
                rows.Add(row);
                grid.Controls.Add(row.Caption);
                grid.Controls.Add(row.Value);
            }

            stack.Controls.Add(grid);
            return new ValueGridView(fields, rows);
        }

        private PredicateLedView BuildSimStatusGrid(TableLayoutPanel stack)
        {
            var predicates = new List<Func<FlightData, bool>>();
            var leds = new List<LedIndicator>();
            var flow = NewFlow();

            Action<string, Func<FlightData, bool>, Color> add = (caption, predicate, color) =>
            {
                var led = NewLed(caption, color);
                leds.Add(led);
                predicates.Add(predicate);
                flow.Controls.Add(led);
            };

            add("In 3D",        f => f.IntellivibeData.In3D,        LedIndicator.StateGreen);
            add("On Ground",    f => f.IntellivibeData.IsOnGround,  LedIndicator.StateGreen);
            add("Firing Gun",   f => f.IntellivibeData.IsFiringGun, LedIndicator.StateGreen);
            add("Paused",       f => f.IntellivibeData.IsPaused,    LedIndicator.AdvisoryAmber);
            add("Frozen",       f => f.IntellivibeData.IsFrozen,    LedIndicator.AdvisoryAmber);
            add("Over-G",       f => f.IntellivibeData.IsOverG,     LedIndicator.CautionRed);
            add("Ejecting",     f => f.IntellivibeData.IsEjecting,  LedIndicator.CautionRed);
            add("End of Flight",f => f.IntellivibeData.IsEndFlight, LedIndicator.CautionRed);
            add("Exited Game",  f => f.IntellivibeData.IsExitGame,  LedIndicator.CautionRed);

            stack.Controls.Add(flow);
            return new PredicateLedView(predicates, leds);
        }

        /// <summary>Five green-on-black character lines, like the real unit.</summary>
        private Label[] BuildDisplayBlock(TableLayoutPanel stack)
        {
            var panel = new MetroPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.Black,
                UseCustomBackColor = true,   // MetroFramework ignores BackColor without this
                Padding = new Padding(8),
                Margin = new Padding(4, 0, 0, 12),
                Theme = _theme,
            };

            var lines = new Label[DedTextCodec.LineCount];
            // Dock=Top stacks in reverse add order, so build bottom-up to get line 1 on top.
            for (int i = DedTextCodec.LineCount - 1; i >= 0; i--)
            {
                lines[i] = new Label
                {
                    Dock = DockStyle.Top,
                    AutoSize = false,
                    Height = 20,
                    Text = new string(' ', DedTextCodec.LineLength),
                    ForeColor = Color.LawnGreen,
                    BackColor = Color.Transparent,
                    Font = _dedFont,
                    UseMnemonic = false,     // DED text contains literal '&' characters
                };
                panel.Controls.Add(lines[i]);
            }

            stack.Controls.Add(panel);
            return lines;
        }

        // --- Primitives -----------------------------------------------------------------

        private MetroTabPage NewPage(MetroTabControl tabs, string title, out TableLayoutPanel stack)
        {
            var page = new MetroTabPage
            {
                Text = title,
                Theme = _theme,
                HorizontalScrollbar = false,
                VerticalScrollbar = false,
            };

            // AutoScroll host. Keeping MetroFramework's own scrollbars off and letting the
            // native ones do the work is what actually scrolls reliably here.
            var scroll = new MetroPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                HorizontalScrollbar = false,
                VerticalScrollbar = false,
                Padding = new Padding(8),
                Theme = _theme,
            };

            // Dock=Top plus GrowAndShrink is what gives AutoScroll a scroll extent to compute.
            // Dock=Fill with AutoSize silently breaks scrolling.
            stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                GrowStyle = TableLayoutPanelGrowStyle.AddRows,
                BackColor = MetroPaint.BackColor.Form(_theme),   // plain container: no Theme property to inherit
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            scroll.Controls.Add(stack);
            page.Controls.Add(scroll);
            tabs.TabPages.Add(page);
            return page;
        }

        private void AddSection(TableLayoutPanel stack, string text)
        {
            stack.Controls.Add(new MetroLabel
            {
                Text = text,
                AutoSize = true,
                FontSize = MetroLabelSize.Medium,
                FontWeight = MetroLabelWeight.Bold,
                Theme = _theme,
                Margin = new Padding(0, 6, 0, 6),
            });
        }

        private void AddSubHeader(TableLayoutPanel stack, string text)
        {
            stack.Controls.Add(new MetroLabel
            {
                Text = text,
                AutoSize = true,
                FontSize = MetroLabelSize.Small,
                FontWeight = MetroLabelWeight.Regular,
                Theme = _theme,
                Margin = new Padding(4, 2, 0, 2),
            });
        }

        private FlowLayoutPanel NewFlow()
        {
            // LeftToRight + WrapContents reflows horizontally and grows downward. TopDown would
            // wrap into columns and force a horizontal scrollbar instead.
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(4, 0, 0, 12),
                BackColor = MetroPaint.BackColor.Form(_theme),   // plain container: no Theme property to inherit
            };
        }

        private LedIndicator NewLed(string caption, Color onColor)
        {
            return new LedIndicator
            {
                Text = caption,
                OnColor = onColor,
                Theme = _theme,
            };
        }

        private static Color ColorFor(LedRole role)
        {
            switch (role)
            {
                case LedRole.State:    return LedIndicator.StateGreen;
                case LedRole.Advisory: return LedIndicator.AdvisoryAmber;
                default:               return LedIndicator.CautionRed;
            }
        }
    }
}
