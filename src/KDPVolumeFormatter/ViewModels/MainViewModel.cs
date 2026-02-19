using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using System.Threading;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.Input;
using KDPVolumeFormatter;
using KDPVolumeFormatter.Core.Defaults;
using KDPVolumeFormatter.Core.Models;
using KDPVolumeFormatter.Core.Services;
using KDPVolumeFormatter.Services;

namespace KDPVolumeFormatter.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly ProjectService _projectService;
    private readonly RecentProjectsService _recentProjects;
    private readonly JobQueueService _jobQueue;
    private readonly AppDefaultsDto _defaults;
    private Project? _project;
    private string? _windowTitle;
    private readonly ObservableCollection<Chapter> _chapters = new();
    private readonly ObservableCollection<Volume> _volumes = new();
    private CancellationTokenSource? _issueEditPersistCts;
    private bool _isReformatRunning;
    private const int ReformatLlmMinOutputTokens = 1024;
    private const int ReformatLlmMaxOutputTokens = 8192;

    public MainViewModel(ProjectService projectService, RecentProjectsService recentProjects, JobQueueService jobQueue, AppDefaultsDto defaults)
    {
        _projectService = projectService;
        _recentProjects = recentProjects;
        _jobQueue = jobQueue;
        _defaults = defaults;
        _projectService.ProjectChanged += OnProjectChanged;
        _jobQueue.Changed += () => { RaisePropertyChanged(nameof(JobsCount)); RaisePropertyChanged(nameof(ShowJobs)); RaisePropertyChanged(nameof(JobsDisplayText)); };
        _projectService.UndoStateChanged += () => { RaisePropertyChanged(nameof(CanUndo)); (UndoCommand as IRelayCommand)?.NotifyCanExecuteChanged(); };

        NewCommand = new RelayCommand(New);
        OpenCommand = new AsyncRelayCommand(OpenAsync);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => _projectService.CurrentFilePath is not null);
        SaveAsCommand = new AsyncRelayCommand(SaveAsAsync, () => _project is not null);
        DuplicateCommand = new RelayCommand(Duplicate, () => _project is not null);
        ImportChaptersCommand = new AsyncRelayCommand(ImportChaptersAsync, () => _project is not null);
        ExitCommand = new RelayCommand(() => Environment.Exit(0));
        UndoCommand = new RelayCommand(_projectService.Undo, () => _projectService.CanUndo);
        AboutCommand = new RelayCommand(ShowAbout);
        UserGuideCommand = new AsyncRelayCommand(ShowUserGuideAsync);
        SupportCommand = new AsyncRelayCommand(ShowSupportAsync);
        ReportBugCommand = new RelayCommand(ReportBug);
        CheckForUpdatesCommand = new RelayCommand(CheckForUpdates);
        OpenRecentCommand = new AsyncRelayCommand<string?>(OpenRecentAsync, path => !string.IsNullOrEmpty(path));
        OpenRecentListCommand = new AsyncRelayCommand(OpenRecentListAsync, () => _recentProjects.Paths.Count > 0);
        ReformatForKdpCommand = new RelayCommand(() => _ = ReformatForKdpAsync(), () => !_isReformatRunning && _project is { } p && p.Chapters.Count > 0);
        GenerateVolumePlanCommand = new RelayCommand(GenerateVolumePlan, () => _project is { } px && px.Chapters.Count > 0);
        MoveChapterToNextVolumeCommand = new RelayCommand(MoveChapterToNextVolume, CanMoveChapterToNextVolume);
        MoveChapterToPreviousVolumeCommand = new RelayCommand(MoveChapterToPreviousVolume, CanMoveChapterToPreviousVolume);
        DeleteChapterCommand = new RelayCommand(DeleteChapter, () => _project is not null && SelectedChapter is not null);
        UploadCoverCommand = new AsyncRelayCommand(UploadCoverAsync);
        RemoveCoverCommand = new AsyncRelayCommand(RemoveCoverAsync, () => _project is not null);
        ApplyCoverFramingCommand = new AsyncRelayCommand(ApplyCoverFramingAsync, () => _project is not null && CurrentCoverPreviewImage is not null);
        GenerateCoverLetteringCommand = new AsyncRelayCommand(GenerateCoverLetteringAsync, () => _project is not null && CurrentCoverPreviewImage is not null);
        GenerateCoverCommand = new AsyncRelayCommand(GenerateCoverAsync, () => _project is not null);
        GenerateInteriorArtCommand = new AsyncRelayCommand(GenerateInteriorArtAsync, () => _project is not null);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => CanExport);
        BrowseExportFolderCommand = new AsyncRelayCommand(BrowseExportFolderAsync);
        RunPreflightCommand = new RelayCommand(RunPreflight, () => _project is not null);
        IgnoreIssueCommand = new RelayCommand<Issue?>(IgnoreIssue, issue => issue is not null);
        InsertSceneSeparatorCommand = new RelayCommand(InsertSceneSeparatorIntoIssueEditor, () => HasSelectedIssue);
        SettingsApiCommand = new AsyncRelayCommand(() => ShowSettingsAsync(0));
        SettingsFormatCommand = new AsyncRelayCommand(() => ShowSettingsAsync(1));
        SettingsShortcutsCommand = new AsyncRelayCommand(() => ShowSettingsAsync(2));
        CreateNewProjectCommand = new AsyncRelayCommand(ShowCreateProjectAsync);
        OpenLatestCommand = new AsyncRelayCommand(OpenLatestAsync, () => _recentProjects.Paths.Count > 0);
        OpenImportSettingsCommand = new AsyncRelayCommand(ShowImportSettingsAsync);
        OpenDetectionRulesCommand = new AsyncRelayCommand(ShowDetectionRulesAsync);
        OpenTemplatesCommand = new AsyncRelayCommand(ShowTemplatesAsync);
        ClearCompletedJobsCommand = new RelayCommand(() => _jobQueue.ClearCompleted());
        SetStepCommand = new RelayCommand<object?>(p =>
        {
            if (p != null && int.TryParse(p.ToString(), out var i) && i >= 0 && i <= 6) SelectedTabIndex = i;
        });
        ToggleMoreDetailsCommand = new RelayCommand(() => IsMoreDetailsExpanded = !IsMoreDetailsExpanded);

        RecentPaths = new ObservableCollection<string>(_recentProjects.Paths);

        _project = _projectService.Current;
        SyncChaptersFromProject();
        SyncChapterEditorFontFromFormat();
        WindowTitle = _project?.Name ?? AppInfo.ProductName;
        // Start with a new project so the user can work immediately
        if (_project is null)
            New();
    }

    public Project? Project
    {
        get => _project;
        private set { if (SetProperty(ref _project, value)) SyncChaptersFromProject(); }
    }

    /// <summary>Observable chapter list for UI; kept in sync with Project.Chapters.</summary>
    public ObservableCollection<Chapter> Chapters => _chapters;
    /// <summary>Observable volume list for UI; kept in sync with Project.Volumes.</summary>
    public ObservableCollection<Volume> Volumes => _volumes;
    private readonly ObservableCollection<InteriorImageItem> _interiorImageItems = new();
    public ObservableCollection<InteriorImageItem> InteriorImageItems => _interiorImageItems;

    private void SyncChaptersFromProject()
    {
        var selectedId = _selectedChapter?.ChapterId;
        _chapters.Clear();
        if (_project?.Chapters != null)
            foreach (var c in _project.Chapters)
                _chapters.Add(c);
        if (!string.IsNullOrEmpty(selectedId))
            SelectedChapter = _chapters.FirstOrDefault(c => c.ChapterId == selectedId);
    }

    private void SyncVolumesFromProject()
    {
        _volumes.Clear();
        if (_project?.Volumes != null)
            foreach (var v in _project.Volumes)
                _volumes.Add(v);
        _coverVolumeIndex = Math.Clamp(_coverVolumeIndex, 0, Math.Max(0, _volumes.Count - 1));
        RaisePropertyChanged(nameof(CoverVolumeIndex));
        RaisePropertyChanged(nameof(CoverVolume));
        RaisePropertyChanged(nameof(CurrentCoverSummary));
        RefreshCoverPreview();
    }

    private void SyncInteriorImageItems()
    {
        _interiorImageItems.Clear();
        if (_project?.Images == null) return;
        var volumes = _project.Volumes ?? new List<Volume>();
        var chapters = _project.Chapters ?? new List<Chapter>();
        foreach (var asset in _project.Images)
            _interiorImageItems.Add(new InteriorImageItem(asset, volumes, chapters, () => _projectService.Update(_ => { })));
    }

    public string? WindowTitle
    {
        get => _windowTitle;
        set => SetProperty(ref _windowTitle, value);
    }

    public bool CanUndo => _projectService.CanUndo;

    public string Title { get => _project?.Metadata?.Title ?? ""; set { if (_project?.Metadata is { } m) { m.Title = value ?? ""; if (_project is { } p && !string.IsNullOrWhiteSpace(value)) { p.Name = value ?? ""; WindowTitle = p.Name; RaisePropertyChanged(nameof(ProjectName)); } _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string Author { get => _project?.Metadata?.Author ?? ""; set { if (_project?.Metadata is { } m) { m.Author = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string Subtitle { get => _project?.Metadata?.Subtitle ?? ""; set { if (_project?.Metadata is { } m) { m.Subtitle = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string PenName { get => _project?.Metadata?.PenName ?? ""; set { if (_project?.Metadata is { } m) { m.PenName = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string SeriesName { get => _project?.Metadata?.SeriesName ?? ""; set { if (_project?.Metadata is { } m) { m.SeriesName = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); RaisePropertyChanged(nameof(HasSeriesName)); } } }
    public string Language { get => _project?.Language ?? "en"; set { if (_project is { } p) { p.Language = value ?? "en"; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string GenrePreset { get => _project?.GenrePreset ?? ""; set { if (_project is { } p) { p.GenrePreset = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string Dedication { get => _project?.Metadata?.Dedication ?? ""; set { if (_project?.Metadata is { } m) { m.Dedication = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string AuthorNote { get => _project?.Metadata?.AuthorNote ?? ""; set { if (_project?.Metadata is { } m) { m.AuthorNote = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string AlsoBy { get => _project?.Metadata?.AlsoBy ?? ""; set { if (_project?.Metadata is { } m) { m.AlsoBy = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string CopyrightYear { get => _project?.Metadata?.CopyrightYear ?? ""; set { if (_project?.Metadata is { } m) { m.CopyrightYear = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string CopyrightHolder { get => _project?.Metadata?.CopyrightHolder ?? ""; set { if (_project?.Metadata is { } m) { m.CopyrightHolder = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public int TrimSizeIndex { get => (int)(_project?.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine); set { if (_project?.FormatProfiles?.Print is { } p && value >= 0 && value <= 3) { p.TrimSize = (TrimSize)value; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string ProjectName { get => _project?.Name ?? ""; set { if (_project is { } p) { p.Name = value ?? ""; _projectService.Update(_ => { }); WindowTitle = p.Name; RaisePropertyChanged(); } } }

    private Chapter? _selectedChapter;
    public Chapter? SelectedChapter { get => _selectedChapter; set { if (SetProperty(ref _selectedChapter, value)) { RaisePropertyChanged(nameof(SelectedChapterRawText)); RaisePropertyChanged(nameof(SelectedChapterCleanText)); RaisePropertyChanged(nameof(SelectedChapterFinalText)); (DeleteChapterCommand as IRelayCommand)?.NotifyCanExecuteChanged(); } } }
    public string SelectedChapterRawText { get => _selectedChapter?.RawText ?? ""; set { if (_selectedChapter is { } ch) { ch.RawText = value ?? ""; ch.WordCount = System.Text.RegularExpressions.Regex.Split((value ?? "").Trim(), @"\s+").Length; if (string.IsNullOrWhiteSpace(value)) ch.WordCount = 0; _projectService.Update(_ => { }); RaisePropertyChanged(nameof(SelectedChapterRawText)); } } }
    public string SelectedChapterCleanText { get => _selectedChapter?.CleanText ?? ""; set { if (_selectedChapter is { } ch) { ch.CleanText = value ?? ""; ch.WordCount = System.Text.RegularExpressions.Regex.Split((value ?? "").Trim(), @"\s+").Length; _projectService.Update(_ => { }); RaisePropertyChanged(nameof(SelectedChapterCleanText)); RaisePropertyChanged(nameof(SelectedChapterFinalText)); } } }
    public string SelectedChapterFinalText { get => _selectedChapter?.CleanText ?? ""; set { if (_selectedChapter is { } ch) { ch.CleanText = value ?? ""; ch.WordCount = System.Text.RegularExpressions.Regex.Split((value ?? "").Trim(), @"\s+").Length; _projectService.Update(_ => { }); RaisePropertyChanged(nameof(SelectedChapterFinalText)); RaisePropertyChanged(nameof(SelectedChapterCleanText)); } } }
    private int _chapterEditorTabIndex;
    public int ChapterEditorTabIndex { get => _chapterEditorTabIndex; set => SetProperty(ref _chapterEditorTabIndex, value); }

    private double _chapterEditorFontSize = 14;
    public double ChapterEditorFontSize { get => _chapterEditorFontSize; set { if (SetProperty(ref _chapterEditorFontSize, Math.Clamp(value, 8, 72))) { RaisePropertyChanged(nameof(ChapterEditorFontSizeText)); RaisePropertyChanged(nameof(ChapterEditorFontSizeSelected)); } } }
    public string ChapterEditorFontSizeText { get => ((int)_chapterEditorFontSize).ToString(); set { if (int.TryParse(value, out var v) && v >= 8 && v <= 72) ChapterEditorFontSize = v; } }
    public int ChapterEditorFontSizeSelected { get => (int)_chapterEditorFontSize; set { var v = Math.Clamp(value, 8, 72); if ((int)_chapterEditorFontSize != v) ChapterEditorFontSize = v; } }
    private string _chapterEditorFontFamily = "Segoe UI";
    public string ChapterEditorFontFamily { get => _chapterEditorFontFamily; set => SetProperty(ref _chapterEditorFontFamily, value ?? "Segoe UI"); }
    public static IReadOnlyList<int> ChapterEditorFontSizes { get; } = new[] { 10, 12, 14, 16, 18, 20, 24 };
    public static IReadOnlyList<string> ChapterEditorFontFamilies { get; } = new[] { "Segoe UI", "Consolas", "Times New Roman", "Georgia", "Calibri", "Arial" };

    private Volume? _selectedVolume;
    public Volume? SelectedVolume { get => _selectedVolume; set { if (SetProperty(ref _selectedVolume, value)) { RefreshChaptersInSelectedVolume(); RaisePropertyChanged(nameof(SelectedVolumeName)); RaisePropertyChanged(nameof(SelectedVolumeChapterCount)); RaisePropertyChanged(nameof(SelectedVolumeWordCount)); (MoveChapterToNextVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged(); (MoveChapterToPreviousVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged(); } } }

    private readonly ObservableCollection<VolumeChapterItem> _chaptersInSelectedVolume = new();
    public ObservableCollection<VolumeChapterItem> ChaptersInSelectedVolume => _chaptersInSelectedVolume;
    private VolumeChapterItem? _selectedChapterInVolume;
    public VolumeChapterItem? SelectedChapterInVolume { get => _selectedChapterInVolume; set { if (SetProperty(ref _selectedChapterInVolume, value)) { (MoveChapterToNextVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged(); (MoveChapterToPreviousVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged(); } } }
    public string SelectedVolumeName { get => _selectedVolume?.Name ?? ""; set { if (_selectedVolume is { } v) { v.Name = value ?? ""; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public string SelectedVolumeChapterCount => _selectedVolume != null ? $"{_selectedVolume.ChapterIds.Count} chapters" : "";
    public string SelectedVolumeWordCount => _selectedVolume != null ? $"{_selectedVolume.WordCount} words" : "";

    private int _selectedTabIndex;
    public int SelectedTabIndex { get => _selectedTabIndex; set { if (SetProperty(ref _selectedTabIndex, value)) { for (int i = 0; i <= 6; i++) RaisePropertyChanged($"IsTab{i}Visible"); RaisePropertyChanged(nameof(CanExport)); } } }
    public bool IsTab0Visible => SelectedTabIndex == 0;
    public bool IsTab1Visible => SelectedTabIndex == 1;
    public bool IsTab2Visible => SelectedTabIndex == 2;
    public bool IsTab3Visible => SelectedTabIndex == 3;
    public bool IsTab4Visible => SelectedTabIndex == 4;
    public bool IsTab5Visible => SelectedTabIndex == 5;
    public bool IsTab6Visible => SelectedTabIndex == 6;
    public bool CanExport => _project is { } p && p.Chapters.Count >= 1 && (p.Volumes.Count >= 1 || SingleVolumeMode) && (CoverPresentForEbook || !ExportCoverJpg) && (CoverPresentForEbook || !ExportCoverPdf);
    public string ExportReadyHint
    {
        get
        {
            if (CanExport) return "Set output folder below, then click Export.";
            if (_project is null) return "Create or open a project first.";
            if (_project.Chapters.Count == 0) return "Import chapters first (your TXT/RTF files). Then Volumes tab → Create volumes.";
            if (_project.Volumes.Count == 0 && !SingleVolumeMode) return "Volumes tab → check One volume or set max words per volume → Create volumes.";
            if ((ExportCoverJpg || ExportCoverPdf) && !CoverPresentForEbook) return "Add cover (Cover tab) or uncheck Cover JPG / Cover PDF.";
            return "Choose an output folder below.";
        }
    }
    private bool _singleVolumeMode = true;
    public bool SingleVolumeMode { get => _singleVolumeMode; set { if (SetProperty(ref _singleVolumeMode, value)) RaisePropertyChanged(nameof(CanExport)); } }
    private int _maxWordsPerVolume;
    /// <summary>Max words per volume when creating volumes; 0 = one volume containing all chapters.</summary>
    public int MaxWordsPerVolume { get => _maxWordsPerVolume; set => SetProperty(ref _maxWordsPerVolume, value); }
    public string MaxWordsPerVolumeText { get => _maxWordsPerVolume <= 0 ? "" : _maxWordsPerVolume.ToString(); set { if (int.TryParse(value, out var v) && v >= 0) MaxWordsPerVolume = v; } }
    private bool CoverPresentForEbook => _project?.Covers?.Any(c => c.TargetType == CoverTargetType.EbookFront && c.ArtDrafts.Count > 0) ?? false;
    private bool _autosaved = true;
    public bool Autosaved { get => _autosaved; set => SetProperty(ref _autosaved, value); }
    public void NotifyAutosaveSaving() { Autosaved = false; }
    public void NotifyAutosaveCompleted() { Autosaved = true; }
    private bool _isMoreDetailsExpanded;
    public bool IsMoreDetailsExpanded { get => _isMoreDetailsExpanded; set => SetProperty(ref _isMoreDetailsExpanded, value); }
    public int ChaptersCount => _project?.Chapters?.Count ?? 0;
    public int TotalWords => _project?.Chapters?.Sum(c => c.WordCount) ?? 0;
    public int VolumesCount => _project?.Volumes?.Count ?? 0;
    public bool IsNoVolumes => VolumesCount == 0;
    public bool IsVolumesNotEmpty => VolumesCount > 0;
    public bool IsWelcomeState => _project != null && _project.Chapters.Count == 0 && string.IsNullOrWhiteSpace(_project.Metadata?.Title);
    public bool IsMainContentVisible => !IsWelcomeState;
    public IReadOnlyList<Issue> VisibleIssues => (_project?.Issues ?? new List<Issue>()).Where(i => !i.Ignored).ToList();
    public int WarningsCount => VisibleIssues.Count(i => i.Severity == IssueSeverity.Warning || i.Severity == IssueSeverity.Error);
    private Issue? _selectedIssue;
    private string? _selectedIssueId;
    private string _selectedIssueChapterText = "";
    private bool _isLoadingIssueEditorText;
    public Issue? SelectedIssue
    {
        get => _selectedIssue;
        set
        {
            if (!SetProperty(ref _selectedIssue, value)) return;
            _selectedIssueId = value?.IssueId;
            SyncIssueSelection();
            RaisePropertyChanged(nameof(SelectedIssueMessage));
            RaisePropertyChanged(nameof(SelectedIssueSeverity));
            RaisePropertyChanged(nameof(SelectedIssueWhere));
            RaisePropertyChanged(nameof(SelectedIssueFix));
            RaisePropertyChanged(nameof(SelectedIssueChapterTitle));
            RaisePropertyChanged(nameof(SelectedIssueTargetHint));
            RaisePropertyChanged(nameof(HasSelectedIssue));
            LoadIssueEditorTextFromSelectedIssue();
            (InsertSceneSeparatorCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        }
    }
    public bool HasSelectedIssue => SelectedIssue is not null;
    public string SelectedIssueMessage => SelectedIssue?.Message ?? "Select an issue from the left list.";
    public string SelectedIssueSeverity => SelectedIssue?.Severity.ToString() ?? "";
    public string SelectedIssueWhere => ExtractIssueSection(SelectedIssue?.Message, "Where:");
    public string SelectedIssueFix => ExtractIssueSection(SelectedIssue?.Message, "Fix:");
    public string SelectedIssueChapterTitle => GetSelectedIssueChapter()?.Title ?? "";
    public string SelectedIssueTargetHint => BuildIssueTargetHint();
    private int _issueEditorCaretIndex;
    public int IssueEditorCaretIndex { get => _issueEditorCaretIndex; set => SetProperty(ref _issueEditorCaretIndex, Math.Max(0, value)); }
    public string SelectedIssueChapterText
    {
        get => _selectedIssueChapterText;
        set
        {
            if (!SetProperty(ref _selectedIssueChapterText, value ?? ""))
                return;
            if (_isLoadingIssueEditorText)
                return;

            var chapter = GetSelectedIssueChapter();
            if (chapter is null) return;
            chapter.CleanText = _selectedIssueChapterText;
            chapter.WordCount = string.IsNullOrWhiteSpace(chapter.CleanText)
                ? 0
                : System.Text.RegularExpressions.Regex.Split(chapter.CleanText.Trim(), @"\s+").Length;
            // Keep editing smooth: no full ProjectChanged on each keystroke.
            ScheduleIssueEditPersist();
            RaisePropertyChanged(nameof(SelectedChapterCleanText));
            RefreshStatusBar();
        }
    }

    public ICommand NewCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand ExitCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand AboutCommand { get; }
    public ICommand UserGuideCommand { get; }
    public ICommand SupportCommand { get; }
    public ICommand ReportBugCommand { get; }
    public ICommand CheckForUpdatesCommand { get; }
    public ICommand ImportChaptersCommand { get; }
    public ICommand OpenRecentCommand { get; }
    public ICommand OpenRecentListCommand { get; }
    public ICommand ReformatForKdpCommand { get; }
    public ICommand GenerateVolumePlanCommand { get; }
    public ICommand MoveChapterToNextVolumeCommand { get; }
    public ICommand MoveChapterToPreviousVolumeCommand { get; }
    public ICommand DeleteChapterCommand { get; }
    public ICommand UploadCoverCommand { get; }
    public ICommand RemoveCoverCommand { get; }
    public ICommand ApplyCoverFramingCommand { get; }
    public ICommand GenerateCoverLetteringCommand { get; }
    public ICommand GenerateCoverCommand { get; }
    public ICommand GenerateInteriorArtCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand BrowseExportFolderCommand { get; }
    public ICommand RunPreflightCommand { get; }
    public ICommand IgnoreIssueCommand { get; }
    public ICommand InsertSceneSeparatorCommand { get; }
    public ICommand SettingsApiCommand { get; }
    public ICommand SettingsFormatCommand { get; }
    public ICommand SettingsShortcutsCommand { get; }
    public ICommand CreateNewProjectCommand { get; }
    public ICommand OpenLatestCommand { get; }
    public ICommand OpenImportSettingsCommand { get; }
    public ICommand OpenDetectionRulesCommand { get; }
    public ICommand OpenTemplatesCommand { get; }
    public ICommand ClearCompletedJobsCommand { get; }
    public ICommand SetStepCommand { get; }
    public ICommand ToggleMoreDetailsCommand { get; }
    public IReadOnlyList<string> TabNames { get; } = new[] { "Project", "Chapters", "Volumes", "Format", "Cover", "Export", "Issues" };
    public string StatusBarWarningsText => WarningsCount > 0 ? $"Warnings: {WarningsCount} (click to view)" : "Warnings: 0";
    public string ChaptersSummaryText => $"{ChaptersCount} chapters | {TotalWords} words | Fix {WarningsCount} issues";
    public string VersionBuildStampText => AppInfo.VersionWithBuildStamp;
    public bool HasSeriesName => !string.IsNullOrWhiteSpace(SeriesName);
    public int JobsCount => _jobQueue.Count;
    public bool ShowJobs => JobsCount > 0;
    public string JobsDisplayText => $"Jobs ({JobsCount})";
    public ObservableCollection<JobItem> Jobs => _jobQueue.Jobs;

    private int _coverTargetIndex;
    private int _coverVolumeIndex;
    public int CoverTargetIndex
    {
        get => _coverTargetIndex;
        set
        {
            if (!SetProperty(ref _coverTargetIndex, value)) return;
            RaisePropertyChanged(nameof(CurrentCoverSummary));
            RaisePropertyChanged(nameof(CoverPreviewFrameWidth));
            RaisePropertyChanged(nameof(CoverPreviewFrameHeight));
            RaisePropertyChanged(nameof(CoverPreviewImageRenderWidth));
            RaisePropertyChanged(nameof(CoverPreviewImageRenderHeight));
            RaisePropertyChanged(nameof(CoverPreviewTranslateX));
            RaisePropertyChanged(nameof(CoverPreviewTranslateY));
            RefreshCoverPreview();
        }
    }
    /// <summary>Index into Volumes for "this cover is for which volume". When no volumes, 0 is used and effective volume is first/null.</summary>
    public int CoverVolumeIndex
    {
        get => _coverVolumeIndex;
        set
        {
            if (!SetProperty(ref _coverVolumeIndex, value)) return;
            RaisePropertyChanged(nameof(CurrentCoverSummary));
            RaisePropertyChanged(nameof(CoverVolume));
            RaisePropertyChanged(nameof(InteriorArtChapterOptions));
            if (_project?.Chapters != null && (InteriorArtChapter == null || !InteriorArtChapterOptions.Any(c => c.ChapterId == InteriorArtChapter.ChapterId)))
                InteriorArtChapter = InteriorArtChapterOptions.FirstOrDefault();
            RefreshCoverPreview();
        }
    }
    /// <summary>Selected volume for cover (for ComboBox SelectedItem binding).</summary>
    public Volume? CoverVolume
    {
        get => (Volumes.Count > 0 && CoverVolumeIndex >= 0 && CoverVolumeIndex < Volumes.Count) ? Volumes[CoverVolumeIndex] : null;
        set
        {
            var idx = -1;
            if (value != null && _project?.Volumes != null)
            {
                for (var i = 0; i < _project.Volumes.Count; i++)
                {
                    if (string.Equals(_project.Volumes[i].VolumeId, value.VolumeId, StringComparison.Ordinal))
                    {
                        idx = i;
                        break;
                    }
                }
            }

            if (idx < 0 && Volumes.Count > 0)
                idx = 0;

            if (idx >= 0)
                CoverVolumeIndex = idx;

            RaisePropertyChanged(nameof(CoverVolume));
        }
    }
    public string CurrentCoverSummary
    {
        get
        {
            if (_project?.Covers == null) return "No artwork yet. Use Upload artwork or Generate (AI).";
            var type = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
            var volId = GetEffectiveCoverVolumeId();
            var cover = GetOrCreateCover(volId, type, createIfMissing: false);
            if (cover?.ArtDrafts == null || cover.ArtDrafts.Count == 0) return Volumes.Count > 0 ? $"No artwork yet for {GetCoverVolumeLabel()} ({type}). Use Upload or Generate (AI)." : "No artwork yet. Use Upload artwork or Generate (AI).";
            var latest = cover.ArtDrafts.Last();
            var src = latest.Source == CoverDraftSource.Upload ? "Uploaded" : "Generated";
            var path = string.IsNullOrEmpty(latest.ImagePath) ? "" : ": " + Path.GetFileName(latest.ImagePath);
            var volLabel = Volumes.Count > 0 ? GetCoverVolumeLabel() + ": " : "";
            return $"{volLabel}{cover.ArtDrafts.Count} draft(s). Latest: {src}{path}.";
        }
    }

    private Bitmap? _coverPreviewBitmap;
    private string? _coverPreviewSourcePath;
    private DateTime _coverPreviewSourceLastWriteUtc;
    /// <summary>Loaded cover image for preview on Cover tab. Refreshed when cover/volume/target changes.</summary>
    public Bitmap? CurrentCoverPreviewImage
    {
        get => _coverPreviewBitmap;
        private set
        {
            if (_coverPreviewBitmap == value) return;
            _coverPreviewBitmap?.Dispose();
            _coverPreviewBitmap = value;
            RaisePropertyChanged();
            (ApplyCoverFramingCommand as IRelayCommand)?.NotifyCanExecuteChanged();
            (GenerateCoverLetteringCommand as IRelayCommand)?.NotifyCanExecuteChanged();
            RaisePropertyChanged(nameof(CoverPreviewFrameWidth));
            RaisePropertyChanged(nameof(CoverPreviewFrameHeight));
            RaisePropertyChanged(nameof(CoverPreviewImageRenderWidth));
            RaisePropertyChanged(nameof(CoverPreviewImageRenderHeight));
            RaisePropertyChanged(nameof(CoverPreviewTranslateX));
            RaisePropertyChanged(nameof(CoverPreviewTranslateY));
        }
    }
    private double _coverFrameZoom = 1.0;
    private double _coverFrameOffsetX;
    private double _coverFrameOffsetY;
    public double CoverFrameZoom
    {
        get => _coverFrameZoom;
        set
        {
            if (SetProperty(ref _coverFrameZoom, Math.Clamp(value, 1.0, 3.0)))
            {
                RaisePropertyChanged(nameof(CoverPreviewImageRenderWidth));
                RaisePropertyChanged(nameof(CoverPreviewImageRenderHeight));
                RaisePropertyChanged(nameof(CoverPreviewTranslateX));
                RaisePropertyChanged(nameof(CoverPreviewTranslateY));
            }
        }
    }
    public double CoverFrameOffsetX
    {
        get => _coverFrameOffsetX;
        set
        {
            if (SetProperty(ref _coverFrameOffsetX, Math.Clamp(value, -1.0, 1.0)))
                RaisePropertyChanged(nameof(CoverPreviewTranslateX));
        }
    }
    public double CoverFrameOffsetY
    {
        get => _coverFrameOffsetY;
        set
        {
            if (SetProperty(ref _coverFrameOffsetY, Math.Clamp(value, -1.0, 1.0)))
                RaisePropertyChanged(nameof(CoverPreviewTranslateY));
        }
    }
    public double CoverPreviewFrameWidth => 280.0;
    public double CoverPreviewFrameHeight
    {
        get
        {
            var type = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
            var trim = _project?.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine;
            var (tw, th) = CoverImagePostProcessor.GetTargetDimensions(type, trim);
            if (tw <= 0 || th <= 0) return 448.0;
            return CoverPreviewFrameWidth * ((double)th / tw);
        }
    }
    public double CoverPreviewImageRenderWidth
    {
        get
        {
            if (!TryGetPreviewGeometry(out _, out _, out var renderW, out _)) return CoverPreviewFrameWidth;
            return renderW;
        }
    }
    public double CoverPreviewImageRenderHeight
    {
        get
        {
            if (!TryGetPreviewGeometry(out _, out _, out _, out var renderH)) return CoverPreviewFrameHeight;
            return renderH;
        }
    }
    public double CoverPreviewTranslateX
    {
        get
        {
            if (!TryGetPreviewGeometry(out var frameW, out _, out var renderW, out _)) return 0;
            var slackX = frameW - renderW;
            return (slackX / 2.0) + ((Math.Abs(slackX) / 2.0) * CoverFrameOffsetX);
        }
    }
    public double CoverPreviewTranslateY
    {
        get
        {
            if (!TryGetPreviewGeometry(out _, out var frameH, out _, out var renderH)) return 0;
            var slackY = frameH - renderH;
            return (slackY / 2.0) + ((Math.Abs(slackY) / 2.0) * CoverFrameOffsetY);
        }
    }

    private bool TryGetPreviewGeometry(out double frameW, out double frameH, out double renderW, out double renderH)
    {
        frameW = CoverPreviewFrameWidth;
        frameH = CoverPreviewFrameHeight;
        renderW = frameW;
        renderH = frameH;
        var bmp = CurrentCoverPreviewImage;
        if (bmp == null || bmp.PixelSize.Width <= 0 || bmp.PixelSize.Height <= 0) return false;
        var sourceW = (double)bmp.PixelSize.Width;
        var sourceH = (double)bmp.PixelSize.Height;
        var baseScale = Math.Min(frameW / sourceW, frameH / sourceH);
        var scale = baseScale * CoverFrameZoom;
        renderW = sourceW * scale;
        renderH = sourceH * scale;
        return true;
    }

    public void NudgeCoverFrameFromPreviewDrag(double deltaX, double deltaY)
    {
        if (!TryGetPreviewGeometry(out var frameW, out var frameH, out var renderW, out var renderH))
            return;

        var maxShiftX = Math.Abs(frameW - renderW) / 2.0;
        var maxShiftY = Math.Abs(frameH - renderH) / 2.0;
        if (maxShiftX > 0.001)
            CoverFrameOffsetX = CoverFrameOffsetX + (deltaX / maxShiftX);
        if (maxShiftY > 0.001)
            CoverFrameOffsetY = CoverFrameOffsetY + (deltaY / maxShiftY);
    }

    public void NudgeCoverZoomFromWheel(double wheelDeltaY)
    {
        // Positive wheel delta zooms in, negative zooms out.
        var step = wheelDeltaY > 0 ? 0.08 : -0.08;
        CoverFrameZoom = CoverFrameZoom + step;
    }

    private void RefreshCoverPreview()
    {
        var path = GetCurrentCoverImagePath();
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            CurrentCoverPreviewImage = null;
            _coverPreviewSourcePath = null;
            _coverPreviewSourceLastWriteUtc = default;
            return;
        }
        try
        {
            var lastWriteUtc = File.GetLastWriteTimeUtc(path);
            if (CurrentCoverPreviewImage != null &&
                string.Equals(_coverPreviewSourcePath, path, StringComparison.OrdinalIgnoreCase) &&
                _coverPreviewSourceLastWriteUtc == lastWriteUtc)
            {
                (ApplyCoverFramingCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                return;
            }

            var previewBytes = CoverImagePostProcessor.BuildPreviewPngBytes(path, 560, 800);
            if (previewBytes != null && previewBytes.Length > 0)
            {
                using var ms = new MemoryStream(previewBytes);
                CurrentCoverPreviewImage = new Bitmap(ms);
            }
            else
            {
                CurrentCoverPreviewImage = new Bitmap(path);
            }
            _coverPreviewSourcePath = path;
            _coverPreviewSourceLastWriteUtc = lastWriteUtc;
        }
        catch
        {
            CurrentCoverPreviewImage = null;
            _coverPreviewSourcePath = null;
            _coverPreviewSourceLastWriteUtc = default;
        }
        (ApplyCoverFramingCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private string? GetCurrentCoverImagePath()
    {
        if (_project?.Covers == null) return null;
        var type = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
        var volId = GetEffectiveCoverVolumeId();
        var cover = GetOrCreateCover(volId, type, createIfMissing: false);
        if (cover?.ArtDrafts == null || cover.ArtDrafts.Count == 0) return null;
        for (var i = cover.ArtDrafts.Count - 1; i >= 0; i--)
        {
            var resolved = ResolveCoverImagePath(cover.ArtDrafts[i].ImagePath);
            if (!string.IsNullOrWhiteSpace(resolved))
                return resolved;
        }
        return null;
    }

    private string? ResolveCoverImagePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return null;
        if (File.Exists(rawPath)) return rawPath;
        var fileName = Path.GetFileName(rawPath);

        if (!Path.IsPathRooted(rawPath))
        {
            var projectDir = !string.IsNullOrWhiteSpace(_projectService.CurrentFilePath)
                ? Path.GetDirectoryName(_projectService.CurrentFilePath)
                : null;
            if (!string.IsNullOrWhiteSpace(projectDir))
            {
                var fromProjectDir = Path.Combine(projectDir, rawPath);
                if (File.Exists(fromProjectDir)) return fromProjectDir;

                var fromProjectGenerated = Path.Combine(projectDir, "Generated", fileName);
                if (File.Exists(fromProjectGenerated)) return fromProjectGenerated;
            }

            var fromGenerated = Path.Combine(GetGeneratedImagesDirectory(), fileName);
            if (File.Exists(fromGenerated)) return fromGenerated;
        }
        else
        {
            var fromGenerated = Path.Combine(GetGeneratedImagesDirectory(), fileName);
            if (File.Exists(fromGenerated)) return fromGenerated;
        }
        return null;
    }
    public IReadOnlyList<Chapter> InteriorArtChapterOptions
    {
        get
        {
            if (_project?.Chapters == null) return Array.Empty<Chapter>();
            var sourceVolume = CoverVolume ?? SelectedVolume ?? _project.Volumes.FirstOrDefault();
            if (sourceVolume?.ChapterIds == null || sourceVolume.ChapterIds.Count == 0)
                return _project.Chapters.Where(c => !c.Excluded).OrderBy(c => c.Order).ToList();
            var map = _project.Chapters.Where(c => !c.Excluded).ToDictionary(c => c.ChapterId, c => c);
            return sourceVolume.ChapterIds.Where(id => map.ContainsKey(id)).Select(id => map[id]).ToList();
        }
    }
    private Chapter? _interiorArtChapter;
    public Chapter? InteriorArtChapter
    {
        get => _interiorArtChapter;
        set => SetProperty(ref _interiorArtChapter, value);
    }
    private string GetCoverVolumeLabel() => (CoverVolumeIndex >= 0 && CoverVolumeIndex < Volumes.Count) ? (Volumes[CoverVolumeIndex].Name ?? $"Volume {CoverVolumeIndex + 1}") : "Volume 1";
    private string? GetEffectiveCoverVolumeId()
    {
        if (_project?.Volumes == null || _project.Volumes.Count == 0) return null;
        var i = Math.Clamp(CoverVolumeIndex, 0, _project.Volumes.Count - 1);
        return _project.Volumes[i].VolumeId;
    }
    private CoverProject? GetOrCreateCover(string? volumeId, CoverTargetType type, bool createIfMissing = true)
    {
        if (_project?.Covers == null) return null;
        var cover = _project.Covers.FirstOrDefault(c => c.TargetType == type && (c.VolumeId ?? "") == (volumeId ?? ""));
        if (cover != null || !createIfMissing) return cover;
        cover = new CoverProject { CoverId = Guid.NewGuid().ToString("N")[..12], VolumeId = volumeId, TargetType = type };
        _project.Covers.Add(cover);
        return cover;
    }
    private bool _exportEpub = true;
    private bool _exportCoverJpg = true;
    private bool _exportCoverPdf;
    private bool _exportPrintPdf = true;
    private bool _exportPrintDocx;
    public bool ExportEpub { get => _exportEpub; set { if (SetProperty(ref _exportEpub, value)) RefreshCanExport(); } }
    public bool ExportCoverJpg { get => _exportCoverJpg; set { if (SetProperty(ref _exportCoverJpg, value)) RefreshCanExport(); } }
    public bool ExportCoverPdf { get => _exportCoverPdf; set { if (SetProperty(ref _exportCoverPdf, value)) RefreshCanExport(); } }
    public bool ExportPrintPdf { get => _exportPrintPdf; set { if (SetProperty(ref _exportPrintPdf, value)) RefreshCanExport(); } }
    public bool ExportPrintDocx { get => _exportPrintDocx; set { if (SetProperty(ref _exportPrintDocx, value)) RefreshCanExport(); } }
    private string _exportOutputFolder = "";
    public string ExportOutputFolder { get => _exportOutputFolder; set { if (SetProperty(ref _exportOutputFolder, value ?? "")) RefreshCanExport(); } }
    public string PrintFontName { get => _project?.FormatProfiles?.Print?.FontName ?? "Times New Roman"; set { if (_project?.FormatProfiles?.Print is { } p) { p.FontName = value ?? "Times New Roman"; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public int PrintFontSizePt { get => _project?.FormatProfiles?.Print?.FontSizePt ?? 12; set { if (_project?.FormatProfiles?.Print is { } p) { p.FontSizePt = value; _projectService.Update(_ => { }); RaisePropertyChanged(); RaisePropertyChanged(nameof(PrintFontSizePtText)); } } }
    public string PrintFontSizePtText { get => PrintFontSizePt.ToString(); set { if (_project?.FormatProfiles?.Print is { } p && int.TryParse(value, out var v) && v >= 6 && v <= 72) { p.FontSizePt = v; _projectService.Update(_ => { }); RaisePropertyChanged(nameof(PrintFontSizePt)); } } }
    public string KindleFirstLineIndent { get => (_project?.FormatProfiles?.Kindle?.FirstLineIndentInches ?? 0.2).ToString("F2"); set { if (_project?.FormatProfiles?.Kindle is { } k && double.TryParse(value, out var v)) { k.FirstLineIndentInches = v; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }
    public int SceneBreakStyleIndex { get => (int)(_project?.FormatProfiles?.Kindle?.SceneBreakStyle ?? SceneBreakStyle.AsterismsCentered); set { if (_project?.FormatProfiles?.Kindle is { } k && value >= 0) { k.SceneBreakStyle = (SceneBreakStyle)value; _projectService.Update(_ => { }); RaisePropertyChanged(); } } }

    public ObservableCollection<string> RecentPaths { get; }

    public Func<IStorageProvider>? GetStorageProvider { get; set; }
    public Func<string, string, Task<bool>>? ShowMessageAsync { get; set; }
    public Func<Task<string?>>? ShowRecentProjectsDialogAsync { get; set; }
    public Func<int?, Task>? ShowSettingsDialogAsync { get; set; }
    public Func<Task<(string title, string author)?>>? ShowCreateProjectDialogAsync { get; set; }
    public Func<Task>? ShowImportSettingsDialogAsync { get; set; }
    public Func<Task>? ShowDetectionRulesDialogAsync { get; set; }
    public Func<Task>? ShowTemplatesDialogAsync { get; set; }
    public Func<Task>? ShowAboutDialogAsync { get; set; }
    public Func<Task>? ShowUserGuideDialogAsync { get; set; }
    public Func<Task>? ShowSupportDialogAsync { get; set; }
    public Window? OwnerWindow { get; set; }

    private void OnProjectChanged(Project? p)
    {
        Project = p;
        WindowTitle = p?.Name ?? AppInfo.ProductName;
        RaisePropertyChanged(nameof(Title));
        RaisePropertyChanged(nameof(Author));
        RaisePropertyChanged(nameof(Subtitle));
        RaisePropertyChanged(nameof(PenName));
        RaisePropertyChanged(nameof(SeriesName));
        RaisePropertyChanged(nameof(Language));
        RaisePropertyChanged(nameof(GenrePreset));
        RaisePropertyChanged(nameof(Dedication));
        RaisePropertyChanged(nameof(AuthorNote));
        RaisePropertyChanged(nameof(AlsoBy));
        RaisePropertyChanged(nameof(CopyrightYear));
        RaisePropertyChanged(nameof(CopyrightHolder));
        RaisePropertyChanged(nameof(TrimSizeIndex));
        RaisePropertyChanged(nameof(ProjectName));
        RaisePropertyChanged(nameof(HasSeriesName));
        RaisePropertyChanged(nameof(PrintFontName));
        RaisePropertyChanged(nameof(PrintFontSizePt));
        RaisePropertyChanged(nameof(PrintFontSizePtText));
        RaisePropertyChanged(nameof(KindleFirstLineIndent));
        (SaveCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (SaveAsCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (DuplicateCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ImportChaptersCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (OpenRecentListCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ReformatForKdpCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        RaisePropertyChanged(nameof(CanExport));
        RefreshStatusBar();
        RefreshRecentPaths();
        SyncChaptersFromProject();
        var selectedVolumeId = _selectedVolume?.VolumeId;
        SyncVolumesFromProject();
        if (!string.IsNullOrEmpty(selectedVolumeId))
            SelectedVolume = _volumes.FirstOrDefault(v => v.VolumeId == selectedVolumeId);
        SyncInteriorImageItems();
        EnsureIssueSelection();
        RaisePropertyChanged(nameof(VisibleIssues));
        RaisePropertyChanged(nameof(SelectedIssueMessage));
        RaisePropertyChanged(nameof(SelectedIssueSeverity));
        RaisePropertyChanged(nameof(SelectedIssueWhere));
        RaisePropertyChanged(nameof(SelectedIssueFix));
        RaisePropertyChanged(nameof(SelectedIssueChapterTitle));
        RaisePropertyChanged(nameof(SelectedIssueTargetHint));
        RaisePropertyChanged(nameof(SelectedIssueChapterText));
        RaisePropertyChanged(nameof(HasSelectedIssue));
        RaisePropertyChanged(nameof(CurrentCoverSummary));
        RaisePropertyChanged(nameof(InteriorArtChapterOptions));
        if (_project?.Chapters != null && (_interiorArtChapter == null || !InteriorArtChapterOptions.Any(c => c.ChapterId == _interiorArtChapter.ChapterId)))
            InteriorArtChapter = InteriorArtChapterOptions.FirstOrDefault();
        RefreshCoverPreview();
        RaisePropertyChanged(nameof(IsWelcomeState));
        RaisePropertyChanged(nameof(IsMainContentVisible));
        (OpenLatestCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (GenerateVolumePlanCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (DeleteChapterCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private void RefreshRecentPaths()
    {
        RecentPaths.Clear();
        foreach (var p in _recentProjects.Paths) RecentPaths.Add(p);
        (OpenRecentListCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private void RefreshCanExport()
    {
        RaisePropertyChanged(nameof(CanExport));
        RaisePropertyChanged(nameof(ExportReadyHint));
        (ExportCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private void RefreshStatusBar()
    {
        RaisePropertyChanged(nameof(ChaptersCount));
        RaisePropertyChanged(nameof(TotalWords));
        RaisePropertyChanged(nameof(VolumesCount));
        RaisePropertyChanged(nameof(IsNoVolumes));
        RaisePropertyChanged(nameof(IsVolumesNotEmpty));
        RaisePropertyChanged(nameof(WarningsCount));
        RaisePropertyChanged(nameof(StatusBarWarningsText));
        RaisePropertyChanged(nameof(ChaptersSummaryText));
    }

    private void Duplicate()
    {
        _projectService.SnapshotForUndo();
        _projectService.DuplicateCurrent(_defaults);
    }

    private async Task OpenRecentAsync(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        await LoadPathAsync(path);
    }

    private async Task OpenRecentListAsync()
    {
        if (ShowRecentProjectsDialogAsync is null) return;
        var path = await ShowRecentProjectsDialogAsync();
        if (string.IsNullOrEmpty(path)) return;
        await LoadPathAsync(path);
    }

    private async Task LoadPathAsync(string path)
    {
        try
        {
            await _projectService.LoadAsync(path);
            _projectService.SetFilePath(path);
            _recentProjects.Add(path);
            RefreshRecentPaths();
        }
        catch
        {
            _recentProjects.Clear();
            RefreshRecentPaths();
            if (ShowMessageAsync != null)
                await ShowMessageAsync("Open failed", "Could not open project. Recent list cleared.");
        }
    }

    private void ShowAbout()
    {
        _ = ShowAboutDialogAsync?.Invoke();
    }

    private async Task ShowUserGuideAsync()
    {
        if (ShowUserGuideDialogAsync is not null) await ShowUserGuideDialogAsync();
    }

    private async Task ShowSupportAsync()
    {
        if (ShowSupportDialogAsync is not null) await ShowSupportDialogAsync();
    }

    private void ReportBug()
    {
        try
        {
            var url = AppInfo.BugReportUrl;
            var open = url ?? AppInfo.GetBugReportMailto();
            if (!string.IsNullOrEmpty(open))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = open, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private void CheckForUpdates()
    {
        _ = ShowMessageAsync?.Invoke(AppInfo.ProductName, "Update check is not implemented yet. You are running version " + AppInfo.Version + ".");
    }

    private async Task ReformatForKdpAsync()
    {
        if (_project is null || _isReformatRunning) return;
        _isReformatRunning = true;
        (ReformatForKdpCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        try
        {
            _projectService.SnapshotForUndo();
            var settings = AppSettings.LoadFull();
            var useLlm = settings.UseLlmForKdpReformat && HasValidAIConfig(settings);
            if (settings.UseLlmForKdpReformat && !useLlm && ShowMessageAsync != null)
                await ShowMessageAsync("Settings", "LLM reformat is enabled but API provider settings are incomplete. Falling back to rule-based reformat.");

            var fallbackCount = useLlm
                ? await ReformatWithLlmFallbackToRulesAsync(settings, _project.Chapters)
                : ReformatWithRules(settings, _project.Chapters);

            var existing = _project.Issues ?? new List<Issue>();
            var withoutPreflight = existing.Where(i => i.Category != IssueCategory.Preflight).ToList();
            var ignoredSignatures = BuildIgnoredIssueSignatures(existing);
            var preflightResults = ApplyIgnoredState(PreflightService.Run(_project), ignoredSignatures);
            _project.Issues = withoutPreflight.Concat(preflightResults).ToList();
            _projectService.Update(_ => { });
            EnsureIssueSelection();
            // Force UI to show updated CleanText/WordCount: re-sync chapter list and refresh selection
            SyncChaptersFromProject();
            RaisePropertyChanged(nameof(Project));
            RaisePropertyChanged(nameof(VisibleIssues));
            RaisePropertyChanged(nameof(SelectedChapterCleanText));
            RaisePropertyChanged(nameof(SelectedChapterRawText));
            RaisePropertyChanged(nameof(SelectedChapterFinalText));
            RaisePropertyChanged(nameof(SelectedIssueMessage));
            RaisePropertyChanged(nameof(SelectedIssueSeverity));
            RaisePropertyChanged(nameof(SelectedIssueWhere));
            RaisePropertyChanged(nameof(SelectedIssueFix));
            RaisePropertyChanged(nameof(SelectedIssueChapterTitle));
            RaisePropertyChanged(nameof(SelectedIssueTargetHint));
            RaisePropertyChanged(nameof(SelectedIssueChapterText));
            RaisePropertyChanged(nameof(HasSelectedIssue));
            RaisePropertyChanged(nameof(Chapters));
            if (_project.Chapters.Count > 0)
                SelectedChapter = _project.Chapters[0];
            (GenerateVolumePlanCommand as IRelayCommand)?.NotifyCanExecuteChanged();
            RefreshCanExport();
            RefreshStatusBar();
            ChapterEditorTabIndex = 1;
            // No success popup; chapter/issue panels reflect results immediately.
            if (useLlm && fallbackCount > 0 && ShowMessageAsync != null)
                await ShowMessageAsync("Reformat for KDP", $"{fallbackCount} chapter(s) used rule-based fallback because the LLM response was invalid.");
            _ = PersistCurrentProjectAsync();
        }
        finally
        {
            _isReformatRunning = false;
            (ReformatForKdpCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        }
    }

    private int ReformatWithRules(AppSettingsDto settings, IReadOnlyCollection<Chapter> chapters)
    {
        if (_project is null || chapters.Count == 0) return 0;
        var opts = new KdpReformatOptions { DetectionRules = settings.DetectionRules };
        var sceneStyle = _project.FormatProfiles?.Kindle?.SceneBreakStyle ?? SceneBreakStyle.AsterismsCentered;
        foreach (var chapter in chapters)
            KdpReformatService.ReformatChapter(chapter, sceneStyle, opts);
        return 0;
    }

    private async Task<int> ReformatWithLlmFallbackToRulesAsync(AppSettingsDto settings, IReadOnlyCollection<Chapter> chapters)
    {
        if (_project is null || chapters.Count == 0) return 0;
        var sceneStyle = _project.FormatProfiles?.Kindle?.SceneBreakStyle ?? SceneBreakStyle.AsterismsCentered;
        var opts = new KdpReformatOptions { DetectionRules = settings.DetectionRules };
        var modelOverride = string.IsNullOrWhiteSpace(settings.ModelTextReformat) ? null : settings.ModelTextReformat.Trim();
        var fallbackCount = 0;
        foreach (var chapter in chapters)
        {
            var raw = NormalizeLineEndings(chapter.RawText ?? "");
            if (string.IsNullOrWhiteSpace(raw))
            {
                chapter.CleanText = "";
                chapter.WordCount = 0;
                chapter.Status = ChapterStatus.NeedsReview;
                continue;
            }

            var reformatTemplate = GetTemplateById("kdp_reformat_prompt_v1");
            var prompt = reformatTemplate != null
                ? SubstituteVariables(reformatTemplate.TemplateText, new Dictionary<string, string>
                {
                    ["SCENE_BREAK_MARKER"] = sceneStyle == SceneBreakStyle.DiamondOrnament ? "  \u2666  " : "  * * *  ",
                    ["DETECTION_RULES"] = BuildDetectionRulesList(settings.DetectionRules),
                    ["CHAPTER_TEXT"] = raw
                })
                : BuildKdpRuleBasedReformatPrompt(raw, sceneStyle, settings.DetectionRules);
            var maxOutputTokens = EstimateReformatMaxOutputTokens(raw);
            var (formattedText, error) = await AIClient.GenerateTextWithErrorAsync(
                settings.Provider,
                settings,
                prompt,
                modelOverride: modelOverride,
                maxOutputTokens: maxOutputTokens);

            var candidate = NormalizeLlmReformatOutput(formattedText);
            var valid = !IsLikelyInvalidLlmReformat(raw, candidate, error);

            if (!valid)
            {
                KdpReformatService.ReformatChapter(chapter, sceneStyle, opts);
                fallbackCount++;
                continue;
            }

            var finalText = candidate.Trim();
            chapter.CleanText = finalText;
            chapter.WordCount = CountWords(finalText);
            chapter.Status = chapter.WordCount < 200 ? ChapterStatus.NeedsReview : ChapterStatus.Clean;
        }
        return fallbackCount;
    }

    private static int EstimateReformatMaxOutputTokens(string text)
    {
        var estimated = (text.Length / 3) + 512;
        return Math.Clamp(estimated, ReformatLlmMinOutputTokens, ReformatLlmMaxOutputTokens);
    }

    private static string BuildKdpRuleBasedReformatPrompt(string chapterText, SceneBreakStyle sceneBreakStyle, IReadOnlyList<string>? detectionRules)
    {
        var sceneBreakHint = sceneBreakStyle == SceneBreakStyle.DiamondOrnament ? "  \u2666  " : "  * * *  ";
        var rulesText = detectionRules is { Count: > 0 }
            ? string.Join("\n", detectionRules.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => "- " + r.Trim()))
            : "- (none)";
        return
            "You are a KDP manuscript formatter. Apply ONLY the formatting rules below.\n\n" +
            "Critical constraints:\n" +
            "- Keep story meaning unchanged.\n" +
            "- Do not add new story content, facts, events, characters, or dialogue.\n" +
            "- Do not summarize, explain, or comment.\n" +
            "- Return only final formatted text. No markdown, no code fences.\n\n" +
            "Apply these rules in order:\n" +
            "1) Normalize line endings to LF. Convert tabs to spaces. Collapse repeated spaces/tabs inside lines.\n" +
            "2) Replace stat/UI blocks with one scene break marker (" + sceneBreakHint + "). A stat/UI block means 2+ consecutive lines matching patterns like 'Label: value', '[ ... ]', or '_____'.\n" +
            "3) Merge accidental hard wraps into normal paragraphs, but keep dialogue/bracket/emphasis/scene-break lines as separate paragraphs.\n" +
            "4) Remove lines that match any detection regex below.\n" +
            "5) Collapse 3+ blank lines into a single blank line between paragraphs.\n" +
            "6) Normalize scene-break tokens to exactly: " + sceneBreakHint + "\n" +
            "7) Collapse duplicate consecutive scene-break markers.\n" +
            "8) Join soft returns only when previous line does not end sentence punctuation (. ! ? :) and the next line starts with lowercase.\n" +
            "9) Remove left indentation (trim leading spaces) on normal text lines.\n" +
            "10) Trim start/end whitespace of the full chapter.\n\n" +
            "Detection regex rules:\n" + rulesText + "\n\n" +
            "INPUT TEXT:\n<<<BEGIN_TEXT\n" +
            chapterText +
            "\nEND_TEXT>>>";
    }

    private static string BuildDetectionRulesList(IReadOnlyList<string>? detectionRules)
    {
        if (detectionRules is not { Count: > 0 }) return "- (none)";
        var lines = detectionRules
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => "- " + r.Trim())
            .ToList();
        return lines.Count == 0 ? "- (none)" : string.Join("\n", lines);
    }

    private static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static string NormalizeLlmReformatOutput(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var normalized = NormalizeLineEndings(text).Trim();
        var fenceMatch = Regex.Match(normalized, "^```(?:text)?\\s*\\n(?<body>[\\s\\S]*?)\\n```\\s*$", RegexOptions.CultureInvariant);
        if (fenceMatch.Success)
            normalized = fenceMatch.Groups["body"].Value;
        return NormalizeLineEndings(normalized);
    }

    private static bool IsLikelyInvalidLlmReformat(string raw, string candidate, string? error)
    {
        if (!string.IsNullOrWhiteSpace(error)) return true;
        if (string.IsNullOrWhiteSpace(candidate)) return true;
        if (candidate.Contains("```", StringComparison.Ordinal)) return true;
        if (candidate.Contains("BEGIN_TEXT", StringComparison.OrdinalIgnoreCase)) return true;
        if (candidate.Contains("END_TEXT", StringComparison.OrdinalIgnoreCase)) return true;
        if (candidate.StartsWith("Here is", StringComparison.OrdinalIgnoreCase)) return true;
        if (candidate.StartsWith("I ", StringComparison.OrdinalIgnoreCase)) return true;
        if (candidate.Length < Math.Max(20, raw.Length / 4)) return true;
        return false;
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return Regex.Split(text.Trim(), @"\s+").Length;
    }

    private void GenerateVolumePlan()
    {
        if (_project is null) return;
        _projectService.SnapshotForUndo();
        _project.Volumes.Clear();
        var chapters = _project.Chapters.Where(c => !c.Excluded).ToList();
        if (SingleVolumeMode)
        {
            var vol = new Volume
            {
                VolumeId = Guid.NewGuid().ToString("N")[..12],
                Name = "Volume 1",
                Index = 0,
                ChapterIds = chapters.Select(c => c.ChapterId).ToList(),
                WordCount = chapters.Sum(c => c.WordCount),
                Locked = false
            };
            _project.Volumes.Add(vol);
        }
        else if (MaxWordsPerVolume > 0)
        {
            int order = 0;
            var currentIds = new List<string>();
            var currentWords = 0;
            foreach (var ch in chapters)
            {
                if (currentIds.Count > 0 && currentWords + ch.WordCount > MaxWordsPerVolume)
                {
                    _project.Volumes.Add(new Volume
                    {
                        VolumeId = Guid.NewGuid().ToString("N")[..12],
                        Name = "Volume " + (order + 1),
                        Index = order,
                        ChapterIds = new List<string>(currentIds),
                        WordCount = currentWords,
                        Locked = false
                    });
                    order++;
                    currentIds.Clear();
                    currentWords = 0;
                }
                currentIds.Add(ch.ChapterId);
                currentWords += ch.WordCount;
            }
            if (currentIds.Count > 0)
            {
                _project.Volumes.Add(new Volume
                {
                    VolumeId = Guid.NewGuid().ToString("N")[..12],
                    Name = "Volume " + (order + 1),
                    Index = order,
                    ChapterIds = currentIds,
                    WordCount = currentWords,
                    Locked = false
                });
            }
        }
        else
        {
            var vol = new Volume
            {
                VolumeId = Guid.NewGuid().ToString("N")[..12],
                Name = "Volume 1",
                Index = 0,
                ChapterIds = chapters.Select(c => c.ChapterId).ToList(),
                WordCount = chapters.Sum(c => c.WordCount),
                Locked = false
            };
            _project.Volumes.Add(vol);
        }
        _projectService.Update(_ => { });
        SyncVolumesFromProject();
        SelectedVolume = _project.Volumes.Count > 0 ? _project.Volumes[0] : null;
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(VolumesCount));
        RaisePropertyChanged(nameof(IsNoVolumes));
        RaisePropertyChanged(nameof(IsVolumesNotEmpty));
        SelectedTabIndex = 2;
        RefreshCanExport();
        RefreshStatusBar();
        // No success popup; volume list refresh is immediate.
    }

    private void RefreshChaptersInSelectedVolume()
    {
        _chaptersInSelectedVolume.Clear();
        SelectedChapterInVolume = null;
        if (_project is null || _selectedVolume is null) return;
        var chapMap = _project.Chapters.Where(c => !c.Excluded).ToDictionary(c => c.ChapterId, c => c);
        foreach (var id in _selectedVolume.ChapterIds)
        {
            if (chapMap.TryGetValue(id, out var ch))
                _chaptersInSelectedVolume.Add(new VolumeChapterItem(ch.ChapterId, ch.Title ?? "", ch.WordCount));
        }
    }

    private bool CanMoveChapterToNextVolume() =>
        _project is { } p && _selectedVolume is { } v && SelectedChapterInVolume is { } entry &&
        p.Volumes.Count > 0 && p.Volumes.IndexOf(v) >= 0 && p.Volumes.IndexOf(v) < p.Volumes.Count - 1;

    private bool CanMoveChapterToPreviousVolume() =>
        _project is { } p && _selectedVolume is { } v && SelectedChapterInVolume is { } entry &&
        p.Volumes.Count > 0 && p.Volumes.IndexOf(v) > 0;

    private void MoveChapterToNextVolume()
    {
        if (_project is null || _selectedVolume is null || SelectedChapterInVolume is null) return;
        var volIndex = _project.Volumes.IndexOf(_selectedVolume);
        if (volIndex < 0 || volIndex >= _project.Volumes.Count - 1) return;
        _projectService.SnapshotForUndo();
        var chapterId = SelectedChapterInVolume.ChapterId;
        var fromVol = _project.Volumes[volIndex];
        var toVol = _project.Volumes[volIndex + 1];
        if (!fromVol.ChapterIds.Remove(chapterId)) return;
        toVol.ChapterIds.Add(chapterId);
        RecalcVolumeWordCounts(fromVol);
        RecalcVolumeWordCounts(toVol);
        _projectService.Update(_ => { });
        RefreshChaptersInSelectedVolume();
        RaisePropertyChanged(nameof(SelectedVolumeChapterCount));
        RaisePropertyChanged(nameof(SelectedVolumeWordCount));
        RaisePropertyChanged(nameof(Project));
        (MoveChapterToNextVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (MoveChapterToPreviousVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private void MoveChapterToPreviousVolume()
    {
        if (_project is null || _selectedVolume is null || SelectedChapterInVolume is null) return;
        var volIndex = _project.Volumes.IndexOf(_selectedVolume);
        if (volIndex <= 0) return;
        _projectService.SnapshotForUndo();
        var chapterId = SelectedChapterInVolume.ChapterId;
        var fromVol = _project.Volumes[volIndex];
        var toVol = _project.Volumes[volIndex - 1];
        if (!fromVol.ChapterIds.Remove(chapterId)) return;
        toVol.ChapterIds.Add(chapterId);
        RecalcVolumeWordCounts(fromVol);
        RecalcVolumeWordCounts(toVol);
        _projectService.Update(_ => { });
        RefreshChaptersInSelectedVolume();
        RaisePropertyChanged(nameof(SelectedVolumeChapterCount));
        RaisePropertyChanged(nameof(SelectedVolumeWordCount));
        RaisePropertyChanged(nameof(Project));
        (MoveChapterToNextVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (MoveChapterToPreviousVolumeCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private void RecalcVolumeWordCounts(Volume vol)
    {
        if (_project is null) return;
        var chapMap = _project.Chapters.ToDictionary(c => c.ChapterId, c => c.WordCount);
        vol.WordCount = vol.ChapterIds.Sum(id => chapMap.TryGetValue(id, out var w) ? w : 0);
    }

    private void DeleteChapter()
    {
        if (_project is null || SelectedChapter is null) return;
        _projectService.SnapshotForUndo();
        var chapterId = SelectedChapter.ChapterId;
        _project.Chapters.Remove(SelectedChapter);
        foreach (var vol in _project.Volumes)
            if (vol.ChapterIds != null)
                vol.ChapterIds.Remove(chapterId);
        _projectService.Update(_ => { });
        SyncChaptersFromProject();
        SelectedChapter = _chapters.Count > 0 ? _chapters[0] : null;
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(ChaptersSummaryText));
        (DeleteChapterCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ReformatForKdpCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (GenerateVolumePlanCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (ImportChaptersCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (OpenLatestCommand as IRelayCommand)?.NotifyCanExecuteChanged();
    }

    private async Task UploadCoverAsync()
    {
        var provider = GetStorageProvider?.Invoke();
        if (provider is null || _project is null) return;
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Upload cover artwork", AllowMultiple = false, FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg" } } } });
        if (files.Count == 0) return;
        var path = files[0].Path.LocalPath;
        _projectService.SnapshotForUndo();
        var coverType = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
        var volId = GetEffectiveCoverVolumeId();
        var cover = GetOrCreateCover(volId, coverType, createIfMissing: true);
        if (cover is null) return;
        cover.ArtDrafts.Add(new CoverDraft
        {
            DraftId = Guid.NewGuid().ToString("N")[..12],
            CreatedAt = DateTime.UtcNow,
            Source = CoverDraftSource.Upload,
            ImagePath = path
        });
        _projectService.Update(_ => { });
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(CurrentCoverSummary));
        RefreshCoverPreview();
        RefreshCanExport();
        RefreshStatusBar();
        // No success popup; cover preview and summary update immediately.
    }

    private Task RemoveCoverAsync()
    {
        if (_project?.Covers == null) return Task.CompletedTask;
        var type = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
        var volId = GetEffectiveCoverVolumeId();
        var cover = GetOrCreateCover(volId, type, createIfMissing: false);
        if (cover?.ArtDrafts == null || cover.ArtDrafts.Count == 0) return Task.CompletedTask;

        _projectService.SnapshotForUndo();
        cover.ArtDrafts.RemoveAt(cover.ArtDrafts.Count - 1);
        if (cover.ArtDrafts.Count == 0)
            _project.Covers.Remove(cover);
        _projectService.Update(_ => { });
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(CurrentCoverSummary));
        RefreshCoverPreview();
        RefreshCanExport();
        RefreshStatusBar();
        return Task.CompletedTask;
    }

    private async Task ApplyCoverFramingAsync()
    {
        if (_project?.Covers == null) return;
        var sourcePath = GetCurrentCoverImagePath();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return;

        var targetType = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
        var trim = _project.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine;
        byte[] sourceBytes;
        try
        {
            sourceBytes = await File.ReadAllBytesAsync(sourcePath);
        }
        catch
        {
            return;
        }

        var framingZoom = CoverFrameZoom;
        var framingX = CoverFrameOffsetX;
        var framingY = CoverFrameOffsetY;
        var (bytes, err) = await Task.Run(() =>
            CoverImagePostProcessor.ApplyManualFraming(
                sourceBytes,
                targetType,
                trim,
                framingZoom,
                framingX,
                framingY));
        if (bytes == null || bytes.Length == 0)
        {
            return;
        }

        var dir = GetGeneratedImagesDirectory();
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "cover_manual_" + Guid.NewGuid().ToString("N")[..8] + ".png");
        await File.WriteAllBytesAsync(path, bytes);

        _projectService.SnapshotForUndo();
        var volId = GetEffectiveCoverVolumeId();
        var cover = GetOrCreateCover(volId, targetType, createIfMissing: true);
        if (cover == null) return;
        cover.ArtDrafts.Add(new CoverDraft
        {
            DraftId = Guid.NewGuid().ToString("N")[..12],
            CreatedAt = DateTime.UtcNow,
            Source = CoverDraftSource.Generated,
            ImagePath = path,
            PromptUsed = $"[Manual framing] zoom={CoverFrameZoom:F2}, x={CoverFrameOffsetX:F2}, y={CoverFrameOffsetY:F2}"
        });
        _projectService.Update(_ => { });
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(CurrentCoverSummary));
        RefreshCoverPreview();
        RefreshCanExport();
        RefreshStatusBar();
    }

    private async Task GenerateCoverLetteringAsync()
    {
        if (_project is null) return;
        var sourcePath = GetCurrentCoverImagePath();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return;

        var config = AppSettings.LoadFull();
        if (!HasValidAIConfig(config) || string.IsNullOrWhiteSpace(config.ModelImage))
        {
            if (ShowMessageAsync != null) await ShowMessageAsync("Settings", "Set API provider, key, and image model in Settings first.");
            return;
        }

        var title = _project.Metadata?.Title;
        if (string.IsNullOrWhiteSpace(title))
            title = _project.Name;
        if (string.IsNullOrWhiteSpace(title))
            title = "Untitled";

        var prompt =
            $"Add a title \"{title}\" suitable to the theme of this cover image. " +
            "Keep the original artwork, character, composition, and colors intact. " +
            "Place the title in the top safe area with readable cinematic typography. " +
            "Return one final composited image.";

        _jobQueue.Add("Generate cover lettering (AI)", out var jobId);
        _jobQueue.SetRunningStage(jobId, "Generate cover lettering (AI): composing title");
        try
        {
            var (img, imgError) = await AIClient.GenerateImageWithErrorAsync(config.Provider, config, prompt, "1024x1536", sourcePath);
            if (img == null || img.Length == 0)
            {
                _jobQueue.SetFailed(jobId, string.IsNullOrWhiteSpace(imgError) ? "No image response." : imgError);
                return;
            }

            var targetType = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
            var trim = _project.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine;
            var (finalBytes, postError) = CoverImagePostProcessor.NormalizeAndValidate(img, targetType, trim);
            if (finalBytes == null || finalBytes.Length == 0)
            {
                _jobQueue.SetFailed(jobId, string.IsNullOrWhiteSpace(postError) ? "Lettering post-process failed." : postError);
                return;
            }

            var dir = GetGeneratedImagesDirectory();
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "cover_lettered_" + Guid.NewGuid().ToString("N")[..8] + ".png");
            await File.WriteAllBytesAsync(path, finalBytes);

            _projectService.SnapshotForUndo();
            var volId = GetEffectiveCoverVolumeId();
            var cover = GetOrCreateCover(volId, targetType, createIfMissing: true);
            if (cover == null)
            {
                _jobQueue.SetFailed(jobId, "Could not find cover project.");
                return;
            }

            cover.ArtDrafts.Add(new CoverDraft
            {
                DraftId = Guid.NewGuid().ToString("N")[..12],
                CreatedAt = DateTime.UtcNow,
                Source = CoverDraftSource.Generated,
                ImagePath = path,
                PromptUsed = "[Lettering] " + prompt
            });

            _projectService.Update(_ => { });
            RaisePropertyChanged(nameof(Project));
            RaisePropertyChanged(nameof(CurrentCoverSummary));
            RefreshCoverPreview();
            RefreshCanExport();
            RefreshStatusBar();
            _jobQueue.SetCompleted(jobId);
        }
        catch (Exception ex)
        {
            _jobQueue.SetFailed(jobId, ex.Message);
        }
    }

    private async Task GenerateCoverAsync()
    {
        if (_project is null) return;
        var config = AppSettings.LoadFull();
        if (!HasValidAIConfig(config))
        {
            if (ShowMessageAsync != null) await ShowMessageAsync("Settings", "Set API key (OpenAI or Gemini) or Local base URL in Settings, then try again.");
            return;
        }
        var template = GetTemplateById("cover_art_prompt_v1");
        var coverTypeLabel = CoverTargetIndex switch { 0 => "Ebook front cover", 1 => "Paperback full wrap front panel", _ => "Hardcover full wrap front panel" };
        var stylePreset = _defaults.CoverStylePresets?.FirstOrDefault() ?? "professional cover art";
        var targetVolume = CoverVolume ?? SelectedVolume ?? _project.Volumes.FirstOrDefault();
        var summaryJson = targetVolume?.VolumeSummary != null ? JsonSerializer.Serialize(targetVolume.VolumeSummary) : "{}";
        var vars = new Dictionary<string, string>
        {
            ["TITLE"] = _project.Metadata?.Title ?? "Untitled",
            ["AUTHOR"] = _project.Metadata?.Author ?? "",
            ["GENRE"] = _project.GenrePreset ?? "",
            ["STYLE_PRESET"] = stylePreset,
            ["SUMMARY_JSON"] = summaryJson,
            ["NEGATIVE"] = _defaults.DefaultNegative ?? "",
            ["COVER_TYPE"] = coverTypeLabel
        };
        var prompt = template != null ? SubstituteVariables(template.TemplateText, vars) : $"Generate a one-line book cover illustration prompt for: {_project.Metadata?.Title ?? "this book"}. No text in image. Reply with only the prompt.";
        _jobQueue.Add("Generate cover (AI)", out var jobId);
        _jobQueue.SetRunningStage(jobId, "Generate cover (AI): preparing input");
        try
        {
            _jobQueue.SetRunningStage(jobId, "Generate cover (AI): summarizing first 3 chapters");
            var sceneSource = BuildCoverSceneSourceFromFirstChapters(targetVolume, 3);
            var summaryPrompt = BuildCoverSummaryPrompt(sceneSource, _project.Metadata?.Title ?? "Untitled", _project.GenrePreset ?? "");
            var (summaryResult, summaryError) = await AIClient.GenerateTextWithErrorAsync(config.Provider, config, summaryPrompt);
            if (string.IsNullOrWhiteSpace(summaryResult))
            {
                var msg = string.IsNullOrWhiteSpace(summaryError) ? "Summary stage failed. No response from provider." : summaryError;
                _jobQueue.SetFailed(jobId, msg);
                return;
            }

            _jobQueue.SetRunningStage(jobId, "Generate cover (AI): selecting best scene");
            var sceneSelectionPrompt = BuildCoverSceneSelectionPrompt(sceneSource, summaryResult.Trim(), _project.Metadata?.Title ?? "Untitled", _project.GenrePreset ?? "");
            var (sceneResult, sceneError) = await AIClient.GenerateTextWithErrorAsync(config.Provider, config, sceneSelectionPrompt);
            if (string.IsNullOrWhiteSpace(sceneResult))
            {
                var msg = string.IsNullOrWhiteSpace(sceneError) ? "Scene selection stage failed. No response from provider." : sceneError;
                _jobQueue.SetFailed(jobId, msg);
                return;
            }

            _jobQueue.SetRunningStage(jobId, "Generate cover (AI): building final prompt");
            var coverTypeForReference = (CoverTargetType)Math.Clamp(CoverTargetIndex, 0, 2);
            var previousDraft = FindPreviousVolumeCoverDraft(targetVolume, coverTypeForReference);
            var styleReference = BuildCoverStyleReferenceText(previousDraft);
            var coverPromptFromScene = BuildCoverPromptFromScenePrompt(prompt, sceneResult.Trim(), coverTypeLabel, styleReference);
            var (textResult, textError) = await AIClient.GenerateTextWithErrorAsync(config.Provider, config, coverPromptFromScene);
            if (string.IsNullOrEmpty(textResult))
            {
                var msg = string.IsNullOrWhiteSpace(textError) ? "Final prompt stage failed. No response from provider." : textError;
                _jobQueue.SetFailed(jobId, msg);
                return;
            }

            var imagePrompt = textResult.Trim();
            byte[]? imageBytes = null;
            if ((config.Provider == "OpenAI" || config.Provider == "Gemini") && !string.IsNullOrWhiteSpace(config.ModelImage))
            {
                _jobQueue.SetRunningStage(jobId, "Generate cover (AI): generating base image");
                // Single image call only; final required cover size is enforced locally.
                var referenceImagePath = previousDraft?.ImagePath;
                var (img, imgError) = await AIClient.GenerateImageWithErrorAsync(config.Provider, config, imagePrompt, "1024x1536", referenceImagePath);
                imageBytes = img;
                if (imageBytes == null && !string.IsNullOrWhiteSpace(imgError))
                    _jobQueue.SetFailed(jobId, imgError);
            }
            if (imageBytes != null && imageBytes.Length > 0)
            {
                _jobQueue.SetRunningStage(jobId, "Generate cover (AI): applying cover size/layout rules");
                var trim = _project.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine;
                var coverType = coverTypeForReference;
                var (finalBytes, postError) = CoverImagePostProcessor.NormalizeAndValidate(imageBytes, coverType, trim);
                if (finalBytes == null)
                {
                    var msg = string.IsNullOrWhiteSpace(postError)
                        ? "Generated image failed cover layout checks. Retry generation."
                        : postError;
                    _jobQueue.SetFailed(jobId, msg);
                    return;
                }

                var dir = GetGeneratedImagesDirectory();
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "cover_" + Guid.NewGuid().ToString("N")[..8] + ".png");
                await File.WriteAllBytesAsync(path, finalBytes);
                _projectService.SnapshotForUndo();
                var volId = GetEffectiveCoverVolumeId();
                var cover = GetOrCreateCover(volId, coverType, createIfMissing: true);
                if (cover != null)
                {
                    cover.ArtDrafts.Add(new CoverDraft
                    {
                        DraftId = Guid.NewGuid().ToString("N")[..12],
                        CreatedAt = DateTime.UtcNow,
                        Source = CoverDraftSource.Generated,
                        ImagePath = path,
                        PromptUsed = imagePrompt
                    });
                    _projectService.Update(_ => { });
                    RaisePropertyChanged(nameof(Project));
                    RaisePropertyChanged(nameof(CurrentCoverSummary));
                    RefreshCoverPreview();
                    RefreshCanExport();
                    RefreshStatusBar();
                }
                _jobQueue.SetCompleted(jobId);
                // No success popup; result is visible in cover preview and Jobs panel.
            }
            else
            {
                if (_jobQueue.Jobs.FirstOrDefault(j => j.Id == jobId)?.Status == Services.JobStatus.Failed)
                {
                    // Failure is visible in Jobs panel.
                }
                else
                {
                    _jobQueue.SetCompleted(jobId);
                    // No success popup for prompt-only draft.
                }
            }
        }
        catch (Exception ex)
        {
            _jobQueue.SetFailed(jobId, ex.Message);
            // Failure is visible in Jobs panel.
        }
    }

    private string GetGeneratedImagesDirectory()
    {
        var baseDir = _projectService.CurrentFilePath != null ? Path.GetDirectoryName(_projectService.CurrentFilePath) : null;
        if (string.IsNullOrEmpty(baseDir)) baseDir = AppInfo.AppDirectory;
        return Path.Combine(baseDir ?? AppInfo.AppDirectory, "Generated");
    }

    private async Task GenerateInteriorArtAsync()
    {
        if (_project is null) return;
        var config = AppSettings.LoadFull();
        if (!HasValidAIConfig(config))
        {
            if (ShowMessageAsync != null) await ShowMessageAsync("Settings", "Set API key (OpenAI or Gemini) or Local base URL in Settings, then try again.");
            return;
        }
        var stylePreset = _defaults.InteriorStylePresets?.FirstOrDefault() ?? "clean illustration";
        var negative = _defaults.DefaultNegative ?? "";
        string prompt;
        ImageScope scope;
        string scopeId;
        var selectedInteriorChapter = InteriorArtChapter != null && _project.Chapters.Contains(InteriorArtChapter)
            ? InteriorArtChapter
            : null;
        if (selectedInteriorChapter != null)
        {
            var template = GetTemplateById("interior_art_chapter_prompt_v1");
            var chapterBody = !string.IsNullOrWhiteSpace(selectedInteriorChapter.CleanText) ? selectedInteriorChapter.CleanText : selectedInteriorChapter.RawText;
            var chapterText = (chapterBody ?? "").Length > 2000 ? (chapterBody ?? "").Substring(0, 2000) + "..." : (chapterBody ?? "");
            var vars = new Dictionary<string, string>
            {
                ["CHAPTER_TITLE"] = selectedInteriorChapter.Title ?? "Chapter",
                ["GENRE"] = _project.GenrePreset ?? "",
                ["STYLE_PRESET"] = stylePreset,
                ["CHAPTER_TEXT_OR_SUMMARY"] = chapterText,
                ["NEGATIVE"] = negative,
                ["COLOR_MODE"] = "grayscale"
            };
            prompt = template != null ? SubstituteVariables(template.TemplateText, vars) : "One-line interior illustration prompt for chapter: " + (selectedInteriorChapter.Title ?? "Chapter") + ". Reply with only the prompt.";
            scope = ImageScope.Chapter;
            scopeId = selectedInteriorChapter.ChapterId;
        }
        else
        {
            var vol = SelectedVolume ?? _project.Volumes.FirstOrDefault();
            var template = GetTemplateById("interior_art_volume_prompt_v1");
            var summaryJson = vol?.VolumeSummary != null ? JsonSerializer.Serialize(vol.VolumeSummary) : "{}";
            var vars = new Dictionary<string, string>
            {
                ["VOLUME_NAME"] = vol?.Name ?? "Volume 1",
                ["GENRE"] = _project.GenrePreset ?? "",
                ["STYLE_PRESET"] = stylePreset,
                ["SUMMARY_JSON"] = summaryJson,
                ["NEGATIVE"] = negative,
                ["COLOR_MODE"] = "grayscale"
            };
            prompt = template != null ? SubstituteVariables(template.TemplateText, vars) : "One-line interior illustration prompt for volume. Reply with only the prompt.";
            scope = ImageScope.Volume;
            scopeId = vol?.VolumeId ?? "";
        }
        _jobQueue.Add("Generate interior art (AI)", out var jobId);
        _jobQueue.SetRunning(jobId);
        try
        {
            var (textResult, textError) = await AIClient.GenerateTextWithErrorAsync(config.Provider, config, prompt);
            if (string.IsNullOrEmpty(textResult))
            {
                var msg = string.IsNullOrWhiteSpace(textError) ? "No response from provider." : textError;
                _jobQueue.SetFailed(jobId, msg);
                return;
            }
            var imagePrompt = textResult.Trim();
            byte[]? imageBytes = null;
            if ((config.Provider == "OpenAI" || config.Provider == "Gemini") && !string.IsNullOrWhiteSpace(config.ModelImage))
            {
                var (img, imgError) = await AIClient.GenerateImageWithErrorAsync(config.Provider, config, imagePrompt);
                imageBytes = img;
                if (imageBytes == null && !string.IsNullOrWhiteSpace(imgError))
                    _jobQueue.SetFailed(jobId, imgError);
            }
            var imagePath = "";
            if (imageBytes != null && imageBytes.Length > 0)
            {
                var dir = GetGeneratedImagesDirectory();
                Directory.CreateDirectory(dir);
                imagePath = Path.Combine(dir, "interior_" + Guid.NewGuid().ToString("N")[..8] + ".png");
                await File.WriteAllBytesAsync(imagePath, imageBytes);
            }
            _projectService.SnapshotForUndo();
            _project!.Images.Add(new ImageAsset
            {
                ImageId = Guid.NewGuid().ToString("N")[..12],
                Scope = scope,
                ScopeId = scopeId,
                Placement = ImagePlacement.ChapterStart,
                ImagePath = imagePath,
                Status = ImageAssetStatus.Draft,
                PromptUsed = imagePrompt
            });
            _projectService.Update(_ => { });
            RaisePropertyChanged(nameof(Project));
            SyncInteriorImageItems();
            if (_jobQueue.Jobs.FirstOrDefault(j => j.Id == jobId)?.Status == Services.JobStatus.Failed)
            {
                // Failure is visible in Jobs panel.
            }
            else
            {
                _jobQueue.SetCompleted(jobId);
                // No success popup; result is visible in interior image list.
            }
        }
        catch (Exception ex)
        {
            _jobQueue.SetFailed(jobId, ex.Message);
            // Failure is visible in Jobs panel.
        }
    }

    private static bool HasValidAIConfig(AppSettingsDto c)
    {
        return c.Provider switch
        {
            "OpenAI" => !string.IsNullOrWhiteSpace(c.OpenAIApiKey),
            "Gemini" => !string.IsNullOrWhiteSpace(c.GeminiApiKey),
            "Local" => !string.IsNullOrWhiteSpace(c.LocalBaseUrl),
            _ => false
        };
    }

    private PromptTemplateDto? GetTemplateById(string id)
    {
        var template = _defaults.PromptTemplates?.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        if (template == null) return null;

        var settings = AppSettings.LoadFull();
        if (settings.PromptTemplateOverrides != null &&
            settings.PromptTemplateOverrides.TryGetValue(template.Id, out var overrideText) &&
            overrideText != null)
        {
            return new PromptTemplateDto
            {
                Id = template.Id,
                Name = template.Name,
                Description = template.Description,
                TemplateText = overrideText,
                Variables = template.Variables?.ToList() ?? new List<string>(),
                UserEditable = template.UserEditable,
                DefaultLocked = template.DefaultLocked
            };
        }

        return template;
    }

    private static string SubstituteVariables(string text, IReadOnlyDictionary<string, string> vars)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = text;
        foreach (var kv in vars)
            result = result.Replace("{" + kv.Key + "}", kv.Value ?? "");
        return result;
    }

    private async Task ExportAsync()
    {
        if (_project is null) return;
        if (string.IsNullOrWhiteSpace(ExportOutputFolder)) { if (ShowMessageAsync != null) await ShowMessageAsync("Export", "Set an output folder first."); return; }
        _jobQueue.Add("Export", out var jobId);
        _jobQueue.SetRunning(jobId);
        var messages = new List<string>();
        // #region agent log
        try { var logPath = @"d:\AI\AppProject\AmazonCreator\.cursor\debug.log"; var parent = Path.GetDirectoryName(logPath); if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent); File.AppendAllText(logPath, JsonSerializer.Serialize(new { id = "export_start", timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), location = "MainViewModel.ExportAsync", message = "Export started", data = new { exportEpub = ExportEpub, exportPrintPdf = ExportPrintPdf }, runId = "export", hypothesisId = "A" }) + "\n"); } catch { }
        // #endregion
        try
        {
            Directory.CreateDirectory(ExportOutputFolder);
            var safeName = string.Join("_", (_project.Name ?? "export").Split(Path.GetInvalidFileNameChars()));
            var fontName = _project.FormatProfiles?.Print?.FontName ?? "Times New Roman";
            var fontSizePt = _project.FormatProfiles?.Print?.FontSizePt ?? 12;
            var kindleIndent = _project.FormatProfiles?.Kindle?.FirstLineIndentInches ?? 0.2;

            if (ExportEpub)
            {
                var epubPath = Path.Combine(ExportOutputFolder, safeName + ".epub");
                ExportEpubService.Export(_project, epubPath, fontName, kindleIndent);
                // #region agent log
                try { var logPath = @"d:\AI\AppProject\AmazonCreator\.cursor\debug.log"; var parent = Path.GetDirectoryName(logPath); if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent); File.AppendAllText(logPath, JsonSerializer.Serialize(new { id = "epub_done", timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), location = "MainViewModel.ExportAsync", message = "EPUB export completed", data = new { path = epubPath, exists = File.Exists(epubPath) }, runId = "export", hypothesisId = "B" }) + "\n"); } catch { }
                // #endregion
                messages.Add("EPUB: " + epubPath);
            }
            if (ExportPrintPdf)
            {
                var pdfPath = Path.Combine(ExportOutputFolder, safeName + ".pdf");
                ExportPdfService.Export(_project, pdfPath, includeFrontMatter: true, includeBackMatter: true, includeToc: _project.FormatProfiles?.Kindle?.TocEnabled ?? true);
                // #region agent log
                try { var logPath = @"d:\AI\AppProject\AmazonCreator\.cursor\debug.log"; var parent = Path.GetDirectoryName(logPath); if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent); File.AppendAllText(logPath, JsonSerializer.Serialize(new { id = "pdf_done", timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), location = "MainViewModel.ExportAsync", message = "PDF export completed", data = new { path = pdfPath, exists = File.Exists(pdfPath) }, runId = "export", hypothesisId = "C" }) + "\n"); } catch { }
                // #endregion
                messages.Add("PDF: " + pdfPath);
            }
            if (ExportCoverJpg)
            {
                var cover = _project.Covers?.FirstOrDefault(c => c.TargetType == CoverTargetType.EbookFront && c.ArtDrafts.Count > 0);
                var draft = cover?.ArtDrafts?.LastOrDefault(d => !string.IsNullOrEmpty(d.ImagePath));
                if (draft != null && File.Exists(draft.ImagePath))
                {
                    var coverPath = Path.Combine(ExportOutputFolder, safeName + "_cover.jpg");
                    File.Copy(draft.ImagePath, coverPath, overwrite: true);
                    messages.Add("Cover: " + coverPath);
                }
                else
                    messages.Add("Cover: skipped (no uploaded image)");
            }
            if (ExportCoverPdf)
            {
                var cover = _project.Covers?.FirstOrDefault(c => c.TargetType == CoverTargetType.EbookFront && c.ArtDrafts.Count > 0);
                var draft = cover?.ArtDrafts?.LastOrDefault(d => !string.IsNullOrEmpty(d.ImagePath));
                if (draft != null && File.Exists(draft.ImagePath))
                {
                    var totalWords = _project.Chapters.Where(c => !c.Excluded).Sum(c => c.WordCount);
                    var estimatedPages = Math.Max(1, totalWords / 300);
                    var trimSize = _project.FormatProfiles?.Print?.TrimSize ?? TrimSize.SixByNine;
                    var coverPdfPath = Path.Combine(ExportOutputFolder, safeName + "_cover.pdf");
                    CoverPdfService.Export(draft.ImagePath, coverPdfPath, trimSize, estimatedPages);
                    messages.Add("Cover PDF: " + coverPdfPath);
                }
                else
                    messages.Add("Cover PDF: skipped (no uploaded image)");
            }

            var manifest = new { Project = _project.Name, ExportedAt = DateTime.UtcNow, ExportEpub, ExportCoverJpg, ExportCoverPdf, ExportPrintPdf, ExportPrintDocx };
            await File.WriteAllTextAsync(Path.Combine(ExportOutputFolder, "export_manifest.json"), System.Text.Json.JsonSerializer.Serialize(manifest, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            _jobQueue.SetCompleted(jobId);
            // No success popup; exported files are written to output folder and job is marked complete.
        }
        catch (Exception ex)
        {
            // #region agent log
            try { var logPath = @"d:\AI\AppProject\AmazonCreator\.cursor\debug.log"; var parent = Path.GetDirectoryName(logPath); if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent); File.AppendAllText(logPath, JsonSerializer.Serialize(new { id = "export_failed", timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), location = "MainViewModel.ExportAsync", message = "Export failed", data = new { error = ex.Message }, runId = "export", hypothesisId = "E" }) + "\n"); } catch { }
            // #endregion
            _jobQueue.SetFailed(jobId, ex.Message);
        }
    }

    private void RunPreflight()
    {
        if (_project is null) return;
        var existing = _project.Issues ?? new List<Issue>();
        var withoutPreflight = existing.Where(i => i.Category != IssueCategory.Preflight).ToList();
        var ignoredSignatures = BuildIgnoredIssueSignatures(existing);
        var preflightResults = ApplyIgnoredState(PreflightService.Run(_project), ignoredSignatures);
        _project.Issues = withoutPreflight.Concat(preflightResults).ToList();
        _projectService.Update(_ => { });
        EnsureIssueSelection();
        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(VisibleIssues));
        RaisePropertyChanged(nameof(WarningsCount));
        RaisePropertyChanged(nameof(SelectedIssueMessage));
        RaisePropertyChanged(nameof(SelectedIssueSeverity));
        RaisePropertyChanged(nameof(SelectedIssueWhere));
        RaisePropertyChanged(nameof(SelectedIssueFix));
        RaisePropertyChanged(nameof(SelectedIssueChapterTitle));
        RaisePropertyChanged(nameof(SelectedIssueTargetHint));
        RaisePropertyChanged(nameof(SelectedIssueChapterText));
        RaisePropertyChanged(nameof(HasSelectedIssue));
        SelectedTabIndex = 6;
    }

    private string BuildCoverSceneSourceFromFirstChapters(Volume? volume, int takeCount)
    {
        if (_project?.Chapters == null || _project.Chapters.Count == 0) return "";
        IEnumerable<Chapter> chapters;
        if (volume != null && volume.ChapterIds.Count > 0)
        {
            var map = _project.Chapters.ToDictionary(c => c.ChapterId, c => c);
            chapters = volume.ChapterIds
                .Take(Math.Max(1, takeCount))
                .Where(id => map.ContainsKey(id))
                .Select(id => map[id]);
        }
        else
        {
            chapters = _project.Chapters.OrderBy(c => c.Order).Take(Math.Max(1, takeCount));
        }

        var parts = new List<string>();
        var index = 1;
        foreach (var ch in chapters)
        {
            var body = !string.IsNullOrWhiteSpace(ch.CleanText) ? ch.CleanText : ch.RawText;
            body ??= "";
            if (body.Length > 3500) body = body[..3500];
            parts.Add($"Chapter {index}: {ch.Title}\n{body}");
            index++;
        }
        return string.Join("\n\n---\n\n", parts);
    }

    private static string BuildCoverSummaryPrompt(string chapterSource, string title, string genre)
    {
        return
            $"Summarize the first chapters for cover design planning.\n\n" +
            $"Book title: {title}\nGenre: {genre}\n\n" +
            "Input chapters:\n" + chapterSource + "\n\n" +
            "Return strict JSON only:\n" +
            "{\n" +
            "  \"summaryBullets\": [\"...\"],\n" +
            "  \"keyCharacters\": [\"...\"],\n" +
            "  \"visualMotifs\": [\"...\"]\n" +
            "}";
    }

    private static string BuildCoverSceneSelectionPrompt(string chapterSource, string summaryJson, string title, string genre)
    {
        return
            $"You are selecting a single best cover scene from the first chapters of a novel.\n\n" +
            $"Book title: {title}\nGenre: {genre}\n\n" +
            "Summary JSON:\n" + summaryJson + "\n\n" +
            "Input chapters:\n" + chapterSource + "\n\n" +
            "Task:\n" +
            "1) Choose ONE strongest scene for the cover.\n" +
            "2) Explain why this scene is best for marketable cover impact.\n" +
            "3) Provide scene details: main subject, setting, action, mood, supporting elements.\n\n" +
            "Return strict JSON only:\n" +
            "{\n" +
            "  \"chosenScene\": {\n" +
            "    \"name\": \"...\",\n" +
            "    \"whyBest\": \"...\",\n" +
            "    \"mainSubject\": \"...\",\n" +
            "    \"setting\": \"...\",\n" +
            "    \"action\": \"...\",\n" +
            "    \"mood\": [\"...\"],\n" +
            "    \"supportingElements\": [\"...\"]\n" +
            "  }\n" +
            "}";
    }

    private static string BuildCoverPromptFromScenePrompt(string baseTemplatePrompt, string chosenSceneJson, string coverTypeLabel, string styleReference)
    {
        return
            "You create final image-generation prompts for book covers.\n\n" +
            "Base cover requirements:\n" + baseTemplatePrompt + "\n\n" +
            "Chosen scene JSON:\n" + chosenSceneJson + "\n\n" +
            (string.IsNullOrWhiteSpace(styleReference) ? "" : "Style consistency reference:\n" + styleReference + "\n\n") +
            $"Target: {coverTypeLabel}\n" +
            "Layout requirements:\n" +
            "- Portrait composition for cover.\n" +
            "- Single clear focal point centered or slightly lower center.\n" +
            "- Keep top 30 percent relatively clean for title placement.\n" +
            "- Avoid collage, split panels, comic layout, or multiple scenes.\n" +
            "- If prior-volume cover reference is provided, treat style continuity as a HARD constraint.\n" +
            "- Keep the SAME protagonist identity: face structure, hairstyle, body build, outfit motifs, silhouette, and rendering technique.\n" +
            "- Keep the same palette/lens/lighting family; only change pose, camera angle, and scene action.\n" +
            "- Do not redesign or replace the main character.\n" +
            "- Cinematic lighting, strong depth, readable silhouette.\n" +
            "- No text, no letters, no logos, no watermark.\n\n" +
            "Return ONE final image prompt line only.";
    }

    private CoverDraft? FindPreviousVolumeCoverDraft(Volume? targetVolume, CoverTargetType coverType)
    {
        if (_project?.Covers == null || _project.Volumes == null || targetVolume == null) return null;
        var index = _project.Volumes.FindIndex(v => v.VolumeId == targetVolume.VolumeId);
        if (index <= 0) return null;
        for (var i = index - 1; i >= 0; i--)
        {
            var volId = _project.Volumes[i].VolumeId;
            var cover = _project.Covers.FirstOrDefault(c => c.TargetType == coverType && string.Equals(c.VolumeId ?? "", volId ?? "", StringComparison.Ordinal));
            var draft = cover?.ArtDrafts?.LastOrDefault(d => !string.IsNullOrWhiteSpace(d.ImagePath) && File.Exists(d.ImagePath));
            if (draft != null) return draft;
        }
        return null;
    }

    private static string BuildCoverStyleReferenceText(CoverDraft? previousDraft)
    {
        if (previousDraft == null) return "";
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(previousDraft.PromptUsed))
            parts.Add("Previous final prompt: " + previousDraft.PromptUsed);
        if (!string.IsNullOrWhiteSpace(previousDraft.ImagePath))
        {
            var imageHints = CoverImagePostProcessor.BuildStyleReferenceFromImage(previousDraft.ImagePath);
            if (!string.IsNullOrWhiteSpace(imageHints))
                parts.Add(imageHints);
        }
        return string.Join("\n", parts);
    }

    private void IgnoreIssue(Issue? issue)
    {
        if (_project is null || issue is null) return;
        issue.Ignored = true;
        _projectService.Update(_ => { });

        if (SelectedIssue?.IssueId == issue.IssueId)
        {
            var next = VisibleIssues.FirstOrDefault(i => i.IssueId != issue.IssueId);
            SelectedIssue = next;
        }

        RaisePropertyChanged(nameof(Project));
        RaisePropertyChanged(nameof(VisibleIssues));
        RefreshStatusBar();
        EnsureIssueSelection();
        RaisePropertyChanged(nameof(SelectedIssueMessage));
        RaisePropertyChanged(nameof(SelectedIssueSeverity));
        RaisePropertyChanged(nameof(SelectedIssueWhere));
        RaisePropertyChanged(nameof(SelectedIssueFix));
        RaisePropertyChanged(nameof(SelectedIssueChapterTitle));
        RaisePropertyChanged(nameof(SelectedIssueTargetHint));
        RaisePropertyChanged(nameof(SelectedIssueChapterText));
        RaisePropertyChanged(nameof(HasSelectedIssue));
        _ = PersistCurrentProjectAsync();
    }

    private static HashSet<string> BuildIgnoredIssueSignatures(IEnumerable<Issue> issues)
    {
        return issues
            .Where(i => i.Ignored)
            .Select(GetIssueSignature)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IReadOnlyList<Issue> ApplyIgnoredState(IReadOnlyList<Issue> freshIssues, HashSet<string> ignoredSignatures)
    {
        foreach (var issue in freshIssues)
            issue.Ignored = ignoredSignatures.Contains(GetIssueSignature(issue));
        return freshIssues;
    }

    private static string GetIssueSignature(Issue issue)
    {
        var coreMessage = issue.Message ?? "";
        var whereIndex = coreMessage.IndexOf(" Where:", StringComparison.Ordinal);
        if (whereIndex >= 0) coreMessage = coreMessage[..whereIndex];
        return $"{issue.Category}|{issue.Severity}|{issue.Location?.ChapterId}|{coreMessage}";
    }

    private void EnsureIssueSelection()
    {
        var visible = VisibleIssues;
        if (visible.Count == 0)
        {
            SelectedIssue = null;
            return;
        }

        var matched = !string.IsNullOrWhiteSpace(_selectedIssueId)
            ? visible.FirstOrDefault(i => i.IssueId == _selectedIssueId)
            : null;

        if (matched is not null)
        {
            if (!ReferenceEquals(SelectedIssue, matched))
                SelectedIssue = matched;
            else
                SyncIssueSelection();
        }
        else
        {
            SelectedIssue = visible[0];
        }
    }

    private void SyncIssueSelection()
    {
        // Keep Issues editor isolated from Chapters tab selection.
        // Changing issue focus must not move global chapter selection/cursor context.
    }

    private Chapter? GetSelectedIssueChapter()
    {
        var chapterId = SelectedIssue?.Location?.ChapterId;
        if (string.IsNullOrWhiteSpace(chapterId) || _project?.Chapters is null) return null;
        return _project.Chapters.FirstOrDefault(c => c.ChapterId == chapterId);
    }

    private static string ExtractIssueSection(string? message, string marker)
    {
        if (string.IsNullOrWhiteSpace(message)) return "";
        var idx = message.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0) return "";
        var start = idx + marker.Length;
        var nextWhere = message.IndexOf("Where:", start, StringComparison.Ordinal);
        var nextFix = message.IndexOf("Fix:", start, StringComparison.Ordinal);
        var endCandidates = new[] { nextWhere, nextFix }.Where(i => i >= 0).ToList();
        var end = endCandidates.Count > 0 ? endCandidates.Min() : message.Length;
        return message[start..end].Trim().TrimEnd('.');
    }

    private string BuildIssueTargetHint()
    {
        var where = SelectedIssueWhere;
        if (string.IsNullOrWhiteSpace(where))
            return "Target: no line/paragraph metadata for this issue.";

        var lineNumber = GetLineFromWhere(where);
        if (lineNumber.HasValue)
            return $"Target: line {lineNumber.Value} selected in editor.";

        var paragraphNumber = GetParagraphFromWhere(where);
        if (paragraphNumber.HasValue)
            return $"Target: paragraph {paragraphNumber.Value} selected in editor.";

        return "Target: chapter start selected in editor.";
    }

    private void LoadIssueEditorTextFromSelectedIssue()
    {
        _isLoadingIssueEditorText = true;
        _selectedIssueChapterText = GetSelectedIssueChapter()?.CleanText ?? "";
        RaisePropertyChanged(nameof(SelectedIssueChapterText));
        _isLoadingIssueEditorText = false;
    }

    private void InsertSceneSeparatorIntoIssueEditor()
    {
        if (!HasSelectedIssue) return;

        var text = SelectedIssueChapterText ?? "";
        var caret = Math.Clamp(IssueEditorCaretIndex, 0, text.Length);
        var marker = GetCurrentSceneBreakMarker();
        var insert = $"\n\n{marker}\n\n";

        SelectedIssueChapterText = text.Insert(caret, insert);
        IssueEditorCaretIndex = caret + insert.Length;
    }

    private string GetCurrentSceneBreakMarker()
    {
        var style = _project?.FormatProfiles?.Kindle?.SceneBreakStyle ?? SceneBreakStyle.AsterismsCentered;
        return style == SceneBreakStyle.DiamondOrnament ? "\u2666" : "* * *";
    }

    private static int? GetLineFromWhere(string where)
    {
        var lineMatch = Regex.Match(where, @"line\s+(\d+)", RegexOptions.IgnoreCase);
        return lineMatch.Success && int.TryParse(lineMatch.Groups[1].Value, out var line) ? line : null;
    }

    private static int? GetParagraphFromWhere(string where)
    {
        var paragraphMatch = Regex.Match(where, @"paragraph\s+(\d+)", RegexOptions.IgnoreCase);
        return paragraphMatch.Success && int.TryParse(paragraphMatch.Groups[1].Value, out var paragraph) ? paragraph : null;
    }

    private async Task BrowseExportFolderAsync()
    {
        var provider = GetStorageProvider?.Invoke();
        if (provider is null) return;
        var folder = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Export output folder", AllowMultiple = false });
        if (folder.Count > 0) { ExportOutputFolder = folder[0].Path.LocalPath; RaisePropertyChanged(nameof(ExportOutputFolder)); RefreshCanExport(); }
    }

    private void ScheduleIssueEditPersist()
    {
        _issueEditPersistCts?.Cancel();
        _issueEditPersistCts = new CancellationTokenSource();
        var token = _issueEditPersistCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(700, token);
                await PersistCurrentProjectAsync(token);
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    private async Task PersistCurrentProjectAsync(CancellationToken ct = default)
    {
        try
        {
            if (_projectService.CurrentFilePath is { Length: > 0 } path)
                await _projectService.SaveAsync(path, ct);
        }
        catch
        {
            // Keep editor responsive; persistence errors are non-fatal here.
        }
    }

    private async Task ShowSettingsAsync(int tabIndex = 0)
    {
        if (ShowSettingsDialogAsync is not null) await ShowSettingsDialogAsync(tabIndex);
    }

    private async Task ShowCreateProjectAsync()
    {
        if (ShowCreateProjectDialogAsync is null || _project is null) return;
        var result = await ShowCreateProjectDialogAsync();
        if (result is null) return;
        _project.Metadata ??= new BookMetadata();
        _project.Metadata.Title = result.Value.title;
        _project.Metadata.Author = result.Value.author;
        if (!string.IsNullOrWhiteSpace(result.Value.title))
            _project.Name = result.Value.title;
        _projectService.Update(_ => { });
        WindowTitle = _project.Name ?? AppInfo.ProductName;
        RaisePropertyChanged(nameof(Title));
        RaisePropertyChanged(nameof(Author));
        RaisePropertyChanged(nameof(ProjectName));
        RaisePropertyChanged(nameof(WindowTitle));
        RaisePropertyChanged(nameof(IsWelcomeState));
        RaisePropertyChanged(nameof(IsMainContentVisible));
        (OpenLatestCommand as IRelayCommand)?.NotifyCanExecuteChanged();

        // Auto-save to project folder next to exe: Projects\{BookTitle}\BookTitle.kdp.json
        var path = AppInfo.GetDefaultProjectPath(_project.Name ?? "Untitled");
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _projectService.SetFilePath(path);
            await _projectService.SaveAsync(path);
            _recentProjects.Add(path);
            RefreshRecentPaths();
        }
        catch (Exception)
        {
            if (ShowMessageAsync != null)
                await ShowMessageAsync("Save failed", "Could not auto-save project. Try Save As or check write permissions.");
        }
    }

    private async Task OpenLatestAsync()
    {
        var path = _recentProjects.Paths.FirstOrDefault();
        if (string.IsNullOrEmpty(path)) return;
        await LoadPathAsync(path);
        RaisePropertyChanged(nameof(IsWelcomeState));
    }

    private async Task ShowImportSettingsAsync()
    {
        if (ShowImportSettingsDialogAsync is not null) await ShowImportSettingsDialogAsync();
    }

    private async Task ShowDetectionRulesAsync()
    {
        if (ShowDetectionRulesDialogAsync is not null) await ShowDetectionRulesDialogAsync();
    }

    private async Task ShowTemplatesAsync()
    {
        if (ShowTemplatesDialogAsync is not null) await ShowTemplatesDialogAsync();
    }

    private async Task ImportChaptersAsync()
    {
        var provider = GetStorageProvider?.Invoke();
        if (provider is null || _project is null) return;
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Chapters (TXT, RTF, or Word)",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Text / RTF / Word") { Patterns = new[] { "*.txt", "*.rtf", "*.doc", "*.docx" } }
            }
        });
        if (files.Count == 0) return;
        var paths = files.Select(f => f.Path.LocalPath).ToList();
        var chapters = ChapterImportService.ImportFiles(paths);
        _projectService.SnapshotForUndo();
        var startOrder = _project.Chapters.Count;
        for (int i = 0; i < chapters.Count; i++)
        {
            chapters[i].Order = startOrder + i;
            _project.Chapters.Add(chapters[i]);
            _chapters.Add(chapters[i]);
        }
        // Auto-format for KDP after import. If LLM mode is enabled and configured, use LLM rule-based reformat with rule fallback.
        var settings = AppSettings.LoadFull();
        var useLlm = settings.UseLlmForKdpReformat && HasValidAIConfig(settings);
        if (useLlm)
            await ReformatWithLlmFallbackToRulesAsync(settings, _project.Chapters);
        else
            ReformatWithRules(settings, _project.Chapters);
        _projectService.Update(_ => { });
        SyncChaptersFromProject();
        SelectedTabIndex = 1;
        if (_project.Chapters.Count > 0)
            SelectedChapter = _project.Chapters[0];
        RaisePropertyChanged(nameof(SelectedChapterCleanText));
        RaisePropertyChanged(nameof(SelectedChapterFinalText));
        RaisePropertyChanged(nameof(Chapters));
        (ReformatForKdpCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        (GenerateVolumePlanCommand as IRelayCommand)?.NotifyCanExecuteChanged();
        RefreshCanExport();
        RefreshStatusBar();
    }

    private void New()
    {
        _projectService.New(_defaults);
        ApplyDefaultFormatFromSettings();
    }

    private void ApplyDefaultFormatFromSettings()
    {
        var p = _projectService.Current;
        if (p?.FormatProfiles == null) return;
        var s = AppSettings.LoadFull();
        if (p.FormatProfiles.Print != null)
        {
            p.FormatProfiles.Print.FontName = s.DefaultPrintFontName ?? "Times New Roman";
            p.FormatProfiles.Print.FontSizePt = s.DefaultPrintFontSizePt > 0 ? s.DefaultPrintFontSizePt : 12;
        }
        if (p.FormatProfiles.Kindle != null)
        {
            p.FormatProfiles.Kindle.FirstLineIndentInches = s.DefaultKindleFirstLineIndentInches > 0 ? s.DefaultKindleFirstLineIndentInches : 0.2;
            p.FormatProfiles.Kindle.SceneBreakStyle = (SceneBreakStyle)(s.DefaultSceneBreakStyleIndex >= 0 ? s.DefaultSceneBreakStyleIndex : 0);
        }
        RaisePropertyChanged(nameof(PrintFontName));
        RaisePropertyChanged(nameof(PrintFontSizePt));
        RaisePropertyChanged(nameof(PrintFontSizePtText));
        SyncChapterEditorFontFromFormat();
        RaisePropertyChanged(nameof(KindleFirstLineIndent));
        RaisePropertyChanged(nameof(SceneBreakStyleIndex));
    }

    /// <summary>Apply format-from-above: chapter editor preview uses same font/size as Settings → Format (print).</summary>
    private void SyncChapterEditorFontFromFormat()
    {
        var pt = _project?.FormatProfiles?.Print;
        if (pt != null)
        {
            ChapterEditorFontSize = Math.Clamp(pt.FontSizePt, 8, 72);
            ChapterEditorFontFamily = pt.FontName ?? "Times New Roman";
        }
    }

    private async Task OpenAsync()
    {
        var provider = GetStorageProvider?.Invoke();
        if (provider is null) return;
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Project",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("KDP Project") { Patterns = new[] { "*.kdp.json" } } }
        });
        if (files.Count == 0) return;
        var path = files[0].Path.LocalPath;
        await _projectService.LoadAsync(path);
        _projectService.SetFilePath(path);
        _recentProjects.Add(path);
        RefreshRecentPaths();
    }

    private async Task SaveAsync()
    {
        if (_projectService.CurrentFilePath is null) return;
        await _projectService.SaveAsync();
    }

    private async Task SaveAsAsync()
    {
        var provider = GetStorageProvider?.Invoke();
        if (provider is null) return;
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Project As",
            DefaultExtension = "kdp.json",
            FileTypeChoices = new[] { new FilePickerFileType("KDP Project") { Patterns = new[] { "*.kdp.json" } } }
        });
        if (file is null) return;
        var path = file.Path.LocalPath;
        await _projectService.SaveAsync(path);
        _projectService.SetFilePath(path);
        _recentProjects.Add(path);
        RefreshRecentPaths();
    }
}

/// <summary>Display item for a chapter in the selected volume (Volumes tab).</summary>
public sealed class VolumeChapterItem
{
    public string ChapterId { get; }
    public string Title { get; }
    public int WordCount { get; }
    public VolumeChapterItem(string chapterId, string title, int wordCount)
    {
        ChapterId = chapterId;
        Title = title;
        WordCount = wordCount;
    }
}

/// <summary>One option in "Section in volume" on Cover tab: Start of volume or a chapter in that volume.</summary>
public sealed class VolumeSectionOption
{
    public string Label { get; }
    public ImageScope Scope { get; }
    public string ScopeId { get; }
    public VolumeSectionOption(string label, ImageScope scope, string scopeId) { Label = label; Scope = scope; ScopeId = scopeId; }
    public override bool Equals(object? obj) => obj is VolumeSectionOption o && o.Scope == Scope && string.Equals(o.ScopeId, ScopeId, StringComparison.Ordinal);
    public override int GetHashCode() => HashCode.Combine(Scope, ScopeId);
}

/// <summary>Display item for interior art on Cover tab; assign to which volume and which section (start or chapter) in that volume.</summary>
public sealed class InteriorImageItem : ViewModelBase
{
    private readonly ImageAsset _asset;
    private readonly IList<Volume> _volumes;
    private readonly IList<Chapter> _chapters;
    private readonly Action _onChanged;

    public InteriorImageItem(ImageAsset asset, IList<Volume> volumes, IList<Chapter> chapters, Action onChanged)
    {
        _asset = asset;
        _volumes = volumes;
        _chapters = chapters;
        _onChanged = onChanged;
    }

    public string ImageId => _asset.ImageId;
    public string FileName => string.IsNullOrEmpty(_asset.ImagePath) ? "(no file)" : Path.GetFileName(_asset.ImagePath);
    public string StatusText => _asset.Status.ToString();

    private Volume? GetCurrentVolume()
    {
        if (_volumes.Count == 0) return null;
        if (_asset.Scope == ImageScope.Volume)
            return _volumes.FirstOrDefault(v => v.VolumeId == _asset.ScopeId) ?? _volumes[0];
        return _volumes.FirstOrDefault(v => v.ChapterIds != null && v.ChapterIds.Contains(_asset.ScopeId)) ?? _volumes[0];
    }

    /// <summary>Which volume this interior art is in. Change to set a different volume (starts as "Start of volume" for that volume).</summary>
    public Volume? ImageVolume
    {
        get => GetCurrentVolume();
        set
        {
            if (value == null) return;
            _asset.Scope = ImageScope.Volume;
            _asset.ScopeId = value.VolumeId;
            _onChanged();
            RaisePropertyChanged(nameof(ImageVolume));
            RaisePropertyChanged(nameof(SectionOptions));
            RaisePropertyChanged(nameof(SelectedSection));
            RaisePropertyChanged(nameof(ScopeDisplay));
        }
    }

    /// <summary>Where in the volume: Start of volume, or Chapter 1, Chapter 2, ... (chapters in the selected volume).</summary>
    public IList<VolumeSectionOption> SectionOptions
    {
        get
        {
            var vol = GetCurrentVolume();
            if (vol == null) return Array.Empty<VolumeSectionOption>();
            var list = new List<VolumeSectionOption> { new VolumeSectionOption("Start of volume", ImageScope.Volume, vol.VolumeId) };
            if (vol.ChapterIds != null)
                foreach (var chId in vol.ChapterIds)
                {
                    var ch = _chapters?.FirstOrDefault(c => c.ChapterId == chId);
                    list.Add(new VolumeSectionOption(ch != null ? (ch.Title ?? chId) : chId, ImageScope.Chapter, chId));
                }
            return list;
        }
    }

    public VolumeSectionOption? SelectedSection
    {
        get => SectionOptions.FirstOrDefault(o => o.Scope == _asset.Scope && o.ScopeId == _asset.ScopeId);
        set
        {
            if (value == null) return;
            _asset.Scope = value.Scope;
            _asset.ScopeId = value.ScopeId;
            _onChanged();
            RaisePropertyChanged(nameof(SelectedSection));
            RaisePropertyChanged(nameof(ScopeDisplay));
        }
    }

    public string ScopeDisplay
    {
        get
        {
            var vol = GetCurrentVolume();
            if (vol == null) return _asset.ScopeId ?? "—";
            if (_asset.Scope == ImageScope.Volume) return $"{vol.Name} (start)";
            var ch = _chapters?.FirstOrDefault(c => c.ChapterId == _asset.ScopeId);
            return ch != null ? $"{vol.Name} → {ch.Title}" : $"{vol.Name} → {_asset.ScopeId}";
        }
    }

    public IList<Volume> VolumeList => _volumes;
}



