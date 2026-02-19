# UI Function Audit (re-debug pass)

Every UI function was re-checked. Status and fixes applied.

## Menu

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| New | NewCommand | `New()` → ProjectService.New | OK |
| Open... | OpenCommand | `OpenAsync()` → picker, load, set path | OK |
| Save | SaveCommand | `SaveAsync()` when CurrentFilePath set | OK |
| Save As... | SaveAsCommand | `SaveAsAsync()` → save picker, save | OK |
| Import TXT/RTF... | ImportChaptersCommand | `ImportChaptersAsync()` → picker, ChapterImportService | OK |
| Undo | UndoCommand | `_projectService.Undo()` | OK |
| Recent Projects... | OpenRecentListCommand | `OpenRecentListAsync()` → dialog, LoadPathAsync | OK |
| Exit | ExitCommand | `Environment.Exit(0)` | OK |
| Settings | SettingsCommand | `ShowSettingsAsync()` → Settings dialog, LoadFull/SaveFull | OK |
| About | AboutCommand | `ShowAbout()` → message dialog | OK |

## Left panel (chapters)

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Import Chapters... | ImportChaptersCommand | Same as menu Import | OK |
| Clean All | CleanAllChaptersCommand | `CleanAllChapters()` → ChapterCleanService.CleanAll | OK |
| Chapter list | Project.Chapters, SelectedChapter | Two-way list + selection | OK |
| Chapter text | SelectedChapterRawText | Two-way; updates chapter RawText + WordCount | OK |

## Step bar

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| 1–6 step buttons | SetStepCommand + CommandParameter 0–5 | Sets CurrentStepIndex | OK |

## Step 0 – Project & Import

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Project name, Title, Author, etc. | Various text bindings | VM properties → Project metadata | OK |
| New / Open / Save / Save As | Same commands as menu | OK |

## Step 1 – Split volumes

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Volumes list | Project.Volumes | OK |
| Generate volume plan | GenerateVolumePlanCommand | `GenerateVolumePlan()` → one volume per chapter | OK |

## Step 2 – Reformat

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Print font | PrintFontName | VM → FormatProfiles.Print.FontName | OK |
| Font size (pt) | PrintFontSizePtText | **Fixed:** now bound to string property that parses int (6–72); avoids TextBox↔int binding issues | OK |
| Kindle indent | KindleFirstLineIndent | VM string ↔ double | OK |

## Step 3 – Cover

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Cover type | CoverTargetIndex | ComboBox 0/1/2 | OK |
| Upload artwork | UploadCoverCommand | `UploadCoverAsync()` → picker, add CoverDraft to project | OK |
| Generate artwork (AI) | GenerateCoverCommand | `GenerateCoverAsync()` → AppSettings + AIClient, show result | OK |
| Interior art list | Project.Images | OK |
| Generate interior art (AI) | GenerateInteriorArtCommand | `GenerateInteriorArtAsync()` → AI, add ImageAsset to project | OK |

## Step 4 – Export

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| EPUB / Cover JPG / etc. | ExportEpub, ExportCoverJpg, ... | VM properties | OK |
| Output folder | ExportOutputFolder | VM; Browse sets and raises property | OK |
| Browse... | BrowseExportFolderCommand | Folder picker, set ExportOutputFolder | OK |
| Export | ExportCommand | `ExportAsync()` → manifest + export_info.txt, message | OK |

## Step 5 – Issues

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Issues list | Project.Issues | Read-only display | OK |

## Settings dialog

| Function | Binding | Handler | Status |
|----------|---------|---------|--------|
| Provider | ComboBox 0=OpenAI, 1=Gemini, 2=Local | GetResult().Provider | OK |
| OpenAI / Gemini / Local fields | Shown by provider; GetResult() reads all | OK |
| Keybinding list | KeybindingRows; GetResult() builds Keybindings dict | OK |
| OK / Cancel | ResultOk, GetResult() | App calls SaveFull(dlg.GetResult()) | OK |

## AIClient (Local)

| Item | Status |
|------|--------|
| OpenAI | CallOpenAIAsync to api.openai.com | OK |
| Gemini | CallGeminiAsync to generativelanguage.googleapis.com | OK |
| Local | **Fixed:** CallLocalAsync tries OpenAI-compatible /v1/chat/completions first, then Ollama /api/generate so both OpenAI-compatible servers and raw Ollama work | OK |

## Fixes applied this pass

1. **PrintFontSizePt:** TextBox now bound to `PrintFontSizePtText` (string); parses int 6–72 and syncs to `PrintFontSizePt`. Avoids two-way string↔int binding issues.
2. **Local AI:** Local provider now tries `/v1/chat/completions` then falls back to Ollama `/api/generate` so local model URL works for both OpenAI-compatible and Ollama.

## Unbound / unused

- **DuplicateCommand:** Still in VM; not bound in UI (Duplicate was removed from menu). No bug.
- **OpenRecentCommand:** Parameterized command for “open this path”; not used by current Recent Projects dialog (dialog returns path to App, which calls LoadPathAsync). No bug.

Build after audit: **succeeded**.
