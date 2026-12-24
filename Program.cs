using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text.Json;
using Fleck;
using HidSharp;

namespace DualSenseReader
{
    internal static class Program
    {
        private const string Url = "ws://127.0.0.1:8181";
        private const int SONY_VID = 0x054C;
        private const int DUALSENSE_PID = 0x0CE6;
        private const int DUALSENSE_EDGE_PID = 0x0DF2;
        private const int MaxDeadzone = 50;

        private sealed class Client
        {
            public string? Sent;
            public Task? Pending;
        }

        private static readonly ConcurrentDictionary<IWebSocketConnection, Client> Clients = new();

        // Referências imutáveis trocadas inteiras: a leitura, o envio e a web usam threads diferentes.
        private static volatile DualSenseState _raw = new();
        private static volatile Calibration _calibration = new();
        private static string? _lastLog;

        internal static DualSenseState Current => _calibration.Apply(_raw);

        private static async Task<int> Main(string[] args)
        {
            if (args.Contains("--testar")) return SelfTest.Run();

            // O Fleck reutiliza a porta, então uma segunda cópia abriria sem erro e dividiria os clientes.
            using var instance = new Mutex(true, "DualSenseReader", out bool first);
            if (!first)
            {
                Console.Error.WriteLine("O DualSense Reader já está aberto em outra janela.");
                return 1;
            }

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            using var server = new WebSocketServer(Url);
            try
            {
                server.Start(Configure);
            }
            catch (SocketException ex)
            {
                Console.Error.WriteLine($"Não foi possível abrir {Url}: {ex.Message}");
                return 1;
            }

            Console.WriteLine($"DualSense Reader em {Url}. Abra o index.html no navegador. Ctrl+C encerra.");

            var reader = Task.Run(() => ReadController(cts.Token));
            await Broadcast(cts.Token);
            await reader;
            return 0;
        }

        private static void Configure(IWebSocketConnection socket)
        {
            socket.OnOpen = () =>
            {
                if (IsLocalPage(socket.ConnectionInfo.Origin)) Clients[socket] = new Client();
                else socket.Close();
            };
            socket.OnClose = () => Clients.TryRemove(socket, out _);
            socket.OnMessage = message =>
            {
                if (Clients.ContainsKey(socket)) HandleWebMessage(message);
            };
        }

        // Sem isto, qualquer site aberto no navegador poderia ler o controle. Arquivo local chega como "null".
        internal static bool IsLocalPage(string? origin) =>
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.IsLoopback;

        private static void ReadController(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var device = DeviceList.Local.GetHidDevices(SONY_VID)
                        .FirstOrDefault(d => d.ProductID is DUALSENSE_PID or DUALSENSE_EDGE_PID);

                    if (device == null)
                    {
                        Log("Aguardando um DualSense por USB ou Bluetooth...");
                    }
                    else if (!device.TryOpen(out HidStream stream))
                    {
                        Log("O controle foi encontrado, mas não abriu. Feche Steam ou DS4Windows.");
                    }
                    else
                    {
                        using (stream)
                        {
                            stream.ReadTimeout = 1000;
                            RequestFullReports(device, stream);
                            Log("Controle conectado.");
                            ReadReports(stream, device.GetMaxInputReportLength(), ct);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"Controle desconectado: {ex.Message}");
                }

                _raw = new DualSenseState();
                ct.WaitHandle.WaitOne(1000);
            }
        }

        // Por Bluetooth, ler o relatório de calibração faz o controle passar do modo reduzido para o completo.
        private static void RequestFullReports(HidDevice device, HidStream stream)
        {
            try
            {
                var feature = new byte[device.GetMaxFeatureReportLength()];
                feature[0] = 0x05;
                stream.GetFeature(feature);
            }
            catch (Exception ex)
            {
                Log($"Modo completo indisponível, seguindo com o reduzido: {ex.Message}");
            }
        }

        internal static void ReadReports(Stream stream, int reportLength, CancellationToken ct)
        {
            var buffer = new byte[reportLength];
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    int length = stream.Read(buffer, 0, buffer.Length);
                    if (length == 0) return;
                    if (DualSenseReport.Parse(buffer, length) is { } state) _raw = state;
                }
                catch (TimeoutException)
                {
                    // No modo reduzido o controle parado não envia nada; ele continua conectado.
                }
            }
        }

        private static async Task Broadcast(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
            string? printed = null;
            try
            {
                while (await timer.WaitForNextTickAsync(ct))
                {
                    var state = Current;
                    string json = JsonSerializer.Serialize(state);

                    foreach (var (socket, client) in Clients)
                    {
                        // Cliente lento pula quadros em vez de acumular uma fila.
                        if (client.Sent == json || !socket.IsAvailable || client.Pending is { IsCompleted: false }) continue;
                        client.Sent = json;
                        client.Pending = socket.Send(json);
                    }

                    if (json != printed && state.Connection != null && !Console.IsOutputRedirected)
                    {
                        printed = json;
                        Console.Write($"\rLS:({state.CalibratedLX,5:F2},{state.CalibratedLY,5:F2}) | RS:({state.CalibratedRX,5:F2},{state.CalibratedRY,5:F2}) | L2:{state.L2,3}% R2:{state.R2,3}%   ");
                    }
                }
            }
            catch (OperationCanceledException) { }
        }

        internal static void HandleWebMessage(string message)
        {
            try
            {
                using var doc = JsonDocument.Parse(message);
                var root = doc.RootElement;

                switch (root.GetProperty("action").GetString())
                {
                    case "calibrateCenter" when _raw is { Connection: not null } raw:
                        _calibration = _calibration with { LX = raw.RawLX, LY = raw.RawLY, RX = raw.RawRX, RY = raw.RawRY };
                        break;
                    case "resetCalibration":
                        _calibration = new Calibration();
                        break;
                    case "setDeadzone":
                        // Em 100% a conta dividiria por zero.
                        int value = (int)Math.Clamp(root.GetProperty("value").GetDouble(), 0, MaxDeadzone);
                        _calibration = _calibration with { Deadzone = value };
                        break;
                }
            }
            catch (Exception ex)
            {
                Log($"Mensagem da tela ignorada: {ex.Message}");
            }
        }

        private static void Log(string message)
        {
            if (message == _lastLog) return;
            _lastLog = message;
            Console.WriteLine($"\n{message}");
        }
    }
}
