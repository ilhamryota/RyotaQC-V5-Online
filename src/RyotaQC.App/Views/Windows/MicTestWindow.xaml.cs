using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using RyotaQC.App.Services;

namespace RyotaQC.App.Views.Windows;

public partial class MicTestWindow : Window
{
    private const int SampleRate = 16000;
    private const int BufferSizeBytes = 1600; // 50 ms at 16 kHz, 16-bit mono
    private const int BufferCount = 4;
    private const double MinValidSignalRatio = 0.015; // 1.5% peak PCM threshold (blocks dead/muted mic WAV)

    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint WhdrDone = 0x00000001;
    private const uint WhdrPrepared = 0x00000002;

    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _pollTimer;
    private readonly Stopwatch _stopwatch;
    private readonly MediaPlayer _player;

    private string _recordPath = string.Empty;
    private bool _isRecording;
    private bool _hasValidAudioSignal;
    private double _peakSignalRatio;

    private IntPtr _hWaveIn;
    private readonly List<(byte[] Buffer, GCHandle DataHandle, IntPtr HeaderPtr)> _waveBuffers = [];
    private MemoryStream? _pcmStream;

    public MicTestWindow()
    {
        InitializeComponent();
        _stopwatch = new Stopwatch();
        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _uiTimer.Tick += (_, _) => ElapsedText.Text = $"Elapsed: {_stopwatch.Elapsed:mm\\:ss}";

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        _pollTimer.Tick += PollWaveBuffers;

        _player = new MediaPlayer();
        UpdateButtons();
    }

    public bool Passed { get; private set; }

    private void StartRecording_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isRecording)
        {
            return;
        }

        if (waveInGetNumDevs() == 0)
        {
            StatusText.Text = "Tidak ada perangkat mikrofon terdeteksi di sistem Windows.";
            Passed = false;
            return;
        }

        try
        {
            _player.Stop();
            _player.Close();

            _recordPath = BuildRecordingPath();
            var folder = Path.GetDirectoryName(_recordPath);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);
            }
            if (File.Exists(_recordPath))
            {
                File.Delete(_recordPath);
            }

            _pcmStream?.Dispose();
            _pcmStream = new MemoryStream();
            _peakSignalRatio = 0;
            _hasValidAudioSignal = false;
            Passed = false;

            var format = new WaveFormatEx
            {
                wFormatTag = 1, // PCM
                nChannels = 1,
                nSamplesPerSec = SampleRate,
                wBitsPerSample = 16,
                nBlockAlign = 2,
                nAvgBytesPerSec = SampleRate * 2,
                cbSize = 0
            };

            var openRes = waveInOpen(out _hWaveIn, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            if (openRes != 0 || _hWaveIn == IntPtr.Zero)
            {
                StatusText.Text = $"Gagal membuka perangkat mikrofon (kode MMSYSERR {openRes}).";
                CleanupWaveIn();
                return;
            }

            var hdrSize = Marshal.SizeOf<WaveHdr>();
            for (var i = 0; i < BufferCount; i++)
            {
                var buffer = new byte[BufferSizeBytes];
                var dataHandle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                var hdrPtr = Marshal.AllocHGlobal(hdrSize);
                var hdr = new WaveHdr
                {
                    lpData = dataHandle.AddrOfPinnedObject(),
                    dwBufferLength = (uint)buffer.Length,
                    dwBytesRecorded = 0,
                    dwUser = IntPtr.Zero,
                    dwFlags = 0,
                    dwLoops = 0,
                    lpNext = IntPtr.Zero,
                    reserved = IntPtr.Zero
                };
                Marshal.StructureToPtr(hdr, hdrPtr, false);

                waveInPrepareHeader(_hWaveIn, hdrPtr, hdrSize);
                waveInAddBuffer(_hWaveIn, hdrPtr, hdrSize);
                _waveBuffers.Add((buffer, dataHandle, hdrPtr));
            }

            var startRes = waveInStart(_hWaveIn);
            if (startRes != 0)
            {
                StatusText.Text = $"Gagal memulai perekaman mikrofon (kode {startRes}).";
                CleanupWaveIn();
                return;
            }

            _isRecording = true;
            _stopwatch.Restart();
            _uiTimer.Start();
            _pollTimer.Start();
            VuProgressBar.Value = 0;
            PeakLevelText.Text = "Peak: 0% (Live: 0%)";
            StatusText.Text = "Recording berjalan... silakan bicara ke mikrofon & amati grafik VU Meter.";
            SavedFileText.Text = "File rekaman: (merekam PCM 16 kHz...)";
            UpdateButtons();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Gagal mulai recording: {ex.Message}";
            _isRecording = false;
            _stopwatch.Reset();
            _uiTimer.Stop();
            _pollTimer.Stop();
            CleanupWaveIn();
            UpdateButtons();
        }
    }

    private void PollWaveBuffers(object? sender, EventArgs e)
    {
        if (!_isRecording || _hWaveIn == IntPtr.Zero)
        {
            return;
        }

        DrainCompletedBuffers(requeue: true);
    }

    private void DrainCompletedBuffers(bool requeue)
    {
        var hdrSize = Marshal.SizeOf<WaveHdr>();
        double framePeak = 0;

        foreach (var (buffer, _, hdrPtr) in _waveBuffers)
        {
            var hdr = Marshal.PtrToStructure<WaveHdr>(hdrPtr);
            if ((hdr.dwFlags & WhdrDone) == 0)
            {
                continue;
            }

            var recorded = (int)Math.Min(hdr.dwBytesRecorded, (uint)buffer.Length);
            if (recorded >= 2)
            {
                _pcmStream?.Write(buffer, 0, recorded);

                for (var i = 0; i + 1 < recorded; i += 2)
                {
                    var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                    var ratio = Math.Abs(sample == short.MinValue ? 32767 : sample) / 32768d;
                    if (ratio > framePeak) framePeak = ratio;
                    if (ratio > _peakSignalRatio) _peakSignalRatio = ratio;
                }
            }

            if (requeue && _hWaveIn != IntPtr.Zero)
            {
                hdr.dwBytesRecorded = 0;
                hdr.dwFlags = WhdrPrepared;
                Marshal.StructureToPtr(hdr, hdrPtr, false);
                waveInAddBuffer(_hWaveIn, hdrPtr, hdrSize);
            }
        }

        var livePct = Math.Round(Math.Clamp(framePeak * 100d, 0, 100));
        var peakPct = Math.Round(Math.Clamp(_peakSignalRatio * 100d, 0, 100));
        VuProgressBar.Value = livePct;
        PeakLevelText.Text = $"Peak: {peakPct:0}% (Live: {livePct:0}%)";
    }

    private void StopRecording_OnClick(object sender, RoutedEventArgs e)
    {
        if (!_isRecording)
        {
            return;
        }

        StopAndFinalizeRecording();
    }

    private void StopAndFinalizeRecording()
    {
        _isRecording = false;
        _uiTimer.Stop();
        _pollTimer.Stop();
        _stopwatch.Stop();

        try
        {
            if (_hWaveIn != IntPtr.Zero)
            {
                waveInReset(_hWaveIn);
                DrainCompletedBuffers(requeue: false);
            }

            CleanupWaveIn();

            var pcmBytes = _pcmStream?.ToArray() ?? [];
            _pcmStream?.Dispose();
            _pcmStream = null;

            if (pcmBytes.Length > 0 && !string.IsNullOrWhiteSpace(_recordPath))
            {
                WriteWavFile(_recordPath, pcmBytes, SampleRate, 1, 16);
            }

            var fileExists = !string.IsNullOrWhiteSpace(_recordPath) && File.Exists(_recordPath);
            var peakPct = Math.Round(_peakSignalRatio * 100d, 1);
            _hasValidAudioSignal = fileExists && pcmBytes.Length >= SampleRate / 4 && _peakSignalRatio >= MinValidSignalRatio;
            Passed = _hasValidAudioSignal;

            VuProgressBar.Value = Math.Clamp(peakPct, 0, 100);
            PeakLevelText.Text = $"Peak: {peakPct:0.#}%";

            if (!fileExists || pcmBytes.Length == 0)
            {
                StatusText.Text = "Recording gagal menyimpan data suara dari mikrofon.";
                SavedFileText.Text = "File rekaman: -";
            }
            else if (!_hasValidAudioSignal)
            {
                StatusText.Text =
                    $"Sinyal suara sangat lemah / sunyi (Peak {peakPct:0.#}% < {MinValidSignalRatio * 100:0.#}%). " +
                    "Mic terindikasi mute atau tidak menangkap suara. Klik Play untuk cek manual.";
                SavedFileText.Text = $"File rekaman: {_recordPath}";
            }
            else
            {
                StatusText.Text =
                    $"Suara mikrofon terdeteksi baik (Peak {peakPct:0.#}%). Klik Play Recording untuk memverifikasi kejelasan audio.";
                SavedFileText.Text = $"File rekaman: {_recordPath}";
            }
        }
        catch (Exception ex)
        {
            CleanupWaveIn();
            StatusText.Text = $"Gagal stop recording: {ex.Message}";
        }
        finally
        {
            UpdateButtons();
        }
    }

    private void PlayRecording_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_recordPath) || !File.Exists(_recordPath))
        {
            StatusText.Text = "File rekaman belum ada.";
            return;
        }

        try
        {
            _player.Stop();
            _player.Open(new Uri(_recordPath, UriKind.Absolute));
            _player.Play();
            if (_hasValidAudioSignal)
            {
                Passed = true;
                StatusText.Text = "Memutar hasil recording mic (sinyal valid terdeteksi).";
            }
            else
            {
                StatusText.Text = "Memutar hasil recording (Peak sunyi — jika suara terdengar jelas, klik 'Tandai OK').";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Gagal play recording: {ex.Message}";
        }
    }

    private void MarkPass_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isRecording)
        {
            StopAndFinalizeRecording();
        }

        Passed = true;
        Close();
    }

    private void OpenFolder_OnClick(object sender, RoutedEventArgs e)
    {
        var folder = WorkspacePathService.GetWritableTempFolder();
        if (File.Exists(_recordPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{_recordPath}\"",
                UseShellExecute = true
            });
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = folder,
            UseShellExecute = true
        });
    }

    private void Close_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _uiTimer.Stop();
        _pollTimer.Stop();
        _stopwatch.Stop();
        _player.Stop();
        _player.Close();

        if (_isRecording)
        {
            _isRecording = false;
            try
            {
                if (_hWaveIn != IntPtr.Zero)
                {
                    waveInReset(_hWaveIn);
                    DrainCompletedBuffers(requeue: false);
                }
            }
            catch
            {
            }
        }

        CleanupWaveIn();
        _pcmStream?.Dispose();
        _pcmStream = null;
        base.OnClosing(e);
    }

    private void CleanupWaveIn()
    {
        var hdrSize = Marshal.SizeOf<WaveHdr>();
        foreach (var (_, dataHandle, hdrPtr) in _waveBuffers)
        {
            try
            {
                if (_hWaveIn != IntPtr.Zero && hdrPtr != IntPtr.Zero)
                {
                    waveInUnprepareHeader(_hWaveIn, hdrPtr, hdrSize);
                }
            }
            catch
            {
            }

            if (hdrPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(hdrPtr);
            }

            if (dataHandle.IsAllocated)
            {
                dataHandle.Free();
            }
        }

        _waveBuffers.Clear();

        if (_hWaveIn != IntPtr.Zero)
        {
            try
            {
                waveInClose(_hWaveIn);
            }
            catch
            {
            }

            _hWaveIn = IntPtr.Zero;
        }
    }

    private void UpdateButtons()
    {
        StartButton.IsEnabled = !_isRecording;
        StopButton.IsEnabled = _isRecording;
        PlayButton.IsEnabled = !_isRecording && !string.IsNullOrWhiteSpace(_recordPath) && File.Exists(_recordPath);
    }

    private static string BuildRecordingPath()
    {
        var folder = WorkspacePathService.GetWritableTempFolder();
        return Path.Combine(folder, $"MicTest_{DateTime.Now:yyyyMMdd_HHmmss}.wav");
    }

    private static void WriteWavFile(string path, byte[] pcmData, int sampleRate, short channels, short bitsPerSample)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);

        var byteRate = sampleRate * channels * (bitsPerSample / 8);
        var blockAlign = (short)(channels * (bitsPerSample / 8));

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcmData.Length);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // AudioFormat = PCM
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write(blockAlign);
        bw.Write(bitsPerSample);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(pcmData.Length);
        bw.Write(pcmData);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr hWaveIn, uint uDeviceID, ref WaveFormatEx lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr hWaveIn);

    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr hWaveIn);

    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr hWaveIn);
}
