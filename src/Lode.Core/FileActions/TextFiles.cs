/// <summary>
/// The files that are text by their names alone: common formats whose type the system may not
/// know as text. What Edit is offered on, with whatever else the system says is text.
/// </summary>
static class TextFiles
{
    static HashSet<string> extensions =
    [
        with(StringComparer.OrdinalIgnoreCase),
        ".txt", ".md", ".markdown", ".log", ".csv", ".tsv",
        ".json", ".jsonc", ".xml", ".yml", ".yaml", ".toml", ".ini", ".cfg", ".conf", ".config", ".env",
        ".editorconfig", ".gitignore", ".gitattributes",
        ".cs", ".csx", ".csproj", ".props", ".targets", ".sln", ".slnx", ".vb", ".fs", ".fsx",
        ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx", ".css", ".scss", ".less", ".html", ".htm",
        ".py", ".rb", ".go", ".rs", ".java", ".kt", ".c", ".h", ".cpp", ".hpp", ".swift", ".php", ".sql",
        ".ps1", ".psm1", ".psd1", ".bat", ".cmd", ".sh", ".svg"
    ];

    /// <summary>
    /// True for a file whose extension is one of text's. One with no extension is not known
    /// to be.
    /// </summary>
    public static bool HasTextExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length > 0 &&
               extensions.Contains(extension);
    }
}
