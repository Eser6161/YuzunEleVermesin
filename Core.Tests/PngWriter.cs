using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using TabuYuz.Core;

/// <summary>Avatar çizimlerini görsel kontrol için PNG'ye yazar (bağımlılıksız, sadece test projesinde).</summary>
internal static class PngWriter
{
    public static void WriteStrip(string path, List<AvatarRenderer> images)
    {
        int size = images[0].Size;
        int width = size * images.Count;
        var raw = new MemoryStream();
        for (int y = size - 1; y >= 0; y--) // PNG üstten alta, tampon alttan üste
        {
            raw.WriteByte(0);
            foreach (var img in images)
                raw.Write(img.Pixels, y * size * 4, size * 4);
        }

        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) raw.WriteTo(z);
            compressed = ms.ToArray();
        }

        using (var f = File.Create(path))
        {
            f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ihdr = new byte[13];
            WriteBE(ihdr, 0, (uint)width);
            WriteBE(ihdr, 4, (uint)size);
            ihdr[8] = 8;  // bit derinliği
            ihdr[9] = 6;  // RGBA
            Chunk(f, "IHDR", ihdr);
            Chunk(f, "IDAT", compressed);
            Chunk(f, "IEND", new byte[0]);
        }
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBE(len, 0, (uint)data.Length);
        s.Write(len, 0, 4);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td, 0, td.Length);
        var crc = new byte[4];
        WriteBE(crc, 0, Crc32(td));
        s.Write(crc, 0, 4);
    }

    private static void WriteBE(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }

    private static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFF;
    }
}
