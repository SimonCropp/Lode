/// <summary>
/// A diff read from something other than git, which a <see cref="DiffSource"/> then names: what
/// Find in Files' Replace would make of a file, before anything is replaced.
/// </summary>
interface IDiffPreview
{
    /// <summary>
    /// The diff, and the lines of the file as it would be left, for showing more of it. Too big
    /// to show straight away unless <paramref name="evenIfLarge"/>.
    /// </summary>
    (FileDiff Diff, IReadOnlyList<string>? Lines) Read(bool evenIfLarge);
}
