/// <summary>
/// Something the user did, as the renderer reports it. Keep the kinds and modifiers in step with
/// LodeEventKind and LodeModifiers in lode.h.
/// </summary>
/// <param name="Id">A key's virtual key code, or a scrollbar's id, a command's or a box's, or
/// what a drop is to do, as a <see cref="DropKind"/>.</param>
/// <param name="Value">Where a scrollbar was moved to, in points down, or 1 for files dragged
/// that this window began the drag of.</param>
/// <param name="Amount">How far a wheel turned, down positive: in points where
/// <paramref name="Precise"/>, as a trackpad reports it, otherwise in lines.</param>
/// <param name="Text">What a key typed, if it typed anything, all a box now says, or the paths
/// of the files let go of, or the folders, files and links macOS handed Lode to open, with a zero
/// between one and the next.</param>
readonly record struct InputEvent(
    InputKind Kind,
    int Id = 0,
    float X = 0,
    float Y = 0,
    int Clicks = 1,
    InputModifiers Modifiers = InputModifiers.None,
    int Value = 0,
    float Amount = 0,
    bool Precise = false,
    string Text = "");

enum InputKind
{
    None = 0,
    MouseDown = 1,
    MouseUp = 2,
    MouseDragged = 3,
    RightDown = 4,
    Key = 5,
    Wheel = 6,
    ScrollTo = 7,
    Command = 8,
    Close = 9,
    Quit = 10,
    FieldChanged = 11,
    FieldFocused = 12,
    DragOver = 13,
    DragLeft = 14,
    Drop = 15,
    DragEnded = 16,
    Open = 17,
    WheelAcross = 18
}

[Flags]
enum InputModifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Option = 4,
    Command = 8
}

/// <summary>
/// The virtual key codes of the keys the window answers, which are the keyboard's positions
/// rather than its letters, and the same on every Mac.
/// </summary>
static class KeyCodes
{
    public const int Return = 36;
    public const int Tab = 48;
    public const int Space = 49;
    public const int Delete = 51;
    public const int Escape = 53;
    public const int Enter = 76;
    public const int Home = 115;
    public const int PageUp = 116;
    public const int F4 = 118;
    public const int End = 119;
    public const int PageDown = 121;
    public const int Left = 123;
    public const int Right = 124;
    public const int Down = 125;
    public const int Up = 126;
}
