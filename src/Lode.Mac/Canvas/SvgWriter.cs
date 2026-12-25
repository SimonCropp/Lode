/// <summary>
/// A canvas as an SVG document, which any browser shows, so a test's snapshot of the window can
/// be looked at on a machine with no Mac. It stands in for liblode_ui: a symbol is drawn as a
/// character that reads like it, a file's icon as a square, a picture as a hatched one, what a
/// box to type in says as text, and text is cut short by the measure the layout used. Not what
/// a Mac draws to the pixel, but everything is where the model put it.
/// </summary>
static class SvgWriter
{
    // What reads like each SF Symbol the window uses. One not listed is drawn as a dot, with its
    // name beside it in the markup.
    static Dictionary<string, string> glyphs = new()
    {
        ["chevron.left"] = "‹",
        ["chevron.right"] = "›",
        ["chevron.forward"] = "›",
        ["chevron.up"] = "▴",
        ["chevron.down"] = "▾",
        ["arrow.up"] = "↑",
        ["arrow.up.forward"] = "↗",
        ["arrow.down"] = "↓",
        ["arrow.up.and.down"] = "↕",
        ["ellipsis.circle"] = "⋯",
        ["arrow.up.to.line"] = "⤒",
        ["arrow.down.to.line"] = "⤓",
        ["doc"] = "▯",
        ["arrow.triangle.2.circlepath"] = "⟳",
        ["xmark"] = "×",
        ["plus"] = "+",
        ["person.badge.plus"] = "☺",
        ["house"] = "⌂",
        ["folder"] = "▭",
        ["externaldrive"] = "▤",
        ["arrow.triangle.branch"] = "⑂",
        ["checkmark"] = "✓",
        ["exclamationmark.triangle"] = "⚠",
        ["slash.circle"] = "⊘",
        ["magnifyingglass"] = "⌕",
        ["cloud"] = "☁",
        ["lock"] = "▣",
        ["book.closed"] = "▮",
        ["arrow.down.circle"] = "⇩",
        ["tray.and.arrow.down"] = "⤓",
        ["pin"] = "⚲",
        ["clock"] = "◷"
    };

    public static string Write(Canvas canvas, ITextMeasure measure)
    {
        var builder = new StringBuilder();
        var width = Number(canvas.Size.Width);
        var height = Number(canvas.Size.Height);
        builder.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" font-family=\"-apple-system, 'Segoe UI', sans-serif\">\n");
        builder.Append($"  <title>{Escape(canvas.Title)}</title>\n");
        builder.Append($"  <rect width=\"{width}\" height=\"{height}\"{Paint("fill", canvas.Background)}/>\n");
        foreach (var item in canvas.Items)
        {
            Write(builder, item, measure);
        }

        foreach (var scroller in canvas.Scrollers)
        {
            Write(builder, scroller, canvas.Dark);
        }

        foreach (var field in canvas.Fields)
        {
            Write(builder, field, measure);
        }

        foreach (var tip in canvas.Tips)
        {
            builder.Append($"  <!-- tip {Box(tip.Bounds)}: {Escape(tip.Text).Replace("--", "- -")} -->\n");
        }

        builder.Append("</svg>\n");
        return builder.ToString();
    }

    static void Write(StringBuilder builder, CanvasItem item, ITextMeasure measure)
    {
        var bounds = item.Bounds;
        switch (item.Kind)
        {
            case ItemKind.Fill:
                builder.Append($"  <rect {Box(bounds)}{Radius(item.Radius)}{Paint("fill", item.Color)}/>\n");
                break;
            case ItemKind.Stroke:
                var edge = RectangleF.Inflate(bounds, -0.5f, -0.5f);
                builder.Append($"  <rect {Box(edge)}{Radius(item.Radius)} fill=\"none\"{Paint("stroke", item.Color)}/>\n");
                break;
            case ItemKind.Text:
                WriteText(builder, item, measure);
                break;
            case ItemKind.Symbol:
                var glyph = glyphs.GetValueOrDefault(item.Text, "•");
                var size = Math.Min(bounds.Width, bounds.Height);
                builder.Append($"  <text x=\"{Number(bounds.X + bounds.Width / 2)}\" y=\"{Number(bounds.Y + bounds.Height / 2)}\" font-size=\"{Number(size)}\" text-anchor=\"middle\" dominant-baseline=\"central\"{Paint("fill", item.Color)} data-symbol=\"{Escape(item.Text)}\">{glyph}</text>\n");
                break;
            case ItemKind.FileIcon:
                var opacity = item.Flags.HasFlag(ItemFlags.Dimmed) ? " opacity=\"0.5\"" : "";
                builder.Append($"  <rect {Box(RectangleF.Inflate(bounds, -1.5f, -1.5f))} rx=\"2\" fill=\"#8AB4F8\" stroke=\"#5F8DD3\"{opacity} data-icon=\"{Escape(item.Text)}\"/>\n");
                break;
            case ItemKind.Thumbnail:
                // As an icon, with a line across its foot for the picture there may be of it.
                var faint = item.Flags.HasFlag(ItemFlags.Dimmed) ? " opacity=\"0.5\"" : "";
                builder.Append($"  <rect {Box(RectangleF.Inflate(bounds, -1.5f, -1.5f))} rx=\"4\" fill=\"#8AB4F8\" stroke=\"#5F8DD3\"{faint} data-thumbnail=\"{Escape(item.Text)}\"/>\n");
                break;
            case ItemKind.Image:
                // Where the picture may be, with its corners joined: how big it is drawn is the
                // picture's to say, which only the renderer reads. By its file's name alone, as
                // the folder it is kept in is another on every machine.
                builder.Append($"  <rect {Box(RectangleF.Inflate(bounds, -0.5f, -0.5f))} fill=\"#B8C4D6\" stroke=\"#7F8FA6\" data-image=\"{Escape(Path.GetFileName(item.Text))}\"/>\n");
                builder.Append($"  <path d=\"M{Number(bounds.X)} {Number(bounds.Y)}L{Number(bounds.Right)} {Number(bounds.Bottom)}M{Number(bounds.Right)} {Number(bounds.Y)}L{Number(bounds.X)} {Number(bounds.Bottom)}\" stroke=\"#7F8FA6\"/>\n");
                break;
        }
    }

    // What a box says: one line centred down it, cut off at its edge rather than with an
    // ellipsis, or each of its lines from its top, as many as it has the height for.
    static void Write(StringBuilder builder, CanvasField field, ITextMeasure measure)
    {
        var bounds = field.Bounds;
        var focused = field.Focused ? " data-focused=\"true\"" : "";
        var (size, family) = FontOf(field.Font);
        var open = $"font-size=\"{size}\"{family} dominant-baseline=\"central\"{Paint("fill", field.Color)} data-field=\"{field.Id}\"{focused}";
        if (!field.Multiline)
        {
            var shown = field.Text;
            while (shown.Length > 0 &&
                   measure.Width(shown, field.Font) > bounds.Width)
            {
                shown = shown[..^1];
            }

            builder.Append($"  <text x=\"{Number(bounds.X)}\" y=\"{Number(bounds.Y + bounds.Height / 2)}\" {open}>{Escape(shown)}</text>\n");
            return;
        }

        const float lineHeight = 17;
        var lines = field.Text.Split('\n');
        if (lines.Length == 1 &&
            lines[0].Length == 0)
        {
            builder.Append($"  <text x=\"{Number(bounds.X)}\" y=\"{Number(bounds.Y + lineHeight / 2)}\" {open}></text>\n");
            return;
        }

        for (var index = 0; index < lines.Length; index++)
        {
            var y = bounds.Y + index * lineHeight;
            if (y + lineHeight > bounds.Bottom)
            {
                break;
            }

            builder.Append($"  <text x=\"{Number(bounds.X)}\" y=\"{Number(y + lineHeight / 2)}\" {open}>{Escape(Fitted(lines[index], bounds.Width, field.Font, false, measure))}</text>\n");
        }
    }

    static (int Size, string Family) FontOf(FontRole font) =>
        font switch
        {
            FontRole.Small => (11, ""),
            FontRole.Mono => (12, " font-family=\"ui-monospace, Menlo, Consolas, monospace\""),
            _ => (13, "")
        };

    static void WriteText(StringBuilder builder, CanvasItem item, ITextMeasure measure)
    {
        var bounds = item.Bounds;
        var text = Fitted(item.Text, bounds.Width, item.Font, item.Flags.HasFlag(ItemFlags.TruncateMiddle), measure);
        var (x, anchor) = item.Flags switch
        {
            _ when item.Flags.HasFlag(ItemFlags.Center) => (bounds.X + bounds.Width / 2, " text-anchor=\"middle\""),
            _ when item.Flags.HasFlag(ItemFlags.Right) => (bounds.Right, " text-anchor=\"end\""),
            _ => (bounds.X, "")
        };
        var (size, weight) = item.Font switch
        {
            FontRole.Bold => (13, " font-weight=\"bold\""),
            FontRole.Small => (11, ""),
            // Kept as typed: a line of code starts with the spaces it is indented by.
            FontRole.Mono => (12, " font-family=\"ui-monospace, Menlo, Consolas, monospace\" xml:space=\"preserve\""),
            _ => (13, "")
        };
        builder.Append($"  <text x=\"{Number(x)}\" y=\"{Number(bounds.Y + bounds.Height / 2)}\" font-size=\"{size}\"{weight}{anchor} dominant-baseline=\"central\"{Paint("fill", item.Color)}>{Escape(text)}</text>\n");
    }

    /// <summary>
    /// <paramref name="text"/>, or as much of it as fits in <paramref name="width"/> with an
    /// ellipsis where it was cut: at its end, or in its middle, as AppKit cuts a line.
    /// </summary>
    internal static string Fitted(string text, float width, FontRole font, bool middle, ITextMeasure measure)
    {
        if (measure.Width(text, font) <= width)
        {
            return text;
        }

        for (var kept = text.Length - 1; kept > 0; kept--)
        {
            var head = middle ? (kept + 1) / 2 : kept;
            var cut = $"{text[..head]}…{text[^(kept - head)..]}";
            if (measure.Width(cut, font) <= width)
            {
                return cut;
            }
        }

        return "…";
    }

    static void Write(StringBuilder builder, CanvasScroller scroller, bool dark)
    {
        if (scroller.Total <= scroller.Visible ||
            scroller.Total <= 0)
        {
            return;
        }

        var track = RectangleF.Inflate(scroller.Bounds, -3, -2);
        var knobHeight = Math.Max(20, track.Height * scroller.Visible / scroller.Total);
        var travelled = (float) scroller.Top / (scroller.Total - scroller.Visible);
        var knob = new RectangleF(track.X, track.Y + (track.Height - knobHeight) * travelled, track.Width, knobHeight);
        builder.Append($"  <rect {Box(knob)}{Radius(track.Width / 2)}{Paint("fill", dark ? 0x66FFFFFFu : 0x59000000u)} data-scroller=\"{scroller.Id}\"/>\n");
    }

    static string Box(RectangleF bounds) =>
        $"x=\"{Number(bounds.X)}\" y=\"{Number(bounds.Y)}\" width=\"{Number(bounds.Width)}\" height=\"{Number(bounds.Height)}\"";

    static string Radius(float radius) =>
        radius > 0 ? $" rx=\"{Number(radius)}\"" : "";

    // 0xAARRGGBB as SVG has it: the colour, and how opaque it is where it isn't entirely.
    static string Paint(string attribute, uint color)
    {
        var alpha = color >> 24;
        var paint = $" {attribute}=\"#{color & 0xFFFFFF:X6}\"";
        return alpha == 0xFF ? paint : $"{paint} {attribute}-opacity=\"{Number(alpha / 255f)}\"";
    }

    static string Number(float value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
