namespace OtioSharp.Bundles;

internal static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    internal static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        var value = ~crc;
        foreach (var current in data)
        {
            value = Table[(value ^ current) & 0xFF] ^ (value >> 8);
        }

        return ~value;
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < 256; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }
}
