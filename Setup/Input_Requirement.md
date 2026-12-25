# Image Selection, Filtering, Comparison, Viewing Application

## Objective
The application shall read and parse every image, PDF, and text file in a configurable source folder. It shall compare the extracted information with the bride profile configured in the application, categorize each groom profile as **Matching** or **Non-Matching**, and move it to the corresponding configurable destination folder.

The application is intended to help a client search groom profiles received through WhatsApp or other sources. Downloading profiles from WhatsApp or other sources is outside the application’s scope. The client will add the downloaded profiles to the configured source folder.

The bride profile will be configured once for a single client and is expected to remain unchanged. Groom profiles may be provided as images, PDFs, or text files. They may be written in Telugu, English, or a combination of both. The application shall extract information from these files and compare it with the criteria in the bride profile.

## Pre-requisities

1. Check the configurable locations are accessible.
2. Check the configurable locations are available and exists, if not create a folder.
3. Check the necessary packages are installed to read the pdf, images (.png, .jpg, .jpeg or similar image formats) of different languages like Telugu, English. If not then recommend to install the necessary packages to read the above mentioned file formats.
4. Check bride profile is available upfront in the required format (.pdf or .jpg or .png or .jpeg) and able to read the data.

## Input & Output Folders & Files

1. Bride Profile details folder location - E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Bride_Details
2. Groom Profile input details folder location - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Input_Groom_Details"
3. Matching Profile folder location - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Matching"
4. Non-Matching Profile folder location - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Non-Matching"
5. Partial-Matching Profile folder location - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Partial-Matching"
6. Bride profile details - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Bride_Details\BrideProfileDetails.jpeg"
7. Bride profile matching star details - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Bride_Details\matchingStarDetails.json"
8. Minimum criteria details - "E:\OneDrive - Philips\Personal\Sis_Profiles_AI\Bride_Details\matchingCriteria.json"

## Application Source Folders & Files

1. Application shall be created, ran from this location - D:\GitHubRepos\ProfileMatcher
    * All application related code shall be created under this folder.

## Main Process

1. Read bride profile details configured in BrideDetails folder. Parse the data like Name, Fathers Name, DOB (Date of birth), TOB (Time of birth), Star, Raasi (Rasi), Gothram, Maternal/Uncle's/Uncles Gothram and save it in an easy format preferrably in a json format. So that this data does not require to read every time on every comparison.

2. Capture the salary details of the bridge details as well and save it in the same .json file. Similarly if there are other details which is not mentioned in the above list as well read those details and save it in the same .json file.

3. Call the json file as Bride_Details.json.

4. This data can be read during the service startup and also allow to re-read the updated profile details from the UI application by providing an button to sync/read Bride details.

5. Read each and every file present in the InputSource location folder. Input file may be of type images like .jpg or .png or .jpeg. Input impage file types can be other formats as well. Input source can also be a .pdf or .doc or .docx or .txt file formats.

6. The input source details is about the groom details. Capture the groom name, fathers name, contact number, address details, salary (if present), occupation (if present), job details (if present), occupation (if present), expectations (if present), references (if present), gothram or swagothram (if present), menamamma gothram or maternal gothram or Uncles gothram or uncle's gothram(if present).
    * Every profile may have different names of gothram. 1. Self gothram and 2. Maternal Gothram
    Some profiles may list Maternal Gothram as Menamamma gothram or Uncles gothram or uncle's gothram.

7. Some of the details may not present as I have asked in the above to capture it, in that case keep it as "NA". Save the data in json fomrat. Keep the json file with the groom fullname.json.

8. The application shall log an error message in case if any of the groom details are not able to read into the log file. Use any available logger framework/libraries to log it. While logging use actual file name, groom name, error that is faced to access the file, to read the content or to parse or some other issue.

9. Once the data is read into .json file for each profile, the next step is to do the comparison with the data with bride details. Following are the minimum rules in order to consider that it is matching basic profile details
    a. Star of groom must be in the list of the matching stars of Bride
    b. Gothram or Swagothram of groom must not be the same as Brides
    c. Maternal Gothram of groom may be matching with brides maternal gothram. Such profiles are allowed to say as "Matching"
    d. Bride salary must be 20 Lakhs Per Annum (LPA) or monthly minimum 1,20,000 per month. All salaries in Indian Rupees.
    e. Some of the groom profiles might be in USD or AED. Such cases do not check for the salary comparison.
    f. Give priority to the profiles which are near to bride location. Near meaning here is bordering districts with-in 400 Kms.
    
10. Profiles which are matching all above criteria move them to a different folder "Matching" and save it under the sub-folder based on the date.
    a. Subfolder name should be the current system date in "DD.MM.YYYY" format.

11. Profiles which are not matching any above criteria move them to a different folder "Non-Matching" and save it under the sub-folder based on the date.
    a. Subfolder name should be the current system date in "DD.MM.YYYY" format.

12. Profiles which are partially matching any above criteria move them to a different folder "Partial-Matching" and save it under the sub-folder based on the date.
    a. Subfolder name should be the current system date in "DD.MM.YYYY" format.

## Main Application Features

1. The application shall consists of 2 components.
    a. Main UI application
    b. Backend service (preferrably a Windows or an IIS hosted REST Service)

Note: If the requirement does not need to create a web service, I would prefer to keep it simple Windows based application having all logic in-place with in the one application.

I am open for suggestions.

### Main Functionalities of Backend service/application

1. The system shall be able to read bride profile details, matching star details (**matchingStarDetails.json**) that are saved in **Bride_Details** folder.
2. The system shall be able to save the read bride details in a .json format for each read on the next time.
3. The system shall be able to read the each input groom details from the configured location.
4. The system shall be able to parse the read each profile data (groom profile) and compare with brides profile details, matching stars and the minimum criterial details.
5. Matching criteria details are available in the Bride_Details folder. Refer to **matchingCriteria.json** file
6. The system shall be able to move the groom profile based on the comparison result
    a. Move the groom profile details to **Matching** folder if all minimum criteria is met.
    b. Move the groom profile details to **Non-Matching** folder if any of the minimum criteria is not met.
    c. Move the groom profile details to **Partial-Matching** folder if at-least 1 criteria is met.
7. The system shall allow to view the groom profile details in the application.
8. The system shall allow to filter by Matching, Non-Matching, Partial-Matching folders and view the groom details belongs to that folder.
9. The system shall allow to enter some notes for each profile. The field is a free text where user can input any details.
10. The system shall allow to add a follow-up button with a date field and remind in the application with list of follow-ups.
11. The system shall allow to change the groom profile to either matching, non-matching or partial-matching. E.g. If the profile is in matching then system shall allow to select either Non-matching or Partial-Matching and allow to save the profile. The saved profile shall be moved to the respective folder as per above mentioned.
12. The system shall allow to move a matching profile to either non-matching or partial-matching profiles. The data saved for the profile shall not be deleted. This is applicable for profiles that are in non-matching and partial-matching that movement of profiles shall be allowed with in other folders.
13. The notes data shall be saved in the groom profile json file.
14. The followup data shall be saved in common json with a link to the groom profile details.
    Note: The groom profile details may be in either Matching, Non-Matching, Partial-Matching folders. So followup.json file shall point to the right location.
    If the profile from non-matching folder is moved to matching then the link/path in followup data shall also be updated.  

---

# Additions and Clarifications - 19.12.2026

This section was added on **19.12.2026**. The sections above are unchanged. It records what the application does that the
original requirements did not state, the decisions taken while building it, and the two enhancements requested on 19.12.2026.
Where this section is more specific than the text above, this section describes the implemented behaviour.

## A. Enhancements requested on 19.12.2026 (implemented)

### A1. Gender of the groom

1. `matchingCriteria.json` now includes a `gender` section: `"groomMustBe": "Male"`. Setting it to an empty string switches the check off.
2. If the profile is **Female**, it is always moved to **Non-Matching**, even when star, gothram and salary all match, and even when other details could not be read.
3. Gender is read from the "Gender" or "Sex" line (Male / M / Boy and Female / F / Girl, and the Telugu words for these).
   A "Bride Name" or "Girl's Name" label also marks the profile as female.
4. If a profile has **no gender line**, the profile is not held back by this check. The Match result shows the note
   "Gender not found in the profile; treated as Male." Only a clearly Female profile is rejected.
5. Profiles that were filed before this rule existed are not re-checked. Use "Save and move" to correct them.

### A2. Order of profiles and sub-folders

1. The profile list is shown in the **order in which the profiles were processed** (oldest first). A **Processed** column shows the date and time.
   Clicking a column heading sorts by that column.
2. The date **sub-folders** (e.g. `19.12.2026`) are shown in a **Sub-folder** column and in the details of each profile (`Matching \ 19.12.2026`).
3. The **Folder** filter offers All, Matching, Partial-Matching and Non-Matching.
4. A **Sub-folder** filter lists the sub-folders that actually exist under the selected folder, in date order, each with the number of profiles in it
   (e.g. `19.12.2026 (12)`). The list changes when the Folder filter changes.

## B. Behaviour not stated in the original requirements (implemented)

### B1. Application and technology

1. A single Windows desktop application (WPF, .NET 10). There is no separate web service; all logic runs inside the one application.
2. Code is under `D:\GitHubRepos\ProfileMatcher`:
   `src\ProfileMatcher.Core` (reading, parsing, matching, storage), `src\ProfileMatcher.App` (screen) and `tests\ProfileMatcher.Tests`.
3. Run with `dotnet run --project src\ProfileMatcher.App` from that folder (see `README.md`).
4. All folder and file locations in this document, and the OCR settings, are in `appsettings.json` next to the program and can be changed without rebuilding.
5. A local `nuget.config` restores packages from nuget.org only, because the corporate package feed in the global NuGet configuration returns 401.

### B2. Reading the files

1. Supported files: images (`.jpg`, `.jpeg`, `.png`, `.bmp`, `.gif`, `.tif`, `.tiff`, `.webp`; `.heic` is accepted but has not been tested), `.pdf`, `.docx` and `.txt`.
   Legacy `.doc` is **not** supported; the log asks the user to save the file as `.docx` or `.pdf`.
2. Text is read from images with the locally installed **Tesseract OCR** using English and Telugu (`eng+tel`). No data leaves the machine.
3. Every image is **pre-processed inside the application** before OCR (grey scale, contrast stretch, enlargement).
   If too few field labels are recognised, the application retries automatically with an inverted image (light text on a dark background)
   and a different page layout mode.
4. Words that the OCR is very unsure about are dropped, and scan noise (stray symbols, short fragments, background Telugu text next to English values)
   is trimmed from the values.
5. PDFs with a text layer are read directly. Scanned PDFs are drawn page by page and read with OCR.
6. For Word files, tables written as "label | value" are read as "label : value".
7. All sub-folders of the input folder are read, not only the top level.
8. Files with the same labels in different wording are understood (for example Gotra / Gothram / Swagothram, Nakshatra / Star, Package / Income / Salary,
   Uncle's Gothram / Maternal Gotra / Menamamma Gothram). Telugu labels are supported for the main fields.
9. Spelling variants of the 27 stars are treated as the same star (for example Magha = Makha, Dhanishta = Dhanista, Mrigasira = Mrugasira,
   Sathabisham = Shatabhisha, Uttarabadhra = Uttarabhadra), and a step/pada such as "1st Step" is ignored.
   Gothrams are compared by sound, so small spelling differences do not hide a match.
10. A second "Gothram" line without a prefix (for example when the "Uncle's" label is partly unreadable) is taken as the maternal gothram.
11. Other details on the profile (height, complexion, siblings, caste, e-mail, landline, father's/mother's occupation and any other "label : value" line)
    are kept in `OtherDetails` in the groom json, as the requirement asked for "other details".
12. Contact numbers are the numbers in the contact field. Numbers of other people (references, brother-in-law) are kept in their own fields.

### B3. Bride profile

1. At start-up the application uses `Bride_Details.json` (in the `Bride_Details` folder) if it is newer than the bride profile file;
   otherwise it reads the bride profile again. The **Sync Bride Details** button always reads it again and rewrites the json.
2. The bride's district is found from her address (Anakapalli) and is used for the location priority.
3. If the bride's name, star, gothram or district cannot be read, a warning is shown, because matching would be unreliable.
4. Profiles that were already filed are **not** re-checked after a bride sync or after `matchingCriteria.json` is changed.

### B4. Matching rules (resolves the overlap between points 9-12 and 6a-c of the original text)

| Result | Rule |
|---|---|
| **Matching** | Gender is not Female, and star, gothram and salary **all pass**. A USD/AED salary is not compared and does not block. |
| **Non-Matching** | The profile is Female, **or** none of star, gothram and salary passed and none is unknown. |
| **Partial-Matching** | Everything else: at least one passed but not all, **or** star, gothram or salary could not be read. |

1. A profile where star, gothram or salary could not be read is never put in Non-Matching for that reason. It goes to Partial-Matching and is marked **Review**.
2. **Star:** the groom's star must be in `matchingStarDetails.json` (after spelling variants are treated as equal).
3. **Gothram:** the groom's gothram / swagothram must differ from the bride's. The same maternal gothram is allowed.
4. **Salary** (all amounts in Indian rupees):
   1. Annual figures are compared with 20 lakhs per annum and monthly figures with 1,20,000 per month. The two are not converted into each other.
   2. A range such as "42-50 Lakhs" uses the lower figure.
   3. USD and AED salaries are not compared (shown as "Not compared"). Any other currency is treated as unreadable and the profile is marked Review.
   4. A salary without a unit or period is guessed (a large number is annual, a small one monthly, a very small one is lakhs) and the Match result says so.
   5. The original text said "Bride salary" in point 9d; this means the **groom's** salary.
5. **Location:** the district in the groom's address is found from a built-in list of Andhra Pradesh, Telangana and some other places (`LocationService.cs`).
   Distance is the straight-line distance between district centres, so it is approximate. A profile within 400 km is **Near**, otherwise **Far**,
   and **Unknown** when the district is not found. Location only sets a priority and never changes the folder.

### B5. Filing the profiles

1. The original file is **moved** (not copied) from the input folder, together with its json, into
   `<Matching | Partial-Matching | Non-Matching>\DD.MM.YYYY\` (the date of processing).
2. The json is named after the groom's full name. If the same name already exists, `(2)`, `(3)` is added so nothing is overwritten.
   When the name cannot be read, the original file name is used.
3. A file that cannot be processed (unsupported type, unreadable, or no field labels found) is **left in the input folder** and an error is logged.
   It is tried again the next time the input folder is processed.
4. Each groom json also holds: a unique profile id, the original file name, how the file was read, the processing time, the match result
   (each criterion, why it passed or failed, and the location), the current folder, notes and a history of moves.
5. Missing details are saved as "NA".

### B6. Logging and set-up checks

1. Logging uses Serilog, one file per day (`logs\profilematcher-<date>.log` next to the program), kept for 60 days.
2. Error and warning lines name the **file**, the **groom**, the **stage** (read content, parse details, compare, save and move) and the **error**.
   A warning also lists the details that were not found in a profile.
3. The **Setup checks** tab (and a message at start-up) runs the pre-requisites: folders exist and are accessible (missing output folders are created),
   Tesseract and its English and Telugu language data are installed (with the command to install them if not), and the bride profile, matching star file
   and matching criteria file are present and can be opened. **Sync** and **Process** are disabled while a check fails.

### B7. Screen

1. **Process Input Folder** reads, compares and files the profiles, then shows a summary (counts per folder, profiles marked Review, files that failed).
   The profile list shows only profiles that have already been processed, not the files still waiting in the input folder.
2. The list shows processed time, name, folder, sub-folder, star, salary, location (Near / Far with km) and a Review flag, and can be searched by name, star, gothram,
   address, occupation, notes, father's name or phone number.
3. A profile shows its details, the match result with the reason for each criterion, and the original image (other file types open with the "Open original file" button).
4. **Notes** are saved in the groom json.
5. **Save and move** moves a profile from any folder to any other folder (Matching, Partial-Matching, Non-Matching). The profile is placed in the
   target folder under today's date, nothing is deleted, notes are kept, and the move is added to the history.
6. **Follow-ups:**
   1. A follow-up has a date and a note and is saved in one common file, `followup.json`, next to the folders (`Sis_Profiles_AI\followup.json`).
   2. Each follow-up is linked to the groom json by profile id and path. The path is updated automatically when the profile is moved to another folder.
   3. The Follow-ups tab lists them by date; overdue ones are red and today's are orange. A follow-up can be marked done, deleted, or opened at its profile.
   4. A reminder message is shown at start-up, and the application checks again every 15 minutes while it is open. The message appears when the number of due or overdue follow-ups has gone up; the Follow-ups tab title always shows how many are due.

## C. Known limitations and open items (as on 19.12.2026)

1. **Open decision:** a file with no field labels (for example a poster with the name and details in centred lines) cannot be read reliably.
   Today it stays in the input folder with an error logged. Proposed: move it to Partial-Matching marked Review, with the OCR text saved in its json.
2. **Open decision:** some pictures clip the first letters of the labels ("ame", "ate of Birth", "irth Star"), and then nothing is read.
   Proposed: match labels even when their first letters are missing.
3. Scanned PDFs, Telugu-only profiles and Word files from real clients have not been tested; they have only been tested with generated samples.
4. Reading is only as good as the picture: low-quality, rotated or very decorative images can give wrong or missing values. Profiles with an unreadable star,
   gothram or salary are marked Review so that they are checked by hand.
5. Legacy `.doc` files are not supported (see B2).

---

# Update - 20.12.2026

This section is appended to the earlier text. Where it changes something written before, that is said clearly.

## D. Duplicate profiles

1. **Why:** the same groom profile can arrive more than once (the same picture forwarded again, or a different picture or file of the same person).
2. **When it is checked:** before a profile is processed. Each file is compared with
   - the profiles already processed (Matching, Partial-Matching and Non-Matching folders),
   - the files processed earlier in the same run, and
   - the files that are still waiting in `Input_Groom_Details` (the oldest file is processed first, so the oldest copy is always the original).
3. **How a duplicate is recognised:**
   1. The file is byte-for-byte identical to an earlier one (checked before any OCR is done).
   2. After reading, the same person is identified when two details agree: name and date of birth, or name and a phone number.
      Name matching ignores initials, titles ("Chi.", "Mr."), word order and small spelling or OCR differences.
   3. If the name cannot be read on either side, date of birth and phone number together are used.
   4. One shared detail is not enough. Brothers or twins who share a phone number, or two people with the same name, are not marked as duplicates.
4. **What happens:** the profile is marked **Duplicate** and moved to the new folder **DuplicateProfiles** (inside date sub-folders, like the other folders).
   The folder is configurable (`DuplicateFolder` in `appsettings.json`) and is checked at start-up with the other folders.
5. **Link to the original:** the groom json holds *Duplicate of* with the original's profile id, name, file path, current location (folder / date) and the reason it was
   judged a duplicate. If the original is later moved to another folder, the path in its duplicates is updated automatically.
   When a duplicate matches several earlier profiles, the oldest one is the original, so a duplicate of a duplicate always points to the original.
6. **Manual marking:** a **Mark as Duplicate** button on the profile details (asks for confirmation) moves any profile to DuplicateProfiles.
   Because the user has not picked an original, the link is left **blank** and the profile shows "(not linked)". The folder it came from is remembered.
7. **Undo:** a duplicate (automatic or manual) can be put back with *Save and move* to Matching, Partial-Matching or Non-Matching; the duplicate mark and link are then removed.
   Every move is written in the profile's history.
8. **Screen:**
   1. The **Folder** filter has a new item **Duplicate**, and the sub-folder filter lists its date folders.
   2. The list has a new column **Duplicate of** (original's name, "(not linked)" for a manual mark, blank for others).
   3. The details show *Duplicate of* and *Why a duplicate*, and a **Go to original profile** button selects the original in the list.
9. **Processing summary and log:** the summary and the "Done" log line count duplicates. Each duplicate writes a log line naming the file, the groom, the original and the reason.
10. **Change to earlier text (B5):** there are now four folders (Matching, Partial-Matching, Non-Matching, DuplicateProfiles).
    **Change to the processing order (B1):** files are processed oldest first (by file last-modified time, then by name), so that the oldest copy of a profile is the original.

## E. Log viewer

1. A new tab **Logs** shows the log file as a table instead of plain text: Time, Level, File, Groom, Stage, Result and Message.
   Errors are red and warnings are orange.
2. **Select a file:** a drop-down lists the log files of the log folder (the latest is selected when the tab is opened); **Browse** opens any other log file.
   **Reload** re-reads the file (also while the application is writing to it), **Open in Notepad** and **Open log folder** are available.
3. **Filters:** check boxes for **Errors**, **Warnings**, **Info** and **Debug**, and a search box (matches file name, groom name or message).
   Debug is off by default. A summary line shows how many entries are shown and how many are errors / warnings.
4. Selecting a row shows its full text below, including any exception details that follow the entry in the file.
5. Logging itself is unchanged; the viewer only reads the file.

## F. Known limitations of this update (as on 20.12.2026)

1. An identical copy of a file that could not be read (an unreadable first copy is not stored as a profile) cannot be linked to an original; the copy is treated like the first one.
2. Duplicates are judged by the details read from the profile. If a real duplicate is read so badly that neither name, date of birth nor phone number agrees, it is not found; use **Mark as Duplicate**.
3. A change in a profile's details (for example a new phone number) with an otherwise identical name and date of birth is still reported as a duplicate; check the reason shown.
4. The open items in section C (unreadable files, scanned PDFs, Telugu-only profiles) are unchanged.

---

# Update 2 - 20.12.2026

## G. Date of birth is the 1st matching criterion

1. **Rule:** the groom must be at least **1 day older** than the bride, that is, born at least 1 day **before** the bride's date of birth.
   The bride's date of birth is read from her profile (`Bride_Details.json`, now 07-04-1994, so the groom must be born on or before 06-04-1994).
   (The first wording of this rule said "after"; it was corrected on the same day to "older".)
2. **If the rule is not met** (born on the same day as the bride, or later, i.e. younger), the profile is **Non-Matching**, whatever star, gothram and salary say.
   It works like the gender rule and is shown in the details as "Date of birth" at the top of the criteria list, with the reason (for example "Groom born 01-01-1996, 634 day(s) younger than the bride").
3. **Date of birth not readable** (missing, or not a real date such as 31-02-1996): the profile cannot be Matching. It goes to Partial-Matching and is marked **Review**.
   It is not sent to Non-Matching, because the problem may only be the reading of the picture.
4. **Date format:** day first (dd-mm-yyyy, with - / or . as separators). A two-digit year is read as 20yy up to the current year and 19yy after that.
5. **Setting:** `matchingCriteria.json` has a new `dateOfBirth` section with `minimumDaysOlderThanBride` (now 1). Removing the value (null) switches the check off.
6. **If the bride's date of birth cannot be read,** the check is skipped (nothing is failed because of it) and a warning is written in the log.
7. **Order of the rules:** date of birth and gender are both hard rules (a failure of either gives Non-Matching, and both reasons are shown). The star, gothram and salary rules then decide
   Matching / Partial-Matching / Non-Matching as before.
8. **Profiles that were processed earlier are not re-checked.** The rule applies to profiles processed from now on; the user will re-process the existing profiles manually.

---

# Update 3 - 22.12.2026

## H. New folders, new rules for Non-Matching, and easier viewing

### H1. Folders (all under Sis_Profiles_AI, each with `DD.MM.YYYY` sub-folders)

| Folder | What goes there |
|---|---|
| Matching | Date of birth, star, gothram and salary all pass. |
| Partial-Matching | Everything else: a star that does not match, or a date of birth, star, gothram or salary that could not be read (marked Review). |
| Non-Matching | The gothram rule or the salary rule is not met. |
| **Incompatible** (new) | The date of birth (age) rule is not met, or the groom is not Male. |
| Duplicate | Same file or same person received before (see D). |
| **Photos** (new) | A picture of the groom with no bio-data. |
| **NeedsReview** (new) | A file that could not be turned into a profile. |

The folder paths are `IncompatibleFolder`, `NeedsReviewFolder` and `PhotosFolder` in `appsettings.json`.
The Folder filter has new items **Incompatible**, **Needs Review** and **Photos**.

**Changes to earlier text:** (a) a Female profile and a profile that fails the age rule no longer go to Non-Matching (see A, G); they go to Incompatible.
(b) a profile that fails only the gothram rule, or only the salary rule, now goes to Non-Matching (before, it went to Partial-Matching, and Non-Matching needed star,
gothram and salary all to fail). A star that does not match, on its own, still gives Partial-Matching. (c) Files that could not be read are no longer left in the input folder (see C):
they are moved to NeedsReview. The input folder holds only files that are waiting to be processed.

### H2. Incompatible and Non-Matching groups

1. Incompatible has sub-folders (inside the date folder) **Age** and **Gender**. A profile that fails both goes to Age (the first).
2. Non-Matching has sub-folders **Gothrams** and **Salary**. A profile that fails both goes to Gothrams (the first).
3. A profile that is moved to Incompatible or Non-Matching by hand is filed by its own match result. If it has no failing rule it goes to **Other**. Profiles that were already in
   Non-Matching before this change are not moved; they are shown as **Other**.
4. A new filter **Reason** next to Sub-folder is enabled only for Non-Matching (Gothrams, Salary, Other), Incompatible (Age, Gender, Other) and Needs Review (the reasons in H4).
   The list has a **Reason** column. Each entry shows how many profiles it holds.
5. The gothram rule itself is unchanged (the groom's gothram must differ from the bride's; a maternal gothram that is the same as the bride's is allowed).
6. The reasons are stored in the profile's match result, so a profile moved away and back is filed in the same group again.

### H3. Photos

1. A picture is a photo when no field labels are found and the picture has hardly any readable text. To tell a plain photo from a collage with a small bio-data panel,
   a picture that gave almost no text is read again in 6 enlarged, overlapping pieces. If fewer than 10 clearly readable words are found (`PhotoMaxReadableWords`), it is a photo;
   otherwise the area with the text is cut out and read again at a larger size, and the normal reading continues.
2. For a photo no details are shown: only the Original tab (image viewer), **View original file** and **View folder**. A photo can be moved to Matching, Non-Matching,
   Partial-Matching, Incompatible, or back to Needs Review (all buttons are enabled), in case a bio-data was taken for a photo.
3. A photo whose text is too small to read is not recognised as a bio-data. If the text is readable but has no labels (a poster), it goes to Needs Review instead.

### H4. Needs Review

1. Files that cannot be turned into a profile are moved (not copied) from the input folder to `NeedsReview\DD.MM.YYYY\` with a small json that holds the reason. The reasons are:
   **No details found** (labels or text, but no usable values), **Unreadable file** (corrupt or not a real picture), **Unsupported file type** (for example `.doc`, videos), **Read error**.
2. The summary after processing counts these by reason; the log has a warning line with the file, the reason and where it was saved.
3. A file stays in the input folder only when it could not be moved at all (for example it is open in another program), or when the OCR program is missing. The latter is a setup problem,
   so no file is sent to Needs Review for it.
4. In Needs Review the details show why it needs review and what to do. The buttons Matching, Non-Matching, Partial-Matching, Incompatible and **Photos** move it. Notes and follow-ups are kept.
5. The same file received again is recognised as a duplicate, also for Photos and Needs Review files.
6. Also read better (less goes to Needs Review): labels with a wrong letter ("Date of Birt"), noise in front of a label, "Paternal Gotram", a date with the month in words ("29 July 1994"),
   a salary with a dollar sign ("$150K"), and collages where the bio-data is only a small part of the picture. Pictures that are not bio-data at all (posters, invitations) or bio-data in Kannada
   or in small Telugu print are still not readable and go to Needs Review.

### H5. Buttons above the tabs

1. Above the Details / Match result / Original tabs there are buttons **Matching, Non-Matching, Partial-Matching, Incompatible, Photos, Needs Review**.
   A button is shown only if the selected profile can be moved there: the button of its current folder is hidden. For example a Matching profile shows Non-Matching, Partial-Matching and Incompatible.
2. **Photos** is shown only for a profile in Needs Review; **Needs Review** only for a profile in Photos.
3. A click moves the profile at once (no confirmation) and saves the notes typed. The drop-down in the Move box stays.
4. Several profiles can be selected (Ctrl / Shift) and moved with one click; the app asks once to confirm. With several selected, only the buttons work.

### H6. Image viewer

1. The Original tab fits the whole image in the available space (**Fit to window**).
2. **Enlarge (100%)** shows the image at full size with horizontal and vertical scroll bars; **+** and **-** or Ctrl + mouse wheel zoom.
3. **Open in popup window** opens the image in a window of its own, with the same buttons. It can be moved, resized and left open beside the application; Esc closes it. More than one can be open.
4. The buttons on the Details tab are now called **View original file** and **View folder**.

### H7. Open items (as on 22.12.2026)

1. Pictures with bio-data only as small print, in Kannada, or in Telugu are not read reliably by the OCR on this machine and go to Needs Review. A better reading would need an online
   service, which sends the profiles outside this computer, so it is not used.
2. A photo with a bio-data card in the picture that is too small to read is filed in Photos; use the Needs Review button to correct it.
3. Reading a picture that has almost no text takes longer (about 3 to 4 seconds each) because of the enlarged reading.
4. Profiles already filed are not re-checked; re-process them by hand if the new rules should apply.

---

# Update 4 - 24.12.2026

## I. After a move, the next profile is shown

1. When a profile is moved with one of the buttons above the tabs (Matching, Non-Matching, Partial-Matching, Incompatible, Photos, Needs Review), the application selects the **next profile** in the
   list and shows it on the right panel. The user does not have to select it again.
2. "Next" is the row below the moved profile in the list as it is shown at that moment (same Folder, Sub-folder, Reason and Search filters, same sort order).
   If the moved profile was the last row, the row above it is shown. If no other row is left, nothing is selected.
3. This works the same for **Save and move** (the drop-down) and **Mark as Duplicate**.
4. When several profiles are selected and moved together, the profile after the last moved one is shown.
5. When the Folder filter is **All**, a moved profile stays in the list under its new folder; the next row below it is still the one that is selected.
6. If a move fails, the message is shown and the profile that could not be moved stays selected.
7. The Original tab (or any other tab) stays as it was, so a series of profiles can be looked at and moved one after the other.
