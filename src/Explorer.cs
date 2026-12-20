using System.Runtime.InteropServices;

namespace FilePickerMover;

internal static class Explorer
{
    private static readonly Guid ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    internal static bool IsFolderPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) &&
        !path.StartsWith(@"\\?\", StringComparison.Ordinal) &&
        !path.StartsWith(@"\\.\", StringComparison.Ordinal) &&
        path.IndexOfAny(['\0', '\r', '\n', '*', '?', '"', '<', '>', '|']) < 0;

    // Read the folder being displayed, never SelectedItems or the window title.
    // Calls to another process may block, so the tray never runs this directly.
    internal static string? Read(nint hwnd)
    {
        var references = new List<object>();
        dynamic Track(object value)
        {
            if (Marshal.IsComObject(value)) references.Add(value);
            return value;
        }
        try
        {
            dynamic windows = Track(Activator.CreateInstance(Type.GetTypeFromCLSID(ShellWindows, true)!)!);
            string? result = null;
            int count = windows.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    dynamic browser = Track(windows.Item(i));
                    if ((long)browser.HWND != hwnd.ToInt64()) continue;
                    dynamic document = Track(browser.Document);
                    dynamic folder = Track(document.Folder);
                    dynamic item = Track(folder.Self);
                    string? path = item.Path;
                    if (!IsFolderPath(path)) return null;
                    // If several tabs report the same HWND, don't guess between paths.
                    if (result != null && result != path) return null;
                    result = path;
                }
                catch (COMException) { } // A different Explorer window may have closed.
            }
            return result;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or
            Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentException)
        {
            return null;
        }
        finally
        {
            for (int i = references.Count - 1; i >= 0; i--)
                Marshal.ReleaseComObject(references[i]);
        }
    }
}
