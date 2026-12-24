/// <summary>
/// The order names are listed in, as the system's own file manager lists them: a run of digits
/// by the number it is, so that file2 comes before file10, and case set aside.
/// </summary>
static class NaturalOrder
{
    // Asked of the culture once, as a sort asks for every pair of names.
    static CompareInfo comparing = CultureInfo.CurrentCulture.CompareInfo;

    /// <summary>
    /// Windows' own comparison on Windows, as Explorer sorts by, so that a folder reads the same
    /// in both. Elsewhere the culture's, with digits as numbers, which is what Finder's order
    /// comes to.
    /// </summary>
    public static int Compare(string first, string second)
    {
        if (OperatingSystem.IsWindows())
        {
            return StrCmpLogicalW(first, second);
        }

        return comparing.Compare(first, second, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
    }
}
