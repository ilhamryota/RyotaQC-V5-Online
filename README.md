# RyotaQC V5 Online

<div align="center">

![Main Menu](docs/main-menu.png)

**Aplikasi Quality Control (QC) untuk teknisi perbaikan & refurbish laptop Windows.**

Dibangun dengan C# + WPF + MVVM · .NET 10 · Auto-update dari GitHub Releases

</div>

---

## Tentang Project

**RyotaQC V5 Online** adalah aplikasi desktop Windows yang membantu teknisi QC melakukan checklist pengujian laptop secara terstruktur, lengkap dengan report PDF, sinkronisasi ke ERP, dan auto-update otomatis.

## Cara Install (untuk teknisi / user)

> **Jangan** menjalankan `RyotaQC.App.exe` langsung dari folder repo/backup — itu
> bukan cara install, dan bisa memunculkan error *"This app can't run on your PC"*.

1. Buka halaman **Releases**: https://github.com/ilhamryota/RyotaQC-V5-Online/releases/latest
2. Unduh **`RyotaQC-V5-Setup-x64-v5.1.8.exe`** (atau **`RyotaQC-V5-Portable-win-x64-v5.1.8.zip`** untuk flashdisk portable) dan **`SHA256SUMS.txt`**
3. Verifikasi unduhan (wajib — unduhan terpotong adalah penyebab umum error "can't run"):
   ```powershell
   Get-FileHash .\RyotaQC-V5-Setup-x64-v5.1.8.exe -Algorithm SHA256
   ```
   Cocokkan hasilnya dengan baris di `SHA256SUMS.txt`.
4. Tutup aplikasi RyotaQC bila sedang berjalan
5. Klik kanan installer → **Run as administrator** → tunggu sampai selesai
6. Buka aplikasi dan pastikan nomor versi di menu utama sudah **v5.1.8**

> User yang masih di v5.0.2 / v5.0.3 / v5.0.4 / v5.0.5 **wajib** update manual
> sekali (langkah di atas) — auto-update dari versi-versi itu tidak akan berhasil,
> karena installer-nya berisi aplikasi versi lama. Detail: `docs\UPDATE_AND_INTEGRATION_GUIDE.md`
>
> User yang **sudah di v5.0.6 atau lebih baru** tidak perlu langkah di atas lagi —
> cukup buka aplikasi lalu ikuti popup update:
> 1. Klik **"Update Sekarang"** → tunggu unduhan + verifikasi selesai.
> 2. Muncul pilihan **"Ingin update sekarang atau nanti?"**
>    - **Install Sekarang** → setujui UAC → aplikasi menutup, memasang versi baru,
>      lalu terbuka kembali sendiri dan menampilkan **"Update berhasil"** dengan
>      pilihan **Restart aplikasi? Ya/Tidak**.
>    - **Nanti** → aplikasi tetap bisa dipakai di versi sekarang; tawaran yang sama
>      muncul lagi setiap aplikasi dibuka.
>
> Jika instalasi gagal, aplikasi sekarang **memberi tahu** (kode keluar installer +
> path log) dan file update tetap tersimpan di
> `%LOCALAPPDATA%\RyotaQC\updates\` sehingga bisa dicoba lagi tanpa mengunduh ulang.

## 4 Menu Utama

| # | Menu | Fungsi |
|---|------|--------|
| 1 | **System Information** | Informasi hardware real dari WMI: CPU, OS, RAM, Storage, GPU, serial number |
| 2 | **Wallpaper Desktop** | Set wallpaper desktop standar RyotaQC dengan 1 klik |
| 3 | **Software Licensing** | Buka MAS activation script sebagai administrator |
| 4 | **Quality Control** | Checklist 14 test laptop + sinkronisasi hasil ke ERP database |

## Quality Control — 14 Test

LCD Test, Storage Health, Battery Health, Battery Report, Keyboard Test, Audio Test, Benchmark, Camera, Touchscreen Test, Port Test, Touchpad, WiFi, Backlight, Mic.

Setiap test punya popup hasil seragam: **OK** (hijau) / **Optional** (abu-abu) / **Fail** (merah + catatan).
Shortcut: **Enter = OK**, **Space = Optional**, **Esc = Fail**.

Sebelum hasil dikirim ke ERP, parameter wajib harus lengkap: **Skor Fisik**, **Tipe/Model Laptop**, **Kelengkapan**, LCD, Storage Health, Battery Health, Battery Report, Keyboard, Audio, Port, Touchpad, WiFi, Mic, Benchmark, dan Camera. Backlight & Touchscreen opsional (otomatis `-`). Jika ada yang kosong, pengiriman ditolak dengan popup **"GAGAL Kirim ke ERP"** yang menyebutkan item yang belum diisi.

Tester QC **wajib dipilih** dan datanya ditarik langsung dari user ERP; tester baru bisa didaftarkan dari popup dan langsung tersimpan di database ERP. Tester terpilih otomatis mengisi kolom **Tester QC** pada kanban.

Storage NVMe/SSD/M.2 NVMe otomatis masuk kolom **Storage SSD**, sedangkan HDD/SATA masuk **Storage HDD**.

Hasil QC bisa:
- Disimpan sebagai **PDF** (QuestPDF)
- Disimpan sebagai **Notepad**
- **Sync ke ERP Hub** (`http://109.123.239.163:8005`) untuk update database pusat

## Fitur Auto-Update (Wajib)

Aplikasi **otomatis cek update** 5 detik setelah dibuka. Jika ada versi baru:
- Popup **"Update Wajib"** muncul
- User **tidak bisa menutup** popup sampai update selesai
- User klik "Update Sekarang" → download → restart otomatis

**Versi user tidak bisa dipakai sampai update versi terbaru diinstal.**

## Tech Stack

| Komponen | Teknologi |
|----------|-----------|
| Bahasa | C# 13 (.NET 10) |
| UI | WPF + MVVM |
| MVVM Toolkit | CommunityToolkit.Mvvm 8.4.2 |
| DI | Microsoft.Extensions.DependencyInjection 9.0.8 |
| PDF | QuestPDF 2025.7.4 |
| System Info | System.Management (WMI) |
| Target | Windows 10/11 x64 |

## Branch Strategy

| Branch | Isi | Untuk Siapa |
|--------|-----|-------------|
| **`Development`** | Source code project | Developer |
| **`Production`** | EXE self-contained siap pakai | User / teknisi |

## Cara Build Portable (flashdisk)

Jalankan dari PowerShell di folder utama proyek.

```powershell
# 1. Publish aplikasi ke staging
.\scripts\01-publish-release.ps1 -Version 5.1.8

# 2. Buat folder USB dan ZIP portable
.\scripts\03-build-portable.ps1 -Version 5.1.8 -CreateZip
```

Hasil build ada di `release\portable\`.

- `RyotaQC-V5-Portable-win-x64-v5.1.8\` — salin seluruh folder ke flashdisk, lalu buka `RyotaQC.exe`.
- `RyotaQC-V5-Portable-win-x64-v5.1.8.zip` — paket update portable untuk GitHub Releases.

Saat teknisi memilih **Perbarui portable**, aplikasi memverifikasi ZIP dan mengekstraknya ke folder sementara di flashdisk. Setelah aplikasi ditutup, updater mengganti folder `App` dan membuka RyotaQC kembali. [Panduan distribusi dan update portable](docs/release-packaging.md)

## Cara Build Rilis (pipeline resmi)

Selalu pakai pipeline di bawah — **jangan** compile installer langsung dari
folder `publish\` buatan tangan:

```powershell
# 1. Publish aplikasi + staging payload ke release\staging\RyotaQC-V5
powershell -File scripts\01-publish-release.ps1 -Version 5.0.9

# 2. Compile Setup EXE (script ini MENOLAK jalan kalau versi payload != versi rilis)
powershell -File scripts\02-build-setup.ps1 -Version 5.0.9 `
  -InnoCompilerPath "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"

# 3. ZIP update (isi di root, tanpa wrapper folder) + SHA256SUMS.txt
powershell -File scripts\04-build-update-zip.ps1 -Version 5.0.9
```

Hasil ada di `release\`:
- `RyotaQC-V5-Setup-x64-v5.0.9.exe` — installer
- `RyotaQC-V5-Update-v5.0.9.zip` — paket auto-update
- `SHA256SUMS.txt` — checksum, di-upload juga ke release

**Penting:** semua `#define` di `installer\RyotaQC.Setup.iss` dibungkus
`#ifndef`. Tanpa itu, nilai `/D...` dari command line **diabaikan** oleh Inno
Setup dan installer bisa berisi aplikasi versi lama — inilah bug yang membuat
rilis v5.0.3 / v5.0.4 / v5.0.5 tidak pernah benar-benar meng-update aplikasi.

## Versi

- Versi saat ini: **5.1.8**
- Setiap update naik 1 angka di belakang: 5.0.2 → 5.0.3 → 5.0.4 ...
- Versi ditampilkan di menu utama aplikasi.

## Lisensi & Credits

- **Author:** IlhamRyota
- **Contributor:** [Aji Eka](https://github.com/jiekam) (Portable Edition, Updater & Uninstaller)
- **Copyright:** © RyotaQC V5
- Repo: https://github.com/ilhamryota/RyotaQC-V5-Online

---

<div align="center">

**RYOTAQC V5 ONLINE**

Dibuat oleh **IllhamRyota**

</div>
