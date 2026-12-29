using F4SharedMem;
using F4SharedMem.Headers;
using FalconBMSArduinoConnector.Controls;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace FalconBMSArduinoConnector.UI
{
    /// <summary>
    /// One tab's worth of live data. The update loop only calls <see cref="Update"/> on the
    /// visible tab, and <see cref="Reset"/> on every view when BMS goes away.
    /// </summary>
    internal interface IDataView
    {
        void Update(FlightData fd);
        void Reset();
    }

    /// <summary>A block of lamps all driven by the same bitfield, so Update is one uint read.</summary>
    internal sealed class LedGridView : IDataView
    {
        private readonly FlagSource _source;
        private readonly FlagDescriptor[] _flags;
        private readonly LedIndicator[] _leds;

        public LedGridView(FlagSource source, IList<FlagDescriptor> flags, IList<LedIndicator> leds)
        {
            _source = source;
            _flags = new FlagDescriptor[flags.Count];
            _leds = new LedIndicator[leds.Count];
            flags.CopyTo(_flags, 0);
            leds.CopyTo(_leds, 0);
        }

        public void Update(FlightData fd)
        {
            uint bits = FlagCatalog.Value(fd, _source);
            for (int i = 0; i < _leds.Length; i++)
                _leds[i].On = (bits & _flags[i].Mask) != 0;   // setter no-ops when unchanged
        }

        public void Reset()
        {
            for (int i = 0; i < _leds.Length; i++)
                _leds[i].On = false;
        }

    }

    /// <summary>A block of caption/value instrument rows.</summary>
    internal sealed class ValueGridView : IDataView
    {
        private readonly DataField[] _fields;
        private readonly DataValueRow[] _rows;

        public ValueGridView(IList<DataField> fields, IList<DataValueRow> rows)
        {
            _fields = new DataField[fields.Count];
            _rows = new DataValueRow[rows.Count];
            fields.CopyTo(_fields, 0);
            rows.CopyTo(_rows, 0);
        }

        public void Update(FlightData fd)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                string text;
                try
                {
                    text = _fields[i].Format(fd);
                }
                catch (Exception)
                {
                    // A malformed snapshot must not take the whole UI down mid-tick
                    text = DataValueRow.Blank;
                }
                _rows[i].Set(text);
            }
        }

        public void Reset()
        {
            for (int i = 0; i < _rows.Length; i++)
                _rows[i].Reset();
        }

    }

    /// <summary>
    /// The five ECM programs. Each program is its own uint of <see cref="EcmBits"/> state,
    /// so this cannot reuse <see cref="LedGridView"/>.
    /// </summary>
    internal sealed class EcmView : IDataView
    {
        private readonly uint[] _masks;
        private readonly LedIndicator[][] _leds;   // [program][flag]

        public EcmView(uint[] masks, LedIndicator[][] leds)
        {
            _masks = masks;
            _leds = leds;
        }

        public void Update(FlightData fd)
        {
            uint[] ecm = fd != null ? fd.ecmBits : null;
            for (int p = 0; p < _leds.Length; p++)
            {
                uint bits = ecm != null && p < ecm.Length ? ecm[p] : 0u;
                for (int i = 0; i < _leds[p].Length; i++)
                    _leds[p][i].On = (bits & _masks[i]) != 0;
            }
        }

        public void Reset()
        {
            foreach (var program in _leds)
                foreach (var led in program)
                    led.On = false;
        }

    }

    /// <summary>Lamps driven by arbitrary booleans off the snapshot (Intellivibe sim status).</summary>
    internal sealed class PredicateLedView : IDataView
    {
        private readonly Func<FlightData, bool>[] _predicates;
        private readonly LedIndicator[] _leds;

        public PredicateLedView(IList<Func<FlightData, bool>> predicates, IList<LedIndicator> leds)
        {
            _predicates = new Func<FlightData, bool>[predicates.Count];
            _leds = new LedIndicator[leds.Count];
            predicates.CopyTo(_predicates, 0);
            leds.CopyTo(_leds, 0);
        }

        public void Update(FlightData fd)
        {
            for (int i = 0; i < _leds.Length; i++)
            {
                bool on;
                try { on = _predicates[i](fd); }
                catch (Exception) { on = false; }
                _leds[i].On = on;
            }
        }

        public void Reset()
        {
            for (int i = 0; i < _leds.Length; i++)
                _leds[i].On = false;
        }

    }

    /// <summary>
    /// The DED and PFL character displays. Lines are run through <see cref="DedTextCodec"/>
    /// so the preview matches exactly what goes out over the wire, inversion included.
    /// </summary>
    internal sealed class DisplayLinesView : IDataView
    {
        private const string BlankLine = "                        "; // 24 spaces

        private readonly Label[] _ded;
        private readonly Label[] _pfl;

        public DisplayLinesView(Label[] ded, Label[] pfl)
        {
            _ded = ded;
            _pfl = pfl;
        }

        public void Update(FlightData fd)
        {
            for (int i = 0; i < DedTextCodec.LineCount; i++)
            {
                SetLine(_ded[i], Pick(fd.DEDLines, i), Pick(fd.Invert, i));
                SetLine(_pfl[i], Pick(fd.PFLLines, i), Pick(fd.PFLInvert, i));
            }
        }

        private static string Pick(string[] arr, int i)
        {
            return arr != null && i < arr.Length ? arr[i] : null;
        }

        private static void SetLine(Label label, string disp, string inv)
        {
            string text = DedTextCodec.Normalize(disp, inv);
            if (label.Text == text) return;
            label.Text = text;
        }

        public void Reset()
        {
            foreach (var l in _ded) if (l.Text != BlankLine) l.Text = BlankLine;
            foreach (var l in _pfl) if (l.Text != BlankLine) l.Text = BlankLine;
        }

    }

    /// <summary>A tab that mixes several blocks, e.g. instrument rows plus a lamp grid.</summary>
    internal sealed class CompositeView : IDataView
    {
        private readonly IDataView[] _parts;

        public CompositeView(IList<IDataView> parts)
        {
            _parts = new IDataView[parts.Count];
            parts.CopyTo(_parts, 0);
        }

        public void Update(FlightData fd) { foreach (var p in _parts) p.Update(fd); }
        public void Reset() { foreach (var p in _parts) p.Reset(); }
    }
}
