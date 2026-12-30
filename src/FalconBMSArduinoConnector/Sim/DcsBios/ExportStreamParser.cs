using System;
using System.Text;

namespace FalconBMSArduinoConnector.Sim.DcsBios
{
    /// <summary>
    /// Decodes the DCS-BIOS export stream into a flat 16-bit address space, mirroring the
    /// state machine in the official Arduino library.
    ///
    /// Framing is <c>0x55 0x55 0x55 0x55</c> at the start of each update, then repeated
    /// <c>&lt;address u16&gt;&lt;length u16&gt;&lt;length bytes of data&gt;</c>. Address and length are
    /// always even and every integer is little-endian. DCS-BIOS guarantees the sync pattern never
    /// occurs inside a write, splitting the write if it otherwise would, so counting four
    /// consecutive 0x55 bytes is a reliable resynchronisation point from any state.
    /// </summary>
    internal sealed class ExportStreamParser
    {
        /// <summary>The address space is 16-bit and byte-addressed, so half as many words.</summary>
        public const int AddressSpaceWords = 0x10000 / 2;

        private const byte SyncByte = 0x55;
        private const int SyncByteCount = 4;

        private enum State
        {
            WaitForSync,
            AddressLow,
            AddressHigh,
            CountLow,
            CountHigh,
            DataLow,
            DataHigh,
        }

        private readonly ushort[] _words = new ushort[AddressSpaceWords];
        private readonly object _gate = new object();

        private State _state = State.WaitForSync;
        private int _syncCount;
        private int _address;
        private int _count;
        private byte _dataLow;

        /// <summary>
        /// Raised on the UDP thread at each frame boundary. String values must only be read
        /// between frames: a long string can be delivered as several partial writes, and reading
        /// mid-frame can catch half of the old value and half of the new one.
        /// </summary>
        public event Action FrameComplete;

        /// <summary>Feeds one received datagram through the state machine.</summary>
        public void ProcessBytes(byte[] buffer, int length)
        {
            if (buffer == null) return;

            int boundaries = 0;
            lock (_gate)
            {
                for (int i = 0; i < length; i++)
                    if (ProcessChar(buffer[i])) boundaries++;
            }

            // Raised outside the lock so a handler doing real work cannot stall the parser.
            // One datagram can carry more than one frame, so count rather than latch.
            for (int i = 0; i < boundaries; i++)
                FrameComplete?.Invoke();
        }

        /// <summary>Returns true when this byte completed the sync sequence.</summary>
        private bool ProcessChar(byte c)
        {
            switch (_state)
            {
                case State.WaitForSync:
                    break;

                case State.AddressLow:
                    _address = c;
                    _state = State.AddressHigh;
                    break;

                case State.AddressHigh:
                    _address |= c << 8;
                    _state = State.CountLow;
                    break;

                case State.CountLow:
                    _count = c;
                    _state = State.CountHigh;
                    break;

                case State.CountHigh:
                    _count |= c << 8;
                    _state = State.DataLow;
                    break;

                case State.DataLow:
                    _dataLow = c;
                    _count--;
                    _state = State.DataHigh;
                    break;

                case State.DataHigh:
                    _count--;
                    Write(_address, (ushort)(_dataLow | (c << 8)));
                    _address += 2;
                    _state = _count > 0 ? State.DataLow : State.AddressLow;
                    break;
            }

            // Runs after the state machine, exactly as the Arduino library does: a 0x55 can be
            // legitimate data and must still be stored before it is counted towards the sync.
            if (c == SyncByte) _syncCount++;
            else _syncCount = 0;

            if (_syncCount != SyncByteCount) return false;

            _syncCount = 0;
            _state = State.AddressLow;
            return true;
        }

        private void Write(int address, ushort value)
        {
            int word = address >> 1;
            if (word >= 0 && word < _words.Length)
                _words[word] = value;
        }

        /// <summary>Reads the 16-bit word containing <paramref name="address"/>.</summary>
        public ushort ReadWord(int address)
        {
            int word = address >> 1;
            if (word < 0 || word >= _words.Length) return 0;
            lock (_gate) return _words[word];
        }

        /// <summary>Applies the mask and shift from a control reference output.</summary>
        public int ReadValue(int address, ushort mask, int shiftBy)
        {
            return (ReadWord(address) & mask) >> shiftBy;
        }

        /// <summary>
        /// Reads a fixed-length string. Two characters live in each word, low byte first.
        /// Trailing spaces are kept, since DED lines are column-aligned and padding is meaningful.
        /// </summary>
        public string ReadString(int address, int maxLength)
        {
            if (maxLength <= 0) return string.Empty;

            var sb = new StringBuilder(maxLength);
            lock (_gate)
            {
                for (int i = 0; i < maxLength; i++)
                {
                    int byteAddress = address + i;
                    int word = byteAddress >> 1;
                    if (word < 0 || word >= _words.Length) break;

                    ushort value = _words[word];
                    byte b = (byteAddress & 1) == 0 ? (byte)(value & 0xFF) : (byte)(value >> 8);
                    if (b == 0) break;   // DCS-BIOS null-terminates short strings
                    sb.Append((char)b);
                }
            }
            return sb.ToString();
        }

        /// <summary>Clears the address space, so a stale cockpit cannot survive a mission change.</summary>
        public void Clear()
        {
            lock (_gate)
            {
                Array.Clear(_words, 0, _words.Length);
                _state = State.WaitForSync;
                _syncCount = 0;
            }
        }
    }
}
