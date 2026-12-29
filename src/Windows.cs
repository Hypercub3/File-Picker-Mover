using System.Runtime.InteropServices;
using System.Text;

namespace FilePickerMover;

internal static class Windows
{
    internal const uint Foreground = 3, Destroy = 0x8001;
    internal delegate void EventProc(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time);
    private delegate bool EnumProc(nint hwnd, nint data);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetWinEventHook(uint min, uint max, nint module, EventProc handler,
        uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll")]
    internal static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern int GetDlgCtrlID(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint hwnd, EnumProc callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    internal static nint Focus()
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        return GetGUIThreadInfo(0, ref info) ? info.Focus : 0;
    }

    internal static string Class(nint hwnd)
    {
        if (hwnd == 0) return "";
        var text = new StringBuilder(128);
        GetClassName(hwnd, text, text.Capacity);
        return text.ToString();
    }

    internal static nint Find(nint root, string className, Func<nint, bool>? match = null)
    {
        if (root == 0) return 0;
        nint result = 0;
        EnumChildWindows(root, (child, _) =>
        {
            if (Class(child) != className || !(match?.Invoke(child) ?? true)) return true;
            result = child;
            return false;
        }, 0);
        return result;
    }

    internal static nint AddressBar(nint dialog) => Find(dialog, "Address Band Root");

    internal static nint FolderTreeHandle(nint dialog)
    {
        var shell = Find(dialog, "SHBrowseForFolder ShellNameSpace Control",
            h => GetParent(h) == dialog);
        return Find(shell, "SysTreeView32", IsWindowVisible);
    }

    internal static bool HasFolderTree(nint dialog) => FolderTreeHandle(dialog) != 0;

    internal static bool IsPicker(nint hwnd) =>
        Class(hwnd) == "#32770" && IsWindowVisible(hwnd) &&
        (HasFolderTree(hwnd) || (AddressBar(hwnd) != 0 && Find(hwnd, "SHELLDLL_DefView") != 0)) &&
        Find(hwnd, "Button", b => GetDlgCtrlID(b) == 1) != 0;
}

