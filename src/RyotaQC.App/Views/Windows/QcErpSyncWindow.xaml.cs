using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using RyotaQC.App.Models;
using RyotaQC.App.Services;

namespace RyotaQC.App.Views.Windows;

/// <summary>
/// "Hubungkan ke ERP" popup, shown every time the Quality Control menu is
/// opened.
///
/// Two exclusive ways to bind the QC session to a Kanban unit:
///   - Via No PO       : enter a PO, then pick one of its unit codes.
///   - Via Kode Unit   : search a unit code directly (PO is filled in when the
///                       unit happens to belong to one).
///
/// Only ONE mode is shown at a time, and the unit picker is a compact combo box
/// (the old version used a 210px-tall list that swallowed the whole dialog).
///
/// "Tanpa ERP" keeps working exactly as before: QC is usable without a link.
/// </summary>
public partial class QcErpSyncWindow : Window
{
    private readonly IErpSyncService _erpSync;
    private readonly QcErpConnection _current;
    private readonly ObservableCollection<PoUnitItem> _poUnits = new();
    private readonly ObservableCollection<PoUnitItem> _queueUnits = new();
    private readonly ObservableCollection<TesterInfo> _testers = new();

    private PoUnitItem? _selectedUnit;
    private string _selectedPoNumberFromLookup = string.Empty;
    private string _selectedMode = "po";
    private bool _changingExisting;

    /// <summary>Result handed back to the caller.</summary>
    public QcErpConnection Result { get; private set; } = QcErpConnection.None;

    public QcErpSyncWindow(IErpSyncService erpSync, QcErpConnection? current = null)
    {
        _erpSync = erpSync;
        _current = current ?? QcErpConnection.None;

        InitializeComponent();

        // Keep the tall modal inside the usable desktop area on smaller
        // laptop screens; the inner ScrollViewer handles the overflow.
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 24);

        PoUnitCombo.ItemsSource = _poUnits;
        PoUnitCombo.SelectionChanged += PoUnitCombo_SelectionChanged;

        QueueUnitList.ItemsSource = _queueUnits;

        TesterCombo.ItemsSource = _testers;
        TesterCombo.SelectionChanged += (_, _) => UpdateConnectButton();

        Services.Sfx.Action();
        _ = LoadTestersAsync();
        ShowCurrentConnection();
        UpdateConnectButton();
    }

    // =====================================================================
    // Initial state
    // =====================================================================

    private void ShowCurrentConnection()
    {
        _changingExisting = false;

        if (!_current.Connected || _current.Unit is null)
        {
            ConnectedPanel.Visibility = Visibility.Collapsed;
            ModeSelector.Visibility = Visibility.Visible;
            return;
        }

        ConnectedText.Text = _current.BadgeText.Replace("  ·  ", " · ");
        ConnectedPanel.Visibility = Visibility.Visible;

        // The unit is already linked: hide the picker until the user asks to
        // change it. That keeps "enter QC" a one-click step for repeat users.
        ModeSelector.Visibility = Visibility.Collapsed;
        PoPanel.Visibility = Visibility.Collapsed;
        UnitPanel.Visibility = Visibility.Collapsed;
        SnPanel.Visibility = Visibility.Collapsed;
        QueuePanel.Visibility = Visibility.Collapsed;
        ConnectButton.Visibility = Visibility.Collapsed;
        FooterStatusText.Text = "Klik Lanjutkan untuk memakai unit ini, atau Ganti untuk memilih unit lain.";
    }

    private async Task LoadTestersAsync()
    {
        try
        {
            var result = await _erpSync.GetTestersAsync();
            if (result is { Success: true } && result.Data.Count > 0)
            {
                _testers.Clear();
                foreach (var t in result.Data)
                {
                    _testers.Add(t);
                }

                // Restore the previous tester when re-entering the menu. When
                // there is no previous tester, the user must pick one (tester
                // is mandatory before connecting to ERP).
                if (_current.Tester is not null)
                {
                    var match = _testers.FirstOrDefault(t => t.Id == _current.Tester.Id)
                                ?? _testers.FirstOrDefault(t => string.Equals(
                                    t.Name,
                                    _current.Tester.Name,
                                    StringComparison.OrdinalIgnoreCase));
                    if (match is not null)
                    {
                        TesterCombo.SelectedItem = match;
                    }
                }

                UpdateConnectButton();
            }
        }
        catch
        {
            // Tester list is loaded from the hub; on failure the user can
            // still register a new tester or continue without ERP.
        }
    }

    // QC-TESTER-REALTIME (20261109): muat ulang daftar tester tepat saat dropdown
    // dibuka, supaya penambahan/penghapusan tester di Kanban ERP langsung tampil
    // tanpa perlu menutup jendela "Hubungkan ke ERP".
    private async void TesterCombo_DropDownOpened(object sender, EventArgs e)
    {
        await ReloadTestersAsync();
    }

    private async Task ReloadTestersAsync()
    {
        try
        {
            var previous = TesterCombo.SelectedItem as TesterInfo ?? _current.Tester;

            var result = await _erpSync.GetTestersAsync();
            if (result is not { Success: true })
            {
                return;
            }

            _testers.Clear();
            foreach (var t in result.Data)
            {
                _testers.Add(t);
            }

            if (previous is not null)
            {
                var match = _testers.FirstOrDefault(t => t.Id == previous.Id)
                            ?? _testers.FirstOrDefault(t => string.Equals(
                                t.Name,
                                previous.Name,
                                StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    TesterCombo.SelectedItem = match;
                }
            }

            UpdateConnectButton();
        }
        catch
        {
            // Tester list comes from the hub; ignore transient failures.
        }
    }

    // =====================================================================
    // Mode switching
    // =====================================================================

    private void ModePo_Checked(object sender, RoutedEventArgs e)
    {
        if (PoPanel is null || UnitPanel is null || SnPanel is null || QueuePanel is null)
        {
            return;
        }

        _selectedMode = "po";
        PoPanel.Visibility = Visibility.Visible;
        UnitPanel.Visibility = Visibility.Collapsed;
        SnPanel.Visibility = Visibility.Collapsed;
        QueuePanel.Visibility = Visibility.Collapsed;
        UpdateConnectButton();
    }

    private void ModeUnit_Checked(object sender, RoutedEventArgs e)
    {
        if (PoPanel is null || UnitPanel is null || SnPanel is null || QueuePanel is null)
        {
            return;
        }

        _selectedMode = "unit";
        PoPanel.Visibility = Visibility.Collapsed;
        UnitPanel.Visibility = Visibility.Visible;
        SnPanel.Visibility = Visibility.Collapsed;
        QueuePanel.Visibility = Visibility.Collapsed;
        UpdateConnectButton();
    }

    private void ModeSn_Checked(object sender, RoutedEventArgs e)
    {
        if (PoPanel is null || UnitPanel is null || SnPanel is null || QueuePanel is null)
        {
            return;
        }

        _selectedMode = "sn";
        PoPanel.Visibility = Visibility.Collapsed;
        UnitPanel.Visibility = Visibility.Collapsed;
        SnPanel.Visibility = Visibility.Visible;
        QueuePanel.Visibility = Visibility.Collapsed;
        UpdateConnectButton();
    }

    private async void ModeQueue_Checked(object sender, RoutedEventArgs e)
    {
        if (PoPanel is null || UnitPanel is null || SnPanel is null || QueuePanel is null)
        {
            return;
        }

        _selectedMode = "queue";
        PoPanel.Visibility = Visibility.Collapsed;
        UnitPanel.Visibility = Visibility.Collapsed;
        SnPanel.Visibility = Visibility.Collapsed;
        QueuePanel.Visibility = Visibility.Visible;
        UpdateConnectButton();

        if (_queueUnits.Count == 0)
        {
            await LoadLiveQueueAsync();
        }
    }

    private void UpdateConnectButton(bool updateHint = true)
    {
        if (ConnectButton is null)
        {
            return;
        }

        ConnectButton.Content = "↗   Hubungkan ke ERP";

        // While an existing unit is linked, the picker is hidden and the card
        // shows Lanjutkan / Ganti. Do not overwrite that hint with picker
        // instructions until the user actually chooses "Ganti".
        if (_current.Connected && !_changingExisting)
        {
            ConnectButton.IsEnabled = false;
            return;
        }

        var hasUnit = _selectedMode == "po"
            ? PoUnitCombo?.SelectedItem is PoUnitItem
            : _selectedUnit is not null;

        // QC-TESTER (20261106): tester opsional. Hanya unit yang wajib.
        ConnectButton.IsEnabled = hasUnit;

        if (!updateHint)
        {
            return;
        }

        if (!hasUnit)
        {
            FooterStatusText.Text = "Pilih kode unit terlebih dahulu.";
        }
        else
        {
            FooterStatusText.Text = "Unit siap. Klik Hubungkan ke ERP (tester opsional).";
        }
    }

    // =====================================================================
    // Via No PO
    // =====================================================================

    private async void PoSearch_Click(object sender, RoutedEventArgs e)
    {
        var po = (PoBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(po))
        {
            SetFooter("Masukkan No PO terlebih dahulu.", "#F0A020");
            return;
        }

        PoSearchButton.IsEnabled = false;
        PoUnitCombo.IsEnabled = false;
        _poUnits.Clear();
        _selectedUnit = null;
        UpdateConnectButton();
        SetFooter($"Mencari unit pada PO '{po}' ...", "#4CA7FF");

        try
        {
            var result = await _erpSync.LookupPoUnitsAsync(po);

            if (result is { Success: true, Data: not null } && result.Data.Units.Count > 0)
            {
                foreach (var unit in result.Data.Units)
                {
                    _poUnits.Add(unit);
                }

                PoStatusText.Text =
                    $"{result.Data.Units.Count} unit ditemukan. Pembayaran: {result.Data.PaymentStatus}. " +
                    "Pilih kode unit di atas.";
                SetFooter($"PO '{po}' siap. Pilih kode unit lalu klik Hubungkan ke ERP.", "#39C86B");
            }
            else
            {
                PoStatusText.Text = result?.Message ?? $"PO '{po}' tidak memiliki unit yang siap QC.";
                SetFooter(PoStatusText.Text, "#F0A020");
            }
        }
        catch (Exception ex)
        {
            PoStatusText.Text = $"Gagal mencari PO: {ex.Message}";
            SetFooter(PoStatusText.Text, "#FF6B6B");
        }
        finally
        {
            PoSearchButton.IsEnabled = true;
            PoUnitCombo.IsEnabled = true;
            UpdateConnectButton(updateHint: false);
        }
    }

    private void PoUnitCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _selectedUnit = PoUnitCombo.SelectedItem as PoUnitItem;
        UpdateConnectButton();

        if (_selectedUnit is not null && _selectedMode == "po")
        {
            PoStatusText.Text = $"Dipilih: {_selectedUnit.InternalId} · {_selectedUnit.Brand} · {_selectedUnit.Status}";
        }
    }

    // =====================================================================
    // Via Kode Unit
    // =====================================================================

    private async void UnitSearch_Click(object sender, RoutedEventArgs e)
    {
        var code = Services.ErpSyncService.ExtractScanCode(UnitCodeBox.Text);
        if (string.IsNullOrWhiteSpace(code))
        {
            SetFooter("Masukkan Kode Unit terlebih dahulu.", "#F0A020");
            return;
        }

        if (!string.Equals((UnitCodeBox.Text ?? string.Empty).Trim(), code, StringComparison.Ordinal))
        {
            UnitCodeBox.Text = code;
        }

        UnitSearchButton.IsEnabled = false;
        _selectedUnit = null;
        _selectedPoNumberFromLookup = string.Empty;
        UpdateConnectButton();
        UnitDetailText.Text = "Mencari...";
        SetFooter($"Mencari kode unit '{code}' di kanban ERP ...", "#4CA7FF");

        try
        {
            var result = await _erpSync.LookupUnitAsync(code);
            if (result is { Success: true, Data: not null })
            {
                var d = result.Data;
                var candidate = BuildPoUnitItem(d, code);
                UnitDetailText.Text = FormatLookupUnitDetails(d, candidate.InternalId);

                if (string.Equals(d.Status, "SOLD", StringComparison.OrdinalIgnoreCase))
                {
                    _selectedUnit = null;
                    _selectedPoNumberFromLookup = string.Empty;
                    UnitStatusText.Text = $"DITOLAK: {candidate.InternalId} sudah berstatus SOLD.";
                    SetFooter($"Unit '{candidate.InternalId}' sudah berstatus SOLD (Terjual) dan terkunci dari QC.", "#FF6B6B");
                }
                else
                {
                    _selectedUnit = candidate;
                    _selectedPoNumberFromLookup = d.PoNumber ?? string.Empty;
                    UnitStatusText.Text = _selectedUnit.InternalId;
                    SetFooter($"Unit '{_selectedUnit.InternalId}' ditemukan. Klik Hubungkan ke ERP.", "#39C86B");
                }
            }
            else
            {
                UnitDetailText.Text = "Unit tidak ditemukan.";
                UnitStatusText.Text = result?.Message ?? $"Kode '{code}' tidak ada di database ERP.";
                SetFooter(UnitStatusText.Text, "#F0A020");
            }
        }
        catch (Exception ex)
        {
            UnitDetailText.Text = $"Error: {ex.Message}";
            SetFooter(UnitDetailText.Text, "#FF6B6B");
        }
        finally
        {
            UnitSearchButton.IsEnabled = true;
            UpdateConnectButton(updateHint: false);
        }
    }

    // =====================================================================
    // Via Serial Number
    // =====================================================================

    private async void SnSearch_Click(object sender, RoutedEventArgs e)
    {
        var serial = Services.ErpSyncService.ExtractScanCode(SnBox.Text);
        if (string.IsNullOrWhiteSpace(serial))
        {
            SetFooter("Masukkan Serial Number terlebih dahulu.", "#F0A020");
            return;
        }

        if (!string.Equals((SnBox.Text ?? string.Empty).Trim(), serial, StringComparison.Ordinal))
        {
            SnBox.Text = serial;
        }

        SnSearchButton.IsEnabled = false;
        _selectedUnit = null;
        _selectedPoNumberFromLookup = string.Empty;
        UpdateConnectButton();
        SnDetailText.Text = "Mencari Serial Number...";
        SetFooter($"Mencari Serial Number '{serial}' di kanban ERP ...", "#4CA7FF");

        try
        {
            var result = await _erpSync.LookupUnitBySerialNumberAsync(serial);
            if (result is { Success: true, Data: not null })
            {
                var d = result.Data;
                var candidate = BuildPoUnitItem(d, serial);
                SnDetailText.Text = FormatLookupUnitDetails(d, candidate.InternalId);

                if (string.Equals(d.Status, "SOLD", StringComparison.OrdinalIgnoreCase))
                {
                    _selectedUnit = null;
                    _selectedPoNumberFromLookup = string.Empty;
                    SnStatusText.Text = $"DITOLAK: {candidate.InternalId} (SN: {d.SerialNumber}) sudah berstatus SOLD.";
                    SetFooter($"Unit '{candidate.InternalId}' sudah berstatus SOLD (Terjual) dan terkunci dari QC.", "#FF6B6B");
                }
                else
                {
                    _selectedUnit = candidate;
                    _selectedPoNumberFromLookup = d.PoNumber ?? string.Empty;
                    SnStatusText.Text = $"{_selectedUnit.InternalId} · SN: {d.SerialNumber}";
                    SetFooter($"Unit '{_selectedUnit.InternalId}' (SN {d.SerialNumber}) ditemukan. Klik Hubungkan ke ERP.", "#39C86B");
                }
            }
            else
            {
                SnDetailText.Text = "Unit tidak ditemukan.";
                SnStatusText.Text = result?.Message ?? $"Serial Number '{serial}' tidak ada di database ERP.";
                SetFooter(SnStatusText.Text, "#F0A020");
            }
        }
        catch (Exception ex)
        {
            SnDetailText.Text = $"Error: {ex.Message}";
            SetFooter(SnDetailText.Text, "#FF6B6B");
        }
        finally
        {
            SnSearchButton.IsEnabled = true;
            UpdateConnectButton(updateHint: false);
        }
    }

    private static PoUnitItem BuildPoUnitItem(ErpUnitData d, string fallbackCode) => new()
    {
        Id = d.Id,
        PraQcCode = string.IsNullOrWhiteSpace(d.PraQcCode) ? d.InternalId : d.PraQcCode,
        InternalId = string.IsNullOrWhiteSpace(d.InternalId) ? fallbackCode : d.InternalId,
        SerialNumber = d.SerialNumber,
        PoNumber = d.PoNumber ?? string.Empty,
        Status = d.Status,
        QcColumn = d.QcColumn,
        ProductName = d.ProductName,
        Brand = d.Brand,
        DestinationOutletName = d.DestinationOutletName,
        Completeness = d.Completeness,
        Model = d.Model,
        QcStatus = d.QcStatus,
        Notes = d.Notes,
        Tests = d.Tests,
        NumericTests = d.NumericTests
    };

    // =====================================================================
    // Live QC Queue
    // =====================================================================

    private async Task LoadLiveQueueAsync()
    {
        if (QueueRefreshButton is not null) QueueRefreshButton.IsEnabled = false;
        QueueStatusText.Text = "Memuat antrean QC live dari ERP Hub...";
        SetFooter("Memuat daftar antrean QC...", "#4CA7FF");

        try
        {
            var result = await _erpSync.GetLiveQueueAsync(QueueSearchBox?.Text);
            _queueUnits.Clear();
            if (result is { Success: true, Data: not null } && result.Data.Units.Count > 0)
            {
                foreach (var unit in result.Data.Units)
                {
                    _queueUnits.Add(unit);
                }

                QueueStatusText.Text = $"{result.Data.Units.Count} unit aktif di antrean/running. Klik unit untuk memilih.";
                SetFooter("Pilih unit pada antrean lalu klik Hubungkan ke ERP.", "#39C86B");
            }
            else
            {
                QueueStatusText.Text = result?.Message ?? "Tidak ada unit di Antrean / Tes Running saat ini.";
                SetFooter(QueueStatusText.Text, "#F0A020");
            }
        }
        catch (Exception ex)
        {
            QueueStatusText.Text = $"Gagal memuat antrean: {ex.Message}";
            SetFooter(QueueStatusText.Text, "#FF6B6B");
        }
        finally
        {
            if (QueueRefreshButton is not null) QueueRefreshButton.IsEnabled = true;
            UpdateConnectButton(updateHint: false);
        }
    }

    private async void QueueRefresh_Click(object sender, RoutedEventArgs e)
    {
        await LoadLiveQueueAsync();
    }

    private async void QueueSearchBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await LoadLiveQueueAsync();
        }
    }

    private void QueueUnitList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (QueueUnitList.SelectedItem is PoUnitItem item)
        {
            _selectedUnit = item;
            _selectedPoNumberFromLookup = item.PoNumber ?? string.Empty;
            QueueStatusText.Text = $"Dipilih: {item.InternalId} · {item.CleanProductName}";
            SetFooter($"Unit '{item.InternalId}' dipilih. Klik Hubungkan ke ERP.", "#39C86B");
        }
        else
        {
            _selectedUnit = null;
        }

        UpdateConnectButton(updateHint: false);
    }

    private void QueueUnitList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (QueueUnitList.SelectedItem is PoUnitItem item && !string.Equals(item.Status, "SOLD", StringComparison.OrdinalIgnoreCase))
        {
            _selectedUnit = item;
            _selectedPoNumberFromLookup = item.PoNumber ?? string.Empty;
            Connect_Click(sender, new RoutedEventArgs());
        }
    }

    private static string FormatLookupUnitDetails(ErpUnitData d, string internalId) =>
        $"Kode Unit   : {internalId}\n" +
        $"Pra-QC Code : {(string.IsNullOrWhiteSpace(d.PraQcCode) ? "-" : d.PraQcCode)}\n" +
        $"Serial      : {(string.IsNullOrWhiteSpace(d.SerialNumber) ? "-" : d.SerialNumber)}\n" +
        $"Produk      : {d.ProductName}\n" +
        $"Brand/Model : {d.Brand}{(string.IsNullOrWhiteSpace(d.Model) ? string.Empty : $" / {d.Model}")}\n" +
        $"No PO       : {(string.IsNullOrWhiteSpace(d.PoNumber) ? "-" : d.PoNumber)}\n" +
        $"Tujuan      : {(string.IsNullOrWhiteSpace(d.DestinationOutletName) ? "-" : d.DestinationOutletName)}\n" +
        $"Status      : {d.Status}{(string.IsNullOrWhiteSpace(d.QcColumn) ? string.Empty : $" ({d.QcColumn})")}";

    // =====================================================================
    // Connect / keep / skip
    // =====================================================================

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedUnit is null)
        {
            SetFooter("Pilih atau cari kode unit terlebih dahulu.", "#F0A020");
            return;
        }

        if (string.Equals(_selectedUnit.Status, "SOLD", StringComparison.OrdinalIgnoreCase))
        {
            SetFooter($"DITOLAK: Unit '{_selectedUnit.InternalId}' sudah berstatus SOLD dan terkunci.", "#FF6B6B");
            return;
        }

        var tester = ResolveTester();
        // QC-TESTER (20261106): tester opsional. Jangan blokir koneksi bila kosong.

        var poNumber = _selectedMode == "po"
            ? (PoBox.Text ?? string.Empty).Trim()
            : (!string.IsNullOrWhiteSpace(_selectedUnit.PoNumber) ? _selectedUnit.PoNumber : _selectedPoNumberFromLookup);

        Result = new QcErpConnection
        {
            Unit = _selectedUnit,
            PoNumber = poNumber,
            Connected = true,
            Tester = tester,
            TesterName = tester?.Name ?? string.Empty,
            Mode = _selectedMode
        };

        Services.Sfx.Launch();
        DialogResult = true;
        Close();
    }

    private void Keep_Click(object sender, RoutedEventArgs e)
    {
        // QC-TESTER (20261106): tester opsional, jadi Lanjutkan selalu bisa.
        var tester = ResolveTester() ?? _current.Tester;

        Result = new QcErpConnection
        {
            Unit = _current.Unit,
            PoNumber = _current.PoNumber,
            Connected = true,
            Tester = tester,
            TesterName = tester?.Name ?? string.Empty,
            Mode = _current.Mode
        };

        Services.Sfx.Launch();
        DialogResult = true;
        Close();
    }

    private void Change_Click(object sender, RoutedEventArgs e)
    {
        _changingExisting = true;
        ConnectedPanel.Visibility = Visibility.Collapsed;
        ModeSelector.Visibility = Visibility.Visible;
        PoPanel.Visibility = _selectedMode == "po" ? Visibility.Visible : Visibility.Collapsed;
        UnitPanel.Visibility = _selectedMode == "unit" ? Visibility.Visible : Visibility.Collapsed;
        SnPanel.Visibility = _selectedMode == "sn" ? Visibility.Visible : Visibility.Collapsed;
        QueuePanel.Visibility = _selectedMode == "queue" ? Visibility.Visible : Visibility.Collapsed;
        ConnectButton.Visibility = Visibility.Visible;
        FooterStatusText.Text = "Pilih kode unit terlebih dahulu.";
        UpdateConnectButton();
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        Result = new QcErpConnection
        {
            Unit = null,
            PoNumber = string.Empty,
            Connected = false,
            Tester = ResolveTester(),
            TesterName = ResolveTesterName(),
            Mode = string.Empty
        };

        Services.Sfx.Close();
        DialogResult = false;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        // Closing keeps an existing connection; with no connection it behaves
        // exactly like "Tanpa ERP" so QC stays reachable.
        if (_current.Connected)
        {
            var tester = ResolveTester() ?? _current.Tester;
            Result = tester is null
                ? _current
                : new QcErpConnection
                {
                    Unit = _current.Unit,
                    PoNumber = _current.PoNumber,
                    Connected = true,
                    Tester = tester,
                    TesterName = tester.Name,
                    Mode = _current.Mode
                };
        }
        else
        {
            Result = new QcErpConnection
            {
                Connected = false,
                Tester = ResolveTester(),
                TesterName = ResolveTesterName()
            };
        }

        DialogResult = Result.Connected;
        Close();
    }

    // =====================================================================
    // Testers & Log
    // =====================================================================

    // QC-LOG (20261106): lihat riwayat hasil QC unit ini dari ERP.
    private async void History_Click(object sender, RoutedEventArgs e)
    {
        var code = _selectedUnit?.InternalId
                   ?? _selectedUnit?.PraQcCode
                   ?? _selectedUnit?.SerialNumber
                   ?? string.Empty;

        if (string.IsNullOrWhiteSpace(code))
        {
            SetFooter("Pilih atau cari kode unit terlebih dahulu untuk melihat log.", "#F0A020");
            return;
        }

        HistoryButton.IsEnabled = false;
        try
        {
            var result = await _erpSync.GetQcHistoryAsync(code);
            var entries = result?.Data ?? new System.Collections.Generic.List<QcHistoryEntry>();
            QcHistoryWindow.Show(
                string.IsNullOrWhiteSpace(result?.InternalId) ? code : result!.InternalId!,
                entries,
                result?.UnitInfo);
        }
        catch (Exception ex)
        {
            SetFooter($"Gagal memuat log QC: {ex.Message}", "#FF6B6B");
        }
        finally
        {
            HistoryButton.IsEnabled = true;
        }
    }

    private TesterInfo? ResolveTester()
    {
        if (TesterCombo.SelectedItem is TesterInfo t)
        {
            return t;
        }

        // The previous session's tester is valid even before the asynchronous
        // tester list finishes loading (or when the hub is temporarily down).
        return _current.Tester;
    }

    private string ResolveTesterName() => ResolveTester()?.Name ?? string.Empty;

    private void SetFooter(string text, string color = "#8C97AB")
    {
        FooterStatusText.Text = text;
        FooterStatusText.Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        try
        {
            DragMove();
        }
        catch
        {
            // DragMove throws when the button is released before it starts.
        }
    }

    /// <summary>
    /// Shows the connect popup and returns the resulting connection.
    /// <paramref name="current"/> is the existing connection (if any) so the
    /// window can offer "Lanjutkan" instead of forcing a re-selection.
    /// </summary>
    public static QcErpConnection Show(IErpSyncService erpSync, Window? owner = null, QcErpConnection? current = null)
    {
        var window = new QcErpSyncWindow(erpSync, current);
        if (owner is not null && owner.IsVisible)
        {
            window.Owner = owner;
        }

        window.ShowDialog();
        return window.Result;
    }
}
