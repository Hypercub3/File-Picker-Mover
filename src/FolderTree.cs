using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FilePickerMover;

internal static class FolderTree
{
    private const int BffmSetSelectionW = 0x400 + 103;
    private const int BffmSetExpanded = 0x400 + 106;
    private const int TvmExpand = 0x1102, TveExpand = 2;
    private const int TvmGetNextItem = 0x110A, TvmSelectItem = 0x110B;
    private const int TvgnChild = 4, TvgnCaret = 9, TvgnFirstVisible = 5;
    private const uint VmOperation = 0x8, VmWrite = 0x20;
    private const uint ReserveCommit = 0x3000, ReadWrite = 4, Release = 0x8000;

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")]
    private static extern nint VirtualAllocEx(SafeProcessHandle process, nint address, nuint size,
        uint allocation, uint protection);
    [DllImport("kernel32.dll")]
    private static extern bool WriteProcessMemory(SafeProcessHandle process, nint address,
        byte[] data, nuint size, out nuint written);
    [DllImport("kernel32.dll")]
    private static extern bool VirtualFreeEx(SafeProcessHandle process, nint address, nuint size, uint type);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(nint hwnd, int message, nint wParam,
        nint lParam, uint flags, uint timeout, out nint result);

    internal static bool Select(nint dialog, string path, Func<bool> active)
    {
        // Windows doesn't marshal the path for WM_USER messages. Give the shell
        // a Unicode string in its own address space for the duration of the call.
        if (GetWindowThreadProcessId(dialog, out uint pid) == 0 || pid == 0) return false;
        using var process = OpenProcess(VmOperation | VmWrite, false, pid);
        if (process.IsInvalid) return false;
        var bytes = Encoding.Unicode.GetBytes(path + '\0');
        var size = (nuint)bytes.Length;
        var buffer = VirtualAllocEx(process, 0, size, ReserveCommit, ReadWrite);
        if (buffer == 0) return false;
        try
        {
            if (!WriteProcessMemory(process, buffer, bytes, size, out var written) || written != size)
                return false;

            bool SendPath(int message)
            {
                if (!active() || !Windows.HasFolderTree(dialog) ||
                    GetWindowThreadProcessId(dialog, out var owner) == 0 || owner != pid) return false;
                if (SendMessageTimeout(dialog, message, 1, buffer, 0x22, 2000, out _) != 0)
                    return true;
                // On timeout the shell may still be reading the path.
                buffer = 0;
                return false;
            }

            // Expand the same path without toggling it or selecting a child.
            if (!SendPath(BffmSetSelectionW) || !SendPath(BffmSetExpanded)) return false;
            ScrollToSelection(dialog, active);
            return true;
        }
        finally
        {
            if (buffer != 0) VirtualFreeEx(process, buffer, 0, Release);
        }
    }

    private static void ScrollToSelection(nint dialog, Func<bool> active)
    {
        var tree = Windows.FolderTreeHandle(dialog);
        nint Selected() => tree != 0 && active() && Windows.FolderTreeHandle(dialog) == tree &&
            SendMessageTimeout(tree, TvmGetNextItem, TvgnCaret, 0, 0x22, 350, out var current) != 0
                ? current : 0;

        var item = Selected();
        if (item == 0) return;

        // Large branches can load asynchronously. Retry expansion only while
        // the same folder is selected and the shell hasn't exposed children.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (SendMessageTimeout(tree, TvmGetNextItem, TvgnChild, item, 0x22, 350, out var child) == 0) return;
            if (child != 0) break;
            Thread.Sleep(200);
            if (Selected() != item) return;
            if (SendMessageTimeout(tree, TvmExpand, TveExpand, item, 0x22, 900, out var expanded) == 0) return;
            if (expanded != 0) break;
        }

        // FIRSTVISIBLE scrolls without changing selection or collapsing siblings.
        if (Selected() == item)
            SendMessageTimeout(tree, TvmSelectItem, TvgnFirstVisible, item, 0x22, 350, out _);
    }
}
