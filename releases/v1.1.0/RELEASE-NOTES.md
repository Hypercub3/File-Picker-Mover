## File Picker Mover 1.1.0 for Windows x64

File Picker Mover now follows File Explorer in classic **Browse For Folder** dialogs. Open a folder in Explorer, then return to the dialog. The folder stays highlighted and expands to show its immediate subfolders. The tree scrolls the selection as close to the top as Windows allows and leaves other branches open.

Check the selected folder and click **OK** to confirm. The dialog can only select folders within its allowed root. Save As, Open, and Select Folder dialogs continue to work as before.

### Install or update

1. If File Picker Mover is running, right-click its tray icon and choose **Exit**.
2. Download **FilePickerMover.exe**. To update, replace your previous copy in the same location so any existing startup entry still works.
3. Run the executable. The yellow folder with a blue arrow appears in the notification area. No installer or separate .NET runtime is required.

To verify the download, run `Get-FileHash .\FilePickerMover.exe -Algorithm SHA256` in PowerShell and compare the result with **SHA256SUMS.txt**.
