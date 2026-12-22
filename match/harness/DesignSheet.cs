using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;

/// <summary>Every piece of a team's design on one picture, painted as Unity gets it.</summary>
static class DesignSheet
{
    /// <summary>The pieces, and where each goes on the sheet (centimetres).</summary>
    private static (Drawing D, double X, double Y)[] Layout(DesignParts parts, TeamDesign d, Uniform u)
    {
        var kit = new Kit(parts, d, u, "Sample");
        var artist = new Artist(parts, d.Palette);
        return new[]
        {
            (kit.Body(), 0.0, 0.0), (kit.Letters("Sample", "19"), 0, 0), (kit.Sleeve(), 142, 0), (kit.SleeveNumber("19"), 142, 0), (artist.Logo(d.Logo), 206, 0), (artist.Logo(d.Alt ?? d.Logo), 310, 0),
            (kit.Socks(), 0, 104), (kit.Pants(), 52, 104), (kit.Pad(), 136, 104), (kit.Blocker(), 218, 104), (kit.Glove(), 271, 104), (kit.Mask(), 315, 104),
        };
    }

    public static void Write(string designPath, string partsPath, string uniform, string outPath)
    {
        const double k = 4;
        var parts = DesignParts.Read(File.ReadAllText(partsPath));
        var d = ContractJson.ReadDesign(File.ReadAllText(designPath));
        var errors = KitCheck.Errors(d, parts);
        if (errors.Count > 0) throw new FormatException(string.Join("; ", errors));
        var r = new Raster((int)(412 * k), (int)(178 * k));
        for (var i = 0; i < r.Pixels.Length; i++) r.Pixels[i] = (byte)(i % 4 == 3 ? 255 : 0x90);
        foreach (var (drawing, x, y) in Layout(parts, d, uniform == "away" ? d.Away : uniform == "third" ? d.Third : d.Home)) r.Draw(drawing, x * k, y * k, drawing.W * k, drawing.H * k);
        File.WriteAllBytes(outPath, Png(r));
    }

    private static byte[] Png(Raster r)
    {
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string type, byte[] data)
        {
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            Span<byte> n = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(n, data.Length);
            ms.Write(n);
            ms.Write(body);
            var crc = 0xffffffffu;
            foreach (var b in body)
            {
                crc ^= b;
                for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) * 0xedb88320u);
            }
            BinaryPrimitives.WriteUInt32BigEndian(n, ~crc);
            ms.Write(n);
        }
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, r.W);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), r.H);
        (head[8], head[9]) = (8, 6);
        Chunk("IHDR", head);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            for (var y = 0; y < r.H; y++)
            {
                z.WriteByte(0);
                z.Write(r.Pixels, y * r.W * 4, r.W * 4);
            }
        Chunk("IDAT", raw.ToArray());
        Chunk("IEND", Array.Empty<byte>());
        return ms.ToArray();
    }
}
