using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RyotaQC.App.Enums;
using RyotaQC.App.Models;
using RyotaQC.App.Services;
using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace RyotaQC.App.ViewModels.Pages;

public sealed partial class SystemInformationPageViewModel : ObservableObject
{
    private readonly ISystemInfoService _systemInfoService;
    private readonly IExternalToolLauncher _launcher;
    private readonly INavigationService _navigationService;
    private readonly IAudioFeedbackService _audio;
    private readonly DispatcherTimer _clockTimer;

    [ObservableProperty]
    private bool isBusy;

    // Header
    [ObservableProperty]
    private string clockText = System.DateTime.Now.ToString("HH:mm");

    // Overview
    [ObservableProperty] private string osName = "-";
    [ObservableProperty] private string osVersion = "-";
    [ObservableProperty] private string systemModel = "-";
    [ObservableProperty] private string serialNumber = "-";
    [ObservableProperty] private string userName = "-";

    // CPU
    [ObservableProperty] private string cpuName = "-";
    [ObservableProperty] private string cpuClock = string.Empty;

    // RAM
    [ObservableProperty] private string ramInstalled = "-";
    [ObservableProperty] private string ramTechnology = "-";
    [ObservableProperty] private string ramSpeed = "-";
    [ObservableProperty] private string ramTotalSlots = "-";
    [ObservableProperty] private string ramOnboard = "-";

    // Memory card
    [ObservableProperty] private string ramSlotsFree = "-";
    [ObservableProperty] private string ramSlotsUsed = "-";

    // Storage / Display (legacy summary strings)
    [ObservableProperty] private string storageDetail = "-";
    [ObservableProperty] private string displayDetail = "-";

    // Structured storage
    public ObservableCollection<StorageDriveInfo> StorageDrives { get; } = new();

    public ObservableCollection<StorageDriveInfo> FilteredStorageDrives { get; } = new();

    // Structured display
    public ObservableCollection<DisplayAdapterInfo> DisplayAdapters { get; } = new();

    public ObservableCollection<DisplayAdapterInfo> FilteredDisplayAdapters { get; } = new();

    [ObservableProperty] private string displayGpuSummary = "-";
    [ObservableProperty] private string monitorResolutionText = "-";
    [ObservableProperty] private string monitorTier = "-";
    [ObservableProperty] private string monitorRefreshRate = "-";
    [ObservableProperty] private string monitorBitsPerPixel = "-";
    [ObservableProperty] private bool hasDisplayAdapters;

    // Live search state
    [ObservableProperty] private string searchQuery = string.Empty;
    [ObservableProperty] private bool hasSearchQuery;
    [ObservableProperty] private bool isSearchBarVisible = true;
    [ObservableProperty] private string searchResultSummary = string.Empty;
    [ObservableProperty] private bool hasNoSearchMatches;
    [ObservableProperty] private bool showOverviewCard = true;
    [ObservableProperty] private bool showCpuCard = true;
    [ObservableProperty] private bool showRamSummaryCard = true;
    [ObservableProperty] private bool showStorageCard = true;
    [ObservableProperty] private bool showDisplayCard = true;
    [ObservableProperty] private bool showOsCard = true;
    [ObservableProperty] private bool showMemoryCard = true;
    [ObservableProperty] private bool showProcessorRowCard = true;

    public event Action? SearchFocusRequested;

    public SystemInformationPageViewModel(
        ISystemInfoService systemInfoService,
        IExternalToolLauncher launcher,
        INavigationService navigationService,
        IAudioFeedbackService audio)
    {
        _systemInfoService = systemInfoService;
        _launcher = launcher;
        _navigationService = navigationService;
        _audio = audio;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        BackToHomeCommand = new RelayCommand(() =>
        {
            _audio.PlayExit();
            _navigationService.Navigate(AppPage.Dashboard);
        });
        OpenDiskManagementCommand = new RelayCommand(() => _launcher.LaunchById("disk_management"));
        OpenUserAccountsCommand = new RelayCommand(() => _launcher.LaunchById("user_accounts"));
        OpenSearchCommand = new RelayCommand(() =>
        {
            IsSearchBarVisible = true;
            SearchFocusRequested?.Invoke();
        });
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty);
        OpenSettingsCommand = new RelayCommand(() => _navigationService.Navigate(AppPage.Settings));

        _clockTimer = new DispatcherTimer { Interval = System.TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => ClockText = System.DateTime.Now.ToString("HH:mm");
        _clockTimer.Start();

        _ = RefreshAsync();
    }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IRelayCommand BackToHomeCommand { get; }

    public IRelayCommand OpenDiskManagementCommand { get; }

    public IRelayCommand OpenUserAccountsCommand { get; }

    public IRelayCommand OpenSearchCommand { get; }

    public IRelayCommand ClearSearchCommand { get; }

    public IRelayCommand OpenSettingsCommand { get; }

    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var data = await _systemInfoService.GetSystemInfoAsync();

            OsName = data.OsName;
            OsVersion = data.OsVersion;
            SystemModel = data.SystemModel;
            SerialNumber = data.BiosSerialNumber;
            UserName = data.UserName;

            CpuName = data.CpuName;
            CpuClock = data.CpuClock;

            RamInstalled = data.RamInstalled;
            RamTechnology = data.RamTechnology;
            RamSpeed = data.RamSpeed;
            RamTotalSlots = data.RamTotalSlots;
            RamSlotsFree = data.RamSlotsFree;
            RamSlotsUsed = data.RamSlotsUsed;
            RamOnboard = data.RamOnboard;

            StorageDetail = data.StorageDetail;
            DisplayDetail = data.DisplayDetail;

            // Structured storage
            StorageDrives.Clear();
            foreach (var drive in data.StorageDrives)
            {
                StorageDrives.Add(drive);
            }

            // Structured display
            DisplayAdapters.Clear();
            foreach (var adapter in data.DisplayAdapters)
            {
                DisplayAdapters.Add(adapter);
            }
            HasDisplayAdapters = DisplayAdapters.Count > 0;
            DisplayGpuSummary = string.IsNullOrWhiteSpace(data.DisplayGpuSummary) ? "-" : data.DisplayGpuSummary;

            var monitor = data.PrimaryMonitor;
            MonitorResolutionText = monitor?.ResolutionText ?? "-";
            MonitorTier = string.IsNullOrWhiteSpace(monitor?.Tier) ? "-" : monitor!.Tier;
            MonitorRefreshRate = monitor is { RefreshRate: > 0 } ? $"{monitor.RefreshRate} Hz" : "-";
            MonitorBitsPerPixel = monitor is { BitsPerPixel: > 0 } ? $"{monitor.BitsPerPixel} bit" : "-";

            ApplySearchFilter();
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchQueryChanged(string value)
    {
        ApplySearchFilter();
    }

    private void ApplySearchFilter()
    {
        var q = (SearchQuery ?? string.Empty).Trim();
        var hasQuery = !string.IsNullOrWhiteSpace(q);

        static bool Contains(string? source, string term) =>
            !string.IsNullOrWhiteSpace(source) && source.Contains(term, System.StringComparison.OrdinalIgnoreCase);

        FilteredStorageDrives.Clear();
        foreach (var drive in StorageDrives)
        {
            if (!hasQuery ||
                Contains(drive.Model, q) ||
                Contains(drive.FriendlyName, q) ||
                Contains(drive.MediaType, q) ||
                Contains(drive.Interface, q) ||
                Contains(drive.FormFactor, q) ||
                Contains(drive.SerialNumber, q) ||
                Contains(drive.SizeText, q) ||
                drive.Volumes.Any(v => Contains(v.DriveLetter, q) || Contains(v.Label, q) || Contains(v.FileSystem, q) || Contains(v.SizeText, q)))
            {
                FilteredStorageDrives.Add(drive);
            }
        }

        FilteredDisplayAdapters.Clear();
        foreach (var adapter in DisplayAdapters)
        {
            if (!hasQuery ||
                Contains(adapter.Name, q) ||
                Contains(adapter.AdapterType, q) ||
                Contains(adapter.VramText, q) ||
                Contains(adapter.CurrentResolution, q) ||
                Contains(adapter.DriverVersion, q))
            {
                FilteredDisplayAdapters.Add(adapter);
            }
        }

        if (!hasQuery)
        {
            HasSearchQuery = false;
            ShowOverviewCard = ShowCpuCard = ShowRamSummaryCard = ShowStorageCard =
                ShowDisplayCard = ShowOsCard = ShowMemoryCard = ShowProcessorRowCard = true;
            HasNoSearchMatches = false;
            SearchResultSummary = string.Empty;
            return;
        }

        HasSearchQuery = true;

        ShowOverviewCard = Contains("overview sistem model serial user windows os", q) ||
                           Contains(OsName, q) || Contains(OsVersion, q) ||
                           Contains(SystemModel, q) || Contains(SerialNumber, q) || Contains(UserName, q);

        var cpuHit = Contains("cpu processor core ghz", q) || Contains(CpuName, q) || Contains(CpuClock, q);
        ShowCpuCard = cpuHit;
        ShowProcessorRowCard = cpuHit;

        var ramHit = Contains("ram memory ddr mhz slot onboard", q) ||
                     Contains(RamInstalled, q) || Contains(RamTechnology, q) ||
                     Contains(RamSpeed, q) || Contains(RamOnboard, q) ||
                     Contains(RamSlotsUsed, q) || Contains(RamSlotsFree, q);
        ShowRamSummaryCard = ramHit;
        ShowMemoryCard = ramHit;

        ShowStorageCard = Contains("storage disk ssd hdd nvme sata volume drive", q) || FilteredStorageDrives.Count > 0;
        ShowDisplayCard = Contains("display monitor gpu vga vram layar resolusi refresh", q) ||
                          Contains(DisplayGpuSummary, q) || Contains(MonitorResolutionText, q) ||
                          Contains(MonitorTier, q) || FilteredDisplayAdapters.Count > 0;
        ShowOsCard = Contains("operating system windows os version", q) || Contains(OsName, q) || Contains(OsVersion, q);

        var matchCards = (ShowOverviewCard ? 1 : 0) + (ShowCpuCard ? 1 : 0) + (ShowRamSummaryCard ? 1 : 0) +
                         (ShowStorageCard ? 1 : 0) + (ShowDisplayCard ? 1 : 0) + (ShowOsCard ? 1 : 0);
        HasNoSearchMatches = matchCards == 0;
        SearchResultSummary = HasNoSearchMatches
            ? $"Tidak ada item cocok untuk \"{q}\""
            : $"Menampilkan {matchCards} bagian cocok ({FilteredStorageDrives.Count} disk, {FilteredDisplayAdapters.Count} GPU)";
    }
}
