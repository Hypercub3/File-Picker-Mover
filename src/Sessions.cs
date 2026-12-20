namespace FilePickerMover;

// Each picker consumes each Explorer visit once. No global "last folder" survives
// the opening of a new dialog. All access is on the WinForms message thread.
internal sealed class Sessions
{
    private readonly Dictionary<nint, Visit?> pending = [];
    internal int Count => pending.Count;
    internal void Open(nint dialog) => pending.TryAdd(dialog, null);
    internal void Close(nint dialog) => pending.Remove(dialog);
    internal void Reset() => pending.Clear();

    internal void Prune()
    {
        foreach (var dialog in pending.Keys.ToArray())
            if (!Windows.IsWindowVisible(dialog)) Close(dialog);
    }

    internal void Viewed(Visit visit)
    {
        foreach (var dialog in pending.Keys) pending[dialog] = visit;
    }

    internal bool HasVisit(nint dialog) => pending.GetValueOrDefault(dialog) != null;

    internal Visit? Take(nint dialog)
    {
        if (!pending.TryGetValue(dialog, out var visit)) return null;
        pending[dialog] = null;
        return visit;
    }
}

internal sealed class Visit(nint window)
{
    internal nint Window { get; } = window;
    internal Task<string?> Folder { get; private set; } = Task.FromResult<string?>(null);

    // Keep a snapshot in case Explorer is closed instead of switched away from.
    // Refresh once more on departure so the last navigation wins.
    internal void Refresh()
    {
        if (!Windows.IsWindowVisible(Window) || !Folder.IsCompleted) return;
        Folder = Task.Run(() => Explorer.Read(Window));
    }
}

