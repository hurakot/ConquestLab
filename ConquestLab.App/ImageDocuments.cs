using Avalonia.Media.Imaging;
using ConquestLab.Core;

namespace ConquestLab.App;

public static class ImageDocuments
{
    public static GameDocument FromBytes(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > 60L * 1024 * 1024)
            throw new InvalidDataException("Размер изображения должен быть от 1 байта до 60 МБ.");
        using var bitmap = new Bitmap(new MemoryStream(bytes));
        double scale = Math.Min(1.0, 320.0 / Math.Max(bitmap.PixelSize.Width, bitmap.PixelSize.Height));
        var m = MapData.Create(
            Math.Max(1, (int)Math.Round(bitmap.PixelSize.Width * scale)),
            Math.Max(1, (int)Math.Round(bitmap.PixelSize.Height * scale)));
        return new GameDocument { Map = m, Image = bytes };
    }

    public static GameDocument FromFile(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 60L * 1024 * 1024)
            throw new InvalidDataException("Некорректный размер изображения.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return FromBytes(memory.ToArray());
    }
}
