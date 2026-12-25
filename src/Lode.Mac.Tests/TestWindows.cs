/// <summary>
/// Several windows over one test's folders, as the model has them. The head's part is the
/// test's: each window asked for is noted with where it was to go, as are those brought
/// forward and those shut, and where a point is on the screen is whatever the test says.
/// </summary>
sealed class TestWindows : IDisposable
{
    public TestWindow First { get; }

    public BrowserWindows Windows { get; }

    /// <summary>
    /// Every window asked for, the first included, in the order asked.
    /// </summary>
    public List<TestWindow> Opened { get; } = [];

    public List<Rectangle?> Places { get; } = [];

    public List<Browser> Raised { get; } = [];

    public List<Browser> Shut { get; } = [];

    /// <summary>
    /// What a point is over, and where it is on the screen, for a tab dragged off its row.
    /// </summary>
    public BrowserWindows.Spot Spot { get; set; }

    /// <param name="started">
    /// Whether the first window is up already, as a Lode that has started has it. False for a
    /// test of what a start opens, which starts the windows itself.
    /// </param>
    public TestWindows(TestWindow first, bool started = true)
    {
        First = first;
        var own = started;
        Windows = new(
            first.Settings,
            place =>
            {
                // The first asked for is the test's own window, with its tab on its folder.
                var window = first;
                if (!own)
                {
                    window = first.Another();
                }

                own = false;
                Opened.Add(window);
                Places.Add(place);
                return window.Browser;
            })
        {
            SpotOf = (_, _) => Spot,
            Raise = Raised.Add,
            Shut = Shut.Add
        };
        if (started)
        {
            Windows.Start([]);
        }
    }

    /// <summary>
    /// Another window, opened from the first on the folder it shows.
    /// </summary>
    public TestWindow New()
    {
        First.Run(Browser.Command.NewWindow);
        return Opened[^1];
    }

    public string Front => string.Join(", ", Windows.Front?.Tabs.Select(_ => _.Title) ?? []);

    public void Dispose() =>
        First.Dispose();
}
