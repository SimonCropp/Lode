// The structs of native/include/lode.h, field for field. Sequential layout with the platform's
// own packing is what a C compiler gives the header's, so the two agree without an offset being
// written down on either side. LodeAbiTests pins their sizes, which is what moves when a field
// is added to one side only.

// ReSharper disable RedundantUnsafeContext
[StructLayout(LayoutKind.Sequential)]
struct LodeString
{
    public int Offset;
    public int Length;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeItem
{
    public int Kind;
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public uint Color;
    public LodeString Text;
    public int Font;
    public int Flags;
    public float Radius;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeScroller
{
    public int Id;
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public int Top;
    public int Visible;
    public int Total;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeField
{
    public int Id;
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public LodeString Text;
    public uint Color;
    public int Font;
    public int Flags;
    public int Revision;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeTip
{
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public LodeString Text;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct LodeScreen
{
    public int Generation;
    public byte* Strings;
    public int StringsLength;
    public LodeItem* Items;
    public int ItemCount;
    public LodeScroller* Scrollers;
    public int ScrollerCount;
    public LodeTip* Tips;
    public int TipCount;
    public LodeString Title;
    public uint Background;
    public int Dark;
    public LodeField* Fields;
    public int FieldCount;
    public LodeString Drag;
    public int Drop;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeEvent
{
    public int Kind;
    public int Window;
    public int Id;
    public float X;
    public float Y;
    public int Clicks;
    public int Modifiers;
    public int Value;
    public float Amount;
    public int Precise;
    public LodeString Text;
}

[StructLayout(LayoutKind.Sequential)]
struct LodePlacement
{
    public int X;
    public int Y;
    public int Width;
    public int Height;
    public int Known;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct LodeInput
{
    public int SystemDark;
    public int Front;
    public LodeEvent* Events;
    public int EventCount;
    public byte* Strings;
    public int StringsLength;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeWindowState
{
    public float Width;
    public float Height;
    public float PointerX;
    public float PointerY;
    public int Minimized;
    public LodePlacement Placement;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeSpot
{
    public int ScreenX;
    public int ScreenY;
    public int Window;
    public float X;
    public float Y;
}

[StructLayout(LayoutKind.Sequential)]
struct LodeMenuItem
{
    public int Id;
    public int Parent;
    public int Flags;
    public LodeString Title;
    public LodeString Key;
    public int KeyModifiers;
}
