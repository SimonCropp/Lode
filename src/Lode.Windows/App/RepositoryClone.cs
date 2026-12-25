/// <summary>
/// Clones the repository a link names into the code folder, when it isn't there, with the git
/// the user has installed, so their credentials and SSH keys sign in as for a clone of their
/// own. The link then opens the clone, as it would had it been there already.
/// </summary>
static class RepositoryClone
{
    /// <summary>
    /// Offers to clone the repository <paramref name="link"/> names into
    /// <paramref name="codeFolder"/>, showing how far it has got, or to hand the link on to the
    /// app it was for, as Windows did before Lode took such links over. Its submodules, where it
    /// has any, are fetched once asked, saying where they come from, as a link from a web page
    /// could name any repository, and so its submodules any url. The clone, or the file in it the
    /// link names, once cloned, its submodules fetched or not; otherwise null.
    /// </summary>
    public static string? Offer(RepositoryLink link, string codeFolder, RepositoryLinks links)
    {
        // The clone runs off this thread, and tells the dialog how far it has got, and that it
        // has ended, through this. Before any window, nothing has put one here yet; and what was
        // here is put back once the dialog has gone.
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            return Ask(link, codeFolder, links);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>
    /// Each page of the dialog, once it shows. Tests click its buttons, as nobody can answer a
    /// dialog in them.
    /// </summary>
    internal static Action<TaskDialogPage>? PageShown;

    static string? Ask(RepositoryLink link, string codeFolder, RepositoryLinks links)
    {
        var destination = Destination(codeFolder, link);
        var app = link.Handler.App;
        var canForward = links.ForwardCommand(link.Handler) != null;
        var forwards = new List<TaskDialogButton>();
        string? cloned = null;

        var clone = new TaskDialogCommandLinkButton(
            "Clone it into the code folder",
            $"To {destination}, then open it in Lode.")
        {
            // The dialog stays, to show the clone going.
            AllowCloseDialog = false
        };
        var ask = new TaskDialogPage
        {
            Caption = "Lode",
            Heading = $"{link.Name} isn't cloned in the code folder",
            Text = $"Lode looked for it up to two levels into {codeFolder}.",
            AllowCancel = true,
            DefaultButton = clone,
            Buttons =
            {
                clone
            }
        };
        AddForward(ask);
        ask.Buttons.Add(TaskDialogButton.Cancel);
        ask.Created += (_, _) => PageShown?.Invoke(ask);
        clone.Click += (_, _) => ask.Navigate(Cloning());

        var answer = MessageBoxes.ShowDialog(ask, TaskDialogStartupLocation.CenterScreen);
        if (forwards.Contains(answer) &&
            !link.Forward(links))
        {
            MessageBoxes.Show($"{app} wouldn't start.", "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        return cloned;

        void AddForward(TaskDialogPage page)
        {
            if (!canForward)
            {
                return;
            }

            var forward = new TaskDialogCommandLinkButton($"Open the link in {app}");
            forwards.Add(forward);
            page.Buttons.Add(forward);
        }

        TaskDialogPage Cloning()
        {
            var url = RemoteSite.For(link.Remote)?.Url ?? link.Remote;
            return Working(
                $"Cloning {link.Name}",
                (progress, cancel) => GitClone.Clone(url, destination, link.Branch, progress, cancel),
                async (page, result, cancelled) =>
                {
                    if (result.Succeeded)
                    {
                        cloned = link.In(destination);

                        // A link from a web page could name any repository, and so its
                        // submodules any url: they are fetched only once asked, saying where
                        // from.
                        var submodules = await Task.Run(() => GitClone.SubmoduleUrls(destination), Cancel.None);
                        if (submodules.Count > 0)
                        {
                            page.Navigate(AskSubmodules(submodules));
                            return;
                        }

                        page.BoundDialog?.Close();
                        return;
                    }

                    if (cancelled)
                    {
                        page.BoundDialog?.Close();
                        return;
                    }

                    page.Navigate(Failed(result.Output));
                });
        }

        // The clone is there by now, and opens however this is answered, but for its submodules
        // being fetched first.
        TaskDialogPage AskSubmodules(IReadOnlyList<string> urls)
        {
            var fetch = new TaskDialogCommandLinkButton(
                "Fetch them",
                "And any they have in turn, then open it in Lode.")
            {
                // The dialog stays, to show them coming.
                AllowCloseDialog = false
            };
            var leave = new TaskDialogCommandLinkButton(
                "Open it without them",
                "Their folders stay empty: git submodule update --init --recursive fetches them later.");
            var from = string.Join(Environment.NewLine, urls.Select(_ => $"  {_}"));
            var page = new TaskDialogPage
            {
                Caption = "Lode",
                Heading = $"Fetch the submodules of {link.Name}?",
                Text = $"""
                        It is cloned, to {destination}. Its submodules come from:

                        {from}

                        A link from a web page can name any repository, so Lode asks before fetching them. Those they have in turn can't be seen until they are fetched.
                        """,
                AllowCancel = true,
                DefaultButton = fetch,
                Buttons =
                {
                    fetch,
                    leave
                }
            };
            page.Created += (_, _) => PageShown?.Invoke(page);
            fetch.Click += (_, _) => page.Navigate(FetchingSubmodules());
            return page;
        }

        // Cancelled, git is stopped, and the clone opens with what of them it fetched.
        TaskDialogPage FetchingSubmodules() =>
            Working(
                $"Fetching the submodules of {link.Name}",
                (progress, cancel) => GitClone.FetchSubmodules(destination, progress, cancel),
                (page, result, cancelled) =>
                {
                    if (result.Succeeded ||
                        cancelled)
                    {
                        page.BoundDialog?.Close();
                        return Task.CompletedTask;
                    }

                    page.Navigate(SubmodulesFailed(result.Output));
                    return Task.CompletedTask;
                });

        TaskDialogPage SubmodulesFailed(string output)
        {
            var page = new TaskDialogPage
            {
                Caption = "Lode",
                Heading = $"Cloned {link.Name}, but couldn't fetch its submodules",
                Text = GitClone.Reason(output),
                Icon = TaskDialogIcon.Warning,
                AllowCancel = true,
                Expander = new(output)
                {
                    CollapsedButtonText = "Show what git said",
                    ExpandedButtonText = "Hide what git said"
                },
                Buttons =
                {
                    new TaskDialogCommandLinkButton(
                        "Open it as it is",
                        "Their folders are empty: git submodule update --init --recursive fetches them once what stopped it is put right.")
                }
            };
            page.Created += (_, _) => PageShown?.Invoke(page);
            return page;
        }

        // A page showing git's progress at the work, with Cancel, which stops git, then what it
        // came to, and whether it was cancelled, given to what ends it.
        TaskDialogPage Working(string heading, Func<Action<string>, Cancel, CodeCommands.RepoResult> work, Func<TaskDialogPage, CodeCommands.RepoResult, bool, Task> ended)
        {
            var cancellation = new CancelSource();
            var cancel = TaskDialogButton.Cancel;

            // Git is stopped, and what it leaves taken care of, before the dialog goes.
            cancel.AllowCloseDialog = false;
            var page = new TaskDialogPage
            {
                Caption = "Lode",
                Heading = heading,
                Text = Showing(destination, "Starting git"),
                ProgressBar = new(TaskDialogProgressBarState.Marquee),
                AllowCancel = true,
                Buttons =
                {
                    cancel
                }
            };
            cancel.Click += (_, _) =>
            {
                cancel.Enabled = false;
                page.Text = Showing(destination, "Cancelling");
                cancellation.Cancel();
            };
            page.Created += async (_, _) =>
            {
                PageShown?.Invoke(page);
                IProgress<string> progress = new Progress<string>(line =>
                {
                    if (page.BoundDialog != null &&
                        !cancellation.IsCancellationRequested)
                    {
                        Show(page, destination, line);
                    }
                });

                // Cancel.None, not the token: the work watches the token itself, and cancelled,
                // ends having taken care of what it leaves, a clone what it cloned so far
                // deleted. Given the token, a Cancel before the work had started would have the
                // await throw instead, and nothing would close the dialog.
                var result = await Task.Run(
                    () => work(progress.Report, cancellation.Token),
                    Cancel.None);
                await ended(page, result, cancellation.IsCancellationRequested);
            };
            return page;
        }

        TaskDialogPage Failed(string output)
        {
            var page = new TaskDialogPage
            {
                Caption = "Lode",
                Heading = $"Couldn't clone {link.Name}",
                Text = GitClone.Reason(output),
                Icon = TaskDialogIcon.Warning,
                AllowCancel = true,
                Expander = new(output)
                {
                    CollapsedButtonText = "Show what git said",
                    ExpandedButtonText = "Hide what git said"
                }
            };
            AddForward(page);
            page.Buttons.Add(TaskDialogButton.Close);
            page.Created += (_, _) => PageShown?.Invoke(page);
            return page;
        }
    }

    static string Showing(string destination, string line) =>
        $"To {destination}{Environment.NewLine}{Environment.NewLine}{line}";

    static void Show(TaskDialogPage page, string destination, string line)
    {
        page.Text = Showing(destination, line);
        var bar = page.ProgressBar!;
        if (GitClone.Percent(line) is { } percent)
        {
            bar.State = TaskDialogProgressBarState.Normal;
            bar.Value = percent;
            return;
        }

        bar.State = TaskDialogProgressBarState.Marquee;
    }

    /// <summary>
    /// Where a clone of the repository <paramref name="link"/> names goes: a folder named for it
    /// at the top of <paramref name="codeFolder"/>, as GitHub Desktop names one. With that taken,
    /// by a fork of another owner say, one in a folder named for the owner, which is still near
    /// enough the top for the link to find. With that taken too, the name with a number.
    /// </summary>
    internal static string Destination(string codeFolder, RepositoryLink link) =>
        GitClone.Destination(codeFolder, link.Name);
}
