// Text docked across a page, as tall as it is wrapped at the page's width. Docking leaves a
// label that sizes itself as it sizes itself, which is on one line, so this one doesn't, but
// takes the height its text needs at the width docking gives it, again whenever that width,
// or what it shows, changes.

sealed class WrappingLabel : Label
{
    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        Fit();
    }

    protected override void OnTextChanged(EventArgs args)
    {
        base.OnTextChanged(args);
        Fit();
    }

    protected override void OnFontChanged(EventArgs args)
    {
        base.OnFontChanged(args);
        Fit();
    }

    protected override void OnPaddingChanged(EventArgs args)
    {
        base.OnPaddingChanged(args);
        Fit();
    }

    void Fit()
    {
        var height = GetPreferredSize(new(Width, 0)).Height;
        if (Height != height)
        {
            Height = height;
        }
    }
}
