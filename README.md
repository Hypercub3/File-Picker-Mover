# File Picker Mover

File Picker Mover is a Windows tray utility. It changes the folder shown in a file dialog when you switch back from File Explorer. It never moves files.

## Try it

1. Run **dist\FilePickerMover.exe**. Look for the yellow folder with a blue arrow in the notification area, including the hidden icons menu.
2. Open **Save As**, **Open**, or **Select Folder** in another program.
3. Leave the dialog open and switch to a File Explorer window. Open the destination folder, or simply view an already-open folder.
4. Return to the dialog. The folder changes automatically. Check the destination and choose Save, Open, or Select Folder yourself.

The destination is the folder displayed in Explorer. Selecting a subfolder without opening it leaves the current folder as the destination. If you visit several Explorer windows, the last one wins. Repeat the switch as often as needed.

Each dialog tracks visits separately. A new dialog starts without a destination. Switching to a different application alone does nothing. Once the dialog follows a visit, you can navigate inside the dialog freely until you use Explorer again.

## Controls

Right-click the tray icon to pause, enable, open settings, or exit. Double-click for settings. Pausing clears pending visits and turns the folder and arrow gray. Enabling restores their colors. The utility starts enabled each time you run it.

**Start with Windows** is off by default. It adds a per-user Run entry named `FilePickerMover` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Clear the checkbox before moving or removing the executable. There is no installer. The single-file .NET bundle extracts native runtime files under your Windows temporary directory on first launch.

## Scope and limitations

- Built for 64-bit Windows. Tested on Windows 10. Standard Explorer-style Windows dialogs with an address bar are supported, including those opened by other applications.
- Custom pickers, old tree-only selectors and applications running as administrator may not respond. Windows 11 Explorer tabs are unverified. If several tabs expose different folders under one window handle, the utility skips the ambiguous destination.
- Use real filesystem folders. Virtual locations such as This PC, search results, inaccessible folders and slow or unavailable shares may be skipped. If a switch is interrupted, revisit Explorer and return to the dialog.
- The utility checks the foreground window and changes the address bar only. It does not use the clipboard or send global keystrokes. It keeps pending visits in memory and does not log folder paths. Windows and the host application can still maintain their own folder history.
- Windows can reset a selection in a file list when changing folders. Check any selections before accepting the dialog.

## Build and test

Use PowerShell with the .NET 10 SDK on Windows. The first publish may need NuGet access for the self-contained runtime packs.

```powershell
.\build.ps1
dotnet run --project tests
```

The first command produces the self-contained x64 executable. The second runs the tracking and path tests.

The following optional integration tests take focus, open temporary windows and cancel the test dialogs. Close any running copy of File Picker Mover first and let each test finish without switching windows.

```powershell
dotnet run --project tests -- --desktop
dotnet run --project tests -- --package .\dist\FilePickerMover.exe
dotnet run --project tests -- --apps
```

The desktop test runs a separate tray process and exercises Save As, Open and Select Folder with two Explorer windows. The package test uses the published executable and stops its test process afterward. The app test targets classic Windows 10 Notepad and Firefox installed in Program Files. It uses a temporary offline profile and a local test download.

Source files are in `src`. The monitor listens for foreground and window destruction events. Explorer's shell automation interface supplies the folder path, and targeted Win32 messages read and update the address bar. The path is checked before sending Enter to that control.
