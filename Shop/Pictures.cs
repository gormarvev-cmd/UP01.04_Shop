namespace Shop;

static class Pictures
{
    // Windows supports JPEG, PNG, GIF and BMP natively. Read Netpbm separately.
    public static BitmapSource Load(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".pgm" or ".ppm"))
        {
            using var input = File.OpenRead(path);
            var source = BitmapFrame.Create(input, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
            source.Freeze();
            return source;
        }
        using var stream = File.OpenRead(path);
        int Byte()
        {
            int b = stream.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            return b;
        }
        string Token()
        {
            int b = Byte();
            while (b <= 32 || b == '#')
            {
                if (b == '#') while (Byte() != '\n') { }
                b = Byte();
            }
            string text = "";
            while (b > 32)
            {
                if (text.Length > 10) throw new InvalidDataException();
                text += (char)b;
                b = stream.ReadByte();
            }
            if (b == '\r' && stream.ReadByte() != '\n') stream.Position--;
            return text;
        }
        string format = Token();
        int w = int.Parse(Token()), h = int.Parse(Token()), max = int.Parse(Token());
        if (w is < 1 or > 300 || h is < 1 or > 200) throw new InvalidDataException("Предел — 300×200.");
        if (format is not ("P2" or "P3" or "P5" or "P6") || max is < 1 or > 65535) throw new InvalidDataException();
        int Sample()
        {
            int n = format is "P2" or "P3" ? int.Parse(Token()) : max > 255 ? Byte() * 256 + Byte() : Byte();
            if (n < 0 || n > max) throw new InvalidDataException();
            return n * 255 / max;
        }
        var pixels = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int r = Sample();
                int i = (y * w + x) * 3;
                pixels[i] = (byte)r;
                pixels[i + 1] = (byte)(format is "P2" or "P5" ? r : Sample());
                pixels[i + 2] = (byte)(format is "P2" or "P5" ? r : Sample());
            }
        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Rgb24, null, pixels, w * 3);
    }
}
