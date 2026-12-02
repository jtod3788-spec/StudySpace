# StudySpace for Windows

StudySpace runs as a regular Windows desktop program. Open `StudySpace-Native.exe` on Windows 10 or 11. It uses Windows Forms for the interface and Windows' PDF engine for reading. Your workspace is saved locally in `%LOCALAPPDATA%\StudySpace\Desktop`.

To bring over your data, export a `.studyspace` backup from the previous edition, then open **Settings → Restore backup** in this edition.

PDF text search and quotation extraction use the OCR languages installed in Windows. EPUBs open in a native text reader with chapter navigation and reading preferences. Publisher styles and inline artwork are omitted in EPUBs.

## Build from source

On Windows, install the Windows SDK if it is missing. Run the following from this source directory in Windows PowerShell.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script builds `build\StudySpace.exe` with the Windows .NET Framework compiler. It does not fetch packages. The execution policy setting applies only to the PowerShell process used for the build.

Original StudySpace code and artwork are licensed under MIT. See `LICENSE`.
