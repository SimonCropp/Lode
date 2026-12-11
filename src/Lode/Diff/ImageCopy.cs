/// <summary>
/// What Copy image, on a picture in a diff, puts on the clipboard. The picture: as a PNG, first,
/// which keeps what is see-through of it, for what pastes one, a browser or Office say, and as a
/// bitmap, which doesn't, for the rest. And the file it is, for what pastes a file, a folder
/// say: as the diff has it, under its own name, or as near it as Windows takes, written to a
/// folder of Lode's own in the temp folder, as the picture as it was is nowhere on disk, and as
/// it is may not be either, in a commit's diff. What was written more than a day ago is taken
/// away as the next is copied, and as Lode starts.
/// </summary>
static class ImageCopy
{
    /// <summary>
    /// Where the files are written. Tests put it somewhere of their own.
    /// </summary>
    internal static string TempRoot { get; set; } = Path.Combine(Path.GetTempPath(), "Lode", "Images");

    /// <summary>
    /// Puts what was copied on the clipboard, to stay there once Lode has gone, and copied to it
    /// now, while the picture is still held. Tests swap it, leaving the clipboard alone.
    /// </summary>
    internal static Action<DataObject> SetClipboard = data => Clipboard.SetDataObject(data, true);

    /// <summary>
    /// Copies a picture, and the file it is, <paramref name="bytes"/>, as
    /// <paramref name="name"/>. The picture alone where the file can't be written.
    /// </summary>
    public static void Copy(Image image, byte[] bytes, string name)
    {
        ClearOldTemp();
        try
        {
            SetClipboard(Data(image, WriteTemp(bytes, name)));
        }
        catch (ExternalException)
        {
            // Another process is holding the clipboard open.
        }
    }

    /// <summary>
    /// A picture for the clipboard, with the file it is, where there is one.
    /// </summary>
    internal static DataObject Data(Image image, string? file)
    {
        var png = new MemoryStream();
        image.Save(png, ImageFormat.Png);
        png.Position = 0;
        var data = new DataObject();
        data.SetData("PNG", false, png);
        data.SetImage(image);
        if (file != null)
        {
            data.SetFileDropList([file]);
        }

        return data;
    }

    /// <summary>
    /// Writes the file a picture is to the temp folder, and says where: in a folder for what it
    /// holds, so the same picture copied again is written once, and kept a day from when it was
    /// last copied. Under <paramref name="name"/>, made one Windows takes. Null when it can't be
    /// written.
    /// </summary>
    internal static string? WriteTemp(byte[] bytes, string name)
    {
        try
        {
            var folder = Path.Combine(TempRoot, Convert.ToHexString(SHA256.HashData(bytes))[..16]);
            var path = Path.Combine(folder, FileName(name));
            Directory.CreateDirectory(folder);
            if (!File.Exists(path) ||
                new FileInfo(path).Length != bytes.LongLength)
            {
                File.WriteAllBytes(path, bytes);
            }

            Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
            return path;
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// A file's name, as git has it, made one Windows takes, and left as it is where it is one
    /// already. Each character Windows doesn't take is an underscore: with a colon left in, the
    /// file would be written as a stream of another. The dots and spaces at its end, which
    /// Windows drops, are gone. One named as a device is, con.png say, which Windows would open
    /// the device for, has an underscore before it. With nothing left of it, it is image.
    /// </summary>
    internal static string FileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var characters = name.ToCharArray();
        for (var index = 0; index < characters.Length; index++)
        {
            if (invalid.Contains(characters[index]))
            {
                characters[index] = '_';
            }
        }

        var file = new string(characters).TrimEnd('.', ' ');
        if (file.Length == 0)
        {
            return "image";
        }

        if (Zip.IsDevice(file))
        {
            return $"_{file}";
        }

        return file;
    }

    /// <summary>
    /// Takes away the files written for pictures copied more than a day ago. What is newer may
    /// still be to be pasted.
    /// </summary>
    public static void ClearOldTemp()
    {
        if (!Directory.Exists(TempRoot))
        {
            return;
        }

        var before = DateTime.UtcNow.AddDays(-1);
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(TempRoot))
            {
                if (Directory.GetLastWriteTimeUtc(folder) < before)
                {
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch (Exception exception)
                        when (
                            exception is
                                IOException or
                                UnauthorizedAccessException)
                    {
                        // In use, being pasted say: left for the next time.
                    }
                }
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            // Left for the next time.
        }
    }
}
