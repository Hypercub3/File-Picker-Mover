## File Picker Mover for Windows x64

Download and run **FilePickerMover.exe**. The app runs in the notification area and includes its own .NET runtime. No installer is required.

With a Save As, Open, or Select Folder dialog open, switch to File Explorer, open the folder you want, and return to the dialog. The dialog follows the last folder you visited. You still choose the file and confirm the action yourself.

Right-click the tray icon to pause, open settings, or exit. When you pause, the folder and arrow now turn gray. Choose **Enable** to restore their colors and resume following Explorer. Start with Windows is optional and off by default.

Tested on Windows 10. Custom dialogs and elevated apps may not respond. Windows 11 Explorer tabs are unverified.

To verify the download, compare the output of `Get-FileHash .\FilePickerMover.exe -Algorithm SHA256` in PowerShell with **SHA256SUMS.txt**.
