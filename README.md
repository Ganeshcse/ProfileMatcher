# Profile Matcher

A single Windows (WPF, .NET 10) application that reads groom profiles (images, PDF, Word `.docx`, text; Telugu and
English), compares them with the bride profile and files them into **Matching**, **Partial-Matching**,
**Non-Matching**, **Incompatible**, **Duplicate**, **Photos** or **Needs Review** folders under a `DD.MM.YYYY` sub-folder.

## Run

```
cd D:\GitHubRepos\ProfileMatcher
dotnet run --project src\ProfileMatcher.App
```

or start `src\ProfileMatcher.App\bin\Debug\net10.0-windows\ProfileMatcher.exe` after `dotnet build`.

Prerequisites: .NET 10 SDK, and Tesseract OCR with the `eng` and `tel` language data
(`winget install UB-Mannheim.TesseractOCR`). The **Setup checks** tab shows what is missing.

## Settings

`appsettings.json` (next to the exe): all folders and files, the Tesseract path, and the OCR tuning values.
Matching rules come from `Bride_Details\matchingCriteria.json` and `matchingStarDetails.json`.

## How a profile is decided

Checked in this order; the first rule that is not met decides the folder.

| Folder | Rule |
|---|---|
| Incompatible | The groom is not at least 1 day older than the bride (date of birth), or is not Male. Sub-folders: **Age**, then **Gender**. |
| Non-Matching | The gothram rule or the salary rule is not met (a USD/AED salary is not compared). Sub-folders: **Gothrams**, then **Salary**. |
| Matching | Date of birth, star, gothram and salary all pass. |
| Partial-Matching | Everything else: a star that does not match, or a date of birth, star, gothram or salary that could not be read (marked **Review**). |
| Duplicate | The same file or the same person was received before. Linked to the original. |
| Photos | A picture with no readable bio-data (only the groom's photo). |
| Needs Review | A file that could not be read into a profile (unreadable, unsupported, or no details found). You decide its folder with the buttons. |

Every folder has `DD.MM.YYYY` sub-folders. The profile details have **Matching / Non-Matching / Partial-Matching / Incompatible / Photos /
Needs Review** buttons above the tabs (the button for the folder a profile is already in is hidden); several profiles can be selected and
moved at once. In **Needs Review** the **Reason** filter shows why each file could not be read.

Location (bordering districts within 400 km) only sets a **Near / Far** priority and the list order. It never changes the folder.
Distances are straight-line between district centres, so they are approximate. Towns and districts come from
`src\ProfileMatcher.Core\Matching\LocationService.cs`; add new ones there.

## Files it writes

- `Bride_Details\Bride_Details.json`: the bride profile, read once. Use **Sync Bride Details** to read it again.
- `<Folder>\<DD.MM.YYYY>\<Groom name>.json` plus the original file, side by side. Notes are saved in this json.
- `followup.json` (next to the folders): all follow-ups, each linked to its groom json. The link is updated when a profile is moved.
- `logs\profilematcher-<date>.log` (next to the exe): errors name the file, the groom and the reason.

## Tests

```
dotnet test
```

Some tests read the real sample files and bride image (read-only) and are skipped when Tesseract or the files are missing.

## Project layout

- `src\ProfileMatcher.Core`: OCR, parsing, matching, storage (no UI).
- `src\ProfileMatcher.App`: the WPF window.
- `tests\ProfileMatcher.Tests`: xUnit tests.
- `nuget.config`: restores from nuget.org only (the corporate feed in the global config returns 401).
