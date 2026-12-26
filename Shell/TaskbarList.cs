using System.Runtime.InteropServices;

namespace Super.Launcher;

// ITaskbarList3, called through its function table: the project turns built-in COM off, so a COM interface type
// can't be used, and plain delegates over the table's slots need no unsafe code.
internal sealed class TaskbarList
{
    private const int HrInitSlot = 3;
    private const int SetProgressStateSlot = 10;
    private const int SetThumbnailTooltipSlot = 19;
    private const int ProgressNone = 0;
    private const int ProgressIndeterminate = 1;
    private static readonly Guid TaskbarListClass = new("56FDF344-FD6D-11d0-958A-006097C9A090");
    private static readonly Guid TaskbarList3Interface = new("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF");

    private readonly SetProgressStateCall _setProgressState;
    private readonly SetThumbnailTooltipCall _setTooltip;
    private readonly IntPtr _self;

    private TaskbarList(IntPtr self)
    {
        _self = self;
        _setProgressState = Slot<SetProgressStateCall>(self, SetProgressStateSlot);
        _setTooltip = Slot<SetThumbnailTooltipCall>(self, SetThumbnailTooltipSlot);
    }

    // Null when Windows has no taskbar list to give, as in a service session.
    public static TaskbarList? Create()
    {
        try
        {
            var clsid = TaskbarListClass;
            var iid = TaskbarList3Interface;
            if (Native.CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out var self) < 0 || self == IntPtr.Zero)
            {
                return null;
            }

            return Slot<HrInitCall>(self, HrInitSlot)(self) < 0 ? null : new TaskbarList(self);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException or ArgumentException)
        {
            return null;
        }
    }

    public void Show(IntPtr window, bool busy, string status)
    {
        _setProgressState(_self, window, busy ? ProgressIndeterminate : ProgressNone);
        _setTooltip(_self, window, status);
    }

    // The function in slot of the object's table: the object's first field points to the table.
    private static T Slot<T>(IntPtr self, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size));

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int HrInitCall(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetProgressStateCall(IntPtr self, IntPtr window, int state);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int SetThumbnailTooltipCall(IntPtr self, IntPtr window, [MarshalAs(UnmanagedType.LPWStr)] string tip);
}
