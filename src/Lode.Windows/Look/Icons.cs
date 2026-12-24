/// <summary>
/// The toolbar and address bar icons: glyphs of Segoe Fluent Icons, the icon font Windows 11
/// and File Explorer use, so no images ship with Lode. Windows 10 has no Segoe Fluent Icons;
/// there the same code points come from its predecessor, Segoe MDL2 Assets. Each icon is drawn
/// to a bitmap once per size and colour.
/// </summary>
static class Icons
{
    // Code points shared by Segoe Fluent Icons and Segoe MDL2 Assets.
    public const char New = '\uECC8';
    public const char Sort = '\uE8CB';
    public const char Undo = '\uE7A7';
    public const char Redo = '\uE7A6';
    public const char Cut = '\uE8C6';
    public const char Copy = '\uE8C8';
    public const char Paste = '\uE77F';
    public const char Rename = '\uE8AC';
    public const char Delete = '\uE74D';

    public const char Terminal = '\uE756';

    // A wrench, as Explorer's Properties has.
    public const char Properties = '\uE90F';

    public const char ThisPC = '\uE7F4';

    // A machine on the network, at the top of a share's path in the address bar.
    public const char Network = '\uE968';
    public const char ChevronDown = '\uE70D';

    public const char ChevronUp = '\uE70E';

    // This PC's own entries: Manage, and mapping a network drive or disconnecting one.
    public const char Manage = '\uE912';
    public const char MapDrive = '\uE8CE';

    public const char DisconnectDrive = '\uE8CD';

    // A triangle over a bar, as an eject button has.
    public const char Eject = '\uF847';
    public const char Open = '\uE8E5';
    public const char OpenInNewTab = '\uE8A7';

    public const char Edit = '\uE70F';

    // A play button, for running a script.
    public const char Run = '\uE768';

    public const char OpenWith = '\uE7AC';

    // A window with a shield, as Windows marks what runs elevated.
    public const char AdminTerminal = '\uE7EF';

    // Not a glyph of either font, which have no Claude: an eight spoked asterisk, which neither
    // has either, stands for Claude's symbol, drawn from its outline. See claudeOutline.
    public const char Claude = '\u2733';

    // A robot, for the coding agents.
    public const char Agent = '\uE99A';

    // A page, for the actions on files themselves.
    public const char Document = '\uE8A5';
    public const char Shortcut = '\uE71B';
    public const char CopyAsPath = '\uE62F';

    public const char Folder = '\uE8B7';

    // A folder with a zip down it, as Explorer's Compress to ZIP file and Extract All have.
    public const char Zip = '\uF012';

    public const char Git = '\uE895';

    // Not a glyph of either font, which have no git branch: U+2387, the alternative key symbol,
    // which shell prompts show a branch with, stands for one, drawn as GitHub's is: a trunk
    // between two commits, and a branch into it from a third. See DrawBranch.
    public const char Branch = '\u2387';

    public const char Pull = '\uE896';

    // A cloud with an arrow down out of it: what origin has, learned without taking it.
    public const char Fetch = '\uEBD3';

    public const char Push = '\uE898';

    // An arrow round in a circle: a fork brought up to date with the repository it was made
    // from. Git's own, two arrows chasing each other, is the Git submenu's.
    public const char SyncFork = '\uE72C';

    public const char Tag = '\uE8EC';

    // Two arrows, one each way.
    public const char SwitchBranch = '\uE8AB';

    // The default branch brought down into the branch checked out: an arrow down.
    public const char UpdateFromDefault = '';

    // The branch checked out taken up into another: an arrow up, as Update from default branch
    // brings one down.
    public const char MergeInto = '';

    // A branch's commits offered up into another, on the site: Merge current branch into's.
    public const char PullRequest = MergeInto;

    // Arrows pointing in on each other: a branch's commits squashed into one.
    public const char Squash = '';

    // Two arrows round, as Repeat all has: a branch's commits played again on top of another.
    public const char Rebase = '';

    public const char Discard = '\uE7A7';

    // An eraser: the branches done with rubbed out. Purge has the broom.
    public const char CleanUpBranches = '\uE75C';

    // A broom.
    public const char Purge = '\uEA99';
    public const char Package = '\uE7B8';
    public const char Build = '\uE9F5';

    // A checklist: the updates found, to tick those to make.
    public const char Preview = '\uE9D5';

    // A circle struck through, as a no entry sign has: left out of package updates.
    public const char Exclude = '\uE733';
    public const char More = '\uE712';
    public const char NewTab = '\uE710';
    public const char NewWindow = '\uE737';
    public const char Reopen = '\uE7A7';
    public const char CommandPalette = '\uE765';
    public const char ShowHidden = '\uE890';

    public const char ShowSystem = '\uEA18';

    // The list's views: a grid of squares, and lines.
    public const char LargeIcons = '\uE8A9';
    public const char Details = '\uEA37';
    public const char Pin = '\uE718';
    public const char Unpin = '\uE77A';
    public const char Options = '\uE713';
    public const char About = '\uE946';

    public const char Exit = '\uE7E8';

    // A list, for Windows Explorer menu: the full Windows menu.
    public const char MoreOptions = '\uE8FD';

    // The pages of Options.
    public const char View = '\uE890';

    // A lightning bolt, for the actions the bar offers, and lines of a menu, for the right-click
    // menus'.
    public const char ButtonActions = '\uE945';
    public const char MenuActions = '\uE700';
    public const char Code = '\uE943';

    public const char FileExplorer = '\uEC50';

    // An arrow up, for the files a folder down listed at a repository's root too.
    public const char PromotedFiles = '\uE74A';

    // A chain link, for the links sites hand to desktop apps.
    public const char Links = '\uE71B';

    // Arrows round in a circle, as Windows Update has.
    public const char Updates = '\uE777';

    // A magnifier, as Explorer's search box has.
    public const char Search = '\uE721';

    // A wrench and screwdriver, for what most never need: where the settings are kept.
    public const char Advanced = '\uEC7A';

    // A menu entry's submenu, and a tick beside one that is on.
    public const char ChevronRight = '\uE76C';

    public const char CheckMark = '\uE73E';

    // A pencil, for what is uncommitted, and a clock turning back, for the commits.
    public const char Changes = '\uE70F';

    public const char History = '\uE81C';

    // A calendar, for History saying the date each commit was made, and a stopwatch, for its
    // saying how long ago.
    public const char Calendar = '\uE787';

    public const char Stopwatch = '\uE916';

    // A cloud, for cloning a repository from a site.
    public const char Clone = '\uE753';

    // An arrow to the right, as Forward has: between a renamed file's old name and its new one.
    public const char ArrowRight = '\uE72A';

    // A funnel, for narrowing a list to what matches.
    public const char Filter = '\uE71C';

    // Layers one on another, for changes put aside in a stash.
    public const char Stash = '\uE81E';

    // Lines of text, for a commit's description.
    public const char Description = '\uE8E4';

    // A person with a plus, as GitHub Desktop's, for who else wrote a commit.
    public const char CoAuthor = '\uE8FA';

    // A cross, for putting away the diff shown over the folder list.
    public const char Close = '\uE711';

    const string fluentIcons = "Segoe Fluent Icons";
    const string mdl2Assets = "Segoe MDL2 Assets";

    static ConcurrentDictionary<(char, int, int), Bitmap> cache = new();

    static Lazy<string> fontName = new(() =>
    {
        using var installed = new InstalledFontCollection();
        return FontName(installed.Families.Select(_ => _.Name));
    });

    /// <summary>
    /// Segoe Fluent Icons when it is among <paramref name="installed"/>, otherwise Segoe MDL2 Assets.
    /// </summary>
    internal static string FontName(IEnumerable<string> installed)
    {
        if (installed.Contains(fluentIcons, StringComparer.OrdinalIgnoreCase))
        {
            return fluentIcons;
        }

        return mdl2Assets;
    }

    /// <summary>
    /// The glyph as a square bitmap <paramref name="size"/> pixels across, in
    /// <paramref name="color"/>, on a transparent background. Cached: do not dispose it.
    /// </summary>
    public static Bitmap Bitmap(char glyph, int size, Color color) =>
        cache.GetOrAdd((glyph, size, color.ToArgb()), _ => Draw(glyph, size, color));

    static ConcurrentDictionary<(char, int, int, int), Bitmap> spacedCache = new();

    /// <summary>
    /// The glyph as <see cref="Bitmap(char, int, Color)"/> draws it, with <paramref name="gap"/>
    /// transparent pixels after it: for a button that shows text beside its icon, which a tool
    /// strip puts closer than Explorer does. Cached: do not dispose it.
    /// </summary>
    public static Bitmap Bitmap(char glyph, int size, Color color, int gap) =>
        spacedCache.GetOrAdd(
            (glyph, size, color.ToArgb(), gap),
            _ =>
            {
                var bitmap = new Bitmap(size + gap, size);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.DrawImageUnscaled(Bitmap(glyph, size, color), 0, 0);
                return bitmap;
            });

    static Bitmap Draw(char glyph, int size, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        if (glyph == Claude)
        {
            DrawOutline(graphics, claudeOutline, size, color);
            return bitmap;
        }

        if (glyph == Branch)
        {
            DrawBranch(graphics, size, color);
            return bitmap;
        }

        // ClearType needs an opaque background to blend with; this one is transparent.
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        DrawGlyph(graphics, glyph, new(0, 0, size, size), color);
        return bitmap;
    }

    static void DrawGlyph(Graphics graphics, char glyph, Rectangle bounds, Color color)
    {
        // Icon font glyphs fill the em square, so a font as many pixels high as the bounds fits it.
        using var font = new Font(fontName.Value, bounds.Height, GraphicsUnit.Pixel);
        using var brush = PaintWith.Brush(color);
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        // The font's line is a little taller than its glyphs, and with LineLimit a line taller
        // than the bounds draws nothing at all.
        format.FormatFlags &= ~StringFormatFlags.LineLimit;
        graphics.DrawString(glyph.ToString(), font, brush, bounds, format);
    }

    // Claude's symbol, the path of https://commons.wikimedia.org/wiki/File:Claude_AI_symbol.svg,
    // in a square 100 across.
    const string claudeOutline =
        "m19.6 66.5 19.7-11 .3-1-.3-.5h-1l-3.3-.2-11.2-.3L14 53l-9.5-.5-2.4-.5L0 49l.2-1.5 2-1.3 2.9.2 6.3.5 9.5.6 6.9.4L38 49.1h1.6l.2-.7-.5-.4-.4-.4L29 41l-10.6-7-5.6-4.1-3-2-1.5-2-.6-4.2 2.7-3 3.7.3.9.2 3.7 2.9 8 6.1L37 36l1.5 1.2.6-.4.1-.3-.7-1.1L33 25l-6-10.4-2.7-4.3-.7-2.6c-.3-1-.4-2-.4-3l3-4.2L28 0l4.2.6L33.8 2l2.6 6 4.1 9.3L47 29.9l2 3.8 1 3.4.3 1h.7v-.5l.5-7.2 1-8.7 1-11.2.3-3.2 1.6-3.8 3-2L61 2.6l2 2.9-.3 1.8-1.1 7.7L59 27.1l-1.5 8.2h.9l1-1.1 4.1-5.4 6.9-8.6 3-3.5L77 13l2.3-1.8h4.3l3.1 4.7-1.4 4.9-4.4 5.6-3.7 4.7-5.3 7.1-3.2 5.7.3.4h.7l12-2.6 6.4-1.1 7.6-1.3 3.5 1.6.4 1.6-1.4 3.4-8.2 2-9.6 2-14.3 3.3-.2.1.2.3 6.4.6 2.8.2h6.8l12.6 1 3.3 2 1.9 2.7-.3 2-5.1 2.6-6.8-1.6-16-3.8-5.4-1.3h-.8v.4l4.6 4.5 8.3 7.5L89 80.1l.5 2.4-1.3 2-1.4-.2-9.2-7-3.6-3-8-6.8h-.5v.7l1.8 2.7 9.8 14.7.5 4.5-.7 1.4-2.6 1-2.7-.6-5.8-8-6-9-4.7-8.2-.5.4-2.9 30.2-1.3 1.5-3 1.2-2.5-2-1.4-3 1.4-6.2 1.6-8 1.3-6.4 1.2-7.9.7-2.6v-.2H49L43 72l-9 12.3-7.2 7.6-1.7.7-3-1.5.3-2.8L24 86l10-12.8 6-7.9 4-4.6-.1-.5h-.3L17.2 77.4l-4.7.6-2-2 .2-3 1-1 8-5.5Z";

    // An SVG outline in a square 100 across, filled in the colour, inset as the font's glyphs
    // keep from their edges.
    static void DrawOutline(Graphics graphics, string outline, int size, Color color)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = SvgPath.Parse(outline);
        var scale = size * outlineFill / 100;
        var inset = (size - 100 * scale) / 2;
        using var matrix = new Matrix(scale, 0, 0, scale, inset, inset);
        path.Transform(matrix);
        using var brush = PaintWith.Brush(color);
        graphics.FillPath(brush, path);
    }

    const float outlineFill = 0.875f;

    // In a square 100 across: a ring for a commit at each end of the trunk, and one up to the
    // right, the branch curving down from it into the trunk. Filling more of the square than an
    // outline does, and its lines a little heavier than a pixel at the bar's size, so it weighs
    // as much as the font's glyphs beside it.
    static void DrawBranch(Graphics graphics, int size, Color color)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = size * 0.95f / 100;
        var inset = (size - 100 * scale) / 2;
        graphics.TranslateTransform(inset, inset);
        graphics.ScaleTransform(scale, scale);
        using var pen = PaintWith.Pen(color, 9.5f);
        // Each ring kept its half a line in from the edge.
        const float radius = 12;
        const float trunk = 25;
        const float top = 18;
        const float bottom = 82;
        const float branchX = 75;
        const float branchY = 32;
        graphics.DrawEllipse(pen, trunk - radius, top - radius, radius * 2, radius * 2);
        graphics.DrawEllipse(pen, trunk - radius, bottom - radius, radius * 2, radius * 2);
        graphics.DrawEllipse(pen, branchX - radius, branchY - radius, radius * 2, radius * 2);
        graphics.DrawLine(pen, trunk, top + radius, trunk, bottom - radius);
        graphics.DrawBezier(pen, branchX, branchY + radius, branchX, 60, trunk, 50, trunk, bottom - radius);
    }
}
