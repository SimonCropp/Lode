/// <summary>
/// Git push, and what is made of one refused as the branch it goes to has commits the branch here
/// hasn't. Git says that in eight lines, most of them hints, and leaves what was refused for to be
/// found out: here it is fetched, so that how far behind the branch is follows, in the status bar
/// and Changes too, and said in place of the hints. The result says it was refused so, for pulling, then
/// pushing, to be offered: see <see cref="CodeCommands.GitOutcome"/>. It isn't pulled unasked, as
/// that merges or rebases the branch.
/// </summary>
static class GitPush
{
    /// <param name="remote">The remote to push to, where it isn't for git's config to say.</param>
    public static CodeCommands.RepoResult Run(string repo, Cancel cancel, string? remote = null)
    {
        string[] arguments = ["push"];
        if (remote != null)
        {
            arguments = ["push", remote];
        }

        var push = CodeCommands.Git(repo, cancel, network: true, arguments);
        if (push.Succeeded ||
            cancel.IsCancellationRequested ||
            RefusedForCommits(repo, push.Output, remote) is not { } refused)
        {
            return push;
        }

        // Only the remote pushed to, and whether or not it could be: where it couldn't, the
        // commits may be known from before.
        CodeCommands.InTurn(repo, cancel, () => CodeCommands.Git(repo, cancel, network: true, "fetch", refused.Remote));
        var counted = CodeCommands.Git(repo, "rev-list", "--count", "HEAD..@{upstream}");
        if (!counted.Succeeded ||
            !int.TryParse(counted.Output, out var behind) ||
            behind == 0)
        {
            // Nothing a pull would bring in, as where the remote is pushed to at another url, so
            // pulling wouldn't settle it.
            return push;
        }

        List<string> said =
        [
            $"{refused.Tracked} has {GitState.CountOf(behind, "commit")} {refused.Branch} hasn't, so it refused the push.",
            "Pull, then push again.",
            .. WithoutHints(push.Output)
        ];
        return push with
        {
            Output = string.Join('\n', said),
            Refused = refused.Branch
        };
    }

    // The branch refused, the one checked out, and what it tracks, origin/main say, of which
    // remote.
    sealed record Refusal(string Branch, string Tracked, string Remote);

    // What was refused, read from what git said, which is in English, as Git asks it to be. Null
    // where it failed for anything else, offline say, or refused by a hook or a protected branch,
    // or where a pull wouldn't settle it: another branch refused, as push.default=matching pushes
    // every one, one tracking none, or one pushed elsewhere than where it is pulled from, as to a
    // fork by branch.<name>.pushRemote.
    static Refusal? RefusedForCommits(string repo, string output, string? remote)
    {
        if (!output.Contains("! [rejected]", StringComparison.Ordinal))
        {
            return null;
        }

        var symbolic = CodeCommands.Git(repo, "symbolic-ref", "--quiet", "--short", "HEAD");
        if (!symbolic.Succeeded)
        {
            return null;
        }

        var branch = symbolic.Output;
        var read = CodeCommands.Git(
            repo,
            "for-each-ref",
            "--format=%(upstream:short)%0a%(upstream:remotename)%0a%(upstream:remoteref)%0a%(push:remotename)",
            $"refs/heads/{branch}");
        var parts = read.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!read.Succeeded ||
            parts is not [var tracked, var pulledFrom, var trackedRef, var pushedTo] ||
            pushedTo != pulledFrom ||
            (remote ?? pushedTo) != pulledFrom)
        {
            return null;
        }

        foreach (var line in Lines(output))
        {
            if (IsRefusal(line, branch, trackedRef))
            {
                return new(branch, tracked, pulledFrom);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a line git push wrote is of <paramref name="branch"/> refused, at
    /// <paramref name="trackedRef"/>, for the commits that has and it hasn't, not known here
    /// (fetch first) or known (non-fast-forward): "! [rejected] main -> main (fetch first)".
    /// </summary>
    internal static bool IsRefusal(string line, string branch, string trackedRef)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words is ["!", "[rejected]", var from, "->", var to, .. var why] &&
               from == branch &&
               $"refs/heads/{to}" == trackedRef &&
               string.Join(' ', why) is "(fetch first)" or "(non-fast-forward)";
    }

    // What git said, but for its hints, and that it failed, which the line before them says.
    static IEnumerable<string> WithoutHints(string output) =>
        Lines(output)
            .Where(_ => !_.StartsWith("hint:", StringComparison.Ordinal) &&
                        !_.StartsWith("error: failed to push some refs", StringComparison.Ordinal));

    static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
