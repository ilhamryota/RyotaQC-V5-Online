using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FlashCap;
using RyotaQC.App.Services;

namespace RyotaQC.App.Views.Windows;

public partial class CameraTestWindow : Window
{
    private CaptureDevice? _captureDevice;
    private List<CaptureDeviceDescriptor> _descriptors = [];
    private int _frameBusy;
    private int _framesReceived;
    private bool _isMirrored;
    private bool _isClosing;
    private bool _suppressSelectionChange;

    public CameraTestWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAndStartAsync();
    }

    public CameraTestResult TestResult { get; private set; } = new(null, string.Empty);

    private async Task LoadAndStartAsync()
    {
        await StopCaptureAsync();

        _suppressSelectionChange = true;
        try
        {
            var devices = new CaptureDevices();
            _descriptors = devices.EnumerateDescriptors()
                .Where(d => d.Characteristics.Any(c => c.PixelFormat != PixelFormats.Unknown))
                .ToList();

            CameraSelector.Items.Clear();
            foreach (var d in _descriptors)
            {
                CameraSelector.Items.Add(d.Name);
            }

            if (_descriptors.Count == 0)
            {
                ResolutionBadgeText.Text = "0 kamera";
                FallbackOverlay.Visibility = Visibility.Visible;
                StatusMessageText.Text =
                    "Tidak ada perangkat kamera terdeteksi atau kamera sedang digunakan aplikasi lain.\n" +
                    "Coba klik Refresh Kamera atau gunakan tombol Buka Windows Camera.";
                LiveStatusText.Text = "Kamera tidak terdeteksi.";
                return;
            }

            var preferredIdx = _descriptors.FindIndex(d =>
                !d.Name.Contains("OBS", StringComparison.OrdinalIgnoreCase) &&
                !d.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
            CameraSelector.SelectedIndex = preferredIdx >= 0 ? preferredIdx : 0;
        }
        catch (Exception ex)
        {
            FallbackOverlay.Visibility = Visibility.Visible;
            StatusMessageText.Text = $"Gagal membaca daftar kamera: {ex.Message}";
            return;
        }
        finally
        {
            _suppressSelectionChange = false;
        }

        if (CameraSelector.SelectedIndex >= 0 && CameraSelector.SelectedIndex < _descriptors.Count)
        {
            await StartCaptureAsync(_descriptors[CameraSelector.SelectedIndex]);
        }
    }

    private async Task StartCaptureAsync(CaptureDeviceDescriptor descriptor)
    {
        await StopCaptureAsync();
        if (_isClosing) return;

        _framesReceived = 0;
        FallbackOverlay.Visibility = Visibility.Visible;
        StatusMessageText.Text = $"Membuka {descriptor.Name}...";

        try
        {
            var chosen = SelectBestCharacteristics(descriptor);
            if (chosen is null)
            {
                StatusMessageText.Text = $"Format video {descriptor.Name} tidak didukung.";
                return;
            }

            ResolutionBadgeText.Text = $"{chosen.Width}x{chosen.Height} ({chosen.PixelFormat})";

            var device = await descriptor.OpenAsync(
                chosen,
                bufferScope =>
                {
                    if (_isClosing) return;
                    if (Interlocked.Exchange(ref _frameBusy, 1) == 1)
                    {
                        return;
                    }

                    try
                    {
                        var bytes = bufferScope.Buffer.ExtractImage();
                        if (bytes is null || bytes.Length == 0) return;

                        Dispatcher.BeginInvoke(() =>
                        {
                            try
                            {
                                if (_isClosing) return;
                                using var ms = new MemoryStream(bytes);
                                var bmp = new BitmapImage();
                                bmp.BeginInit();
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.StreamSource = ms;
                                bmp.EndInit();
                                bmp.Freeze();

                                CameraPreview.Source = bmp;
                                _framesReceived++;
                                if (_framesReceived == 1)
                                {
                                    FallbackOverlay.Visibility = Visibility.Collapsed;
                                    LiveStatusText.Text = $"Kamera aktif: {descriptor.Name}";
                                }
                            }
                            catch
                            {
                                // Ignore corrupted single frame.
                            }
                            finally
                            {
                                Interlocked.Exchange(ref _frameBusy, 0);
                            }
                        });
                    }
                    catch
                    {
                        Interlocked.Exchange(ref _frameBusy, 0);
                    }
                });

            if (_isClosing)
            {
                device.Dispose();
                return;
            }

            _captureDevice = device;
            await _captureDevice.StartAsync();
        }
        catch (Exception ex)
        {
            FallbackOverlay.Visibility = Visibility.Visible;
            StatusMessageText.Text = $"Kamera gagal dimulai: {ex.Message}\nCoba klik Buka Windows Camera.";
            LiveStatusText.Text = "Pratinjau kamera gagal dimulai.";
        }
    }

    private static VideoCharacteristics? SelectBestCharacteristics(CaptureDeviceDescriptor descriptor)
    {
        var supported = descriptor.Characteristics
            .Where(c => c.PixelFormat != PixelFormats.Unknown && c.Width > 0 && c.Height > 0)
            .ToList();
        if (supported.Count == 0)
        {
            return null;
        }

        // Prefer standard 720p or VGA MJPEG/JPEG first so preview stays crisp and responsive.
        return supported
            .OrderByDescending(c => c.Width is >= 640 and <= 1280 ? 2 : (c.Width <= 1920 ? 1 : 0))
            .ThenByDescending(c => c.PixelFormat == PixelFormats.JPEG ? 2 : 1)
            .ThenByDescending(c => c.Width * c.Height)
            .FirstOrDefault();
    }

    private async Task StopCaptureAsync()
    {
        var dev = _captureDevice;
        _captureDevice = null;
        if (dev is not null)
        {
            try
            {
                await dev.StopAsync();
            }
            catch
            {
            }

            try
            {
                dev.Dispose();
            }
            catch
            {
            }
        }

        CameraPreview.Source = null;
    }

    private async void CameraSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionChange || _isClosing) return;
        var idx = CameraSelector.SelectedIndex;
        if (idx >= 0 && idx < _descriptors.Count)
        {
            await StartCaptureAsync(_descriptors[idx]);
        }
    }

    private async void RefreshCameras_OnClick(object sender, RoutedEventArgs e)
    {
        await LoadAndStartAsync();
    }

    private void ToggleMirror_OnClick(object sender, RoutedEventArgs e)
    {
        _isMirrored = !_isMirrored;
        PreviewScaleTransform.ScaleX = _isMirrored ? -1 : 1;
        MirrorBtn.Content = _isMirrored ? "Mirror: ON" : "Mirror: OFF";
    }

    private void OpenWindowsCamera_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "microsoft.windows.camera:",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessageText.Text = $"Tidak bisa membuka Windows Camera: {ex.Message}";
        }
    }

    private void Pass_OnClick(object sender, RoutedEventArgs e)
    {
        var devName = CameraSelector.SelectedItem?.ToString() ?? "Webcam";
        var note = string.IsNullOrWhiteSpace(NotesBox.Text) ? $"{devName} OK" : NotesBox.Text.Trim();
        TestResult = new CameraTestResult(true, note);
        Close();
    }

    private void Fail_OnClick(object sender, RoutedEventArgs e)
    {
        var note = string.IsNullOrWhiteSpace(NotesBox.Text) ? "Kamera bermasalah / tidak tampil" : NotesBox.Text.Trim();
        TestResult = new CameraTestResult(false, note);
        Close();
    }

    private void Close_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void Window_OnClosing(object? sender, CancelEventArgs e)
    {
        _isClosing = true;
        await StopCaptureAsync();
    }
}
