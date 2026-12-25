/// <summary>
/// Purge as the Windows head runs it: what <see cref="GitPurge"/> finds goes to the Recycle
/// Bin through the shell, with its progress dialog, or outright.
/// </summary>
static class ShellPurge
{
    /// <summary>
    /// Purges <paramref name="folders"/>. <paramref name="owner"/> is the window the shell's
    /// progress dialog belongs to. Once what will go is known, <paramref name="confirm"/>, if
    /// given, is asked, with <see cref="GitPurge.Question"/>: nothing goes if it cancels, and what it picks
    /// says whether it goes to the Recycle Bin or outright. Not asked, it goes outright when
    /// <paramref name="permanent"/>. What matches a pattern of <paramref name="keep"/>, as Options
    /// has them, is left.
    /// </summary>
    public static Task<ActionLog.Outcome> Run(IReadOnlyList<string> folders, bool permanent, IntPtr owner, IProgress<string>? progress = null, Func<string, GitPurge.Answer>? confirm = null, IReadOnlyList<string>? keep = null) =>
        GitPurge.Run(folders, Remove(owner), permanent, progress, confirm, keep);

    static Func<bool, GitPurge.Remover> Remove(IntPtr owner) =>
        permanent =>
        {
            if (permanent)
            {
                return GitPurge.Outright;
            }

            return ToRecycleBin(owner);
        };

    // As one shell operation, so there is one progress dialog for the lot. Lode has asked
    // already, so the shell doesn't, except to warn before deleting outright something too big
    // for the Recycle Bin.
    static GitPurge.Remover ToRecycleBin(IntPtr owner) =>
        (paths, progress) =>
        {
            progress?.Report($"Moving {GitPurge.Items(paths.Count)} to the Recycle Bin");
            return FileOperations.OnStaThread<IReadOnlyList<GitPurge.Failure>>(() =>
            {
                ShellFileOperation.Outcome outcome;
                try
                {
                    outcome = ShellFileOperation.Run(
                        owner,
                        ShellFileOperation.Kind.Delete,
                        paths,
                        null,
                        ShellFileOperation.AllowUndo |
                        ShellFileOperation.RecycleOnDelete |
                        ShellFileOperation.NoConfirmation |
                        ShellFileOperation.WantNukeWarning);
                }
                catch (Exception exception)
                {
                    // None of it done, which each says, so what was found is still listed.
                    return paths
                        .Select(_ => new GitPurge.Failure(_, exception.Message))
                        .ToList();
                }

                // What has gone since the dry run, removed by a build say, is as good as
                // purged.
                var done = outcome.Changes
                    .Select(_ => _.Source)
                    .Concat(outcome.Missing)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return paths
                    .Where(_ => !done.Contains(_))
                    .Select(_ => new GitPurge.Failure(_, "Not moved to the Recycle Bin"))
                    .ToList();
            });
        };
}
