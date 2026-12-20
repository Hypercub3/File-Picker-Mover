using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FilePickerMover;

internal sealed class PickerMonitor : IDisposable
{
    private readonly Sessions sessions = new();
    private readonly Windows.EventProc callback;
    private readonly nint foregroundHook, destroyHook;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 350 };
    private Visit? explorer;
    private nint current;
    private bool currentIsPicker;
    private CancellationTokenSource? transition;
    private bool enabled;

    internal PickerMonitor()
    {
        callback = OnWindowEvent;
        foregroundHook = Hook(Windows.Foreground);
        destroyHook = Hook(Windows.Destroy);
        if (foregroundHook == 0 || destroyHook == 0)
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            Dispose();
            throw error;
        }
        timer.Tick += (_, _) =>
        {
            sessions.Prune();
            Activate(Windows.GetForegroundWindow());
            if (sessions.Count > 0) explorer?.Refresh();
        };
        Enabled = true;
    }

    private nint Hook(uint kind) => Windows.SetWinEventHook(kind, kind, 0, callback, 0, 0, 0);

    internal bool Enabled
    {
        get => enabled;
        set
        {
            if (enabled == value) return;
            enabled = value;
            CancelTransition();
            sessions.Reset();
            current = 0;
            explorer = null;
            timer.Enabled = value;
            if (value) Activate(Windows.GetForegroundWindow());
        }
    }

    private void OnWindowEvent(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (!enabled || hwnd == 0 || obj != 0 || child != 0) return;
        if (kind == Windows.Destroy)
        {
            sessions.Close(hwnd);
            if (explorer?.Window == hwnd) explorer = null;
            if (hwnd == current)
            {
                current = 0;
                CancelTransition();
            }
        }
        else Activate(hwnd);
    }

    private void Activate(nint hwnd)
    {
        if (hwnd == 0) return;
        if (hwnd == current)
        {
            // A newly opened dialog can receive focus before its controls exist.
            if (!currentIsPicker && Windows.IsPicker(hwnd)) EnterPicker(hwnd);
            return;
        }
        CancelTransition();
        if (!currentIsPicker && current != 0 && Windows.IsPicker(current)) sessions.Open(current);
        explorer?.Refresh();
        explorer = null;
        current = hwnd;
        currentIsPicker = false;
        sessions.Prune();
        if (Windows.Class(hwnd) is "CabinetWClass" or "ExploreWClass" && sessions.Count > 0)
        {
            explorer = new Visit(hwnd);
            sessions.Viewed(explorer);
            explorer.Refresh();
        }
        else if (Windows.IsPicker(hwnd)) EnterPicker(hwnd);
    }

    private void EnterPicker(nint hwnd)
    {
        currentIsPicker = true;
        sessions.Open(hwnd);
        if (sessions.HasVisit(hwnd))
        {
            transition = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            _ = Follow(hwnd, transition.Token);
        }
    }

    private async Task Follow(nint dialog, CancellationToken token)
    {
        try
        {
            // A foreground event may be transient. Only consume the visit after
            // focus settles, and bound slow shell or network lookups.
            await Task.Delay(100, token);
            if (Windows.GetForegroundWindow() != dialog || sessions.Take(dialog) is not { } visit) return;
            var path = await visit.Folder.WaitAsync(TimeSpan.FromMilliseconds(850), token);
            if (path is null || !await Task.Run(() => Directory.Exists(path), token)
                    .WaitAsync(TimeSpan.FromMilliseconds(700), token)) return;
            await Task.Run(() => Navigation.TryMove(dialog, path, token), token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or
            InvalidOperationException or ArgumentException or COMException or UnauthorizedAccessException)
        {
            // Closed, busy, inaccessible or replaced dialogs are left alone.
        }
    }

    private void CancelTransition()
    {
        transition?.Cancel();
        transition?.Dispose();
        transition = null;
    }

    public void Dispose()
    {
        Enabled = false;
        timer.Dispose();
        if (foregroundHook != 0) Windows.UnhookWinEvent(foregroundHook);
        if (destroyHook != 0) Windows.UnhookWinEvent(destroyHook);
        GC.KeepAlive(callback);
    }
}

