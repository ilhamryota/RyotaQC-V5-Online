using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using RyotaQC.App.Models;

namespace RyotaQC.App.Services;

public sealed class SystemInfoService : ISystemInfoService
{
    private const int EnumCurrentSettings = -1;
    private readonly IAppLogger _logger;

    public SystemInfoService(IAppLogger logger)
    {
        _logger = logger;
    }

    public Task<SystemInfoModel> GetSystemInfoAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var osName = GetWmiValue("Win32_OperatingSystem", "Caption") ?? "N/A";
            var osVersion = GetWmiValue("Win32_OperatingSystem", "Version") ?? Environment.OSVersion.VersionString;
            var biosSerialRaw = GetWmiValue("Win32_BIOS", "SerialNumber");
            if (IsPlaceholderSerial(biosSerialRaw))
            {
                biosSerialRaw = GetWmiValue("Win32_SystemEnclosure", "SerialNumber");
            }
            var biosSerial = !IsPlaceholderSerial(biosSerialRaw) ? biosSerialRaw!.Trim() : "N/A";
            var cpuName = GetWmiValue("Win32_Processor", "Name") ?? "N/A";
            var rawModel = GetWmiValue("Win32_ComputerSystem", "Model") ?? string.Empty;
            var manufacturer = GetWmiValue("Win32_ComputerSystem", "Manufacturer") ?? string.Empty;
            var productVersion = GetWmiValue("Win32_ComputerSystemProduct", "Version") ?? string.Empty;
            var systemModel = ResolveFriendlySystemModel(manufacturer, rawModel, productVersion);

            var ramText = BuildRamSummary();
            var ramInfo = QueryRamDetail();
            var onboardLabel = GetRamOnboardLabel();
            var storageSummary = BuildStorageSummary();
            var storageDetail = BuildStorageDetail();
            var storageDrives = BuildStorageDrives();
            var lcdInfo = GetLcdInfo();
            var displayDetail = BuildDisplayDetail();
            var vgaInfo = GetVgaInfo();
            var displayAdapters = BuildDisplayAdapters();
            var primaryMonitor = BuildPrimaryMonitor();
            var displayGpuSummary = BuildDisplayGpuSummary(displayAdapters);
            var (friendlyUser, cpuClock) = ResolveFriendlyUserAndCpuClock(cpuName);

            return new SystemInfoModel
            {
                OsName = osName,
                OsVersion = osVersion,
                SystemModel = systemModel,
                SystemManufacturer = manufacturer.Trim(),
                SystemProductVersion = productVersion.Trim(),
                LoggedInUser = $"{Environment.UserDomainName}\\{Environment.UserName}",
                UserName = friendlyUser,
                BiosSerialNumber = biosSerial,
                RamTotal = ramText,
                RamInstalled = ramInfo.Installed,
                RamSlotsUsed = ramInfo.SlotsUsed,
                RamSlotsFree = ramInfo.SlotsFree,
                RamTotalSlots = ramInfo.TotalSlots,
                RamSpeed = ramInfo.Speed,
                RamTechnology = ramInfo.Technology,
                RamOnboard = onboardLabel,
                CpuName = cpuName,
                CpuClock = cpuClock,
                StorageSummary = storageSummary,
                StorageDetail = storageDetail,
                LcdInfo = lcdInfo,
                VgaInfo = vgaInfo,
                DisplayDetail = displayDetail,
                StorageDrives = storageDrives,
                DisplayAdapters = displayAdapters,
                PrimaryMonitor = primaryMonitor,
                DisplayGpuSummary = displayGpuSummary
            };
        }, cancellationToken);
    }

    private string BuildRamSummary()
    {
        var ramTotalGb = 0d;
        var installedSlots = 0;
        var detectedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var detectedSpeeds = new List<int>();

        try
        {
            using var memorySearcher = new ManagementObjectSearcher(
                "SELECT Capacity, SMBIOSMemoryType, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");

            foreach (var memory in memorySearcher.Get().Cast<ManagementObject>())
            {
                var bytes = ParseUlong(memory["Capacity"]);
                if (bytes > 0)
                {
                    ramTotalGb += bytes / 1024d / 1024d / 1024d;
                    installedSlots++;
                }

                var typeValue = ParseInt(memory["SMBIOSMemoryType"]?.ToString());
                var ddrType = MapDdrType(typeValue);
                if (!string.IsNullOrWhiteSpace(ddrType))
                {
                    detectedTypes.Add(ddrType);
                }

                var speed = ParseInt(memory["ConfiguredClockSpeed"]?.ToString());
                if (speed <= 0)
                {
                    speed = ParseInt(memory["Speed"]?.ToString());
                }

                if (speed > 0)
                {
                    detectedSpeeds.Add(speed);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca detail RAM via WMI", ex);
        }

        var totalSlots = GetTotalMemorySlots();
        var availableSlots = totalSlots > 0 ? Math.Max(totalSlots - installedSlots, 0) : 0;

        var ddrInfo = detectedTypes.Count > 0 ? string.Join("/", detectedTypes.OrderBy(x => x)) : "DDR N/A";
        var speedInfo = detectedSpeeds.Count > 0 ? $"{detectedSpeeds.Max()} MHz" : "N/A";
        var perSlotGb = installedSlots > 0 ? ramTotalGb / installedSlots : 0d;
        var availableSlotGb = availableSlots > 0 && perSlotGb > 0 ? availableSlots * perSlotGb : 0d;
        var onboardInfo = DetectOnboardMemory();

        if (ramTotalGb <= 0)
        {
            return "N/A";
        }

        var summary = new StringBuilder();
        summary.AppendLine($"Ram Terinstall = {ramTotalGb.ToString("F1", CultureInfo.InvariantCulture)} GB");
        summary.AppendLine($"Slot Tersedia = {availableSlots} Slot ({(availableSlotGb > 0 ? $"{availableSlotGb.ToString("F1", CultureInfo.InvariantCulture)} GB est." : "N/A")})");
        summary.AppendLine($"Slot Terpasang = {installedSlots} Slot ({ramTotalGb.ToString("F1", CultureInfo.InvariantCulture)} GB total)");
        summary.Append($"Speed = {speedInfo} ({ddrInfo})");

        if (!string.IsNullOrWhiteSpace(onboardInfo))
        {
            summary.AppendLine();
            summary.Append($"Keterangan = {onboardInfo}");
        }

        return summary.ToString();
    }

    private int GetTotalMemorySlots()
    {
        try
        {
            var total = 0;
            using var slotSearcher = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
            foreach (var item in slotSearcher.Get().Cast<ManagementObject>())
            {
                total += ParseInt(item["MemoryDevices"]?.ToString());
            }

            return total;
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca total memory slot", ex);
            return 0;
        }
    }

    private RamDetailInfo QueryRamDetail()
    {
        double totalGb = 0;
        var sticks = 0;
        var detectedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var speeds = new List<int>();

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Capacity, SMBIOSMemoryType, ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory");

            foreach (var memory in searcher.Get().Cast<ManagementObject>())
            {
                var bytes = ParseUlong(memory["Capacity"]);
                if (bytes > 0)
                {
                    totalGb += bytes / 1024d / 1024d / 1024d;
                    sticks++;
                }

                var typeValue = ParseInt(memory["SMBIOSMemoryType"]?.ToString());
                var ddrType = MapDdrType(typeValue);
                if (!string.IsNullOrWhiteSpace(ddrType))
                {
                    detectedTypes.Add(ddrType);
                }

                var speed = ParseInt(memory["ConfiguredClockSpeed"]?.ToString());
                if (speed <= 0)
                {
                    speed = ParseInt(memory["Speed"]?.ToString());
                }

                if (speed > 0)
                {
                    speeds.Add(speed);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca RAM detail", ex);
        }

        var totalSlots = GetTotalMemorySlots();
        if (totalSlots < sticks)
        {
            totalSlots = sticks;
        }

        var freeSlots = Math.Max(totalSlots - sticks, 0);
        var technology = detectedTypes.Count > 0
            ? string.Join("/", detectedTypes.OrderBy(x => x))
            : "DDR";
        var speedText = speeds.Count > 0 ? $"{speeds.Max()} MHz" : "N/A";

        return new RamDetailInfo
        {
            Installed = totalGb > 0 ? $"{totalGb.ToString("F1", CultureInfo.InvariantCulture)} GB" : "N/A",
            SlotsUsed = $"{sticks}",
            SlotsFree = $"{freeSlots}",
            TotalSlots = $"{totalSlots}",
            Speed = speedText,
            Technology = technology
        };
    }

    private string GetRamOnboardLabel()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT DeviceLocator, FormFactor FROM Win32_PhysicalMemory");
            foreach (var item in searcher.Get().Cast<ManagementObject>())
            {
                var locator = item["DeviceLocator"]?.ToString() ?? string.Empty;
                var formFactor = ParseInt(item["FormFactor"]?.ToString());
                if (locator.Contains("onboard", StringComparison.OrdinalIgnoreCase) ||
                    locator.Contains("on board", StringComparison.OrdinalIgnoreCase) ||
                    formFactor == 11)
                {
                    return "Ya";
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal deteksi RAM onboard", ex);
        }

        return "Tidak";
    }

    private string BuildDisplayDetail()
    {
        try
        {
            var mode = new DevMode
            {
                DeviceName = string.Empty,
                FormName = string.Empty,
                Size = (short)Marshal.SizeOf<DevMode>()
            };

            if (EnumDisplaySettings(null, EnumCurrentSettings, ref mode))
            {
                var width = (int)mode.PelsWidth;
                var height = (int)mode.PelsHeight;
                if (width > 0 && height > 0)
                {
                    var tier = MapResolutionTier(width, height);
                    var tierShort = tier
                        .Replace("(UHD / 4K)", "4K")
                        .Replace("(QHD / 2K)", "2K")
                        .Replace("(FHD)", "FHD")
                        .Replace("(HD+)", "HD+")
                        .Replace("(HD)", "HD");
                    return $"{width} x {height} · {tierShort}";
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca resolusi display", ex);
        }

        return "N/A";
    }

    private string BuildStorageDetail()
    {
        try
        {
            var inspected = QueryDisksWithMetadata(excludeRemovable: true);
            if (inspected.Count == 0)
            {
                return "N/A";
            }

            var lines = inspected
                .Select(entry =>
                {
                    var size = FormatCommercialStorageSize(entry.Disk.SizeBytes);
                    var mediaType = ResolveMediaTypeLabel(entry.Disk, entry.Metadata);
                    var connection = ResolveSimpleConnection(entry.Disk, entry.Metadata);
                    return $"{mediaType} {connection} — {size}";
                })
                .ToList();

            return string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca storage detail", ex);
            return "N/A";
        }
    }

    private sealed class InspectedDiskEntry
    {
        public required PhysicalDiskInfo Disk { get; init; }
        public required ManagementObject RawObject { get; init; }
        public StoragePhysicalMetadata? Metadata { get; init; }
    }

    private List<InspectedDiskEntry> QueryDisksWithMetadata(bool excludeRemovable)
    {
        var physicalMetadata = GetPhysicalDiskMetadata();
        var remainingMetadata = new List<StoragePhysicalMetadata>(physicalMetadata);

        using var diskSearcher = new ManagementObjectSearcher(
            "SELECT DeviceID, Index, Model, Size, MediaType, InterfaceType, PNPDeviceID, SerialNumber FROM Win32_DiskDrive");

        var diskObjects = diskSearcher.Get().Cast<ManagementObject>().ToList();
        var ordered = diskObjects
            .Select(item => new
            {
                RawObject = item,
                Disk = new PhysicalDiskInfo
                {
                    DeviceId = item["DeviceID"]?.ToString() ?? string.Empty,
                    Index = ParseInt(item["Index"]?.ToString()),
                    Model = item["Model"]?.ToString() ?? "Unknown Disk",
                    MediaType = item["MediaType"]?.ToString() ?? string.Empty,
                    SizeBytes = ParseUlong(item["Size"]),
                    InterfaceType = item["InterfaceType"]?.ToString() ?? string.Empty,
                    PnpDeviceId = item["PNPDeviceID"]?.ToString() ?? string.Empty,
                    SerialNumber = item["SerialNumber"]?.ToString() ?? string.Empty
                }
            })
            .OrderBy(x => x.Disk.Index)
            .ToList();

        var result = new List<InspectedDiskEntry>(ordered.Count);
        foreach (var entry in ordered)
        {
            var metadata = ResolvePhysicalMetadata(entry.Disk, remainingMetadata);
            if (metadata is not null)
            {
                remainingMetadata.Remove(metadata);
            }

            if (excludeRemovable && IsRemovableOrExternalDisk(entry.Disk, metadata))
            {
                continue;
            }

            result.Add(new InspectedDiskEntry
            {
                Disk = entry.Disk,
                RawObject = entry.RawObject,
                Metadata = metadata
            });
        }

        return result;
    }

    private static bool IsRemovableOrExternalDisk(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata)
    {
        if (metadata is not null && metadata.BusType is 7 or 12 or 13 or 15)
        {
            // 7=USB, 12=SD, 13=MMC, 15=File Backed Virtual (ISO/VHD)
            return true;
        }

        var iface = (disk.InterfaceType ?? string.Empty).ToLowerInvariant();
        var pnp = (disk.PnpDeviceId ?? string.Empty).ToLowerInvariant();
        var media = (disk.MediaType ?? string.Empty).ToLowerInvariant();
        var model = (disk.Model ?? string.Empty).ToLowerInvariant();

        if (iface.Contains("usb") || iface.Contains("1394") || iface.Contains("sd"))
        {
            return true;
        }

        if (pnp.Contains("usbstor") || pnp.Contains(@"usb\") || pnp.Contains("sdstorage") || pnp.Contains("msft") && model.Contains("virtual"))
        {
            return true;
        }

        if (media.Contains("removable") || media.Contains("external"))
        {
            return true;
        }

        return false;
    }

    private static string ResolveSimpleConnection(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata)
    {
        var pnp = disk.PnpDeviceId ?? string.Empty;
        var model = disk.Model ?? string.Empty;
        var iface = disk.InterfaceType ?? string.Empty;
        var loc = metadata?.PhysicalLocation ?? string.Empty;
        var friendly = metadata?.FriendlyName ?? string.Empty;
        var raw = $"{pnp} {model} {iface} {loc} {friendly}".ToLowerInvariant();

        if (metadata?.BusType == 17 || raw.Contains("nvme"))
        {
            return "M.2 NVMe";
        }

        if (raw.Contains("m.2 sata") || raw.Contains("m2 sata") || raw.Contains("ngff"))
        {
            return "M.2 SATA";
        }

        if (raw.Contains("sata iii") || raw.Contains("sata3") || raw.Contains("6gb/s"))
        {
            return "SATA III";
        }

        if (raw.Contains("sata ii") || raw.Contains("sata2") || raw.Contains("3gb/s"))
        {
            return "SATA II";
        }

        if (metadata?.BusType == 11 || raw.Contains("sata"))
        {
            return "SATA";
        }

        if (metadata?.BusType == 12 || raw.Contains("sd"))
        {
            return "eMMC / SD";
        }

        return string.IsNullOrWhiteSpace(iface) ? "Internal" : iface;
    }

    private List<StorageDriveInfo> BuildStorageDrives()
    {
        var result = new List<StorageDriveInfo>();

        try
        {
            var inspected = QueryDisksWithMetadata(excludeRemovable: false);

            foreach (var entry in inspected)
            {
                var disk = entry.Disk;
                var metadata = entry.Metadata;
                var volumes = GetLogicalVolumesForDisk(entry.RawObject);
                var totalDiskBytes = disk.SizeBytes > 0
                    ? disk.SizeBytes
                    : volumes.Aggregate<LogicalVolumeInfo, ulong>(0, (acc, v) => acc + v.SizeBytes);
                var mediaType = ResolveMediaTypeLabel(disk, metadata);
                if (IsRemovableOrExternalDisk(disk, metadata))
                {
                    mediaType = "USB / Removable";
                }
                var connectionType = ResolveConnectionTypeLabel(disk, metadata);
                var formFactor = ResolveFormFactorLabel(disk, metadata, connectionType);

                var volumeInfos = volumes
                    .OrderBy(x => x.DeviceId, StringComparer.OrdinalIgnoreCase)
                    .Select(v => new StorageVolumeInfo
                    {
                        DriveLetter = v.DeviceId.Replace(":", string.Empty),
                        Label = string.IsNullOrWhiteSpace(v.VolumeName) ? "Local Disk" : v.VolumeName,
                        FileSystem = v.FileSystem,
                        SizeBytes = v.SizeBytes,
                        FreeBytes = v.FreeBytes,
                        SizeText = FormatGb(v.SizeBytes, 1) + " GB",
                        FreeText = FormatGb(v.FreeBytes, 1) + " GB",
                        UsedPct = v.SizeBytes > 0
                            ? Math.Round(((double)(v.SizeBytes - v.FreeBytes) / v.SizeBytes) * 100d, 1)
                            : 0d
                    })
                    .ToList();

                result.Add(new StorageDriveInfo
                {
                    Index = disk.Index,
                    Model = disk.Model,
                    FriendlyName = metadata?.FriendlyName ?? disk.Model,
                    MediaType = mediaType,
                    Interface = connectionType,
                    FormFactor = formFactor,
                    SerialNumber = disk.SerialNumber,
                    SizeBytes = totalDiskBytes,
                    SizeText = FormatGb(totalDiskBytes, 1) + " GB",
                    Volumes = volumeInfos
                });
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca storage drives terstruktur", ex);
        }

        return result;
    }

    private List<DisplayAdapterInfo> BuildDisplayAdapters()
    {
        var result = new List<DisplayAdapterInfo>();

        try
        {
            var registryVram = BuildRegistryVramLookup();
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, AdapterRAM, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, VideoProcessor, AdapterDACType, InstalledDisplayDrivers, PNPDeviceID FROM Win32_VideoController");

            foreach (var adapter in searcher.Get().Cast<ManagementObject>())
            {
                var name = adapter["Name"]?.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var adapterRamBytes = ResolveAdapterVramBytes(name, adapter["AdapterRAM"], registryVram);
                var vramText = adapterRamBytes > 0 ? FormatMemory(adapterRamBytes) : "Shared";
                var adapterType = ClassifyGpu(name, adapter);
                var driverVersion = adapter["DriverVersion"]?.ToString() ?? string.Empty;

                var w = ParseInt(adapter["CurrentHorizontalResolution"]?.ToString());
                var h = ParseInt(adapter["CurrentVerticalResolution"]?.ToString());
                var refresh = ParseInt(adapter["CurrentRefreshRate"]?.ToString());
                var resolution = (w > 0 && h > 0)
                    ? $"{w} x {h}" + (refresh > 0 ? $" @ {refresh} Hz" : string.Empty)
                    : string.Empty;

                result.Add(new DisplayAdapterInfo
                {
                    Name = name,
                    VramText = vramText,
                    AdapterType = adapterType,
                    DriverVersion = driverVersion,
                    CurrentResolution = resolution,
                    IsPrimary = result.Count == 0
                });
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca display adapters terstruktur", ex);
        }

        return result;
    }

    /// <summary>
    /// Heuristic GPU classification: Intel/AMD integrated silicon naming -> Integrated,
    /// NVIDIA / discrete AMD naming -> Dedicated.
    /// </summary>
    private static string ClassifyGpu(string name, ManagementObject adapter)
    {
        var raw = (name ?? string.Empty).ToLowerInvariant();
        var pnp = (adapter["PNPDeviceID"]?.ToString() ?? string.Empty).ToLowerInvariant();

        // NVIDIA adapters are always dedicated.
        if (raw.Contains("nvidia") || raw.Contains("geforce") || raw.Contains("rtx") ||
            raw.Contains("gtx") || raw.Contains("quadro") || raw.Contains("tesla"))
        {
            return "Dedicated";
        }

        // AMD dedicated GPUs.
        if (raw.Contains("radeon rx") || raw.Contains("radeon pro") || raw.Contains("radeon vii") ||
            raw.Contains("firepro") || raw.Contains("radeon hd 5") || raw.Contains("radeon hd 7"))
        {
            return "Dedicated";
        }

        // Intel integrated families.
        if (raw.Contains("intel"))
        {
            if (raw.Contains("arc") || raw.Contains("iris xe max"))
            {
                return "Dedicated";
            }

            return "Integrated";
        }

        // AMD integrated (Radeon Graphics / Vega mobile APUs).
        if (raw.Contains("amd") || raw.Contains("radeon"))
        {
            if (raw.Contains("radeon graphics") || raw.Contains("vega") && raw.Contains("graphics") ||
                raw.Contains("radeon(tm) graphics"))
            {
                return "Integrated";
            }

            // APUs reported as "AMD Radeon" without discrete naming usually integrated.
            if (raw.Contains("radeon") && !raw.Contains("rx") && !raw.Contains("pro"))
            {
                return "Integrated";
            }
        }

        // Microsoft Basic Render / virtual -> Unknown.
        if (raw.Contains("microsoft") || raw.Contains("basic render"))
        {
            return "Unknown";
        }

        return "Unknown";
    }

    private MonitorInfo? BuildPrimaryMonitor()
    {
        try
        {
            var mode = new DevMode
            {
                DeviceName = string.Empty,
                FormName = string.Empty,
                Size = (short)Marshal.SizeOf<DevMode>()
            };

            if (EnumDisplaySettings(null, EnumCurrentSettings, ref mode))
            {
                var width = (int)mode.PelsWidth;
                var height = (int)mode.PelsHeight;
                if (width > 0 && height > 0)
                {
                    var tier = MapResolutionTier(width, height);
                    var refresh = (int)mode.DisplayFrequency;
                    var bpp = (int)mode.BitsPerPel;
                    return new MonitorInfo
                    {
                        Width = width,
                        Height = height,
                        RefreshRate = refresh,
                        BitsPerPixel = bpp,
                        ResolutionText = $"{width} x {height}" + (refresh > 0 ? $" @ {refresh} Hz" : string.Empty),
                        Tier = tier
                    };
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca monitor utama", ex);
        }

        return null;
    }

    private static string BuildDisplayGpuSummary(IReadOnlyList<DisplayAdapterInfo> adapters)
    {
        if (adapters.Count == 0)
        {
            return "N/A";
        }

        var primary = adapters.FirstOrDefault(a => a.IsPrimary) ?? adapters[0];
        return string.IsNullOrWhiteSpace(primary.AdapterType) || primary.AdapterType == "Unknown"
            ? primary.Name
            : $"{primary.Name} ({primary.AdapterType})";
    }

    private (string FriendlyUser, string CpuClock) ResolveFriendlyUserAndCpuClock(string cpuName)
    {
        var friendlyUser = Environment.UserName;
        try
        {
            var accountName = GetWmiValue("Win32_ComputerSystem", "UserName");
            if (!string.IsNullOrWhiteSpace(accountName))
            {
                foreach (var separator in new[] { '\\', '/', ';', '-' })
                {
                    var idx = accountName.LastIndexOf(separator);
                    if (idx >= 0 && idx < accountName.Length - 1)
                    {
                        friendlyUser = accountName.Substring(idx + 1);
                        break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca nama user ramah", ex);
        }

        var clock = string.Empty;
        if (!string.IsNullOrWhiteSpace(cpuName))
        {
            var atIdx = cpuName.LastIndexOf(" @ ", StringComparison.OrdinalIgnoreCase);
            if (atIdx >= 0 && atIdx < cpuName.Length - 1)
            {
                clock = cpuName.Substring(atIdx + 3).Trim();
            }
        }

        return (friendlyUser, clock);
    }

    private string DetectOnboardMemory()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT DeviceLocator, FormFactor FROM Win32_PhysicalMemory");
            var hasOnboardKeyword = false;
            foreach (var item in searcher.Get().Cast<ManagementObject>())
            {
                var locator = item["DeviceLocator"]?.ToString() ?? string.Empty;
                var formFactor = ParseInt(item["FormFactor"]?.ToString());
                if (locator.Contains("onboard", StringComparison.OrdinalIgnoreCase) ||
                    locator.Contains("on board", StringComparison.OrdinalIgnoreCase) ||
                    formFactor == 11)
                {
                    hasOnboardKeyword = true;
                    break;
                }
            }

            if (!hasOnboardKeyword)
            {
                return string.Empty;
            }

            var totalSlots = GetTotalMemorySlots();
            return totalSlots > 0
                ? $"Onboard memory terdeteksi, slot tambahan tersedia: {totalSlots} slot total."
                : "Onboard memory terdeteksi, slot tambahan tidak terdeteksi.";
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal deteksi onboard memory", ex);
            return string.Empty;
        }
    }

    private string BuildStorageSummary()
    {
        try
        {
            var inspected = QueryDisksWithMetadata(excludeRemovable: true);
            if (inspected.Count == 0)
            {
                return "N/A";
            }

            var output = new StringBuilder();

            for (var i = 0; i < inspected.Count; i++)
            {
                var entry = inspected[i];
                var disk = entry.Disk;
                var metadata = entry.Metadata;
                var volumes = GetLogicalVolumesForDisk(entry.RawObject);
                var totalDiskBytes = disk.SizeBytes > 0
                    ? disk.SizeBytes
                    : volumes.Aggregate<LogicalVolumeInfo, ulong>(0, (acc, v) => acc + v.SizeBytes);
                var mediaType = ResolveMediaTypeLabel(disk, metadata);
                var connectionType = ResolveConnectionTypeLabel(disk, metadata);
                var formFactor = ResolveFormFactorLabel(disk, metadata, connectionType);

                output.AppendLine($"Disk {disk.Index}");
                output.AppendLine($"Nama Disk = {disk.Model}");
                output.AppendLine($"Jenis Disk = {mediaType}");
                output.AppendLine($"Interface = {connectionType}");
                output.AppendLine($"Form Factor = {formFactor}");
                output.AppendLine($"Total Disk = {FormatCommercialStorageSize(totalDiskBytes)} ({FormatGb(totalDiskBytes, 1)} GB)");

                if (volumes.Count > 0)
                {
                    foreach (var volume in volumes.OrderBy(x => x.DeviceId, StringComparer.OrdinalIgnoreCase))
                    {
                        var volumeName = string.IsNullOrWhiteSpace(volume.VolumeName) ? "Local Disk" : volume.VolumeName;
                        var driveLetter = volume.DeviceId.Replace(":", string.Empty);
                        output.AppendLine(
                            $"{volumeName} ( {driveLetter} ) = {FormatGb(volume.SizeBytes, 1)} GB ({(string.IsNullOrWhiteSpace(volume.FileSystem) ? "N/A" : volume.FileSystem)})");
                    }

                    output.Length -= Environment.NewLine.Length;
                }

                if (i < inspected.Count - 1)
                {
                    output.AppendLine();
                    output.AppendLine();
                }
            }

            return output.ToString();
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca storage summary detail", ex);
            return "N/A";
        }
    }

    private List<StoragePhysicalMetadata> GetPhysicalDiskMetadata()
    {
        var result = new List<StoragePhysicalMetadata>();

        try
        {
            var scope = new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Storage");
            scope.Connect();
            var query = new ObjectQuery("SELECT FriendlyName, Model, SerialNumber, MediaType, BusType, Size, PhysicalLocation FROM MSFT_PhysicalDisk");
            using var searcher = new ManagementObjectSearcher(scope, query);

            foreach (var item in searcher.Get().Cast<ManagementObject>())
            {
                result.Add(new StoragePhysicalMetadata
                {
                    FriendlyName = item["FriendlyName"]?.ToString() ?? string.Empty,
                    Model = item["Model"]?.ToString() ?? string.Empty,
                    SerialNumber = item["SerialNumber"]?.ToString() ?? string.Empty,
                    MediaType = ParseInt(item["MediaType"]?.ToString()),
                    BusType = ParseInt(item["BusType"]?.ToString()),
                    SizeBytes = ParseUlong(item["Size"]),
                    PhysicalLocation = item["PhysicalLocation"]?.ToString() ?? string.Empty
                });
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca metadata disk dari MSFT_PhysicalDisk", ex);
        }

        return result;
    }

    private StoragePhysicalMetadata? ResolvePhysicalMetadata(PhysicalDiskInfo disk, List<StoragePhysicalMetadata> metadata)
    {
        if (metadata.Count == 0)
        {
            return null;
        }

        var diskSerial = NormalizeComparableText(disk.SerialNumber);
        if (!string.IsNullOrWhiteSpace(diskSerial))
        {
            var serialMatch = metadata.FirstOrDefault(m =>
                !string.IsNullOrWhiteSpace(m.SerialNumber) &&
                NormalizeComparableText(m.SerialNumber) == diskSerial);
            if (serialMatch is not null)
            {
                return serialMatch;
            }
        }

        var diskModel = NormalizeComparableText(disk.Model);
        var modelMatches = metadata
            .Where(m =>
            {
                var metaText = NormalizeComparableText($"{m.Model} {m.FriendlyName}");
                return !string.IsNullOrWhiteSpace(metaText) &&
                       (metaText.Contains(diskModel, StringComparison.Ordinal) ||
                        diskModel.Contains(metaText, StringComparison.Ordinal));
            })
            .OrderBy(m => GetSizeDistance(disk.SizeBytes, m.SizeBytes))
            .ToList();

        if (modelMatches.Count > 0)
        {
            return modelMatches[0];
        }

        var sizeMatch = metadata
            .OrderBy(m => GetSizeDistance(disk.SizeBytes, m.SizeBytes))
            .FirstOrDefault();

        if (sizeMatch is not null && IsSizeClose(disk.SizeBytes, sizeMatch.SizeBytes))
        {
            return sizeMatch;
        }

        return null;
    }

    private static double GetSizeDistance(ulong left, ulong right)
    {
        return Math.Abs((double)left - right);
    }

    private static bool IsSizeClose(ulong left, ulong right)
    {
        if (left == 0 || right == 0)
        {
            return false;
        }

        var diff = Math.Abs((double)left - right);
        var max = Math.Max((double)left, right);
        return diff / max <= 0.03d;
    }

    private static string NormalizeComparableText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var chars = text.Where(char.IsLetterOrDigit).ToArray();
        return new string(chars).ToUpperInvariant();
    }

    private string ResolveMediaTypeLabel(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata)
    {
        if (metadata is not null)
        {
            if (metadata.MediaType == 4)
            {
                return "SSD";
            }

            if (metadata.MediaType == 3)
            {
                return "HDD";
            }

            if (metadata.MediaType == 5)
            {
                return "SCM";
            }

            // NVMe drives are always solid-state even if MediaType is 0 (Unspecified).
            if (metadata.BusType == 17)
            {
                return "SSD";
            }
        }

        // Ignore generic Windows "Fixed hard disk media" boilerplate when classifying by name;
        // every SATA SSD also reports MediaType == "Fixed hard disk media" in Win32_DiskDrive.
        var modelAndMeta = $"{disk.Model} {metadata?.FriendlyName} {metadata?.Model} {disk.PnpDeviceId}".ToLowerInvariant();
        if (modelAndMeta.Contains("nvme") || modelAndMeta.Contains("ssd") || modelAndMeta.Contains("solid state") || modelAndMeta.Contains("emmc"))
        {
            return "SSD";
        }

        if (modelAndMeta.Contains("hdd") || modelAndMeta.Contains("7200rpm") || modelAndMeta.Contains("5400rpm") ||
            modelAndMeta.Contains("rotational") || modelAndMeta.Contains("westerndigital") && modelAndMeta.Contains("wd"))
        {
            return "HDD";
        }

        if ((modelAndMeta.Contains("m.2") || modelAndMeta.Contains("ngff")) &&
            !modelAndMeta.Contains("hdd") && !modelAndMeta.Contains("rpm"))
        {
            return "SSD";
        }

        return "Unknown";
    }

    private string ResolveConnectionTypeLabel(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata)
    {
        var busType = metadata is not null ? MapBusType(metadata.BusType) : string.Empty;
        if (!string.IsNullOrWhiteSpace(busType) && !busType.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            if (busType.Equals("SATA", StringComparison.OrdinalIgnoreCase))
            {
                var sataGen = DetectSataGeneration(disk, metadata);
                return string.IsNullOrWhiteSpace(sataGen) ? $"{busType} (Gen N/A)" : $"{busType} ({sataGen})";
            }

            return busType;
        }

        var source = $"{disk.Model} {disk.PnpDeviceId} {disk.InterfaceType}".ToLowerInvariant();
        if (source.Contains("nvme"))
        {
            return "NVMe";
        }

        if (source.Contains("sata"))
        {
            var sataGen = DetectSataGeneration(disk, metadata);
            return string.IsNullOrWhiteSpace(sataGen) ? "SATA (Gen N/A)" : $"SATA ({sataGen})";
        }

        return string.IsNullOrWhiteSpace(disk.InterfaceType) ? "Unknown" : disk.InterfaceType;
    }

    private static string DetectSataGeneration(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata)
    {
        var source = $"{disk.Model} {disk.PnpDeviceId} {metadata?.FriendlyName} {metadata?.Model}".ToLowerInvariant();
        if (source.Contains("sata iii") || source.Contains("sata3") || source.Contains("6gb/s"))
        {
            return "SATA III";
        }

        if (source.Contains("sata ii") || source.Contains("sata2") || source.Contains("3gb/s"))
        {
            return "SATA II";
        }

        if (source.Contains("sata i") || source.Contains("1.5gb/s"))
        {
            return "SATA I";
        }

        return string.Empty;
    }

    private static string ResolveFormFactorLabel(PhysicalDiskInfo disk, StoragePhysicalMetadata? metadata, string connectionLabel)
    {
        var source = $"{disk.Model} {disk.PnpDeviceId} {metadata?.FriendlyName} {metadata?.Model} {metadata?.PhysicalLocation}".ToLowerInvariant();
        var connection = connectionLabel.ToLowerInvariant();

        if (connection.Contains("nvme") || source.Contains("nvme"))
        {
            return "M.2 NVMe";
        }

        if (connection.Contains("sata") || source.Contains("sata"))
        {
            if (source.Contains("m.2") || source.Contains("ngff"))
            {
                return "M.2 SATA";
            }

            if (source.Contains("2.5"))
            {
                return "2.5\" SATA";
            }

            if (source.Contains("3.5"))
            {
                return "3.5\" SATA";
            }

            return "SATA (Form Factor tidak terdeteksi)";
        }

        if (connection.Contains("usb"))
        {
            return "External / USB";
        }

        if (connection.Contains("sas"))
        {
            return "SAS";
        }

        if (connection.Contains("raid"))
        {
            return "RAID";
        }

        return "Unknown";
    }

    private static string MapBusType(int busType)
    {
        return busType switch
        {
            1 => "SCSI",
            2 => "ATAPI",
            3 => "ATA",
            4 => "IEEE 1394",
            5 => "SSA",
            6 => "Fibre Channel",
            7 => "USB",
            8 => "RAID",
            9 => "iSCSI",
            10 => "SAS",
            11 => "SATA",
            12 => "SD",
            13 => "MMC",
            14 => "MAX",
            15 => "File Backed Virtual",
            16 => "Storage Spaces",
            17 => "NVMe",
            _ => "Unknown"
        };
    }

    private List<LogicalVolumeInfo> GetLogicalVolumesForDisk(ManagementObject diskObject)
    {
        var volumes = new Dictionary<string, LogicalVolumeInfo>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (diskObject is null)
            {
                return [];
            }

            // Use GetRelated() instead of "ASSOCIATORS OF" WQL query.
            // GetRelated() handles the association traversal internally via the
            // WMI COM API, completely avoiding the backslash-escaping pitfalls
            // of WQL string literals for device IDs like "\\.\PHYSICALDRIVE0".
            foreach (var partition in diskObject.GetRelated("Win32_DiskPartition").Cast<ManagementObject>())
            {
                using var partitionObj = partition;

                foreach (var logical in partitionObj.GetRelated("Win32_LogicalDisk").Cast<ManagementObject>())
                {
                    using var logicalObj = logical;

                    var deviceId = logicalObj["DeviceID"]?.ToString();
                    if (string.IsNullOrWhiteSpace(deviceId))
                    {
                        continue;
                    }

                    var driveType = ParseInt(logicalObj["DriveType"]?.ToString());
                    if (driveType > 0 && driveType != 3)
                    {
                        continue;
                    }

                    volumes[deviceId] = new LogicalVolumeInfo
                    {
                        DeviceId = deviceId,
                        VolumeName = logicalObj["VolumeName"]?.ToString() ?? string.Empty,
                        FileSystem = logicalObj["FileSystem"]?.ToString() ?? string.Empty,
                        SizeBytes = ParseUlong(logicalObj["Size"]),
                        FreeBytes = ParseUlong(logicalObj["FreeSpace"])
                    };
                }
            }
        }
        catch (Exception ex)
        {
            var diskDeviceId = diskObject?["DeviceID"]?.ToString() ?? "?";
            _logger.Error($"Gagal membaca volume untuk disk '{diskDeviceId}'", ex);
        }

        return volumes.Values.ToList();
    }

    private string GetVgaInfo()
    {
        try
        {
            var registryVram = BuildRegistryVramLookup();
            using var searcher = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController");
            var lines = new List<string>();

            foreach (var adapter in searcher.Get().Cast<ManagementObject>())
            {
                var name = adapter["Name"]?.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var adapterRamBytes = ResolveAdapterVramBytes(name, adapter["AdapterRAM"], registryVram);
                var vramText = adapterRamBytes > 0 ? FormatMemory(adapterRamBytes) : "Shared / N/A";
                var line = $"{name}, VRAM {vramText}";

                if (!lines.Contains(line, StringComparer.OrdinalIgnoreCase))
                {
                    lines.Add(line);
                }
            }

            return lines.Count == 0 ? "N/A" : string.Join(Environment.NewLine, lines);
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca VGA info", ex);
            return "N/A";
        }
    }

    private string GetLcdInfo()
    {
        try
        {
            var mode = new DevMode
            {
                DeviceName = string.Empty,
                FormName = string.Empty,
                Size = (short)Marshal.SizeOf<DevMode>()
            };

            if (EnumDisplaySettings(null, EnumCurrentSettings, ref mode))
            {
                var width = (int)mode.PelsWidth;
                var height = (int)mode.PelsHeight;
                if (width > 0 && height > 0)
                {
                    return $"Resolusi Layar {width} x {height} {MapResolutionTier(width, height)}";
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca resolusi layar via WinAPI", ex);
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController");

            foreach (var item in searcher.Get().Cast<ManagementObject>())
            {
                var width = ParseInt(item["CurrentHorizontalResolution"]?.ToString());
                var height = ParseInt(item["CurrentVerticalResolution"]?.ToString());
                if (width > 0 && height > 0)
                {
                    return $"Resolusi Layar {width} x {height} {MapResolutionTier(width, height)}";
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca resolusi layar via WMI", ex);
        }

        return "N/A";
    }

    private static string MapResolutionTier(int width, int height)
    {
        var maxSide = Math.Max(width, height);
        var minSide = Math.Min(width, height);

        if (maxSide >= 3840 || minSide >= 2160)
        {
            return "(UHD / 4K)";
        }

        if (maxSide >= 2560 || minSide >= 1440)
        {
            return "(QHD / 2K)";
        }

        if (maxSide >= 1920 || minSide >= 1080)
        {
            return "(FHD)";
        }

        if (maxSide >= 1600 || minSide >= 900)
        {
            return "(HD+)";
        }

        if (maxSide >= 1366 || minSide >= 768)
        {
            return "(HD)";
        }

        return "(SD)";
    }

    private static string FormatGb(ulong bytes, int decimals = 0)
    {
        return (bytes / 1024d / 1024d / 1024d).ToString($"F{decimals}", CultureInfo.InvariantCulture);
    }

    internal static string FormatCommercialStorageSize(ulong bytes)
    {
        if (bytes == 0)
        {
            return "0 GB";
        }

        // Manufacturers size drives in decimal SI units (1 GB = 1,000,000,000 bytes).
        var decimalGb = bytes / 1_000_000_000d;
        var tiers = new (double TargetGb, string Label)[]
        {
            (32d, "32 GB"),
            (64d, "64 GB"),
            (120d, "120 GB"),
            (128d, "128 GB"),
            (160d, "160 GB"),
            (240d, "240 GB"),
            (250d, "250 GB"),
            (256d, "256 GB"),
            (320d, "320 GB"),
            (480d, "480 GB"),
            (500d, "500 GB"),
            (512d, "512 GB"),
            (750d, "750 GB"),
            (1000d, "1 TB"),
            (1024d, "1 TB"),
            (1500d, "1.5 TB"),
            (2000d, "2 TB"),
            (2048d, "2 TB"),
            (4000d, "4 TB")
        };

        foreach (var tier in tiers)
        {
            if (Math.Abs(decimalGb - tier.TargetGb) <= tier.TargetGb * 0.055d)
            {
                return tier.Label;
            }
        }

        if (decimalGb >= 950d)
        {
            return $"{(decimalGb / 1000d).ToString("0.#", CultureInfo.InvariantCulture)} TB";
        }

        return $"{Math.Round(decimalGb).ToString("F0", CultureInfo.InvariantCulture)} GB";
    }

    private static string FormatMemory(ulong bytes)
    {
        var gb = bytes / 1024d / 1024d / 1024d;
        if (gb >= 1)
        {
            return $"{gb.ToString("F1", CultureInfo.InvariantCulture)} GB";
        }

        var mb = bytes / 1024d / 1024d;
        return $"{mb.ToString("F0", CultureInfo.InvariantCulture)} MB";
    }

    internal static bool IsPlaceholderSerial(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var s = raw.Trim();
        var u = s.ToUpperInvariant();
        if (u is "-" or "--" or "N/A" or "NA" or "NONE" or "NULL" or "UNKNOWN"
            or "DEFAULT STRING" or "TO BE FILLED BY O.E.M." or "TO BE FILLED BY OEM"
            or "SYSTEM SERIAL NUMBER" or "CHASSIS SERIAL NUMBER" or "NOT SPECIFIED"
            or "NOT APPLICABLE" or "INVALID" or "0123456789" or "123456789")
        {
            return true;
        }

        if (u.Contains("TO BE FILLED", StringComparison.Ordinal) ||
            u.Contains("DEFAULT STRING", StringComparison.Ordinal))
        {
            return true;
        }

        return s.All(c => c is '-' or '.' or '0' or 'X' or 'x' or '*' or '_');
    }

    private static string ResolveFriendlySystemModel(string manufacturer, string rawModel, string productVersion)
    {
        var cleanModel = rawModel.Trim();
        var cleanVer = productVersion.Trim();
        var verLower = cleanVer.ToLowerInvariant();
        var verIsGeneric = string.IsNullOrWhiteSpace(cleanVer)
            || verLower is "none" or "n/a" or "na" or "default string" or "type1productconfigid" or "system version" or "not specified"
            || verLower.StartsWith("1.", StringComparison.Ordinal)
            || verLower.StartsWith("v1.", StringComparison.Ordinal)
            || cleanVer.All(c => char.IsDigit(c) || c == '.');

        if (!verIsGeneric)
        {
            if (string.IsNullOrWhiteSpace(cleanModel))
            {
                return cleanVer;
            }

            if (!cleanModel.Contains(cleanVer, StringComparison.OrdinalIgnoreCase))
            {
                return $"{cleanVer} · {cleanModel}";
            }
        }

        if (!string.IsNullOrWhiteSpace(cleanModel))
        {
            if (!string.IsNullOrWhiteSpace(manufacturer) &&
                !cleanModel.Contains(manufacturer.Trim(), StringComparison.OrdinalIgnoreCase) &&
                !manufacturer.Contains("lenovo", StringComparison.OrdinalIgnoreCase))
            {
                return $"{manufacturer.Trim()} {cleanModel}".Trim();
            }

            return cleanModel;
        }

        return "N/A";
    }

    private Dictionary<string, ulong> BuildRegistryVramLookup()
    {
        var map = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        try
        {
            const string classPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var classKey = Registry.LocalMachine.OpenSubKey(classPath);
            if (classKey is null)
            {
                return map;
            }

            foreach (var subName in classKey.GetSubKeyNames())
            {
                if (!subName.All(char.IsDigit))
                {
                    continue;
                }

                try
                {
                    using var sub = classKey.OpenSubKey(subName);
                    if (sub is null)
                    {
                        continue;
                    }

                    var driverDesc = sub.GetValue("DriverDesc")?.ToString();
                    var memObj = sub.GetValue("HardwareInformation.qwMemorySize");
                    ulong bytes = memObj switch
                    {
                        long l when l > 0 => (ulong)l,
                        ulong u => u,
                        int i when i > 0 => (ulong)i,
                        uint ui => ui,
                        byte[] rawBytes when rawBytes.Length >= 8 => BitConverter.ToUInt64(rawBytes, 0),
                        byte[] rawBytes when rawBytes.Length == 4 => BitConverter.ToUInt32(rawBytes, 0),
                        _ => 0
                    };

                    if (!string.IsNullOrWhiteSpace(driverDesc) && bytes > 0)
                    {
                        map[driverDesc.Trim()] = bytes;
                    }
                }
                catch
                {
                    // Skip unreadable display driver subkey.
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Gagal membaca VRAM 64-bit dari registry", ex);
        }

        return map;
    }

    private ulong ResolveAdapterVramBytes(string adapterName, object? wmiAdapterRam, Dictionary<string, ulong> registryVram)
    {
        var wmiBytes = ParseUlong(wmiAdapterRam);
        if (registryVram.TryGetValue(adapterName.Trim(), out var regBytes) && regBytes > wmiBytes)
        {
            return regBytes;
        }

        return wmiBytes;
    }

    private static int ParseInt(string? value)
    {
        return int.TryParse(value, out var result) ? result : 0;
    }

    private static ulong ParseUlong(object? value)
    {
        if (value is null)
        {
            return 0;
        }

        return value switch
        {
            ulong ulongValue => ulongValue,
            long longValue when longValue > 0 => (ulong)longValue,
            uint uintValue => uintValue,
            int intValue when intValue > 0 => (ulong)intValue,
            _ => ulong.TryParse(value.ToString(), out var parsed) ? parsed : 0
        };
    }

    private static string MapDdrType(int smbiosType)
    {
        return smbiosType switch
        {
            20 => "DDR",
            21 => "DDR2",
            24 => "DDR3",
            26 => "DDR4",
            34 => "DDR5",
            _ => string.Empty
        };
    }

    private string? GetWmiValue(string className, string propertyName)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher($"SELECT {propertyName} FROM {className}");
            foreach (var obj in searcher.Get().Cast<ManagementObject>())
            {
                return obj[propertyName]?.ToString();
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"WMI query gagal: {className}.{propertyName}", ex);
        }

        return null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DevMode devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct DevMode
    {
        private const int CchDeviceName = 32;
        private const int CchFormName = 32;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchDeviceName)]
        public string DeviceName;
        public short SpecVersion;
        public short DriverVersion;
        public short Size;
        public short DriverExtra;
        public int Fields;
        public int PositionX;
        public int PositionY;
        public int DisplayOrientation;
        public int DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchFormName)]
        public string FormName;
        public short LogPixels;
        public int BitsPerPel;
        public int PelsWidth;
        public int PelsHeight;
        public int DisplayFlags;
        public int DisplayFrequency;
        public int ICMMethod;
        public int ICMIntent;
        public int MediaType;
        public int DitherType;
        public int Reserved1;
        public int Reserved2;
        public int PanningWidth;
        public int PanningHeight;
    }

    private sealed class PhysicalDiskInfo
    {
        public string DeviceId { get; init; } = string.Empty;
        public int Index { get; init; }
        public string Model { get; init; } = string.Empty;
        public string MediaType { get; init; } = string.Empty;
        public ulong SizeBytes { get; init; }
        public string InterfaceType { get; init; } = string.Empty;
        public string PnpDeviceId { get; init; } = string.Empty;
        public string SerialNumber { get; init; } = string.Empty;
    }

    private sealed class LogicalVolumeInfo
    {
        public string DeviceId { get; init; } = string.Empty;
        public string VolumeName { get; init; } = string.Empty;
        public string FileSystem { get; init; } = string.Empty;
        public ulong SizeBytes { get; init; }
        public ulong FreeBytes { get; init; }
    }

    private sealed class StoragePhysicalMetadata
    {
        public string FriendlyName { get; init; } = string.Empty;
        public string Model { get; init; } = string.Empty;
        public string SerialNumber { get; init; } = string.Empty;
        public int MediaType { get; init; }
        public int BusType { get; init; }
        public ulong SizeBytes { get; init; }
        public string PhysicalLocation { get; init; } = string.Empty;
    }

    private sealed class RamDetailInfo
    {
        public string Installed { get; init; } = string.Empty;
        public string SlotsUsed { get; init; } = string.Empty;
        public string SlotsFree { get; init; } = string.Empty;
        public string TotalSlots { get; init; } = string.Empty;
        public string Speed { get; init; } = string.Empty;
        public string Technology { get; init; } = string.Empty;
    }
}
