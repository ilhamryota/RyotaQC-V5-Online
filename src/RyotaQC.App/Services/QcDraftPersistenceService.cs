using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using RyotaQC.App.Models;

namespace RyotaQC.App.Services;

public interface IQcDraftPersistenceService
{
    string ResolveUnitKey(QcErpConnection? connection);
    QcUnitDraftState? LoadDraft(string unitKey);
    void SaveDraft(QcUnitDraftState draft);
    QcSessionSnapshot? LoadLastSession();
    void SaveLastSession(QcErpConnection? connection);
}

public sealed class QcDraftPersistenceService : IQcDraftPersistenceService
{
    private readonly IAppLogger _logger;
    private readonly string _baseDir;
    private readonly string _draftsDir;
    private readonly string _lastSessionPath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public QcDraftPersistenceService(IAppLogger logger)
    {
        _logger = logger;
        _baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RyotaQC");
        _draftsDir = Path.Combine(_baseDir, "drafts");
        _lastSessionPath = Path.Combine(_baseDir, "last_session.json");
    }

    public string ResolveUnitKey(QcErpConnection? connection)
    {
        if (connection is null || !connection.Connected || connection.Unit is null)
        {
            return "NO_ERP";
        }

        var candidate = !string.IsNullOrWhiteSpace(connection.Unit.InternalId)
            ? connection.Unit.InternalId
            : (!string.IsNullOrWhiteSpace(connection.Unit.Id)
                ? connection.Unit.Id
                : (!string.IsNullOrWhiteSpace(connection.Unit.PraQcCode)
                    ? connection.Unit.PraQcCode
                    : connection.Unit.SerialNumber));

        return SanitizeKey(candidate);
    }

    public QcUnitDraftState? LoadDraft(string unitKey)
    {
        try
        {
            var path = ResolveDraftPath(unitKey);
            if (!File.Exists(path))
            {
                return null;
            }

            var raw = File.ReadAllText(path);
            return JsonSerializer.Deserialize<QcUnitDraftState>(raw, _jsonOptions);
        }
        catch (Exception ex)
        {
            _logger.Error($"Gagal membaca draft QC lokal ({unitKey})", ex);
            return null;
        }
    }

    public void SaveDraft(QcUnitDraftState draft)
    {
        if (draft is null || string.IsNullOrWhiteSpace(draft.UnitKey))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_draftsDir);
            var path = ResolveDraftPath(draft.UnitKey);
            var tempPath = path + ".tmp";
            var json = JsonSerializer.Serialize(draft, _jsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.Error($"Gagal menyimpan draft QC lokal ({draft.UnitKey})", ex);
        }
    }

    public QcSessionSnapshot? LoadLastSession()
    {
        try
        {
            if (!File.Exists(_lastSessionPath))
            {
                return null;
            }

            var raw = File.ReadAllText(_lastSessionPath);
            return JsonSerializer.Deserialize<QcSessionSnapshot>(raw, _jsonOptions);
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca last_session.json", ex);
            return null;
        }
    }

    public void SaveLastSession(QcErpConnection? connection)
    {
        try
        {
            Directory.CreateDirectory(_baseDir);
            var snapshot = connection is null || !connection.Connected || connection.Unit is null
                ? new QcSessionSnapshot
                {
                    Connected = false,
                    UnitKey = "NO_ERP",
                    SavedAtUtc = DateTime.UtcNow
                }
                : new QcSessionSnapshot
                {
                    Connected = true,
                    UnitKey = ResolveUnitKey(connection),
                    Mode = connection.Mode ?? string.Empty,
                    PoNumber = connection.PoNumber ?? string.Empty,
                    TesterId = connection.Tester?.Id ?? string.Empty,
                    TesterName = connection.Tester?.Name ?? connection.TesterName ?? string.Empty,
                    UnitId = connection.Unit.Id ?? string.Empty,
                    PraQcCode = connection.Unit.PraQcCode ?? string.Empty,
                    InternalId = connection.Unit.InternalId ?? string.Empty,
                    SerialNumber = connection.Unit.SerialNumber ?? string.Empty,
                    Status = connection.Unit.Status ?? string.Empty,
                    ProductName = connection.Unit.ProductName ?? string.Empty,
                    Brand = connection.Unit.Brand ?? string.Empty,
                    DestinationOutletName = connection.Unit.DestinationOutletName ?? string.Empty,
                    SavedAtUtc = DateTime.UtcNow
                };

            var tempPath = _lastSessionPath + ".tmp";
            var json = JsonSerializer.Serialize(snapshot, _jsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _lastSessionPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal menyimpan last_session.json", ex);
        }
    }

    private string ResolveDraftPath(string unitKey)
    {
        var safe = SanitizeKey(unitKey);
        return Path.Combine(_draftsDir, $"{safe}.json");
    }

    private static string SanitizeKey(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return "NO_ERP";
        }

        foreach (var ch in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(ch, '_');
        }

        value = value.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
        return value.Length > 96 ? value[..96] : value;
    }
}

public sealed class QcSessionSnapshot
{
    public bool Connected { get; set; }
    public string UnitKey { get; set; } = "NO_ERP";
    public string Mode { get; set; } = string.Empty;
    public string PoNumber { get; set; } = string.Empty;
    public string TesterId { get; set; } = string.Empty;
    public string TesterName { get; set; } = string.Empty;
    public string UnitId { get; set; } = string.Empty;
    public string PraQcCode { get; set; } = string.Empty;
    public string InternalId { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string DestinationOutletName { get; set; } = string.Empty;
    public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;

    public QcErpConnection ToErpConnection()
    {
        if (!Connected || string.IsNullOrWhiteSpace(InternalId))
        {
            return new QcErpConnection
            {
                Connected = false,
                Tester = !string.IsNullOrWhiteSpace(TesterName)
                    ? new TesterInfo { Id = TesterId, Name = TesterName }
                    : null,
                TesterName = TesterName
            };
        }

        return new QcErpConnection
        {
            Connected = true,
            Mode = string.IsNullOrWhiteSpace(Mode) ? "unit" : Mode,
            PoNumber = PoNumber,
            Tester = !string.IsNullOrWhiteSpace(TesterName)
                ? new TesterInfo { Id = TesterId, Name = TesterName }
                : null,
            TesterName = TesterName,
            Unit = new PoUnitItem
            {
                Id = UnitId,
                PraQcCode = PraQcCode,
                InternalId = InternalId,
                SerialNumber = SerialNumber,
                Status = Status,
                ProductName = ProductName,
                Brand = Brand,
                DestinationOutletName = DestinationOutletName
            }
        };
    }
}

public sealed class QcUnitDraftState
{
    public string UnitKey { get; set; } = "NO_ERP";
    public string InternalId { get; set; } = string.Empty;
    public string PraQcCode { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string PoNumber { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public string TesterId { get; set; } = string.Empty;
    public string TesterName { get; set; } = string.Empty;
    public string PhysicalScore { get; set; } = string.Empty;
    public string LaptopModel { get; set; } = string.Empty;
    public string Completeness { get; set; } = string.Empty;
    public string QcStatus { get; set; } = "LULUS";
    public string Notes { get; set; } = string.Empty;
    public string BenchmarkActionStatus { get; set; } = "Idle";
    public int? BatteryHealthPercent { get; set; }
    public int? BatteryHealth2Percent { get; set; }
    public int? StorageHealthPercent { get; set; }
    public int? BatteryLifetimeMinutes { get; set; }
    public bool TouchpadOk { get; set; }
    public bool WifiOk { get; set; }
    public bool BacklightOk { get; set; }
    public bool MicOk { get; set; }
    public bool SyncedToErp { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastSyncedAtUtc { get; set; }
    public List<QcChecklistDraftItem> Items { get; set; } = new();
}

public sealed class QcChecklistDraftItem
{
    public string KindName { get; set; } = string.Empty;
    public bool IsChecked { get; set; }
    public string StatusText { get; set; } = "-";
    public string ResultStatus { get; set; } = string.Empty;
    public string ResultNote { get; set; } = string.Empty;
    public string ResultLabel { get; set; } = string.Empty;
    public string ResultColor { get; set; } = "Transparent";
    public bool HasResult { get; set; }
}
