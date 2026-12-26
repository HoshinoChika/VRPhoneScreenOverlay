namespace VRPhoneScreenOverlay.Harmony;

// HOScrcpy calls onData with Annex B data. Configuration NALs can arrive separately
// or alongside the first IDR. Cropping is expressed in chroma sample units.
public sealed class HarmonyParameterSets
{
    private byte[]? _sps, _pps;
    private int _width, _height;
    public HarmonyAccessUnit Parse(byte[] packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        bool key = false, picture = false, changed = false;
        int start = Prefix(packet, 0);
        if (start < 0) { throw new InvalidDataException("HARMONY_INVALID_ANNEX_B"); }
        while (start >= 0)
        {
            int header = start + (packet[start + 2] == 1 ? 3 : 4);
            if (header >= packet.Length) { break; }
            int next = Prefix(packet, header + 1);
            int end = next < 0 ? packet.Length : next;
            int type = packet[header] & 31;
            if (type is 7 or 8)
            {
                if (end - header > 65535) { throw new InvalidDataException("HARMONY_PARAMETER_LIMIT"); }
                byte[] unit = [0, 0, 0, 1, .. packet.AsSpan(header, end - header)];
                if (type == 7 && !unit.AsSpan().SequenceEqual(_sps))
                { (_width, _height) = Dimensions(unit.AsSpan(5)); _sps = unit; _pps = null; changed = true; }
                if (type == 8 && !unit.AsSpan().SequenceEqual(_pps)) { _pps = unit; changed = true; }
            }
            key |= type == 5;
            picture |= type is 1 or 5;
            start = next;
        }
        byte[]? config = changed && _sps != null && _pps != null ? [.. _sps, .. _pps] : null;
        return new(packet, config, _width, _height, key, picture && _sps != null && _pps != null);
    }

    private static int Prefix(ReadOnlySpan<byte> b, int start)
    {
        for (int i = start; i <= b.Length - 3; i++)
        {
            if (b[i] == 0 && b[i + 1] == 0 && (b[i + 2] == 1 || (b[i + 2] == 0 && i + 3 < b.Length && b[i + 3] == 1))) { return i; }
        }
        return -1;
    }

    private static (int Width, int Height) Dimensions(ReadOnlySpan<byte> escaped)
    {
        byte[] data = new byte[escaped.Length];
        int size = 0, zeros = 0;
        foreach (byte value in escaped)
        {
            if (zeros >= 2 && value == 3) { zeros = 0; continue; }
            data[size++] = value;
            zeros = value == 0 ? zeros + 1 : 0;
        }
        Bits bits = new(data.AsSpan(0, size));
        int profile = bits.Read(8);
        bits.Read(16); bits.Golomb();
        int chroma = 1;
        if (profile is 100 or 110 or 122 or 244 or 44 or 83 or 86 or 118 or 128 or 138 or 139 or 134 or 135)
        {
            chroma = bits.Golomb();
            bool separate = chroma == 3 && bits.Read(1) == 1;
            bits.Golomb(); bits.Golomb(); bits.Read(1);
            if (bits.Read(1) == 1)
            {
                for (int i = 0; i < (chroma == 3 ? 12 : 8); i++)
                {
                    if (bits.Read(1) == 0) { continue; }
                    int last = 8, next = 8;
                    for (int j = 0; j < (i < 6 ? 16 : 64); j++)
                    {
                        if (next != 0) { int g = bits.Golomb(); next = (last + ((g & 1) == 1 ? (g + 1) / 2 : -g / 2) + 256) & 255; }
                        if (next != 0) { last = next; }
                    }
                }
            }
            if (separate) { chroma = 0; }
        }
        bits.Golomb();
        int order = bits.Golomb();
        if (order == 0) { bits.Golomb(); }
        if (order == 1)
        {
            bits.Read(1); bits.Golomb(); bits.Golomb();
            int cycle = bits.Golomb();
            if (cycle > 255) { throw new InvalidDataException("HARMONY_INVALID_SPS"); }
            for (int i = 0; i < cycle; i++) { bits.Golomb(); }
        }
        bits.Golomb(); bits.Read(1);
        int width = (bits.Golomb() + 1) * 16, height = (bits.Golomb() + 1) * 16;
        int frameOnly = bits.Read(1);
        if (frameOnly == 0) { bits.Read(1); height *= 2; }
        bits.Read(1);
        if (bits.Read(1) == 1)
        {
            width -= (bits.Golomb() + bits.Golomb()) * (chroma is 1 or 2 ? 2 : 1);
            height -= (bits.Golomb() + bits.Golomb()) * (chroma == 1 ? 2 : 1) * (2 - frameOnly);
        }
        if (width is <= 0 or > 16384 || height is <= 0 or > 16384) { throw new InvalidDataException("HARMONY_INVALID_SIZE"); }
        return (width, height);
    }

    private ref struct Bits(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _position;
        public int Read(int count)
        {
            if (_position + count > _bytes.Length * 8) { throw new InvalidDataException("HARMONY_INVALID_SPS"); }
            int result = 0;
            while (count-- > 0) { result = (result << 1) | ((_bytes[_position / 8] >> (7 - _position++ % 8)) & 1); }
            return result;
        }
        public int Golomb()
        {
            int zeros = 0;
            while (Read(1) == 0) { if (++zeros > 24) { throw new InvalidDataException("HARMONY_INVALID_SPS"); } }
            return (1 << zeros) - 1 + Read(zeros);
        }
    }
}
