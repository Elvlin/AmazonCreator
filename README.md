# KDP Volume Formatter

Windows desktop app for formatting manuscript chapters for Amazon KDP, building volumes, generating cover/interior image using prompts, and exporting EPUB/PDF.
You can edit things manually, all use Ai model to auto format things than polish it afterward.

## Repository Contents

- `src/` application source code
- `tests/` unit tests
- `tools/` helper scripts/utilities
- `KDPVolumeFormatter.sln` solution file

## Tech Stack

- .NET 7
- Avalonia UI
- CommunityToolkit.Mvvm
- QuestPDF

## Prerequisites

- Windows 10/11
- .NET SDK 7.x

## Build

```powershell
dotnet build KDPVolumeFormatter.sln -c Release
```

## Run Tests

```powershell
dotnet test KDPVolumeFormatter.sln -c Release
```

## Publish EXE

```powershell
dotnet publish src/KDPVolumeFormatter/KDPVolumeFormatter.csproj -c Release -o publish/app
```

Published app output:

- `publish/app/KDPVolumeFormatter.exe`

## AI + Template Notes

- AI provider/model settings are in app Settings.
- Prompt templates are editable in the app via **Templates**.
- Template overrides are persisted in local app settings and are not hardcoded into source files.

## GitHub Upload Steps

1. Create a new GitHub repo.
2. Copy this folder content (`publish/Github`) into your local git repo root.
3. Initialize and push:

```powershell
git init
git add .
git commit -m "Initial commit"
git branch -M main
git remote add origin <your-repo-url>
git push -u origin main
```

## Suggested .gitignore

```gitignore
**/bin/
**/obj/
publish/
publish_backup_*/
*.user
*.suo
.vs/
```


