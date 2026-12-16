# 360 Folder Remover

A Windows 10/11 WinForms utility targeting .NET 8. It searches `C:\` for directories named exactly `360`, displays the results, and lets the user select one folder for deletion after confirmation.

## Build

Open `FolderRemover.sln` in Visual Studio 2022 with the .NET 8 SDK, or run:

```powershell
dotnet build FolderRemover.csproj -c Release
```

The app requests administrator approval through Windows UAC. It does not terminate processes or bypass file locks; folders that are in use may fail to delete and will show an error.

## Safety

Search results are not deleted automatically. Only the explicitly selected folder is targeted. Windows system directories and the drive root are blocked. Review the full path before confirming deletion.
