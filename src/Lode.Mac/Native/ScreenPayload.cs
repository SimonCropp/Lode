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
    LodeField[] fields = new LodeField[8];
    int fieldCount;
    LodeString title;
    LodeString drag;
    int drop;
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

        fieldCount = Fit(ref fields, canvas.Fields.Count);
        for (var index = 0; index < fieldCount; index++)
        {
            var field = canvas.Fields[index];
            var flags = 0;
            if (field.Multiline)
            {
                flags |= 1;
            }

            if (field.Focused)
            {
                flags |= 2;
            }

            fields[index] = new()
            {
                Id = field.Id,
                X = field.Bounds.X,
                Y = field.Bounds.Y,
                Width = field.Bounds.Width,
                Height = field.Bounds.Height,
                Text = Add(field.Text),
                Color = field.Color,
                Font = (int) field.Font,
                Flags = flags,
                Revision = field.Revision
            };
        }

        title = Add(canvas.Title);
        // A zero byte between one path and the next, which no path has in it.
        drag = Add(string.Join('\0', canvas.Drag));
        drop = (int) canvas.Drop;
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
        fixed (LodeField* fieldsStart = fields)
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
                Dark = dark ? 1 : 0,
                Fields = fieldsStart,
                FieldCount = fieldCount,
                Drag = drag,
                Drop = drop
            };
            return send(&screen);
        }
    }

    public int Present(int window) =>
        With(_ => LodeUi.Present(window, _));

    public int Draw(int window) =>
        With(_ => LodeUi.Draw(window, _));

    public int Capture(int width, int height, string pngPath) =>
        With(_ => LodeUi.Capture(_, width, height, pngPath));
}
