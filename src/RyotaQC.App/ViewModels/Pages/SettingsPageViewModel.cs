using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RyotaQC.App.Enums;
using RyotaQC.App.Services;
using RyotaQC.App.Views.Windows;

namespace RyotaQC.App.ViewModels.Pages;

public sealed partial class SettingsPageViewModel : ObservableObject
{
    private readonly IAppSettingsService _settingsService;
    private readonly IStartupRegistrationService _startupRegistrationService;
    private readonly INavigationService _navigationService;
    private readonly IUiFeedbackService _feedbackService;
    private readonly IAppUpdateService _updateService;
    private readonly IAudioFeedbackService _audio;
    private bool _syncingMute;

    public SettingsPageViewModel(
        IAppSettingsService settingsService,
        IStartupRegistrationService startupRegistrationService,
        INavigationService navigationService,
        IUiFeedbackService feedbackService,
        IAppUpdateService updateService,
        IAudioFeedbackService audio)
    {
        _settingsService = settingsService;
        _startupRegistrationService = startupRegistrationService;
        _navigationService = navigationService;
        _feedbackService = feedbackService;
        _updateService = updateService;
        _audio = audio;

        AppTitle = "RyotaQC V5 EsteraOne";
        Version = "v" + _updateService.GetCurrentVersion().ToString(3);
        IsPortableMode = WorkspacePathService.IsPortable;
        EditionModeLabel = IsPortableMode ? "Portable USB" : "Installer x64";
        UpdateButtonText = IsPortableMode ? "Cek Update Portable" : "Cek Update Sekarang";
        Copyright = "Copyright © 2026 RyotaQC · EsteraOne Engineering. All rights reserved.";
        Description = "Aplikasi Quality Control desktop untuk diagnosa hardware laptop secara menyeluruh, pengujian komponen real-time, laporan PDF, serta sinkronisasi kanban dan antrean unit langsung ke EsteraOne ERP.";

        launchOnStartup = !IsPortableMode && settingsService.Current.LaunchOnStartup;
        muteUiSfx = _audio.IsMovementMuted;
        _audio.MuteChanged += muted => Application.Current?.Dispatcher.Invoke(() =>
        {
            _syncingMute = true;
            try
            {
                MuteUiSfx = muted;
            }
            finally
            {
                _syncingMute = false;
            }
        });

        UpdateStatusText = "Belum diperiksa.";

        BackToHomeCommand = new RelayCommand(() =>
        {
            _audio.PlayExit();
            _navigationService.Navigate(AppPage.Dashboard);
        });
        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync);
        OpenAuthorCommand = new RelayCommand(() => OpenExternalUrl("https://www.instagram.com/ilhamryota23/"));
        OpenContributorCommand = new RelayCommand(() => OpenExternalUrl("https://github.com/jiekam"));
        OpenRepositoryCommand = new RelayCommand(() => OpenExternalUrl("https://github.com/ilhamryota/RyotaQC-V5-Online"));
    }

    public string AppTitle { get; }

    public string Version { get; }

    public bool IsPortableMode { get; }

    public bool IsStartupEditable => !IsPortableMode;

    public string EditionModeLabel { get; }

    public string UpdateButtonText { get; }

    public string Description { get; }

    public string Copyright { get; }

    public string AuthorName => "IlhamRyota";

    public string AuthorRole => "Project Lead · System & ERP Integration";

    public string ContributorName => "Aji Eka";

    public string ContributorRole => "Portable USB Edition, Updater & Uninstaller";

    public string ContributorGitHubLabel => "github.com/jiekam";

    public IRelayCommand BackToHomeCommand { get; }

    public IAsyncRelayCommand CheckForUpdatesAsyncCommand => CheckForUpdatesCommand;

    public IAsyncRelayCommand CheckForUpdatesCommand { get; }

    public IRelayCommand OpenAuthorCommand { get; }

    public IRelayCommand OpenContributorCommand { get; }

    public IRelayCommand OpenRepositoryCommand { get; }

    [ObservableProperty]
    private bool launchOnStartup;

    [ObservableProperty]
    private bool muteUiSfx;

    [ObservableProperty]
    private string updateStatusText;

    [ObservableProperty]
    private bool isCheckingUpdate;

    partial void OnLaunchOnStartupChanged(bool value)
    {
        if (IsPortableMode)
        {
            launchOnStartup = false;
            return;
        }

        _settingsService.Current.LaunchOnStartup = value;

        if (_settingsService.Save(_settingsService.Current, out var error))
        {
            if (value)
            {
                _startupRegistrationService.EnsureStartupEnabled();
            }
            else
            {
                _startupRegistrationService.DisableStartup();
            }

            return;
        }

        launchOnStartup = !value;
        _feedbackService.ShowToast(string.IsNullOrWhiteSpace(error)
            ? "Gagal menyimpan pengaturan startup."
            : $"Gagal menyimpan pengaturan startup: {error}", false);
    }

    partial void OnMuteUiSfxChanged(bool value)
    {
        if (_syncingMute)
        {
            return;
        }

        _audio.IsMovementMuted = value;
    }

    private void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _feedbackService.ShowToast("Gagal membuka tautan: " + ex.Message, false);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (IsCheckingUpdate)
        {
            return;
        }

        IsCheckingUpdate = true;
        UpdateStatusText = "Memeriksa rilis terbaru...";

        try
        {
            var update = await _updateService.CheckForUpdateAsync();
            if (update is null)
            {
                UpdateStatusText = "Tidak dapat menghubungi server update. Coba lagi nanti.";
                _feedbackService.ShowToast("Gagal memeriksa update.", false);
                return;
            }

            var current = _updateService.GetCurrentVersion();
            if (!update.IsNewerThan(current))
            {
                UpdateStatusText = $"Anda sudah menggunakan versi terbaru (v{current.ToString(3)}).";
                _feedbackService.ShowToast("RyotaQC sudah versi terbaru.", true);
                return;
            }

            UpdateStatusText = $"Update tersedia: {update.FormattedVersion}";
            var existing = Application.Current.Windows.OfType<UpdateWindow>().FirstOrDefault();
            if (existing is not null)
            {
                existing.Activate();
                return;
            }

            var window = new UpdateWindow(_updateService, update, current)
            {
                Owner = Application.Current.MainWindow
            };
            window.Show();
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }
}
