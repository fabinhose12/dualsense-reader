namespace DualSenseReader
{
    /// <summary>Verificação sem controle físico: dotnet run -- --testar</summary>
    internal static class SelfTest
    {
        private static int _failures;

        public static int Run()
        {
            // Mesmo estado nos dois formatos completos: analógicos, L2 cheio, cima + X, L1, PS + mudo, um dedo no centro.
            byte[] payload = new byte[63];
            new byte[] { 0, 255, 128, 128, 255, 0, 0, 0x20, 0x01, 0x05 }.CopyTo(payload, 0);
            new byte[] { 0x01, 0xC0, 0xC3, 0x21, 0x80, 0, 0, 0 }.CopyTo(payload, 32); // x = 960, y = 540

            var usb = DualSenseReport.Parse([0x01, .. payload], 64);
            byte[] bluetooth = [0x31, 0x10, .. payload, .. new byte[13]];
            var bt = DualSenseReport.Parse(bluetooth, 78);
            foreach (var (name, s) in new[] { ("usb", usb), ("bluetooth", bt) })
            {
                Check($"{name}: conexão", s?.Connection == name);
                Check($"{name}: analógico e gatilho", s is { RawLX: 0, RawLY: 255, L2: 100, R2: 0 });
                Check($"{name}: botões", s is { DPad: 0, Cross: true, Circle: false, L1: true, PS: true, Mute: true, Touchpad: false });
                Check($"{name}: um toque no centro", s?.Touches is [{ X: > 0.49 and < 0.51, Y: > 0.49 and < 0.51 }]);
            }

            // Bluetooth reduzido no Windows: ID 0x01 num buffer de 78 bytes.
            byte[] simple = new byte[78];
            new byte[] { 0x01, 10, 20, 30, 40, 0x88, 0x20, 0xFD, 0, 255 }.CopyTo(simple, 0);
            var reduced = DualSenseReport.Parse(simple, 78);
            Check("reduzido: eixos e gatilhos", reduced is { Connection: "bluetooth", RawLX: 10, RawRY: 40, L2: 0, R2: 100 });
            Check("reduzido: contador não vira botão", reduced is { Triangle: true, Options: true, PS: true, Mute: false, Touchpad: false });
            Check("relatórios curtos ou estranhos são ignorados",
                DualSenseReport.Parse([0x01, 0, 0], 3) == null && DualSenseReport.Parse(new byte[78], 78) == null && DualSenseReport.Parse([0x31, .. new byte[19]], 20) == null);

            var calibration = new Calibration(LX: 140, Deadzone: 10);
            Check("zona morta zera o repouso", calibration.Apply(new() { RawLX = 150 }).CalibratedLX == 0);
            Check("extremos chegam a 100% com centro deslocado",
                Near(calibration.Apply(new() { RawLX = 255 }).CalibratedLX, 1) && Near(calibration.Apply(new() { RawLX = 0 }).CalibratedLX, -1));

            Program.HandleWebMessage("""{"action":"setDeadzone","value":100}""");
            Check("zona morta é limitada", Program.Current.Deadzone == 50);
            Program.HandleWebMessage("isto não é json");
            Program.HandleWebMessage("""{"action":"resetCalibration"}""");
            Check("restaurar volta a zona morta a 10%", Program.Current.Deadzone == 10);

            Check("só páginas locais", Program.IsLocalPage("null") && Program.IsLocalPage("http://127.0.0.1:5500") && !Program.IsLocalPage("https://example.com"));

            bool unplugged = false;
            try { Program.ReadReports(new FakeController(bluetooth), 78, CancellationToken.None); }
            catch (IOException) { unplugged = true; }
            Check("silêncio não derruba a leitura; cabo removido encerra", unplugged && Program.Current.Cross);

            Console.WriteLine(_failures == 0 ? "Tudo certo." : $"{_failures} falha(s).");
            return _failures == 0 ? 0 : 1;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        private static void Check(string name, bool ok)
        {
            if (!ok) _failures++;
            Console.WriteLine($"{(ok ? "ok   " : "FALHA")} {name}");
        }

        // Fica em silêncio, manda um relatório e depois é desconectado.
        private sealed class FakeController(byte[] report) : MemoryStream
        {
            private int _reads;

            public override int Read(byte[] buffer, int offset, int count)
            {
                switch (_reads++)
                {
                    case 0: throw new TimeoutException();
                    case 1: report.CopyTo(buffer, offset); return report.Length;
                    default: throw new IOException("removido");
                }
            }
        }
    }
}
