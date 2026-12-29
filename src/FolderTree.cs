using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FilePickerMover;

internal static class FolderTree
{
    private const int BffmSetSelectionW = 0x400 + 103;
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
            if (!WriteProcessMemory(process, buffer, bytes, size, out var written) || written != size ||
                !active() || !Windows.HasFolderTree(dialog) ||
                GetWindowThreadProcessId(dialog, out var owner) == 0 || owner != pid) return false;

            if (SendMessageTimeout(dialog, BffmSetSelectionW, 1, buffer, 0x22, 2000, out _) != 0)
                return true;
            // On timeout the shell may still be reading. Leave this allocation
            // to process cleanup instead of invalidating a live pointer.
            buffer = 0;
            return false;
        }
        finally
        {
            if (buffer != 0) VirtualFreeEx(process, buffer, 0, Release);
        }
    }
}
