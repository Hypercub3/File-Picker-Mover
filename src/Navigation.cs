using System.Runtime.InteropServices;
using System.Text;

namespace FilePickerMover;

internal static class Navigation
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint h, int message, nint wParam,
        string value, uint flags, uint timeout, out nint result);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint h, int message, nint wParam,
        StringBuilder value, uint flags, uint timeout, out nint result);

    private static string? ReadAddress(nint edit)
    {
        var text = new StringBuilder(32768);
        return SendMessageTimeout(edit, 0x000D, text.Capacity, text, 0x22, 350, out _) == 0
            ? null : text.ToString();
    }

    // Run on a worker thread. Never send input to the desktop, the filename box,
    // or the dialog's default button. An existing address edit belongs to the user.
    internal static bool TryMove(nint dialog, string path, CancellationToken token)
    {
        bool Active() => !token.IsCancellationRequested && dialog == Windows.GetForegroundWindow()
            && Windows.IsWindowEnabled(dialog) && Windows.IsWindowVisible(dialog);

        if (!Active() || !Windows.IsPicker(dialog)) return false;
        // Let Alt+Tab and mouse activation finish before moving focus.
        for (int i = 0; i < 40 && Active() && InputHeld(); i++) Thread.Sleep(20);
        if (!Active() || InputHeld()) return false;
        if (Windows.HasFolderTree(dialog))
            return FolderTree.Select(dialog, path, () => Active() && !InputHeld());

        var bar = Windows.AddressBar(dialog);
        var toolbar = Windows.Find(bar, "ToolbarWindow32", h =>
            Windows.Class(Windows.GetParent(h)) == "Breadcrumb Parent" && Windows.IsWindowVisible(h));
        if (toolbar == 0) return false;

        if (!Active() || !Windows.IsChild(dialog, toolbar) ||
            !Windows.IsWindowVisible(toolbar)) return false;

        // The Windows breadcrumb turns into a text editor on a click outside
        // its path segments. (-1,-1) avoids activating a folder or dropdown.
        if (!Windows.PostMessage(toolbar, 0x201, 1, -1) ||
            !Windows.PostMessage(toolbar, 0x202, 0, -1)) return false;

        bool AddressFocused(nint h) => h != 0 && Active() && Windows.Focus() == h &&
            Windows.IsChild(dialog, bar) && Windows.IsChild(bar, h) &&
            Windows.Class(h) == "Edit" && Windows.IsWindowVisible(h) &&
            Windows.Class(Windows.GetParent(h)) == "ComboBox" &&
            Windows.Class(Windows.GetParent(Windows.GetParent(h))) == "ComboBoxEx32";

        // Some Windows dialogs take over a second to create the address editor.
        // Wait only while this dialog still owns focus.
        int retries = 0;
        for (int i = 0; i < 150 && Active(); i++)
        {
            Thread.Sleep(15);
            nint edit = Windows.Focus();
            if (!AddressFocused(edit)) continue;

            // The shell can still be populating the editor when it gets focus.
            // Require a stable value before writing. WM_GETTEXT and WM_SETTEXT
            // address the native control directly, with bounded waits.
            string? previous = ReadAddress(edit);
            if (previous == null) return false;
            Thread.Sleep(55);
            if (!AddressFocused(edit) || InputHeld()) return false;
            if (ReadAddress(edit) != previous) continue;
            if (SameFolder(previous, path))
            {
                if (AddressFocused(edit)) Windows.PostMessage(edit, 0x100, 0x1B, 0x10001);
                return true;
            }
            if (!AddressFocused(edit) ||
                SendMessageTimeout(edit, 0x000C, 0, path, 0x22, 350, out var written) == 0 ||
                written == 0) return false;
            Thread.Sleep(25);
            if (!AddressFocused(edit) || InputHeld()) return false;
            string? actual = ReadAddress(edit);
            if (actual == previous && retries++ < 2) continue;
            if (actual != path || !AddressFocused(edit)) return false;
            // Target only the verified address edit, even if focus subsequently changes.
            if (!Windows.PostMessage(edit, 0x100, 13, 0x1C0001)) return false;
            Windows.PostMessage(edit, 0x101, 13, unchecked((int)0xC01C0001));
            return true;
        }
        return false;
    }

    private static bool InputHeld() => Windows.GetAsyncKeyState(1) < 0 ||
        Windows.GetAsyncKeyState(2) < 0 || Windows.GetAsyncKeyState(18) < 0 ||
        Windows.GetAsyncKeyState(17) < 0 || Windows.GetAsyncKeyState(16) < 0;

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b),
            StringComparison.OrdinalIgnoreCase);
}
