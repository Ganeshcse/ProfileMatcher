using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Services;
using ProfileMatcher.Core.Storage;

namespace ProfileMatcher.App;

public sealed record CategoryOption(ProfileCategory Value, string Text);

public sealed record SubFolderOption(string? Name, string Text);

public partial class MainWindow : Window
{
    private static AppServices Svc => App.Services;

    private readonly ObservableCollection<ProfileRow> _rows = new();
    private ICollectionView? _view;
    private BrideProfile? _bride;
    private bool _setupOk;
    private int _lastDueCount;
    private bool _updatingSubFolders;
    private string? _sortProperty;
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;
    private readonly DispatcherTimer _reminderTimer = new() { Interval = TimeSpan.FromMinutes(15) };

    public MainWindow()
    {
        InitializeComponent();

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = FilterRow;
        ApplyDefaultSort();
        ProfileList.ItemsSource = _view;

        MoveBox.DisplayMemberPath = nameof(CategoryOption.Text);
        _reminderTimer.Tick += (_, _) => RefreshFollowUps(notify: true);
    }

    // ------------------------------------------------------------------ start-up

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        FollowDate.SelectedDate = DateTime.Today.AddDays(1);

        await RunSetupChecksAsync(showProblems: true);
        await LoadBrideAsync(forceSync: false);
        ReloadProfiles();
        InitLogViewer();
        RefreshFollowUps(notify: true);
        _reminderTimer.Start();

        SetStatus(_setupOk ? "Ready." : "Ready, but some setup checks failed. See the Setup checks tab.");
    }

    private async Task RunSetupChecksAsync(bool showProblems)
    {
        SetBusy(true, "Checking folders and OCR setup...");
        try
        {
            var results = await Task.Run(() => PrerequisiteChecker.Run(Svc.Settings, Svc.Extractor));
            CheckList.ItemsSource = results;
            var failed = results.Where(r => !r.Ok).ToList();
            _setupOk = failed.Count == 0;

            foreach (var r in results)
            {
                if (r.Ok) Svc.Log.Information("Setup check OK: {Name} - {Message}", r.Name, r.Message);
                else Svc.Log.Error("Setup check FAILED: {Name} - {Message} {Recommendation}", r.Name, r.Message, r.Recommendation);
            }

            if (!_setupOk && showProblems)
            {
                var sb = new StringBuilder("Some setup checks failed:\n\n");
                foreach (var f in failed)
                {
                    sb.AppendLine($"• {f.Name}: {f.Message}");
                    if (!string.IsNullOrEmpty(f.Recommendation))
                        sb.AppendLine($"   → {f.Recommendation}");
                }
                MessageBox.Show(this, sb.ToString(), "Setup needed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void RecheckSetup_Click(object sender, RoutedEventArgs e)
    {
        await RunSetupChecksAsync(showProblems: false);
        SetStatus(_setupOk ? "All setup checks passed." : "Some setup checks still fail.");
    }

    // ------------------------------------------------------------------ bride

    private async Task LoadBrideAsync(bool forceSync)
    {
        if (!_setupOk)
        {
            BrideSummary.Text = "Bride profile not loaded: fix the setup problems first.";
            return;
        }

        SetBusy(true, forceSync ? "Reading the bride profile again..." : "Loading bride details...");
        try
        {
            _bride = await Task.Run(() => forceSync ? Svc.Bride.Sync() : Svc.Bride.LoadOrSync());
            ShowBrideSummary();

            var warnings = BrideService.Validate(_bride);
            if (warnings.Count > 0)
                MessageBox.Show(this, "The bride profile was read, but:\n\n• " + string.Join("\n• ", warnings) +
                    "\n\nMatching may be unreliable. Check Bride_Details.json, or use a clearer bride image.",
                    "Check the bride details", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "File: {File} | Groom: Bride | Stage: Read bride profile | Error: {Error}", Svc.Settings.Paths.BrideProfileFile, ex.Message);
            _bride = null;
            BrideSummary.Text = "Bride profile could not be read: " + ex.Message;
            MessageBox.Show(this, "The bride profile could not be read.\n\n" + ex.Message, "Bride profile", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowBrideSummary()
    {
        if (_bride is null)
            return;
        BrideSummary.Text = $"Bride: {_bride.FullName}   |   Star: {_bride.Star}   |   Gothram: {_bride.Gothram}   |   " +
                            $"Salary: {_bride.Salary}   |   District: {_bride.Location.District}";
    }

    private async void SyncBride_Click(object sender, RoutedEventArgs e)
    {
        await LoadBrideAsync(forceSync: true);
        if (_bride is not null)
            SetStatus("Bride details read again and saved to Bride_Details.json. Profiles already filed are not re-checked.");
    }

    // ------------------------------------------------------------------ processing

    private async void Process_Click(object sender, RoutedEventArgs e)
    {
        if (_bride is null)
        {
            await LoadBrideAsync(forceSync: false);
            if (_bride is null)
                return;
        }

        SetBusy(true, "Reading groom profiles...");
        ProcessingSummary? summary = null;
        try
        {
            var bride = _bride;
            var progress = new Progress<string>(m => SetStatus("Reading " + m));
            summary = await Task.Run(() =>
            {
                var stars = Svc.Bride.LoadMatchingStars();
                var criteria = Svc.Bride.LoadCriteria();
                var engine = new ProfileMatcherEngine(bride, stars, criteria);
                return Svc.Processing.ProcessInputFolder(engine, progress);
            });
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Processing the input folder failed: {Error}", ex.Message);
            MessageBox.Show(this, "Processing stopped:\n\n" + ex.Message, "Process input folder", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }

        ReloadProfiles();
        RefreshFollowUps(notify: false);

        if (summary is null)
            return;

        if (summary.Files.Count == 0)
        {
            SetStatus("The input folder is empty.");
            MessageBox.Show(this, "There are no files in the input folder:\n" + Svc.Settings.Paths.InputFolder, "Process input folder",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{summary.Files.Count} file(s) read.");
        sb.AppendLine($"   Matching: {summary.Matching}");
        sb.AppendLine($"   Partial-Matching: {summary.Partial}");
        sb.AppendLine($"   Non-Matching: {summary.NonMatching}");
        if (summary.Incompatible > 0)
            sb.AppendLine($"   Incompatible (age or gender): {summary.Incompatible}");
        if (summary.Duplicate > 0)
            sb.AppendLine($"   Duplicate: {summary.Duplicate} (moved to DuplicateProfiles)");
        if (summary.Photos > 0)
            sb.AppendLine($"   Photos only (no bio-data): {summary.Photos}");
        if (summary.NeedsReview > 0)
        {
            sb.AppendLine($"   Needs Review (could not be read): {summary.NeedsReview}");
            foreach (var g in summary.Files.Where(f => f.Category == ProfileCategory.NeedsReview).GroupBy(f => f.ReviewKind ?? "Other").OrderByDescending(g => g.Count()))
                sb.AppendLine($"        {g.Key}: {g.Count()}");
        }
        var review = summary.Files.Count(f => f.NeedsReview && f.Category != ProfileCategory.NeedsReview);
        if (review > 0)
            sb.AppendLine($"   {review} profile(s) need a manual look (marked 'Review').");
        if (summary.Failed > 0)
        {
            sb.AppendLine($"\n{summary.Failed} file(s) could not be filed and are still in the input folder:");
            foreach (var f in summary.Files.Where(f => f.Error is not null).Take(10))
                sb.AppendLine($"   • {f.FileName}: {f.Error}");
            if (summary.Failed > 10)
                sb.AppendLine($"   ...and {summary.Failed - 10} more. See the log.");
            sb.AppendLine("\nThe log folder has the full details.");
        }

        SetStatus($"Done: {summary.Matching} matching, {summary.Partial} partial, {summary.NonMatching} non-matching, {summary.Incompatible} incompatible, " +
                  $"{summary.Duplicate} duplicate, {summary.Photos} photo(s), {summary.NeedsReview} needs review, {summary.Failed} left in the input folder.");
        MessageBox.Show(this, sb.ToString(), "Process input folder", MessageBoxButton.OK,
            summary.Failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    // ------------------------------------------------------------------ profile list

    private void ReloadProfiles()
    {
        var selectedId = (ProfileList.SelectedItem as ProfileRow)?.Profile.ProfileId;

        List<StoredProfile> all;
        try
        {
            all = Svc.Store.LoadAll();
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Loading saved profiles failed");
            SetStatus("Saved profiles could not be loaded: " + ex.Message);
            return;
        }

        _rows.Clear();
        foreach (var s in all)
            _rows.Add(new ProfileRow(s));
        RefreshSubFolders();
        _view?.Refresh();

        if (selectedId is not null)
            SelectProfile(selectedId.Value);

        UpdateCount();
    }

    private void SelectProfile(Guid id)
    {
        var row = _rows.FirstOrDefault(r => r.Profile.ProfileId == id);
        if (row is null)
            return;
        ProfileList.SelectedItem = row;
        ProfileList.ScrollIntoView(row);
    }

    /// <summary>The folder chosen in the Folder filter; null for "All".</summary>
    private ProfileCategory? SelectedCategory =>
        (FilterBox?.SelectedItem as ComboBoxItem)?.Tag is string tag && Enum.TryParse<ProfileCategory>(tag, out var c) ? c : null;

    private bool FilterRow(object item)
    {
        if (item is not ProfileRow r)
            return false;

        if (SelectedCategory is { } category && r.Profile.Category != category)
            return false;

        var sub = (SubFolderBox?.SelectedItem as SubFolderOption)?.Name;
        if (sub is not null && !string.Equals(r.SubFolder, sub, StringComparison.OrdinalIgnoreCase))
            return false;

        var group = GroupFilterBox?.IsEnabled == true ? (GroupFilterBox.SelectedItem as SubFolderOption)?.Name : null;
        if (group is not null && !string.Equals(r.Group, group, StringComparison.OrdinalIgnoreCase))
            return false;

        var text = SearchBox?.Text?.Trim();
        if (string.IsNullOrEmpty(text))
            return true;

        var p = r.Profile;
        return new[] { p.FullName, p.OriginalFileName, p.Star, p.Gothram, p.Address, p.Occupation, p.Notes, p.FathersName, string.Join(" ", p.ContactNumbers) }
            .Any(v => v?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
    }

    private void Category_Changed(object sender, RoutedEventArgs e)
    {
        if (_view is null)
            return;
        RefreshSubFolders();
        _view.Refresh();
        UpdateCount();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (_view is null || _updatingSubFolders)
            return;
        _view.Refresh();
        UpdateCount();
    }

    private void SubFolder_Changed(object sender, RoutedEventArgs e)
    {
        if (_view is null || _updatingSubFolders)
            return;
        RefreshGroups();
        _view.Refresh();
        UpdateCount();
    }

    /// <summary>
    /// Fills the sub-folder list with the folders that exist under the selected folder (all three when "All"),
    /// oldest date first, each with the number of profiles in it.
    /// </summary>
    private void RefreshSubFolders()
    {
        if (SubFolderBox is null || FilterBox is null)
            return;

        var categories = SelectedCategory is { } chosen ? new[] { chosen } : Enum.GetValues<ProfileCategory>();

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in categories)
        {
            try { foreach (var n in Svc.Store.ListSubFolders(c)) names.Add(n); }
            catch (Exception ex) { Svc.Log.Warning("Could not list the sub-folders of {Category}: {Error}", c.Display(), ex.Message); }
        }
        foreach (var r in _rows.Where(r => categories.Contains(r.Profile.Category)))
            names.Add(r.SubFolder);

        int Count(string name) => _rows.Count(r => categories.Contains(r.Profile.Category) &&
                                                    string.Equals(r.SubFolder, name, StringComparison.OrdinalIgnoreCase));

        // dd.MM.yyyy folders in date order, anything else after them by name.
        var ordered = names
            .OrderBy(n => DateTime.TryParseExact(n, "dd.MM.yyyy", null, System.Globalization.DateTimeStyles.None, out var d) ? d : DateTime.MaxValue)
            .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(n => new SubFolderOption(n, $"{n}  ({Count(n)})"))
            .ToList();

        var previous = (SubFolderBox.SelectedItem as SubFolderOption)?.Name;
        var items = new List<SubFolderOption> { new(null, $"All sub-folders  ({_rows.Count(r => categories.Contains(r.Profile.Category))})") };
        items.AddRange(ordered);

        _updatingSubFolders = true;
        try
        {
            SubFolderBox.ItemsSource = items;
            SubFolderBox.SelectedItem = items.FirstOrDefault(i => i.Name is not null && string.Equals(i.Name, previous, StringComparison.OrdinalIgnoreCase)) ?? items[0];
        }
        finally
        {
            _updatingSubFolders = false;
        }

        RefreshGroups();
    }

    /// <summary>
    /// The "Reason" filter: Gothrams / Salary for Non-Matching, Age / Gender for Incompatible, and why the file could not be read for
    /// Needs Review. Only available when one of those folders is selected.
    /// </summary>
    private void RefreshGroups()
    {
        if (GroupFilterBox is null)
            return;

        var category = SelectedCategory;
        var enabled = category is ProfileCategory.NonMatching or ProfileCategory.Incompatible or ProfileCategory.NeedsReview;
        var sub = (SubFolderBox?.SelectedItem as SubFolderOption)?.Name;
        var rows = enabled
            ? _rows.Where(r => r.Profile.Category == category && (sub is null || string.Equals(r.SubFolder, sub, StringComparison.OrdinalIgnoreCase))).ToList()
            : new List<ProfileRow>();

        var names = category switch
        {
            ProfileCategory.NonMatching => ProfileGroups.NonMatchingGroups.ToList(),
            ProfileCategory.Incompatible => ProfileGroups.IncompatibleGroups.ToList(),
            ProfileCategory.NeedsReview => new[] { ReviewKinds.NoDetails, ReviewKinds.Unreadable, ReviewKinds.Unsupported, ReviewKinds.ReadError }
                .Concat(rows.Select(r => r.Group)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            _ => new List<string>(),
        };

        var previous = (GroupFilterBox.SelectedItem as SubFolderOption)?.Name;
        var items = new List<SubFolderOption> { new(null, enabled ? $"All reasons  ({rows.Count})" : "(not used here)") };
        items.AddRange(names.Select(n => new SubFolderOption(n, $"{n}  ({rows.Count(r => string.Equals(r.Group, n, StringComparison.OrdinalIgnoreCase))})")));

        var wasUpdating = _updatingSubFolders;
        _updatingSubFolders = true;
        try
        {
            GroupFilterBox.ItemsSource = items;
            GroupFilterBox.SelectedItem = items.FirstOrDefault(i => i.Name is not null && string.Equals(i.Name, previous, StringComparison.OrdinalIgnoreCase)) ?? items[0];
            GroupFilterBox.IsEnabled = enabled;
        }
        finally
        {
            _updatingSubFolders = wasUpdating;
        }
    }

    private void UpdateCount()
    {
        var shown = _view?.Cast<object>().Count() ?? 0;
        CountText.Text = $"{shown} shown of {_rows.Count} profile(s)";
    }

    private void ApplyDefaultSort()
    {
        if (_view is null)
            return;
        // The order in which the profiles were processed (oldest first); the first file read comes first.
        _view.SortDescriptions.Clear();
        _view.SortDescriptions.Add(new SortDescription(nameof(ProfileRow.ProcessedOn), ListSortDirection.Ascending));
    }

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Content is not string title || _view is null)
            return;

        var property = title switch
        {
            "Processed" => nameof(ProfileRow.ProcessedOn),
            "Name" => nameof(ProfileRow.Name),
            "Folder" => nameof(ProfileRow.Folder),
            "Sub-folder" => nameof(ProfileRow.SubFolder),
            "Reason" => nameof(ProfileRow.Group),
            "Star" => nameof(ProfileRow.Star),
            "Salary" => nameof(ProfileRow.Salary),
            "Location" => nameof(ProfileRow.PriorityRank),
            _ => null,
        };
        if (property is null)
            return;

        _sortDirection = _sortProperty == property && _sortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        _sortProperty = property;

        _view.SortDescriptions.Clear();
        _view.SortDescriptions.Add(new SortDescription(property, _sortDirection));
        _view.SortDescriptions.Add(new SortDescription(nameof(ProfileRow.ProcessedOn), ListSortDirection.Ascending));
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        ReloadProfiles();
        RefreshFollowUps(notify: false);
        SetStatus("Refreshed.");
    }

    // ------------------------------------------------------------------ details

    private List<ProfileRow> SelectedRows => ProfileList.SelectedItems.Cast<ProfileRow>().ToList();

    /// <summary>The selected profile when exactly one is selected; otherwise null.</summary>
    private ProfileRow? Selected => ProfileList.SelectedItems.Count == 1 ? ProfileList.SelectedItem as ProfileRow : null;

    private void ProfileList_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowSelected();

    private void ShowSelected()
    {
        var selected = SelectedRows;
        var row = Selected;
        DetailsPanel.IsEnabled = selected.Count > 0;

        // With several profiles selected only the move buttons work.
        var single = row is not null;
        DetailTabs.IsEnabled = single;
        NotesGroup.IsEnabled = single;
        MoveGroup.IsEnabled = single;
        FollowGroup.IsEnabled = single;
        UpdateQuickMoveButtons(selected);

        if (row is null)
        {
            DetailName.Text = selected.Count > 1 ? $"{selected.Count} profiles selected" : "Select a profile";
            DetailSub.Text = selected.Count > 1 ? "Use the buttons above to move all of them to a folder." : "";
            DetailList.ItemsSource = null;
            CriteriaList.ItemsSource = null;
            RemarksText.Text = "";
            NotesBox.Text = "";
            MoveBox.ItemsSource = null;
            Viewer.Clear();
            return;
        }

        var p = row.Profile;
        var onlyAFile = p.Category is ProfileCategory.Photos or ProfileCategory.NeedsReview;
        DetailName.Text = row.Name;
        DetailSub.Text = onlyAFile
            ? $"{row.Folder} \\ {row.SubFolder}   •   processed {row.ProcessedText}"
            : $"{row.Folder} \\ {row.SubFolder}   •   {row.Distance}   •   processed {row.ProcessedText}" + (p.Match.NeedsReview ? "   •   needs review" : "");

        List<KeyValueRow> items;
        if (onlyAFile)
        {
            // No data is shown for a photo or an unread file: look at the original and decide.
            items = new List<KeyValueRow>();
            if (p.Category == ProfileCategory.NeedsReview)
            {
                items.Add(new KeyValueRow("Why it needs a review", $"{p.ReviewKind}: {p.ReviewReason}"));
                items.Add(new KeyValueRow("What to do", "Look at the original (Original tab), then use the buttons above to move it to the right folder."));
            }
            else
            {
                items.Add(new KeyValueRow("Photo only", "No bio-data was found in this picture. If it is a bio-data after all, use the Needs Review button or move it to a folder."));
            }
            items.Add(new KeyValueRow("Original file", p.OriginalFileName));
            items.Add(new KeyValueRow("Profile file", row.Stored.JsonPath));
        }
        else
        {
            items = new List<KeyValueRow>
            {
                new("Name", p.FullName),
                new("Father's name", p.FathersName),
                new("Mother's name", p.MothersName),
                new("Contact numbers", string.Join(", ", p.ContactNumbers)),
                new("Address", p.Address),
                new("Salary", p.Salary),
                new("Occupation", p.Occupation),
                new("Job details", p.JobDetails),
                new("Qualification", p.Qualification),
                new("Star", p.Star),
                new("Raasi", p.Raasi),
                new("Gothram", p.Gothram),
                new("Maternal gothram", p.MaternalGothram),
                new("Date of birth", p.DateOfBirth),
                new("Time of birth", p.TimeOfBirth),
                new("Place of birth", p.PlaceOfBirth),
                new("Expectations", p.Expectations),
                new("References", p.References),
            };
            items.AddRange(p.OtherDetails.Select(kv => new KeyValueRow(kv.Key, kv.Value)));
            items.Add(new KeyValueRow("Original file", p.OriginalFileName));
            items.Add(new KeyValueRow("Read by", p.ExtractionMethod));
            items.Add(new KeyValueRow("Profile file", row.Stored.JsonPath));
        }

        if (p.DuplicateOf is { } dup)
        {
            var original = FindRow(dup.OriginalProfileId);
            var where = original is not null ? $"{original.Folder} \\ {original.SubFolder}" : dup.OriginalLocation;
            items.Insert(0, new KeyValueRow("Duplicate of", dup.OriginalProfileId is null
                ? "(not linked: marked as a duplicate by hand)"
                : $"{dup.OriginalProfileName}   [{where}]"));
            items.Insert(1, new KeyValueRow("Why a duplicate", dup.Reason));
        }
        DetailList.ItemsSource = items;

        CriteriaList.ItemsSource = p.Match.Criteria.Select(c => new CriterionRow(c)).ToList();
        var remarks = new List<string>(p.Match.Remarks);
        if (p.ManuallyClassified)
            remarks.Add("This profile was moved to its current folder by hand.");
        RemarksText.Text = string.Join("\n", remarks);

        NotesBox.Text = p.Notes;

        // The same moves as the buttons above, as a list (a duplicate is restored with it). Duplicate has its own button.
        MoveBox.ItemsSource = Enum.GetValues<ProfileCategory>()
            .Where(c => c != p.Category && c != ProfileCategory.Duplicate)
            .Select(c => new CategoryOption(c, c.Display()))
            .ToList();
        MoveBox.SelectedIndex = 0;
        MarkDuplicateButton.IsEnabled = p.Category != ProfileCategory.Duplicate;
        GoOriginalButton.Visibility = FindRow(p.DuplicateOf?.OriginalProfileId) is not null ? Visibility.Visible : Visibility.Collapsed;

        // A photo or an unread file has no match result; the picture is what matters.
        MatchTabItem.Visibility = onlyAFile ? Visibility.Collapsed : Visibility.Visible;
        if (onlyAFile)
            DetailTabs.SelectedItem = OriginalTabItem;

        ShowPreview(row);
    }

    // ------------------------------------------------------------------ quick move buttons

    /// <summary>
    /// The profile to show after the given profiles were moved: the next one in the list as it is shown now (same filter and sort),
    /// or the one before when the last row was moved. Null when there is no other row.
    /// </summary>
    private Guid? NextProfileAfter(IReadOnlyCollection<ProfileRow> moved)
    {
        var shown = _view?.Cast<ProfileRow>().ToList() ?? new List<ProfileRow>();
        return ListNavigation.NextAfter(shown, moved)?.Profile.ProfileId;
    }

    /// <summary>Photos are only moved out of NeedsReview and back; every other folder can be reached from anywhere.</summary>
    private static bool CanMove(ProfileCategory from, ProfileCategory to) =>
        from != to && to switch
        {
            ProfileCategory.Photos => from == ProfileCategory.NeedsReview,
            ProfileCategory.NeedsReview => from == ProfileCategory.Photos,
            _ => true,
        };

    /// <summary>Shows a button for every folder the selected profile(s) can be moved to; the folder it is in has no button.</summary>
    private void UpdateQuickMoveButtons(List<ProfileRow> selected)
    {
        QuickMovePanel.Visibility = selected.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in QuickMovePanel.Children.OfType<Button>())
        {
            var show = button.Tag is string tag && Enum.TryParse<ProfileCategory>(tag, out var target) &&
                       selected.Any(r => CanMove(r.Profile.Category, target));
            button.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            button.IsEnabled = true;
        }
    }

    private async void QuickMove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse<ProfileCategory>(tag, out var target))
            return;

        var rows = SelectedRows.Where(r => CanMove(r.Profile.Category, target)).ToList();
        if (rows.Count == 0)
            return;

        if (rows.Count > 1 && MessageBox.Show(this,
                $"Move {rows.Count} profiles to {target.Display()}?\n\nNotes and follow-ups are kept.",
                "Move profiles", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var single = rows.Count == 1 ? rows[0] : null;
        if (single is not null && ReferenceEquals(single, Selected))
            single.Profile.Notes = NotesBox.Text;

        var nextId = NextProfileAfter(rows);
        Viewer.Clear();
        var failures = new List<string>();
        await Task.Run(() =>
        {
            foreach (var r in rows)
            {
                try
                {
                    Svc.Store.Move(r.Stored, target);
                }
                catch (Exception ex)
                {
                    Svc.Log.Error(ex, "File: {File:l} | Groom: {Groom:l} | Stage: Move to {Target:l} | Error: {Error:l}", r.Stored.JsonPath, r.Name, target.Display(), ex.Message);
                    lock (failures)
                        failures.Add($"{r.Name}: {ex.Message}");
                }
            }
        });

        ReloadProfiles();
        RefreshFollowUps(notify: false);
        // Carry on with the next profile, so the user does not have to select it. If something failed, stay on the one that failed.
        if (failures.Count == 0 && nextId is { } next)
            SelectProfile(next);
        else if (failures.Count > 0 && single is not null)
            SelectProfile(single.Profile.ProfileId);

        var moved = rows.Count - failures.Count;
        SetStatus(rows.Count == 1 && failures.Count == 0
            ? $"{rows[0].Name} moved to {target.Display()}."
            : $"{moved} of {rows.Count} profile(s) moved to {target.Display()}.");

        if (failures.Count > 0)
            MessageBox.Show(this, $"{failures.Count} profile(s) could not be moved:\n\n" + string.Join("\n", failures.Take(10)),
                "Move profiles", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private ProfileRow? FindRow(Guid? id) => id is null ? null : _rows.FirstOrDefault(r => r.Profile.ProfileId == id);

    private void GoOriginal_Click(object sender, RoutedEventArgs e)
    {
        if (Selected?.Profile.DuplicateOf?.OriginalProfileId is not { } id || FindRow(id) is null)
            return;

        FilterBox.SelectedIndex = 0;
        SearchBox.Clear();
        if (SubFolderBox.Items.Count > 0)
            SubFolderBox.SelectedIndex = 0;
        MainTabs.SelectedIndex = 0;
        SelectProfile(id);
    }

    private async void MarkDuplicate_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row is null || row.Profile.Category == ProfileCategory.Duplicate)
            return;

        var answer = MessageBox.Show(this,
            $"Mark '{row.Name}' as a duplicate?\n\nThe profile and its original file move to the DuplicateProfiles folder. " +
            "The link to the original profile stays blank. Notes and follow-ups are kept.\n\n" +
            "You can move it back later with 'Save and move'.",
            "Mark as Duplicate", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        var nextId = NextProfileAfter(new[] { row });
        try
        {
            row.Profile.Notes = NotesBox.Text;
            Viewer.Clear();
            await Task.Run(() => Svc.Store.Move(row.Stored, ProfileCategory.Duplicate));
            ReloadProfiles();
            RefreshFollowUps(notify: false);
            if (nextId is { } next)
                SelectProfile(next);
            SetStatus($"{row.Name} marked as a duplicate (original not linked).");
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "File: {File:l} | Groom: {Groom:l} | Stage: Mark as duplicate | Error: {Error:l}", row.Stored.JsonPath, row.Name, ex.Message);
            MessageBox.Show(this, "The profile could not be marked as a duplicate:\n\n" + ex.Message, "Mark as Duplicate", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadProfiles();
        }
    }

    private void ShowPreview(ProfileRow row)
    {
        var path = row.Stored.SourcePath;
        if (path is null || !File.Exists(path))
        {
            Viewer.SetImage(null, "The original file was not found next to the profile file.");
            return;
        }

        if (!DocumentTextExtractor.ImageExtensions.Contains(Path.GetExtension(path)))
        {
            Viewer.SetImage(null, "Preview is only available for images.\nUse 'View original file' on the Details tab.");
            return;
        }

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // do not keep the file locked
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            Viewer.SetImage(bmp);
        }
        catch (Exception ex)
        {
            Viewer.SetImage(null, "The image could not be shown: " + ex.Message);
        }
    }

    private void Viewer_PopupRequested(object sender, EventArgs e)
    {
        if (Viewer.Source is not { } image)
            return;
        var window = new ImageViewerWindow(image, Selected?.Name ?? "Image") { Owner = this };
        window.Show();
    }

    private void OpenSource_Click(object sender, RoutedEventArgs e)
    {
        var path = Selected?.Stored.SourcePath;
        if (path is null || !File.Exists(path))
        {
            MessageBox.Show(this, "The original file was not found.", "View original file", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var json = Selected?.Stored.JsonPath;
        if (json is not null)
            Process.Start("explorer.exe", $"/select,\"{json}\"");
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"\"{Svc.LogFolder}\"");

    // ------------------------------------------------------------------ notes, move, follow-up

    private void SaveNotes_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row is null)
            return;
        try
        {
            row.Profile.Notes = NotesBox.Text;
            Svc.Store.Save(row.Stored);
            SetStatus($"Notes saved for {row.Name}.");
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "File: {File} | Groom: {Groom} | Stage: Save notes | Error: {Error}", row.Stored.JsonPath, row.Name, ex.Message);
            MessageBox.Show(this, "The notes could not be saved:\n\n" + ex.Message, "Notes", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Move_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row is null || MoveBox.SelectedItem is not CategoryOption target)
            return;

        var nextId = NextProfileAfter(new[] { row });
        try
        {
            row.Profile.Notes = NotesBox.Text;
            Viewer.Clear();
            await Task.Run(() => Svc.Store.Move(row.Stored, target.Value));
            ReloadProfiles();
            RefreshFollowUps(notify: false);
            if (nextId is { } next)
                SelectProfile(next);
            SetStatus($"{row.Name} moved to {target.Text}.");
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "File: {File} | Groom: {Groom} | Stage: Move to {Target} | Error: {Error}", row.Stored.JsonPath, row.Name, target.Text, ex.Message);
            MessageBox.Show(this, "The profile could not be moved:\n\n" + ex.Message, "Move profile", MessageBoxButton.OK, MessageBoxImage.Error);
            ReloadProfiles();
        }
    }

    private void AddFollowUp_Click(object sender, RoutedEventArgs e)
    {
        var row = Selected;
        if (row is null)
            return;
        if (FollowDate.SelectedDate is not { } date)
        {
            MessageBox.Show(this, "Pick the follow-up date first.", "Follow-up", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Svc.FollowUps.Add(row.Profile, row.Stored.JsonPath, date, FollowNote.Text);
            FollowNote.Clear();
            RefreshFollowUps(notify: false);
            SetStatus($"Follow-up added for {row.Name} on {date:dd.MM.yyyy}.");
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Adding a follow-up for {Groom} failed", row.Name);
            MessageBox.Show(this, "The follow-up could not be saved:\n\n" + ex.Message, "Follow-up", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ------------------------------------------------------------------ follow-up list

    private void ShowDone_Changed(object sender, RoutedEventArgs e) => RefreshFollowUps(notify: false);

    private void RefreshFollowUps(bool notify)
    {
        List<FollowUp> all;
        try
        {
            all = Svc.FollowUps.LoadAll();
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Loading follow-ups failed");
            SetStatus("Follow-ups could not be loaded: " + ex.Message);
            return;
        }

        var byId = _rows.GroupBy(r => r.Profile.ProfileId).ToDictionary(g => g.Key, g => g.First());
        var rows = all
            .Where(f => ShowDoneBox.IsChecked == true || !f.Done)
            .Select(f => new FollowUpRow(f, byId.GetValueOrDefault(f.ProfileId)))
            .OrderBy(r => r.Done).ThenBy(r => r.Date)
            .ToList();
        FollowGrid.ItemsSource = rows;

        var due = all.Where(f => !f.Done && f.Date.Date <= DateTime.Today).OrderBy(f => f.Date).ToList();
        FollowUpTab.Header = due.Count > 0 ? $"Follow-ups ({due.Count} due)" : "Follow-ups";

        if (notify && due.Count > _lastDueCount)
        {
            var sb = new StringBuilder($"You have {due.Count} follow-up(s) due today or overdue:\n\n");
            foreach (var f in due.Take(8))
                sb.AppendLine($"• {f.Date:dd.MM.yyyy}  {f.ProfileName}{(f.Note.Length > 0 ? " - " + f.Note : "")}");
            if (due.Count > 8)
                sb.AppendLine($"...and {due.Count - 8} more.");
            MessageBox.Show(this, sb.ToString(), "Follow-up reminder", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        _lastDueCount = due.Count;
    }

    private FollowUpRow? SelectedFollowUp => FollowGrid.SelectedItem as FollowUpRow;

    private void FollowDone_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFollowUp is not { } f)
            return;
        Svc.FollowUps.SetDone(f.FollowUp.Id, !f.Done);
        RefreshFollowUps(notify: false);
    }

    private void FollowDelete_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFollowUp is not { } f)
            return;
        if (MessageBox.Show(this, $"Delete the follow-up for {f.ProfileName} on {f.DateText}?", "Delete follow-up",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        Svc.FollowUps.Remove(f.FollowUp.Id);
        RefreshFollowUps(notify: false);
    }

    private void FollowGoTo_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFollowUp?.Profile is not { } p)
            return;

        FilterBox.SelectedIndex = 0;
        SearchBox.Clear();
        MainTabs.SelectedIndex = 0;
        SelectProfile(p.Profile.ProfileId);
    }

    // ------------------------------------------------------------------ helpers

    private void SetStatus(string text) => StatusText.Text = text;

    private void SetBusy(bool busy, string? status = null)
    {
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        ProcessButton.IsEnabled = !busy && _setupOk;
        SyncBrideButton.IsEnabled = !busy && _setupOk;
        RefreshButton.IsEnabled = !busy;
        if (status is not null)
            SetStatus(status);
    }
}
