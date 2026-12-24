/// <summary>
/// A canvas as lode.h's structs: every string in one UTF-8 blob, and each list in an array, all
/// kept from one screen to the next so a frame allocates nothing once they have grown to fit.
/// They are pinned only for the length of a call: the renderer copies what it is handed before
/// it returns.
/// </summary>
sealed unsafe class ScreenPayload
{
    byte[] strings = new byte[16 * 1024];
    int stringsLength;

    // Where each string already in the blob is, so a symbol's name or a date that a hundred
    // rows share is written once.
    Dictionary<string, LodeString> known = [];

    LodeItem[] items = new LodeItem[1024];
    int itemCount;
    LodeScroller[] scrollers = new LodeScroller[4];
    int scrollerCount;
    LodeTip[] tips = new LodeTip[256];
    int tipCount;
    LodeString title;
    uint background;
    bool dark;
    int generation;

    delegate int Send(LodeScreen* screen);

    public void Build(Canvas canvas)
    {
        // A new generation with every build, which is what tells the renderer to draw it.
        generation++;
        stringsLength = 0;
        known.Clear();

        itemCount = Fit(ref items, canvas.Items.Count);
        for (var index = 0; index < itemCount; index++)
        {
            var item = canvas.Items[index];
            items[index] = new()
            {
                Kind = (int) item.Kind,
                X = item.Bounds.X,
                Y = item.Bounds.Y,
                Width = item.Bounds.Width,
                Height = item.Bounds.Height,
                Color = item.Color,
                Text = Add(item.Text),
                Font = (int) item.Font,
                Flags = (int) item.Flags,
                Radius = item.Radius
            };
        }

        scrollerCount = Fit(ref scrollers, canvas.Scrollers.Count);
        for (var index = 0; index < scrollerCount; index++)
        {
            var scroller = canvas.Scrollers[index];
            scrollers[index] = new()
            {
                Id = scroller.Id,
                X = scroller.Bounds.X,
                Y = scroller.Bounds.Y,
                Width = scroller.Bounds.Width,
                Height = scroller.Bounds.Height,
                Top = scroller.Top,
                Visible = scroller.Visible,
                Total = scroller.Total
            };
        }

        tipCount = Fit(ref tips, canvas.Tips.Count);
        for (var index = 0; index < tipCount; index++)
        {
            var tip = canvas.Tips[index];
            tips[index] = new()
            {
                X = tip.Bounds.X,
                Y = tip.Bounds.Y,
                Width = tip.Bounds.Width,
                Height = tip.Bounds.Height,
                Text = Add(tip.Text)
            };
        }

        title = Add(canvas.Title);
        background = canvas.Background;
        dark = canvas.Dark;
    }

    static int Fit<T>(ref T[] array, int count)
    {
        if (array.Length < count)
        {
            Array.Resize(ref array, Math.Max(count, array.Length * 2));
        }

        return count;
    }

    LodeString Add(string text)
    {
        if (text.Length == 0)
        {
            return default;
        }

        if (known.TryGetValue(text, out var added))
        {
            return added;
        }

        var length = Encoding.UTF8.GetByteCount(text);
        if (stringsLength + length > strings.Length)
        {
            Array.Resize(ref strings, Math.Max(strings.Length * 2, stringsLength + length));
        }

        Encoding.UTF8.GetBytes(text, strings.AsSpan(stringsLength));
        added = new()
        {
            Offset = stringsLength,
            Length = length
        };
        stringsLength += length;
        known[text] = added;
        return added;
    }

    int With(Send send)
    {
        fixed (byte* stringsStart = strings)
        fixed (LodeItem* itemsStart = items)
        fixed (LodeScroller* scrollersStart = scrollers)
        fixed (LodeTip* tipsStart = tips)
        {
            var screen = new LodeScreen
            {
                Generation = generation,
                Strings = stringsStart,
                StringsLength = stringsLength,
                Items = itemsStart,
                ItemCount = itemCount,
                Scrollers = scrollersStart,
                ScrollerCount = scrollerCount,
                Tips = tipsStart,
                TipCount = tipCount,
                Title = title,
                Background = background,
                Dark = dark ? 1 : 0
            };
            return send(&screen);
        }
    }

    public int Present() =>
        With(LodeUi.Present);

    public int Draw() =>
        With(LodeUi.Draw);

    public int Capture(int width, int height, string pngPath) =>
        With(_ => LodeUi.Capture(_, width, height, pngPath));
}
