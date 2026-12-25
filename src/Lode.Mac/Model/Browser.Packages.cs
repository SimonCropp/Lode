// The Code menu: NuGet and npm updates, and Git Purge, run by the core as the Windows head runs
// them, each an entry of the Actions panel, for the folders picked, or the folder shown where
// none is.

sealed partial class Browser
{
    /// <summary>
    /// What asks NuGet and npm's registry and writes the updates: the core's, and a test's own
    /// in a test, where neither is to be asked.
    /// </summary>
    internal sealed record PackageCommands(
        Func<IReadOnlyList<string>, IProgress<string>?, IReadOnlyList<string>, Task<CodeCommands.NugetRun>> PreviewNugets,
        Func<IReadOnlyList<string>, IReadOnlyList<PackageChange>, IProgress<string>?, bool, IReadOnlyList<string>, Task<ActionLog.Outcome>> ApplyNugets,
        Func<IReadOnlyList<string>, IProgress<string>?, bool, IReadOnlyList<string>, Task<ActionLog.Outcome>> UpdateNugets,
        Func<IReadOnlyList<string>, IProgress<string>?, bool, IReadOnlyList<string>, Task<ActionLog.Outcome>> UpdateNpm)
    {
        public static PackageCommands Core { get; } = new(
            static (folders, progress, excluded) => CodeCommands.PreviewNugets(folders, progress, excluded),
            static (folders, picked, progress, build, excluded) => CodeCommands.ApplyNugets(folders, picked, progress, build, excluded),
            static (folders, progress, build, excluded) => CodeCommands.UpdateNugets(folders, progress, build, excluded),
            static (folders, progress, build, excluded) => NpmUpdate.Update(folders, progress, build, excluded));
    }

    internal PackageCommands Packages { get; set; } = PackageCommands.Core;

    // What a purge calls where what it deletes goes, and where what it keeps is set, on a Mac.
    static GitPurge.Words purgeWords = new("Trash", "Settings");

    /// <summary>
    /// What was picked in the Preview NuGet Updates list: the updates to make, and whether to
    /// build once they are made.
    /// </summary>
    sealed record NugetChoice(IReadOnlyList<PackageChange> Picked, bool Build);

    // The folders picked, where any are, or the folder shown: a solution, or a package.json, is
    // looked for in each and in the folders under it.
    List<string> PackageFolders()
    {
        var tab = Tab;
        var picked = Picked(tab)
            .Where(_ => _.IsDirectory)
            .Select(_ => _.FullPath)
            .ToList();
        if (picked.Count > 0)
        {
            return picked;
        }

        return [tab.Folder];
    }

    static string Titled(string title, bool build)
    {
        if (build)
        {
            return $"{title} and build";
        }

        return title;
    }

    /// <summary>
    /// Update NuGets: every update there is, made at once, to the versions that have reached
    /// their minimum publish age, then a build where asked for.
    /// </summary>
    void UpdateNugets(bool build)
    {
        var title = Titled("Update NuGets", build);
        var folders = PackageFolders();
        if (AskExcluded(title, folders, () => PreviewNugets(folders, build)) is not {Count: > 0} updating ||
            Busy(title, updating))
        {
            return;
        }

        var excluded = settings.ExcludedFromPackageUpdates();
        Act(
            title,
            updating,
            (progress, _) => Packages.UpdateNugets(updating, progress, build, excluded),
            entry => Finished(entry, null));
    }

    void UpdateNpm(bool build)
    {
        var title = Titled("Update npm packages", build);
        if (AskExcluded(title, PackageFolders(), null) is not {Count: > 0} updating ||
            Busy(title, updating))
        {
            return;
        }

        var excluded = settings.ExcludedFromPackageUpdates();
        Act(
            title,
            updating,
            (progress, _) => Packages.UpdateNpm(updating, progress, build, excluded),
            entry => Finished(entry, null));
    }

    /// <summary>
    /// The folders to run an update on, of those asked for. Any that is excluded from package
    /// updates, or is in a repository that is, is warned of first: whether to update it all the
    /// same, preview what would be updated instead, where <paramref name="preview"/> does, or,
    /// with others asked for too, leave it out. Null where nothing is to be updated. Cancel is
    /// first, as leaving them alone is what was asked for when they were excluded.
    /// </summary>
    List<string>? AskExcluded(string title, List<string> folders, Action? preview)
    {
        var exclusions = settings.ExcludedFromPackageUpdates();
        var others = new List<string>();
        var excluded = new List<string>();
        foreach (var folder in folders)
        {
            if (exclusions.Find(_ => Locations.IsWithin(folder, _)) is { } exclusion)
            {
                if (!excluded.Contains(exclusion))
                {
                    excluded.Add(exclusion);
                }
            }
            else
            {
                others.Add(folder);
            }
        }

        if (excluded.Count == 0)
        {
            return folders;
        }

        var heading = $"“{BrowserTab.NameOf(excluded[0])}” is excluded from package updates";
        var message = $"{title} would update it this once. It stays excluded.";
        var leaveOut = "Leave It Out";
        if (excluded.Count > 1)
        {
            heading = $"{excluded.Count} repositories are excluded from package updates";
            message = $"{string.Join(", ", excluded.Select(BrowserTab.NameOf))}. {title} would update them this once. They stay excluded.";
            leaveOut = "Leave Them Out";
        }

        var buttons = new List<string>
        {
            "Cancel"
        };
        if (others.Count > 0)
        {
            buttons.Add(leaveOut);
        }

        if (preview != null)
        {
            buttons.Add("Preview…");
        }

        buttons.Add("Update Anyway");
        var answer = head.Ask(heading, message, buttons, true);
        if (answer <= 0 ||
            answer >= buttons.Count)
        {
            return null;
        }

        switch (buttons[answer])
        {
            case "Update Anyway":
                return folders;
            case "Preview…":
                preview?.Invoke();
                return null;
            default:
                return others;
        }
    }

    void PreviewNugets() =>
        PreviewNugets(PackageFolders(), false);

    /// <summary>
    /// Preview NuGet Updates: finds, in the Actions panel, every update Update NuGets would
    /// make, making none, then lists them to pick from, and makes those ticked, at the versions
    /// found. Nothing found, nothing is asked. Repositories excluded from package updates are
    /// left out, but for any asked for by name, as nothing is updated unasked.
    /// </summary>
    void PreviewNugets(List<string> folders, bool build)
    {
        const string title = "Update NuGets";
        if (Busy(title, folders))
        {
            return;
        }

        var excluded = settings.ExcludedFromPackageUpdates();
        Act(
            title,
            folders,
            async (progress, _) =>
            {
                var preview = await Packages.PreviewNugets(folders, progress, excluded);
                if (preview.Changes.Count == 0)
                {
                    return CodeCommands.NugetOutcome(preview.Folder, [], preview.Problems);
                }

                progress.Report("Asking which to make");
                var answered = new TaskCompletionSource<NugetChoice?>(TaskCreationOptions.RunContinuationsAsynchronously);
                work.OnMain(() => AskNugets(preview, build, answered));
                if (await answered.Task is not { } choice)
                {
                    return new(false, "Cancelled", "");
                }

                return await Packages.ApplyNugets(folders, choice.Picked, progress, choice.Build, excluded);
            },
            entry => Finished(entry, null));
    }

    /// <summary>
    /// The updates found, under the file each is in, with what it moves from and to and when
    /// that was published, each ticked to be made but those whose version hasn't reached its
    /// minimum publish age: nuget.config's where it sets one, the settings' elsewhere, which the
    /// button changes, ticking them again by it, and which is kept for next time.
    /// </summary>
    void AskNugets(CodeCommands.NugetRun preview, bool build, TaskCompletionSource<NugetChoice?> answered)
    {
        var time = Now;
        var buildAfter = build;
        var rows = NugetRows(preview, time);
        var updates = rows
            .Where(_ => !_.Heading)
            .ToList();
        var opened = new Picker
        {
            Title = $"Update NuGet Packages in “{BrowserTab.NameOf(preview.Folder)}”",
            Placeholder = "Filter updates",
            Ticks = true,
            Accept = "Update",
            Buttons =
            [
                new("Tick All", TickAll)
                {
                    Says = TickAllSays
                },
                new("Minimum Age", ChooseAge)
                {
                    Says = () => $"Minimum Age: {NugetPreview.AgeText(settings.NuGetMinPublishAgeHours)}"
                },
                new("Build Afterwards", () => buildAfter = !buildAfter)
                {
                    Says = BuildAfterSays
                }
            ],
            Accepted = ticked => answered.TrySetResult(new(ticked.Select(_ => _.Value).OfType<PackageChange>().ToList(), buildAfter)),
            Dismissed = () => answered.TrySetResult(null),
            TicksChanged = Warn
        };
        Pick(opened);
        Fill(opened, rows);
        Warn();

        bool EveryTicked() =>
            updates.All(_ => _.Ticked);

        string TickAllSays()
        {
            if (EveryTicked())
            {
                return "Untick All";
            }

            return "Tick All";
        }

        string BuildAfterSays()
        {
            if (buildAfter)
            {
                return "Build Afterwards: On";
            }

            return "Build Afterwards: Off";
        }

        // Every one, whatever its age, or none where every one is ticked.
        void TickAll()
        {
            var tick = !EveryTicked();
            foreach (var row in updates)
            {
                row.Ticked = tick;
            }

            Warn();
        }

        void ChooseAge()
        {
            var ages = NugetPreview.MinPublishAges(settings.NuGetMinPublishAgeHours);
            var items = ages
                .Select((hours, index) => new MenuEntry(index + 1, NugetPreview.AgeText(hours), Checked: hours == settings.NuGetMinPublishAgeHours))
                .ToList();
            DrawNow?.Invoke();
            var at = Pointer ?? new PointF(Size.Width / 2, Size.Height / 2);
            var chosen = head.Menu(items, at.X, at.Y);
            if (chosen <= 0 ||
                chosen > ages.Count)
            {
                return;
            }

            settings.NuGetMinPublishAgeHours = ages[chosen - 1];
            settings.Save();
            foreach (var row in updates)
            {
                if (row.Value is PackageChange change)
                {
                    row.Ticked = NugetTarget.HasReachedMinPublishAge(change, settings.NuGetMinPublishAgeHours, time);
                }
            }

            Warn();
        }

        // Those ticked that haven't reached their minimum publish age, by hand, are said.
        void Warn()
        {
            if (picker is not { } shown ||
                shown.Rows != rows)
            {
                return;
            }

            var tooNew = updates
                .Where(_ => _.Ticked)
                .Select(_ => _.Value)
                .OfType<PackageChange>()
                .Where(_ => !NugetTarget.HasReachedMinPublishAge(_, settings.NuGetMinPublishAgeHours, time))
                .Select(_ => _.Package)
                .Distinct()
                .ToList();
            shown.Message = tooNew.Count switch
            {
                0 => null,
                1 => $"{tooNew[0]} is ticked though its version hasn’t reached its minimum publish age.",
                _ => $"Ticked though their versions haven’t reached their minimum publish age: {string.Join(", ", tooNew)}."
            };
            Dirty = true;
        }
    }

    List<PickRow> NugetRows(CodeCommands.NugetRun preview, DateTimeOffset time)
    {
        var rows = new List<PickRow>();
        foreach (var file in preview.Changes.GroupBy(_ => _.File, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(
                new(Path.GetRelativePath(preview.Folder, file.Key).Replace('\\', '/'))
                {
                    Heading = true
                });
            foreach (var change in file)
            {
                rows.Add(
                    new(change.Package)
                    {
                        Note = $"{change.From} → {NugetPreview.To(change)}",
                        Detail = NugetPreview.Published(change, time),
                        Ticked = NugetTarget.HasReachedMinPublishAge(change, settings.NuGetMinPublishAgeHours, time),
                        Value = change
                    });
            }
        }

        return rows;
    }

    /// <summary>
    /// Git Purge: deletes what git doesn't track, ignored files too, in the folder shown where
    /// it is in a repository, or in every repository under it. What will go is found first, in
    /// the Actions panel, then asked about, saying how much, with where it goes: the Trash, or
    /// deleted for good, whichever the settings prefer being the first button.
    /// </summary>
    void Purge()
    {
        const string title = "Git purge";
        var folder = Tab.Folder;

        // A repository is looked for no further up than the code folder, or, with none set,
        // than the one git said the folder is in.
        var code = settings.CodeDirectory ?? Tab.Git.Repo ?? folder;
        var permanent = settings.PurgePermanently;
        var keep = settings.PurgeKeeps;
        Read(
            () => GitPurge.Folders(folder, code),
            folders =>
            {
                if (folders.Count == 0)
                {
                    Tell($"No git repositories in “{BrowserTab.NameOf(folder)}”", "Git Purge deletes what git doesn’t track, so is for a folder in a repository, or one holding some.");
                    return;
                }

                if (Busy(title, folders))
                {
                    return;
                }

                Act(
                    title,
                    [folder],
                    (progress, _) => GitPurge.Run(folders, Remover, permanent, progress, question => AskPurge(question, permanent), keep, purgeWords),
                    entry => Finished(entry, null));
            });
    }

    // Asked on the main thread, from the thread the purge has got to, which waits on it.
    GitPurge.Answer AskPurge(string question, bool permanent)
    {
        var answered = new TaskCompletionSource<GitPurge.Answer>();
        work.OnMain(() =>
        {
            try
            {
                answered.SetResult(Ask());
            }
            catch (Exception exception)
            {
                answered.SetException(exception);
            }
        });
        return answered.Task.GetAwaiter().GetResult();

        GitPurge.Answer Ask()
        {
            List<string> buttons = ["Move to Trash", "Delete Permanently", "Cancel"];
            if (permanent)
            {
                buttons = ["Delete Permanently", "Move to Trash", "Cancel"];
            }

            var answer = head.Ask("Git Purge", question.TrimEnd(), buttons, true);
            if (answer < 0 ||
                answer > 1)
            {
                return GitPurge.Answer.Cancel;
            }

            if (buttons[answer] == "Move to Trash")
            {
                return GitPurge.Answer.RecycleBin;
            }

            return GitPurge.Answer.Permanently;
        }
    }

    GitPurge.Remover Remover(bool permanent)
    {
        if (permanent)
        {
            return GitPurge.Outright;
        }

        return ToTrash;
    }

    // To the Trash, one at a time, on the main thread, which is where Finder is asked. What
    // has gone since the dry run, removed by a build say, is as good as purged.
    Task<IReadOnlyList<GitPurge.Failure>> ToTrash(IReadOnlyList<string> paths, IProgress<string>? progress)
    {
        progress?.Report($"Moving {GitPurge.Items(paths.Count)} to the Trash");
        var done = new TaskCompletionSource<IReadOnlyList<GitPurge.Failure>>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.OnMain(() =>
        {
            try
            {
                var failures = paths
                    .Where(_ => (File.Exists(_) || Directory.Exists(_)) && head.Trash(_) == null)
                    .Select(_ => new GitPurge.Failure(_, "Not moved to the Trash"))
                    .ToList();
                done.SetResult(failures);
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        });
        return done.Task;
    }
}
