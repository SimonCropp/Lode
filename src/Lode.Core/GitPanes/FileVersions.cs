/// <summary>
/// The files as a commit had them, written out to show beside each other, or to read a picture
/// from: each once, kept for as long as the temp folder keeps it.
/// </summary>
static class FileVersions
{
    /// <summary>
    /// Where the versions of files a commit had are written, for the editor to show beside each
    /// other. Tests put it somewhere of their own.
    /// </summary>
    internal static string Folder { get; set; } = Path.Combine(Path.GetTempPath(), "Lode", "Diffs");

    /// <summary>
    /// Writes <paramref name="path"/> as <paramref name="revision"/> has it to a file of the same
    /// name, so the editor colours it as it would the file, in a folder for the repository and
    /// commit, read only, as editing it changes nothing. As git would check it out, with the
    /// line endings and filters git's config says, so only what the commit changed shows as
    /// changed. Null when git can't write it.
    /// </summary>
    internal static string? Write(string repo, string revision, string path)
    {
        try
        {
            // By commit, as what HEAD is moves with every commit.
            if (!IsSha(revision))
            {
                var resolved = CodeCommands.GitOutput(repo, Cancel.None, ["rev-parse", "--verify", "--quiet", $"{revision}^{{commit}}"]);
                if (!resolved.Succeeded)
                {
                    return null;
                }

                revision = resolved.Output.Trim();
            }

            var folder = Path.Combine(Folder, Hash(repo.ToLowerInvariant()), Hash($"{revision}\0{path}")[..12]);
            var file = Path.Combine(folder, Path.GetFileName(path));
            if (File.Exists(file))
            {
                return file;
            }

            Directory.CreateDirectory(folder);
            var writing = file + ".writing";
            if (!CodeCommands.GitToFile(repo, writing, Cancel.None, "--no-optional-locks", "cat-file", "--filters", $"{revision}:{path}"))
            {
                File.Delete(writing);
                return null;
            }

            File.Move(writing, file, true);
            File.SetAttributes(file, FileAttributes.ReadOnly);
            return file;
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

    static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    static bool IsSha(string revision) =>
        revision.Length is 40 or 64 &&
        revision.All(char.IsAsciiHexDigitLower);
}
