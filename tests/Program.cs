using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace FilePickerMover.Tests;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        try
        {
            if (args is ["--select-tree", var handle, var path])
            {
                var dialog = nint.Parse(handle);
                return Windows.HasFolderTree(dialog) &&
                    FolderTree.Select(dialog, path, () => Windows.IsPicker(dialog)) ? 0 : 1;
            }
            if (args is ["--monitor"])
            {
                using var parent = Process.GetProcessById(int.Parse(Console.ReadLine()!));
                using var tray = new Tray();
                using var timer = new System.Windows.Forms.Timer { Interval = 500 };
                timer.Tick += (_, _) => { if (parent.HasExited) Application.ExitThread(); };
                timer.Start();
                Console.WriteLine("ready");
                Application.Run(tray);
                return 0;
            }
            TestSessions();
            TestPausedIcon();
            if (args is ["--tree"]) Desktop.Run(treeOnly: true);
            if (args is ["--desktop"]) Desktop.Run();
            if (args is ["--package", var exe]) Desktop.Run(package: Path.GetFullPath(exe));
            if (args is ["--apps"]) Desktop.Run(true);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAILED: " + description);
        Console.WriteLine("PASS " + description);
    }

    private static void TestPausedIcon()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("Mover.ico")!;
        using var folder = new Icon(stream, 32, 32);
        using var original = folder.ToBitmap();
        using var paused = Tray.CreatePausedIcon(folder);
        using var gray = paused.ToBitmap();
        Check(gray.Size == original.Size, "paused icon keeps the folder dimensions");
        var shades = new HashSet<byte>();
        for (int y = 0; y < gray.Height; y++)
        for (int x = 0; x < gray.Width; x++)
        {
            var pixel = gray.GetPixel(x, y);
            var source = original.GetPixel(x, y);
            if (pixel.A != source.A || pixel.R != pixel.G || pixel.G != pixel.B)
                throw new Exception($"Unexpected paused icon pixel at ({x}, {y}): {pixel}, original {source}");
            if (pixel.A == 255) shades.Add(pixel.R);
        }
        Check(shades.Count > 1, "paused folder retains contrast and transparency in grayscale");
    }

    private static void TestSessions()
    {
        var sessions = new Sessions();
        var first = new Visit(5);
        var last = new Visit(6);
        sessions.Viewed(first);
        sessions.Open(1);
        Check(sessions.Take(1) == null, "no folder from before the dialog opened");
        sessions.Viewed(first);
        sessions.Open(2);
        Check(sessions.Take(2) == null, "a new dialog starts empty");
        sessions.Open(1);
        Check(sessions.Take(1) == first && sessions.Take(1) == null, "consume a visit only once");
        sessions.Viewed(first);
        sessions.Viewed(last);
        Check(sessions.Take(1) == last && sessions.Take(2) == last, "last visit, independent dialogs");
        sessions.Viewed(first);
        sessions.Close(1);
        sessions.Open(1);
        Check(sessions.Take(1) == null, "reused window handle starts fresh");
        sessions.Reset();
        Check(sessions.Count == 0 && sessions.Take(2) == null, "pause clears history");
        Check(Explorer.IsFolderPath(@"C:\") && Explorer.IsFolderPath(@"J:\Dropbox\Å + spaces") &&
            Explorer.IsFolderPath(@"\\server\share\path"), "drive, Unicode and UNC paths");
        foreach (string s in new[] { "", "::GUID", "shell:Home", "relative", @"C:relative", @"\\.\pipe\x", "C:\\bad\nname" })
            Check(!Explorer.IsFolderPath(s), "reject non-folder input");
    }
}

internal static partial class Desktop
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern nint TreeMessage(nint tree, int message, nint wParam, nint lParam);

    [DllImport("user32.dll")] static extern nint GetLastActivePopup(nint owner);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern void SwitchToThisWindow(nint h, bool altTab);
    private static void Activate(nint hwnd)
    {
        SetForegroundWindow(hwnd);
        if (!Until(() => Windows.GetForegroundWindow() == hwnd, 250))
            SwitchToThisWindow(hwnd, true);
        Program.Check(Until(() => Windows.GetForegroundWindow() == hwnd, 1000), "test window obtained focus");
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(nint hwnd, StringBuilder text, int size);

    private static string Text(nint hwnd)
    {
        var buffer = new StringBuilder(2048);
        GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static bool Until(Func<bool> condition, int milliseconds = 4000)
    {
        var timeout = Stopwatch.StartNew();
        while (timeout.ElapsedMilliseconds < milliseconds)
        {
            if (condition()) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    internal static void Run(bool apps = false, string? package = null, bool treeOnly = false)
    {
        using var monitor = Process.Start(new ProcessStartInfo(package ?? Environment.ProcessPath!,
            package == null ? "--monitor" : "")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            CreateNoWindow = true
        })!;
        if (package == null)
        {
            monitor.StandardInput.WriteLine(Environment.ProcessId);
            Program.Check(monitor.StandardOutput.ReadLine() == "ready", "separate monitor process started");
        }
        else
        {
            Program.Check(monitor.WaitForInputIdle(12000) && !monitor.HasExited, "portable utility running");
        }
        using var owner = new Form { Text = "File Picker Mover tests", Width = 360, Height = 120 };
        owner.Show();
        var target = Directory.CreateTempSubdirectory("Picker Mover Å ");
        nint explorer = 0, secondWindow = 0;
        var second = target.CreateSubdirectory("Nested #2 + test");
        var rows = new List<DirectoryInfo>();
        try
        {
            if (apps)
            {
                TestApps(target.FullName, ref explorer);
                return;
            }
            const string filename = "Keep this + Å.txt";
            using var save = new SaveFileDialog { FileName = filename, InitialDirectory = Environment.SystemDirectory,
                RestoreDirectory = true, AddToRecent = false, Filter = "Text files|*.txt|All files|*.*" };
            using var open = new OpenFileDialog { FileName = filename, InitialDirectory = Environment.SystemDirectory,
                RestoreDirectory = true, AddToRecent = false };
            using var folder = new FolderBrowserDialog { InitialDirectory = Environment.SystemDirectory, AddToRecent = false };
            using var classic = new FolderBrowserDialog { AutoUpgradeEnabled = false,
                ShowNewFolderButton = false, SelectedPath = target.Parent!.FullName,
                Description = "Choose a folder to scan" };
            foreach (CommonDialog picker in new CommonDialog[] { save, open, folder, classic })
            {
                if (treeOnly && picker != classic) continue;
                if (picker == classic)
                {
                    // Give the tree enough rows below the selection to scroll it to the top.
                    for (int i = 0; i < 120; i++)
                        rows.Add(target.CreateSubdirectory($"Row {i:D3}"));
                }
                Console.WriteLine(picker.GetType().Name);
                nint ownerWindow = owner.Handle;
                var probe = Task.Run(() =>
                {
                    nint dialog = 0;
                    try
                    {
                        Program.Check(Until(() => Windows.IsPicker(dialog = GetLastActivePopup(ownerWindow))), "picker detected");
                        string Address() => Text(Windows.Find(Windows.AddressBar(dialog), "ToolbarWindow32",
                            h => Windows.Class(Windows.GetParent(h)) == "Breadcrumb Parent"));
                        string Filename() => Text(Windows.Find(dialog, "Edit",
                            h => Windows.GetDlgCtrlID(h) is 1001 or 1148 && Windows.Class(Windows.GetParent(h)) == "ComboBox"));
                        Thread.Sleep(500);
                        var tree = Windows.Find(dialog, "SysTreeView32");
                        nint Selection() => TreeMessage(tree, 0x110A, 9, 0); // TVM_GETNEXTITEM, TVGN_CARET
                        var initial = picker == classic ? Selection() : 0;
                        if (picker == classic)
                            Program.Check(Windows.HasFolderTree(dialog) && initial != 0, "classic folder tree detected");
                        else
                            Program.Check(Address().EndsWith(Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase), "initial directory unchanged");
                        if (treeOnly)
                        {
                            using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
                            {
                                UseShellExecute = false, CreateNoWindow = true,
                                ArgumentList = { "--select-tree", dialog.ToString(), target.FullName }
                            })!;
                            Program.Check(child.WaitForExit(6000) && child.ExitCode == 0, "sent cross-process selection");
                        }
                        else if (explorer == 0)
                        {
                            using var launch = Process.Start("explorer.exe", $"\"{target.FullName}\"");
                            Program.Check(Until(() =>
                            {
                                var candidate = Windows.GetForegroundWindow();
                                if (Windows.Class(candidate) != "CabinetWClass" ||
                                    !string.Equals(Explorer.Read(candidate),target.FullName,StringComparison.OrdinalIgnoreCase)) return false;
                                explorer = candidate;
                                return true;
                            }, 8000), "Explorer COM returned the test directory");
                        }
                        else
                        {
                            Activate(explorer);
                            Program.Check(Until(() => Windows.GetForegroundWindow() == explorer), "activate existing Explorer");
                        }
                        if (!treeOnly)
                        {
                            Thread.Sleep(650);
                            Activate(dialog);
                            Program.Check(Until(() => Windows.GetForegroundWindow() == dialog), "return to dialog");
                        }
                        if (picker == classic)
                        {
                            Program.Check(Until(() => Selection() != initial && Selection() != 0), "tree selection changed");
                            var selected = Selection();
                            Program.Check(Until(() =>
                            {
                                var child = TreeMessage(tree, 0x110A, 4, selected); // TVGN_CHILD
                                return child != 0 && TreeMessage(tree, 0x110A, 6, selected) == child; // TVGN_NEXTVISIBLE
                            }), "selected folder expanded to reveal its child");
                            Program.Check(Until(() => TreeMessage(tree, 0x110A, 5, 0) == selected),
                                "selected folder is the first visible row"); // TVGN_FIRSTVISIBLE
                            Program.Check(Selection() == selected, "parent folder remains selected");
                            Thread.Sleep(300);
                            Program.Check(GetLastActivePopup(ownerWindow) == dialog, "tree left open for confirmation");
                            // Only the test host accepts its own dialog to verify the exact path.
                            Windows.PostMessage(dialog, 0x111, 1, 0);
                            Until(() => GetLastActivePopup(ownerWindow) != dialog);
                            return;
                        }
                        var success = Until(() => Address().EndsWith(target.FullName, StringComparison.OrdinalIgnoreCase));
                        if (!success)
                        {
                            Console.WriteLine($"Foreground {Windows.GetForegroundWindow() == dialog} Focus {Windows.Class(Windows.Focus())} {Windows.GetDlgCtrlID(Windows.Focus())} Address {Address()}");
                            Windows.Find(Windows.AddressBar(dialog), "Edit", h => { Console.WriteLine($"Address edit [{Text(h)}] visible {Windows.IsWindowVisible(h)}"); return false; });
                        }
                        Program.Check(success, "navigated to Explorer folder");
                        Thread.Sleep(300);
                        if (picker is FileDialog) Program.Check(Filename() == filename, "preserved filename");
                        if (picker == save)
                        {
                            using var launch = Process.Start("explorer.exe", $"\"{second.FullName}\"");
                            Program.Check(Until(() =>
                            {
                                var candidate = Windows.GetForegroundWindow();
                                if (Windows.Class(candidate) != "CabinetWClass" ||
                                    !string.Equals(Explorer.Read(candidate), second.FullName, StringComparison.OrdinalIgnoreCase)) return false;
                                secondWindow = candidate;
                                return true;
                            }, 8000), "second Explorer window");
                            Thread.Sleep(500);
                            Activate(dialog);
                            Program.Check(Until(() => Address().EndsWith(second.FullName, StringComparison.OrdinalIgnoreCase)),
                                "same picker followed the second window");
                            Program.Check(Filename() == filename, "preserved filename on repeat");
                        }
                    }
                    finally
                    {
                        var popup = GetLastActivePopup(ownerWindow);
                        if (popup != ownerWindow && Windows.Class(popup) == "#32770")
                            Windows.PostMessage(popup, 0x10, 0, 0);
                    }
                });
                var result = picker.ShowDialog(owner);
                probe.GetAwaiter().GetResult();
                if (picker == classic)
                    Program.Check(result == DialogResult.OK && string.Equals(classic.SelectedPath,
                        target.FullName, StringComparison.OrdinalIgnoreCase), "classic picker selected Explorer folder");
                else Program.Check(result == DialogResult.Cancel, "closed without accepting");
            }
        }
        finally
        {
            if (secondWindow != 0 && string.Equals(Explorer.Read(secondWindow), second.FullName, StringComparison.OrdinalIgnoreCase))
                Windows.PostMessage(secondWindow, 0x10, 0, 0);
            if (explorer != 0 && string.Equals(Explorer.Read(explorer),target.FullName,StringComparison.OrdinalIgnoreCase))
                Windows.PostMessage(explorer, 0x10, 0, 0);
            Thread.Sleep(250);
            if (package != null && !monitor.HasExited)
            {
                // Only terminate the exact isolated tray process started by this test.
                monitor.Kill();
                monitor.WaitForExit();
            }
            foreach (var row in rows) row.Delete(false);
            second.Delete(false);
            target.Delete(false);
        }
    }
}


