// Whether a newer Lode is on NuGet, and the update to it: the core's Updates, which asks once a
// day, shown as a notice in the status line and asked for from the application menu. The
// update closes Lode, which a shell waits for before it runs dotnet tool update and starts Lode
// again, with the tabs it had.

sealed partial class Browser
{
    /// <summary>
    /// The one the app made for this copy. Until it has, and in tests but where one is given,
    /// one that finds nothing and never asks.
    /// </summary>
    internal Updates Updates { get; set; } = Updates.Instance;

    /// <summary>
    /// The check for updates started last from the menu, done once the window has said what it
    /// found, which is what a test waits on.
    /// </summary>
    internal Task UpdateChecked { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Has the window drawn again, for what the update check found, on the main thread.
    /// </summary>
    public void Redraw() =>
        Dirty = true;

    // What the status line says of an update: that there is one, which a click starts.
    string? UpdateNotice()
    {
        if (Updates.Available is not { } available)
        {
            return null;
        }

        return $"Update to Lode {available.ToNormalizedString()}";
    }

    /// <summary>
    /// Check for Updates: offers the update where a newer Lode is known, and otherwise asks
    /// NuGet now and says what it found.
    /// </summary>
    void CheckForUpdates()
    {
        if (Updates.Tool == null)
        {
            Tell(
                "This copy of Lode isn’t updated from here",
                $"Lode {Updates.Current.ToNormalizedString()} wasn’t installed with dotnet tool install, which is what an update replaces: a build’s output has nothing to update.");
            return;
        }

        if (Updates.Available != null)
        {
            OfferUpdate();
            return;
        }

        if (Updates.Checking)
        {
            return;
        }

        UpdateChecked = Check();

        async Task Check()
        {
            await Updates.Check();
            var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            work.OnMain(() =>
            {
                try
                {
                    Checked();
                }
                finally
                {
                    told.SetResult();
                }
            });
            await told.Task;
        }

        void Checked()
        {
            Dirty = true;
            if (Updates.Available != null)
            {
                OfferUpdate();
                return;
            }

            if (Updates.Error is { } error)
            {
                head.Ask("Lode couldn’t check for updates", error, ["OK"], true);
                return;
            }

            Tell("Lode is up to date", $"{Updates.Current.ToNormalizedString()} is the newest version.");
        }
    }

    void OfferUpdate()
    {
        if (Updates.Available is not { } available)
        {
            return;
        }

        if (head.Ask(
                $"Lode {available.ToNormalizedString()} is available",
                $"This is {Updates.Current.ToNormalizedString()}. Updating closes Lode, runs dotnet tool update, and opens Lode again with the tabs it has now.",
                ["Update and Reopen", "Later"],
                false) != 0)
        {
            return;
        }

        // Not over something part way: closing would cut it short.
        var running = actions().FirstOrDefault(_ => _.State == ActionLog.State.Running);
        if (running != null)
        {
            Tell($"{running.Title} is still under way in “{running.FolderName}”", "Lode can be updated once it has finished.");
            return;
        }

        try
        {
            Updates.Apply();
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    InvalidOperationException or
                    IOException)
        {
            head.Ask("Lode couldn’t start the update", exception.Message, ["OK"], true);
            return;
        }

        // The shell waits for Lode to go, and the loop ends with every window closed: each is
        // saved, for the Lode the update starts to open again.
        End();
    }

    /// <summary>
    /// Says how the update that started this Lode went, where one did: in the status line
    /// where it worked, and as a warning, with what the tool said, where it didn't. Asked once
    /// as Lode starts, as asking takes it.
    /// </summary>
    public void ReportUpdate()
    {
        if (Updates.TakeOutcome() is not { } outcome)
        {
            return;
        }

        if (outcome.Succeeded)
        {
            lastOutcome = $"Lode updated: now running {Updates.Current.ToNormalizedString()}";
            Dirty = true;
            return;
        }

        head.Ask("Lode did not update", outcome.Reason, ["OK"], true);
    }
}
