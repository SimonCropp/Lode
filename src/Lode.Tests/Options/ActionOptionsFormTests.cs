[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class ActionOptionsFormTests
{
    // OK with nothing changed writes nothing down, so the pages of Options have nothing to
    // Reset, nor is any window told of a change.
    [Test]
    public async Task OkWithNothingChangedChangesNothing()
    {
        var settings = new Settings();
        var applied = new List<SettingsChange>();
        using (Answering(_ => DialogResult.OK))
        {
            ActionOptionsForm.Open(null, settings, "gitPull", applied.Add);
        }

        await Assert.That(settings.Actions).IsEmpty();
        await Assert.That(applied).IsEmpty();
    }

    // A tick in Menu options changes the menu alone, the button staying as it was, and every
    // window is told.
    [Test]
    public async Task MenuOptionsLeaveTheButton()
    {
        var settings = new Settings();
        var applied = new List<SettingsChange>();
        using (Answering(_ =>
               {
                   _.Tick("menuNested").Checked = false;
                   return DialogResult.OK;
               }))
        {
            ActionOptionsForm.Open(null, settings, "gitPull", applied.Add);
        }

        await Assert.That(settings.NestsInMenu("gitPull")).IsFalse();
        await Assert.That(settings.ShowsInMenu("gitPull")).IsTrue();
        await Assert.That(settings.ShowsAsButton("gitPull")).IsTrue();
        await Assert.That(settings.NestsButton("gitPull")).IsTrue();
        await Assert.That(applied).IsEquivalentTo([SettingsChange.Actions]);
    }

    static Scope Answering(Func<ActionOptionsForm, DialogResult> answer)
    {
        var showing = ActionOptionsForm.Showing;
        ActionOptionsForm.Showing = (form, _) => answer(form);
        return new(() => ActionOptionsForm.Showing = showing);
    }

    sealed class Scope(Action end) : IDisposable
    {
        public void Dispose() =>
            end();
    }

#if DEBUG
    // Git pull, a button and in the right-click menus, nested under Git in both, as at first.
    [Test]
    public Task NestedAction() =>
        Capture("gitPull");

    // Properties has no parent, so nothing to nest under.
    [Test]
    public Task ActionWithoutAParent() =>
        Capture("properties");

    static async Task Capture(string id)
    {
        using var form = new QuietForm(new(), LodeActions.Find(id)!);
        form.Show();
        Application.DoEvents();
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }
#endif

    sealed class QuietForm(Settings settings, LodeActions.Definition action) :
        ActionOptionsForm(settings, action)
    {
        protected override bool ShowWithoutActivation => true;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
        }
    }
}
