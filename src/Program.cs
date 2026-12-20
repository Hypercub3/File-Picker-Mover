using System.ComponentModel;
using Microsoft.Win32;

namespace FilePickerMover;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(false, @"Local\FilePickerMover-98403F14-B73B-49B2-ACE8-390B7D2351FD", out var first);
        if (!first)
        {
            MessageBox.Show("File Picker Mover is already running. Double-click its folder icon in the notification area to open Settings.",
                "File Picker Mover", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            using var tray = new Tray();
            Application.Run(tray);
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show(ex.Message, "File Picker Mover", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal sealed class Tray : ApplicationContext
{
    private readonly PickerMonitor monitor = new();
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon icon;
    private readonly ToolStripMenuItem toggle;
    private readonly Icon folder = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    private readonly Icon pausedFolder;
    private SettingsForm? settings;

    internal Tray()
    {
        pausedFolder = CreatePausedIcon(folder);
        toggle = new ToolStripMenuItem("&Pause", null, (_, _) => SetEnabled(!monitor.Enabled));
        menu.Items.Add(toggle);
        menu.Items.Add("&Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("E&xit", null, (_, _) => ExitThread());
        icon = new NotifyIcon { Icon = folder, Text = "File Picker Mover", ContextMenuStrip = menu, Visible = true };
        icon.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
    }

    internal static Icon CreatePausedIcon(Icon source)
    {
        using var bitmap = source.ToBitmap();
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
        {
            var pixel = bitmap.GetPixel(x, y);
            int gray = (299 * pixel.R + 587 * pixel.G + 114 * pixel.B + 500) / 1000;
            bitmap.SetPixel(x, y, Color.FromArgb(pixel.A, gray, gray, gray));
        }

        // FromHandle borrows the HICON, so keep an independent copy for the tray.
        nint handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally { Windows.DestroyIcon(handle); }
    }

    private void SetEnabled(bool enabled)
    {
        monitor.Enabled = enabled;
        toggle.Text = enabled ? "&Pause" : "&Enable";
        icon.Text = enabled ? "File Picker Mover" : "File Picker Mover (paused)";
        icon.Icon = enabled ? folder : pausedFolder;
        if (settings is { IsDisposed: false }) settings.UpdateStatus(enabled);
    }

    private void ShowSettings()
    {
        if (settings is { IsDisposed: false })
        {
            settings.Activate();
            return;
        }
        settings = new SettingsForm(folder, monitor.Enabled, () => SetEnabled(!monitor.Enabled));
        settings.Show();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            monitor.Dispose();
            settings?.Dispose();
            icon.Visible = false;
            icon.Dispose();
            pausedFolder.Dispose();
            folder.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class SettingsForm : Form
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "FilePickerMover";
    private readonly Label status = new() { AutoSize = true, Margin = new Padding(0, 7, 12, 0) };
    private readonly Button toggle = new() { AutoSize = true, Margin = Padding.Empty };
    private readonly CheckBox startup = new() { Text = "Start with Windows", AutoSize = true, Margin = new Padding(0, 16, 0, 14) };

    internal SettingsForm(Icon icon, bool enabled, Action change)
    {
        Text = "File Picker Mover";
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = SystemColors.Window;
        var layout = new TableLayoutPanel { ColumnCount = 1, Padding = new Padding(20), AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        var row = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        row.Controls.AddRange([status, toggle]);
        toggle.Click += (_, _) => change();
        UpdateStatus(enabled);
        var title = new Label { Text = "Follow File Explorer", AutoSize = true, Margin = new Padding(0, 0, 0, 8),
            Font = new Font(Font.FontFamily, 14, FontStyle.Bold) };
        var help = new Label { AutoSize = true, MaximumSize = new Size(370, 0), Margin = new Padding(0, 0, 0, 18),
            Text = "With a file or folder dialog open, switch to File Explorer and visit a folder. Return to the dialog to use that folder.\n\nYou choose when to open or save." };
        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right };
        close.Click += (_, _) => Close();
        CancelButton = close;
        layout.Controls.Add(title);
        layout.Controls.Add(help);
        layout.Controls.Add(row);
        layout.Controls.Add(startup);
        layout.Controls.Add(close);
        Controls.Add(layout);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            startup.Checked = string.Equals(key?.GetValue(ValueName) as string,
                $"\"{Application.ExecutablePath}\"", StringComparison.OrdinalIgnoreCase);
            startup.Click += (_, _) => SaveStartup();
        }
        catch (Exception ex) when (RegistryError(ex)) { startup.Enabled = false; }
    }

    internal void UpdateStatus(bool enabled)
    {
        status.Text = enabled ? "Following folders" : "Paused";
        toggle.Text = enabled ? "Pause" : "Enable";
    }

    private static bool RegistryError(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or System.Security.SecurityException;

    private void SaveStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (startup.Checked) key.SetValue(ValueName, $"\"{Application.ExecutablePath}\"");
            else key.DeleteValue(ValueName, false);
        }
        catch (Exception ex) when (RegistryError(ex))
        {
            startup.Checked = !startup.Checked;
            MessageBox.Show(this, ex.Message, "Could not change startup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
