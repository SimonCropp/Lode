/// <summary>
/// What the tray icon says after an update.
/// </summary>
sealed record UpdateNotice(string Title, string Message, ToolTipIcon Icon);

static class UpdateNotices
{
    /// <summary>
    /// What to say about the update that started this Lode, or null when none did (see
    /// <see cref="Updates.TakeOutcome"/>). Said once, since asking takes it.
    /// </summary>
    public static UpdateNotice? Report(this Updates updates) =>
        updates.TakeOutcome()?.Notice(updates.Current.ToNormalizedString());

    /// <summary>
    /// The notice about this outcome. A success says the version rather than what the tool said,
    /// because the Lode showing it is the one the update started: it is the installed one, whether
    /// the update moved it or found it already current. And it is not shown as a warning, which
    /// would make an update that worked look like one that had not. A failure says the
    /// <see cref="ToolUpdateOutcome.Reason"/>.
    /// </summary>
    /// <param name="version">The version running, which is the installed one.</param>
    public static UpdateNotice Notice(this ToolUpdateOutcome outcome, string version)
    {
        if (outcome.Succeeded)
        {
            return new("Lode updated", $"Now running {version}.", ToolTipIcon.Info);
        }

        return new("Lode did not update", outcome.Reason, ToolTipIcon.Warning);
    }
}
