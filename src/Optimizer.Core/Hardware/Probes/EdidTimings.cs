using System.Buffers.Binary;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// The display modes an EDID lists: the detailed timings of the base block, and those of the CTA-861 and DisplayID
/// extension blocks, where monitors put what the base block has no room for (it cannot describe a mode above 655 MHz, so
/// 1440p at 240 Hz is never in it). Layout as the Linux kernel reads it (drivers/gpu/drm/drm_edid.c). Left out: interlaced
/// modes, and modes the monitor only takes with reduced color (YCbCr 4:2:0), which are not what a PC should run at.
/// </summary>
internal static class EdidTimings
{
    private const int BlockSize = 128;
    private const byte TagCta = 0x02, TagDisplayId = 0x70;

    /// <param name="missing">The base block announces more extension blocks than could be read.</param>
    public static IReadOnlyList<EdidTiming> Read(byte[] edid, out bool missing)
    {
        var timings = new List<EdidTiming>();
        for (var at = 54; at <= 108; at += 18) AddDetailed(edid, at, timings);

        // The length of the data counts, not the announced number: Windows can hold a shorter copy than the monitor sent.
        var read = 0;
        for (var start = BlockSize; start + BlockSize <= edid.Length; start += BlockSize)
        {
            var block = edid.AsSpan(start, BlockSize);
            if (Sum(block) != 0) continue;
            read++;
            if (block[0] == TagCta) AddCta(edid, start, timings);
            else if (block[0] == TagDisplayId) AddDisplayId(block, timings);
        }
        missing = read < edid[126];
        return timings.Distinct().ToList();
    }

    private static byte Sum(ReadOnlySpan<byte> block)
    {
        byte sum = 0;
        foreach (var b in block) sum += b;
        return sum;
    }

    /// <summary>An 18 byte detailed timing; false when there is none (its pixel clock is 0).</summary>
    private static bool AddDetailed(byte[] e, int at, List<EdidTiming> timings)
    {
        var clock = (e[at] | (e[at + 1] << 8)) * 10_000.0;
        if (clock == 0) return false;
        var width = e[at + 2] | ((e[at + 4] & 0xF0) << 4);
        var height = e[at + 5] | ((e[at + 7] & 0xF0) << 4);
        var total = (double)(width + (e[at + 3] | ((e[at + 4] & 0x0F) << 8))) * (height + (e[at + 6] | ((e[at + 7] & 0x0F) << 8)));
        var interlaced = (e[at + 17] & 0x80) != 0;
        if (!interlaced && width > 0 && height > 0) timings.Add(new EdidTiming(width, height, clock / total));
        return true;
    }

    private static void AddCta(byte[] e, int start, List<EdidTiming> timings)
    {
        int detailed = e[start + 2]; // where the detailed timings begin; the data blocks lie before them
        if (detailed < 4) return;
        var end = Math.Min(start + detailed, start + BlockSize - 1);
        for (var at = start + 4; at < end; at += 1 + (e[at] & 0x1F))
        {
            const int video = 2;
            if (e[at] >> 5 != video) continue;
            for (var i = at + 1; i <= at + (e[at] & 0x1F) && i < end; i++)
                // 129 to 192 is mode 1 to 64 with the "native" mark.
                if (VideoModes.TryGetValue(e[i] is >= 129 and <= 192 ? (byte)(e[i] & 0x7F) : e[i], out var mode)) timings.Add(mode);
        }
        for (var at = start + detailed; at + 18 < start + BlockSize; at += 18)
            if (!AddDetailed(e, at, timings)) break;
    }

    private static void AddDisplayId(ReadOnlySpan<byte> block, List<EdidTiming> timings)
    {
        const byte typeOne = 0x03, typeSeven = 0x22; // the detailed timings of version 1 and version 2
        var end = Math.Min(5 + block[2], BlockSize - 1);
        for (var at = 5; at + 3 <= end;)
        {
            var (tag, revision, length) = (block[at], block[at + 1] & 0x07, block[at + 2]);
            if (tag == 0 && length == 0) break;
            var data = at + 3;
            if (data + length > end) break;
            if (tag is typeOne or typeSeven && length % 20 == 0)
                for (var t = data; t < data + length; t += 20)
                {
                    var flags = block[t + 3];
                    // From revision 2 on, the top bit of type VII means "only in YCbCr 4:2:0"; before, "preferred".
                    var reduced = tag == typeSeven && revision >= 2 && (flags & 0x80) != 0;
                    if (reduced || (flags & 0x10) != 0) continue; // 0x10: interlaced
                    // Every number is stored less one. Type I counts the clock in 10 kHz, type VII in 1 kHz.
                    var clock = (1.0 + (block[t] | (block[t + 1] << 8) | (block[t + 2] << 16))) * (tag == typeOne ? 10_000 : 1_000);
                    int width = Word(block, t + 4), height = Word(block, t + 12);
                    timings.Add(new EdidTiming(width, height, clock / ((double)(width + Word(block, t + 6)) * (height + Word(block, t + 14))),
                        Preferred: (flags & 0x80) != 0));
                }
            at = data + length;
        }
    }

    private static int Word(ReadOnlySpan<byte> block, int at) => BinaryPrimitives.ReadUInt16LittleEndian(block[at..]) + 1;

    /// <summary>
    /// The numbered modes of CTA-861 (VIC) that matter here: progressive, at least 1280 pixels wide and 50 Hz or more. Size and
    /// rate from the kernel's table; each rate also stands for its 1000/1001 form (59.94 for 60).
    /// </summary>
    private static readonly Dictionary<byte, EdidTiming> VideoModes = new (int Width, int Height, int Hz, byte[] Codes)[]
    {
        (1280, 720, 50, [19, 68]), (1280, 720, 60, [4, 69]), (1280, 720, 100, [41, 70]), (1280, 720, 120, [47, 71]),
        (1680, 720, 50, [82]), (1680, 720, 60, [83]), (1680, 720, 100, [84]), (1680, 720, 120, [85]),
        (1920, 1080, 50, [31, 75]), (1920, 1080, 60, [16, 76]), (1920, 1080, 100, [64, 77]), (1920, 1080, 120, [63, 78]),
        (2560, 1080, 50, [89]), (2560, 1080, 60, [90]), (2560, 1080, 100, [91]), (2560, 1080, 120, [92]),
        (3840, 2160, 50, [96, 106]), (3840, 2160, 60, [97, 107]), (3840, 2160, 100, [117, 119]), (3840, 2160, 120, [118, 120]),
        (4096, 2160, 50, [101]), (4096, 2160, 60, [102]), (4096, 2160, 100, [218]), (4096, 2160, 120, [219]),
        (5120, 2160, 50, [125]), (5120, 2160, 60, [126]), (5120, 2160, 100, [127]), (5120, 2160, 120, [193]),
        (7680, 4320, 50, [198, 206]), (7680, 4320, 60, [199, 207]), (7680, 4320, 100, [200, 208]), (7680, 4320, 120, [201, 209]),
        (10240, 4320, 50, [214]), (10240, 4320, 60, [215]), (10240, 4320, 100, [216]), (10240, 4320, 120, [217]),
    }.SelectMany(m => m.Codes.Select(code => (code, new EdidTiming(m.Width, m.Height, m.Hz)))).ToDictionary(m => m.code, m => m.Item2);
}
