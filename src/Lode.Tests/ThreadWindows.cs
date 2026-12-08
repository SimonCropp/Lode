using System.Runtime.CompilerServices;

/// <summary>
/// The top level windows of a thread, each handed to visit in turn, as EnumThreadWindows
/// visits them, till visit returns false.
/// </summary>
static unsafe partial class ThreadWindows
{
    public static void Visit(uint thread, Func<IntPtr, bool> visit)
    {
        var handle = GCHandle.Alloc(visit);
        try
        {
            EnumThreadWindows(thread, &Visited, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Visited(IntPtr window, IntPtr parameter)
    {
        var visit = (Func<IntPtr, bool>) GCHandle.FromIntPtr(parameter).Target!;
        if (visit(window))
        {
            return 1;
        }

        return 0;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumThreadWindows(uint thread, delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> visit, IntPtr parameter);
}
