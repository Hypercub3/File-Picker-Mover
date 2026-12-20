using System.Diagnostics;

using System.Runtime.InteropServices;


namespace FilePickerMover.Tests;

internal static partial class Desktop
{
    [DllImport("user32.dll")] static extern nint GetMenu(nint h);
    [DllImport("user32.dll")] static extern nint GetSubMenu(nint menu, int pos);
    [DllImport("user32.dll")] static extern int GetMenuItemID(nint menu, int pos);

    private static void TestApps(string target, ref nint explorer)
    {
        using (var app = Process.Start("notepad.exe")!)
        {
            Program.Check(Until(() => { app.Refresh(); return app.MainWindowHandle != 0; }), "new Notepad window");
            nint window = app.MainWindowHandle;
            try
            {
                nint fileMenu = GetSubMenu(GetMenu(window), 0);
                // The Windows 10 Notepad Save As command.
                int save = Enumerable.Range(0, 10).Select(i => GetMenuItemID(fileMenu, i)).First(i => i == 4);
                Windows.PostMessage(window, 0x111, save, 0);
                VerifyAppDialog(window, target, ref explorer);
            }
            finally { Windows.PostMessage(window, 0x10, 0, 0); }
        }

        var firefox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Mozilla Firefox", "firefox.exe");
        var profile = Directory.CreateTempSubdirectory("PickerMoverFirefox-");
        var page = Path.Combine(profile.FullName, "test.html");
        string title = "Picker Mover local test " + Guid.NewGuid().ToString("N");
        File.WriteAllText(page, $"""
            <title>{title}</title>
            <a href="data:text/plain,Picker%20test" download="Test filename.txt">Save test file</a>
            <script>setTimeout(() => document.querySelector('a').click(), 2400)</script>
            """);
        File.WriteAllText(Path.Combine(profile.FullName, "user.js"), $$"""
            user_pref("browser.download.useDownloadDir", false);
            user_pref("browser.download.folderList", 2);
            user_pref("browser.download.dir", {{System.Text.Json.JsonSerializer.Serialize(profile.FullName)}});
            user_pref("browser.shell.checkDefaultBrowser", false);
            user_pref("browser.startup.firstrunSkipsHomepage", true);
            user_pref("browser.aboutwelcome.enabled", false);
            user_pref("browser.startup.homepage_override.mstone", "ignore");
            user_pref("datareporting.policy.dataSubmissionEnabled", false);
            """);
        nint testWindow = 0;
        using var browser = Process.Start(new ProcessStartInfo(firefox)
        {
            ArgumentList = { "-wait-for-browser", "-no-remote", "-offline", "-profile", profile.FullName, new Uri(page).AbsoluteUri }
        })!;
        try
        {
            Program.Check(Until(() =>
            {
                foreach (var candidate in Process.GetProcessesByName("firefox"))
                {
                    using (candidate)
                    {
                        if (!candidate.MainWindowTitle.Contains(title)) continue;
                        testWindow = candidate.MainWindowHandle;
                        return true;
                    }
                }
                return false;
            }, 15000), "isolated Firefox local test window");
            nint window = testWindow;
            VerifyAppDialog(window, target, ref explorer);
        }
        finally
        {
            if (testWindow != 0 && Text(testWindow).Contains(title)) Windows.PostMessage(testWindow, 0x10, 0, 0);
            if (browser.WaitForExit(8000) && profile.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetTempPath())
                && profile.Name.StartsWith("PickerMoverFirefox-", StringComparison.Ordinal))
            {
                for (int i = 0; i < 10 && Directory.Exists(profile.FullName); i++)
                {
                    Thread.Sleep(300);
                    try { profile.Delete(true); }
                    catch (IOException) when (i < 9) { }
                }
            }
        }
    }

    private static void VerifyAppDialog(nint window, string target, ref nint explorer)
    {
        nint dialog = 0;
        Program.Check(Until(() =>
        {
            dialog = GetLastActivePopup(window);
            return Windows.IsPicker(dialog);
        }, 8000), "application picker detected");
        try
        {
            Thread.Sleep(500);
            string Address() => Text(Windows.Find(Windows.AddressBar(dialog), "ToolbarWindow32",
                h => Windows.Class(Windows.GetParent(h)) == "Breadcrumb Parent"));
            Program.Check(!Address().EndsWith(target, StringComparison.OrdinalIgnoreCase), "starts elsewhere");
            if (explorer == 0)
            {
                using var launch = Process.Start("explorer.exe", $"\"{target}\"");
                nint candidate = 0;
                Program.Check(Until(() =>
                {
                    candidate = Windows.GetForegroundWindow();
                    return Windows.Class(candidate) == "CabinetWClass" &&
                        string.Equals(Explorer.Read(candidate), target, StringComparison.OrdinalIgnoreCase);
                }, 8000), "activate test folder");
                explorer = candidate;
            }
            else Activate(explorer);
            Thread.Sleep(700);
            SetForegroundWindow(window);
            Thread.Sleep(150);
            if (Windows.GetForegroundWindow() != dialog) Activate(dialog);
            Program.Check(Until(() => Address().EndsWith(target, StringComparison.OrdinalIgnoreCase)),
                "application picker followed Explorer");
        }
        finally
        {
            Windows.PostMessage(dialog, 0x10, 0, 0);
            Until(() => !Windows.IsWindowVisible(dialog));
        }
    }
}

