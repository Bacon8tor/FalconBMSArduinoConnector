using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace FalconBMSArduinoConnector.Sim.DcsBios
{
    /// <summary>
    /// Receives the DCS-BIOS export stream from its UDP multicast group and feeds it to an
    /// <see cref="ExportStreamParser"/> on a background thread.
    /// </summary>
    internal sealed class DcsBiosClient : IDisposable
    {
        public const string MulticastGroup = "239.255.50.10";
        public const int ExportPort = 5010;

        private readonly ExportStreamParser _parser;
        private readonly object _gate = new object();

        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;
        private long _lastFrameTicks;

        public DcsBiosClient(ExportStreamParser parser)
        {
            _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        }

        public bool IsListening => _running;

        /// <summary>Last error from Start(), surfaced in the status label instead of thrown.</summary>
        public string LastError { get; private set; }

        /// <summary>How long since the last complete frame. <see cref="TimeSpan.MaxValue"/> if never.</summary>
        public TimeSpan SinceLastFrame
        {
            get
            {
                long ticks = Interlocked.Read(ref _lastFrameTicks);
                return ticks == 0 ? TimeSpan.MaxValue : TimeSpan.FromTicks(DateTime.UtcNow.Ticks - ticks);
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_running) return;

                try
                {
                    var udp = new UdpClient();

                    // DCS-BIOS Hub, Bort and other clients may already be bound to this port.
                    // Multicast plus ReuseAddress lets every one of them receive the stream, so
                    // FBAC does not have to be the only listener on the machine.
                    udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, ExportPort));
                    udp.JoinMulticastGroup(IPAddress.Parse(MulticastGroup), IPAddress.Loopback);

                    _udp = udp;
                    _running = true;
                    LastError = null;

                    _thread = new Thread(ReceiveLoop)
                    {
                        IsBackground = true,
                        Name = "FBAC DCS-BIOS " + MulticastGroup + ":" + ExportPort,
                    };
                    _thread.Start();
                }
                catch (Exception ex)
                {
                    // A failed bind must not take the app down; the UI reports it instead.
                    LastError = ex.Message;
                    Debug.WriteLine("DCS-BIOS listener failed to start: " + ex);
                    CloseSocket();
                    _running = false;
                }
            }
        }

        private void ReceiveLoop()
        {
            var endPoint = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                try
                {
                    byte[] datagram = _udp.Receive(ref endPoint);
                    _parser.ProcessBytes(datagram, datagram.Length);
                }
                catch (ObjectDisposedException)
                {
                    return;   // Stop() closed the socket under us
                }
                catch (SocketException ex)
                {
                    if (!_running) return;
                    Debug.WriteLine("DCS-BIOS receive error: " + ex.Message);
                }
                catch (Exception ex)
                {
                    // Matches ArduinoConnector.ReadLoop: a bad frame must not kill the link.
                    Debug.WriteLine("DCS-BIOS parse error: " + ex.Message);
                }
            }
        }

        /// <summary>Hooked to <see cref="ExportStreamParser.FrameComplete"/> to drive the liveness check.</summary>
        public void NoteFrame()
        {
            Interlocked.Exchange(ref _lastFrameTicks, DateTime.UtcNow.Ticks);
        }

        public void Stop()
        {
            lock (_gate)
            {
                if (!_running) return;
                _running = false;
                CloseSocket();

                Thread thread = _thread;
                _thread = null;
                if (thread != null && thread.IsAlive) thread.Join(500);

                Interlocked.Exchange(ref _lastFrameTicks, 0);
            }
        }

        private void CloseSocket()
        {
            try
            {
                _udp?.Close();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DCS-BIOS socket close failed: " + ex.Message);
            }
            _udp = null;
        }

        public void Dispose() => Stop();
    }
}
