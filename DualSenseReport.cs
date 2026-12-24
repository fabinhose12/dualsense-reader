namespace DualSenseReader
{
    /// <summary>Estado enviado à tela. Os valores iniciais são os de um controle em repouso.</summary>
    public record DualSenseState
    {
        /// <summary>"usb", "bluetooth" ou null quando não há controle.</summary>
        public string? Connection { get; init; }
        public int Deadzone { get; init; }

        public byte RawLX { get; init; } = 128;
        public byte RawLY { get; init; } = 128;
        public byte RawRX { get; init; } = 128;
        public byte RawRY { get; init; } = 128;

        public double CalibratedLX { get; init; }
        public double CalibratedLY { get; init; }
        public double CalibratedRX { get; init; }
        public double CalibratedRY { get; init; }

        public int L2 { get; init; }
        public int R2 { get; init; }
        public bool L2Click { get; init; }
        public bool R2Click { get; init; }
        public int DPad { get; init; } = 8;
        public bool Square { get; init; }
        public bool Cross { get; init; }
        public bool Circle { get; init; }
        public bool Triangle { get; init; }
        public bool L1 { get; init; }
        public bool R1 { get; init; }
        public bool L3 { get; init; }
        public bool R3 { get; init; }
        public bool Create { get; init; }
        public bool Options { get; init; }
        public bool PS { get; init; }
        public bool Touchpad { get; init; }
        public bool Mute { get; init; }
        public TouchPoint[] Touches { get; init; } = [];
    }

    /// <summary>Dedo no touchpad, de 0 a 1 a partir do canto superior esquerdo.</summary>
    public record TouchPoint(double X, double Y);

    public record Calibration(byte LX = 128, byte LY = 128, byte RX = 128, byte RY = 128, int Deadzone = 10)
    {
        public DualSenseState Apply(DualSenseState s)
        {
            var (lx, ly) = Stick(s.RawLX, s.RawLY, LX, LY);
            var (rx, ry) = Stick(s.RawRX, s.RawRY, RX, RY);
            return s with { Deadzone = Deadzone, CalibratedLX = lx, CalibratedLY = ly, CalibratedRX = rx, CalibratedRY = ry };
        }

        private (double X, double Y) Stick(byte rawX, byte rawY, byte centerX, byte centerY)
        {
            double x = Axis(rawX, centerX), y = Axis(rawY, centerY), dead = Deadzone / 100.0;
            double magnitude = Math.Sqrt(x * x + y * y);
            if (magnitude <= dead) return (0, 0);

            double scale = Math.Min(1, (magnitude - dead) / (1 - dead)) / magnitude;
            return (x * scale, y * scale);
        }

        // Cada lado usa o próprio curso: com o centro fora de 128, os dois extremos ainda chegam a 100%.
        private static double Axis(byte raw, byte center) =>
            (raw - center) / (double)Math.Max(1, raw > center ? 255 - center : center);
    }

    public static class DualSenseReport
    {
        private const int UsbLength = 64;
        private const int FullPayload = 40; // até o fim dos dois pontos de toque

        /// <summary>Converte um relatório HID (com o ID no byte 0) ou devolve null se não for de entrada.</summary>
        public static DualSenseState? Parse(byte[] r, int length)
        {
            if (length < 10) return null;
            // No Bluetooth o ID 0x01 é um relatório reduzido, com outra ordem de campos; no Windows só o tamanho os separa.
            if (r[0] == 0x01) return length == UsbLength ? Full(r, 1, "usb") : Simple(r);
            if (r[0] == 0x31 && length >= 2 + FullPayload) return Full(r, 2, "bluetooth");
            return null;
        }

        private static DualSenseState Full(byte[] r, int o, string connection) =>
            Buttons(r, o + 7, 0x07, new DualSenseState
            {
                Connection = connection,
                RawLX = r[o], RawLY = r[o + 1], RawRX = r[o + 2], RawRY = r[o + 3],
                L2 = Percent(r[o + 4]), R2 = Percent(r[o + 5]),
                Touches = [.. Touch(r, o + 32), .. Touch(r, o + 36)]
            });

        // Os bits altos do terceiro byte são um contador aqui, e o botão mudo não é enviado.
        private static DualSenseState Simple(byte[] r) =>
            Buttons(r, 5, 0x03, new DualSenseState
            {
                Connection = "bluetooth",
                RawLX = r[1], RawLY = r[2], RawRX = r[3], RawRY = r[4],
                L2 = Percent(r[8]), R2 = Percent(r[9])
            });

        private static DualSenseState Buttons(byte[] r, int o, int specialMask, DualSenseState s)
        {
            int face = r[o], shoulder = r[o + 1], special = r[o + 2] & specialMask;
            return s with
            {
                DPad = face & 0x0F,
                Square = (face & 0x10) != 0,
                Cross = (face & 0x20) != 0,
                Circle = (face & 0x40) != 0,
                Triangle = (face & 0x80) != 0,
                L1 = (shoulder & 0x01) != 0,
                R1 = (shoulder & 0x02) != 0,
                L2Click = (shoulder & 0x04) != 0,
                R2Click = (shoulder & 0x08) != 0,
                Create = (shoulder & 0x10) != 0,
                Options = (shoulder & 0x20) != 0,
                L3 = (shoulder & 0x40) != 0,
                R3 = (shoulder & 0x80) != 0,
                PS = (special & 0x01) != 0,
                Touchpad = (special & 0x02) != 0,
                Mute = (special & 0x04) != 0
            };
        }

        // Coordenadas de 12 bits, 1920 x 1080; o bit 7 do primeiro byte indica "sem dedo".
        private static TouchPoint[] Touch(byte[] r, int o)
        {
            if ((r[o] & 0x80) != 0) return [];
            int x = r[o + 1] | (r[o + 2] & 0x0F) << 8;
            int y = r[o + 2] >> 4 | r[o + 3] << 4;
            return [new TouchPoint(Math.Min(1, x / 1919.0), Math.Min(1, y / 1079.0))];
        }

        private static int Percent(byte value) => (int)Math.Round(value / 255.0 * 100);
    }
}
