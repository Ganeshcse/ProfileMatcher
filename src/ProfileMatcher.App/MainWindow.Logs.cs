using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using ProfileMatcher.Core.Logging;

namespace ProfileMatcher.App;

public sealed record LogFileOption(string Path, string Text);

/// <summary>The Logs tab: reads a log file into columns and filters it by level and text.</summary>
public partial class MainWindow
{
    private List<LogEntry> _logEntries = new();
    private ICollectionView? _logView;
    private string? _logPath;
    private bool _loadingLogList;

    private void InitLogViewer()
    {
        RefreshLogFileList(selectLatest: true);
    }

    /// <summary>Lists the application's own log files, newest first. A file picked with Browse stays in the list.</summary>
    private void RefreshLogFileList(bool selectLatest)
    {
        var options = new List<LogFileOption>();
        try
        {
            if (Directory.Exists(Svc.LogFolder))
            {
                options.AddRange(new DirectoryInfo(Svc.LogFolder).GetFiles("*.log")
                    .OrderByDescending(f => f.Name)
                    .Select(f => new LogFileOption(f.FullName, $"{f.Name}   ({f.Length / 1024.0:0.#} KB)")));
            }
        }
        catch (Exception ex)
        {
            Svc.Log.Warning("The log folder could not be listed: {Error}", ex.Message);
        }

        // Keep a browsed file that is not in the log folder.
        if (_logPath is not null && options.All(o => !string.Equals(o.Path, _logPath, StringComparison.OrdinalIgnoreCase)) && File.Exists(_logPath))
            options.Insert(0, new LogFileOption(_logPath, Path.GetFileName(_logPath) + "   (browsed)"));

        _loadingLogList = true;
        try
        {
            LogFileBox.ItemsSource = options;
            var pick = selectLatest || _logPath is null
                ? options.FirstOrDefault()
                : options.FirstOrDefault(o => string.Equals(o.Path, _logPath, StringComparison.OrdinalIgnoreCase)) ?? options.FirstOrDefault();
            LogFileBox.SelectedItem = pick;
            _logPath = pick?.Path;
        }
        finally
        {
            _loadingLogList = false;
        }

        if (_logPath is not null)
            _ = LoadLogAsync(_logPath);
        else
            LogSummary.Text = "No log files found yet.";
    }

    private async Task LoadLogAsync(string path)
    {
        LogSummary.Text = "Reading " + Path.GetFileName(path) + "...";
        try
        {
            _logEntries = await Task.Run(() => LogFileReader.Read(path));
        }
        catch (Exception ex)
        {
            _logEntries = new List<LogEntry>();
            LogGrid.ItemsSource = null;
            LogDetail.Text = "";
            LogSummary.Text = "The log file could not be read: " + ex.Message;
            return;
        }

        _logView = CollectionViewSource.GetDefaultView(_logEntries);
        _logView.Filter = LogFilter;
        LogGrid.ItemsSource = _logView;
        LogDetail.Text = "";
        UpdateLogSummary();
        ScrollLogToEnd();
    }

    private bool LogFilter(object item)
    {
        if (item is not LogEntry e)
            return false;

        var levelOk = e.Level switch
        {
            LogLevelKind.Error => LogShowError.IsChecked == true,
            LogLevelKind.Warning => LogShowWarning.IsChecked == true,
            LogLevelKind.Information => LogShowInfo.IsChecked == true,
            _ => LogShowDebug.IsChecked == true,
        };
        if (!levelOk)
            return false;

        var text = LogSearchBox.Text.Trim();
        if (text.Length == 0)
            return true;

        return new[] { e.File, e.Groom, e.Stage, e.Result, e.Message, e.Details }
            .Any(v => v.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateLogSummary()
    {
        var shown = _logView?.Cast<object>().Count() ?? 0;
        int Count(LogLevelKind k) => _logEntries.Count(e => e.Level == k);
        LogSummary.Text = $"{shown} of {_logEntries.Count} entries shown   |   " +
                          $"{Count(LogLevelKind.Error)} errors, {Count(LogLevelKind.Warning)} warnings, " +
                          $"{Count(LogLevelKind.Information)} info, {Count(LogLevelKind.Debug)} debug";
    }

    private void ScrollLogToEnd()
    {
        if (_logView is null)
            return;
        var last = _logView.Cast<object>().LastOrDefault();
        if (last is not null)
            LogGrid.ScrollIntoView(last);
    }

    private void LogFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_logView is null)
            return;
        _logView.Refresh();
        UpdateLogSummary();
    }

    private void LogClear_Click(object sender, RoutedEventArgs e)
    {
        LogSearchBox.Clear();
        LogShowError.IsChecked = true;
        LogShowWarning.IsChecked = true;
        LogShowInfo.IsChecked = true;
        LogShowDebug.IsChecked = false;
    }

    private void LogFile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingLogList || LogFileBox.SelectedItem is not LogFileOption option)
            return;
        _logPath = option.Path;
        _ = LoadLogAsync(option.Path);
    }

    private void LogReload_Click(object sender, RoutedEventArgs e) => RefreshLogFileList(selectLatest: false);

    private void LogBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select a log file",
            Filter = "Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
            InitialDirectory = Directory.Exists(Svc.LogFolder) ? Svc.LogFolder : null,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true)
            return;

        _logPath = dialog.FileName;
        RefreshLogFileList(selectLatest: false);
    }

    private void LogNotepad_Click(object sender, RoutedEventArgs e)
    {
        if (_logPath is null || !File.Exists(_logPath))
            return;
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_logPath}\"") { UseShellExecute = true });
    }

    private void LogGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LogDetail.Text = (LogGrid.SelectedItem as LogEntry)?.FullText ?? "";
    }
}
