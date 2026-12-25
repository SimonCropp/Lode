// The boxes to type in. In the window each is the platform's own, over what is drawn, so the
// caret, a selection, undo, paste and an input method are the system's: the model draws the box,
// says what is in it, and is told what it says once that is typed over.

sealed partial class Browser
{
    /// <summary>
    /// What the keyboard is for: the rows, or one of the boxes. Each box's is its id to the
    /// renderer.
    /// </summary>
    internal enum Typing
    {
        Rows,
        Search,
        Find,
        Where,
        Replace,
        Summary,
        Description,
        Picker,
        DiffFind,
        CoAuthors
    }

    internal Typing TypingIn { get; private set; }

    // What each box says on the renderer's side, as far as is known here: what it last
    // reported, or what it was last handed. Handed anything else, the text goes with a
    // revision of its own, which is what has the renderer put it in the box.
    Dictionary<Typing, (string Text, int Revision)> handed = [];

    // The boxes the drawing under way has listed.
    HashSet<Typing> listed = [];

    bool HasKeyboard(Typing box)
    {
        if (picker != null)
        {
            return box == Typing.Picker;
        }

        return TypingIn == box;
    }

    // What a box says, where its text goes. Under a picker it is drawn as any text is: the
    // platform's box would be over the picker, where everything else of the window is under it.
    void Field(Canvas canvas, Typing box, RectangleF bounds, string text, bool multiline = false)
    {
        var palette = Palette;
        if (covered ||
            suggestionsTop != null)
        {
            if (!multiline)
            {
                if (ClearOfSuggestions(MiddleLine(bounds)))
                {
                    canvas.Text(bounds, text, palette.Text);
                }

                return;
            }

            DrawLines(canvas, bounds, text, palette.Text);
            return;
        }

        if (!handed.TryGetValue(box, out var known))
        {
            known = ("", 0);
        }

        if (known.Text != text)
        {
            known = (text, known.Revision + 1);
            handed[box] = known;
        }

        listed.Add(box);
        canvas.Fields.Add(new((int) box, bounds, text, palette.Text, Multiline: multiline, Focused: HasKeyboard(box), Revision: known.Revision));
    }

    const float fieldLine = 17;

    void DrawLines(Canvas canvas, RectangleF bounds, string text, uint color)
    {
        var y = bounds.Y;
        foreach (var line in text.Split('\n'))
        {
            var place = new RectangleF(bounds.X, y, bounds.Width, fieldLine);
            if (place.Bottom > bounds.Bottom ||
                !ClearOfSuggestions(place))
            {
                return;
            }

            canvas.Text(place, line, color);
            y += fieldLine;
        }
    }

    // Where the one line of a box that has no more is: half way down it.
    static RectangleF MiddleLine(RectangleF bounds) =>
        new(bounds.X, bounds.Y + (bounds.Height - fieldLine) / 2, bounds.Width, fieldLine);

    // A box that was not drawn is not typed in: the search box over the settings, or in a
    // window too narrow for it, or the summary once the pane it is in is put away. The keys
    // would otherwise go to a box that isn't there to show them.
    void EndFields()
    {
        if (picker == null &&
            TypingIn != Typing.Rows &&
            !listed.Contains(TypingIn))
        {
            TypingIn = Typing.Rows;
        }
    }

    // A box of one line says one line, whatever was pasted into it.
    static string OneLine(string text)
    {
        if (!text.AsSpan().ContainsAny('\r', '\n'))
        {
            return text;
        }

        return text.ReplaceLineEndings(" ");
    }

    void FieldChanged(Typing box, string text)
    {
        handed[box] = (text, handed.GetValueOrDefault(box).Revision);
        switch (box)
        {
            case Typing.Rows:
                return;
            case Typing.Picker:
                if (picker is { } shown)
                {
                    PickerTyped(shown, OneLine(text));
                }

                return;
            case Typing.Description:
                SetText(box, text.ReplaceLineEndings("\n"));
                return;
        }

        if (picker == null)
        {
            SetText(box, OneLine(text));
        }
    }

    // A click into a box, which is the platform's and never reaches the window as a press.
    void FieldFocused(Typing box)
    {
        if (picker != null ||
            box is Typing.Rows or Typing.Picker ||
            TypingIn == box)
        {
            return;
        }

        TypingIn = box;
        recalled = -1;
    }

    string TextOf(Typing box) =>
        box switch
        {
            Typing.Search => Tab.Filter,
            Typing.Find => findText,
            Typing.Where => whereText,
            Typing.Replace => replaceText,
            Typing.Summary => CommitDrafts.Of(Tab.Git.Repo).Summary,
            Typing.Description => CommitDrafts.Of(Tab.Git.Repo).Description,
            Typing.DiffFind => diffFindText,
            Typing.CoAuthors => CommitDrafts.Of(Tab.Git.Repo).CoAuthors,
            _ => ""
        };

    void SetText(Typing box, string text)
    {
        switch (box)
        {
            case Typing.Search:
                SetFilter(Tab, text);
                break;
            case Typing.Find:
                findText = text;
                break;
            case Typing.Where:
                whereText = text;
                break;
            case Typing.Replace:
                replaceText = text;
                PreviewAgain();
                break;
            case Typing.DiffFind:
                if (diffFindText != text)
                {
                    diffFindText = text;
                    FindInDiff();
                }

                break;
            case Typing.CoAuthors when Tab.Git.Repo is { } coRepo:
                CoAuthorsTyped(coRepo, text);
                break;
            case Typing.Summary when Tab.Git.Repo is { } repo:
                var draft = CommitDrafts.Of(repo);
                CommitDrafts.SetMessage(repo, text, draft.Description, draft.CoAuthors);
                break;
            case Typing.Description when Tab.Git.Repo is { } repo:
                var described = CommitDrafts.Of(repo);
                CommitDrafts.SetMessage(repo, described.Summary, text, described.CoAuthors);
                break;
        }
    }

    // A box: its edge, lit while it has the keyboard, what it is for while it says nothing,
    // and where what it says goes.
    void DrawBox(Canvas canvas, RectangleF bounds, Typing box, string placeholder, string symbol = "", float rightInset = 0, bool multiline = false)
    {
        var palette = Palette;
        var focused = HasKeyboard(box) && !covered;
        var text = TextOf(box);
        canvas.Fill(bounds, palette.Background, 6);
        canvas.Stroke(bounds, focused ? palette.Accent : palette.Edge, 6);
        var left = bounds.X + 8;
        if (symbol.Length > 0)
        {
            canvas.Symbol(new(bounds.X + 7, bounds.Y + (bounds.Height - 14) / 2, 14, 14), symbol, palette.Dim);
            left = bounds.X + 28;
        }

        var area = new RectangleF(left, bounds.Y, bounds.Right - left - 8 - rightInset, bounds.Height);
        var first = area;
        var line = MiddleLine(area);
        if (multiline)
        {
            area = new(left, bounds.Y + 5, area.Width, Math.Max(0, bounds.Height - 10));
            first = new(area.X, area.Y, area.Width, fieldLine);
            line = first;
        }

        if (text.Length == 0 &&
            ClearOfSuggestions(line))
        {
            canvas.Text(first, placeholder, palette.Dim);
        }

        Field(canvas, box, area, text, multiline);
        hits.Add(new(bounds, HitKind.Box, (int) box, Tab: Tab));
    }

    void BoxKey(InputEvent input)
    {
        var box = TypingIn;
        if (box == Typing.CoAuthors)
        {
            CoAuthorsKey(input);
            return;
        }

        var text = TextOf(box);
        switch (input.Id)
        {
            case KeyCodes.Escape:
                switch (box)
                {
                    case Typing.Search:
                        SetFilter(Tab, "");
                        TypingIn = Typing.Rows;
                        break;
                    case Typing.Summary or Typing.Description:
                        TypingIn = Typing.Rows;
                        break;
                    case Typing.DiffFind:
                        CloseDiffFind();
                        break;
                    default:
                        CloseFind();
                        break;
                }

                return;
            case KeyCodes.Tab when box is Typing.Summary or Typing.Description:
                TypingIn = NextCommitBox(box, input.Modifiers.HasFlag(InputModifiers.Shift));
                return;
            case KeyCodes.Return or KeyCodes.Enter when box == Typing.Summary:
                // On to what the commit says under its summary: Command and Return commits.
                TypingIn = Typing.Description;
                return;
            case KeyCodes.Return or KeyCodes.Enter when box == Typing.Search:
                // With Option, what was typed is looked for inside the files instead.
                TypingIn = Typing.Rows;
                if (input.Modifiers.HasFlag(InputModifiers.Option) &&
                    text.Length > 0)
                {
                    FindInside(text);
                }

                return;
            case KeyCodes.Return or KeyCodes.Enter when box is Typing.Find or Typing.Where or Typing.Replace:
                RunFind();
                return;
            case KeyCodes.Return or KeyCodes.Enter when box == Typing.DiffFind:
                StepDiffFind(!input.Modifiers.HasFlag(InputModifiers.Shift));
                return;
            case KeyCodes.Up or KeyCodes.Down or KeyCodes.PageUp or KeyCodes.PageDown or KeyCodes.Home or KeyCodes.End when box == Typing.DiffFind:
                // The diff is still scrolled by the keys the box has no use for.
                if (ShownDiff is { } scrolled)
                {
                    DiffKey(scrolled, input);
                }

                return;
            case KeyCodes.Tab when box is Typing.Find or Typing.Where or Typing.Replace:
                NextBox(input.Modifiers.HasFlag(InputModifiers.Shift));
                return;
            case KeyCodes.Down when box == Typing.Search:
                TypingIn = Typing.Rows;
                Move(Tab, 1, false);
                return;
            case KeyCodes.Up when box is Typing.Find or Typing.Where or Typing.Replace:
                Recall(box, 1);
                return;
            case KeyCodes.Down when box is Typing.Find or Typing.Where or Typing.Replace:
                Recall(box, -1);
                return;
        }
    }
}
