# RyotaQC V5 Packaging (Setup EXE + Portable)

## Ringkas
Urutan paling aman:
1. Publish dan staging release.
2. Build Setup EXE (Inno Setup).
3. Build Portable folder (opsional ZIP).

## Prasyarat
1. .NET SDK 10 terpasang.
2. Inno Setup 6 terpasang (untuk Setup EXE).
3. Jalankan PowerShell dari root project.

## 1) Publish release + staging
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\01-publish-release.ps1 -Version 5.1.7
```

Output utama:
- `release\staging\RyotaQC-V5\`

## 2) Build Setup EXE (Inno Setup)
Jika Inno Setup terinstall default:
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\02-build-setup.ps1 -Version 5.1.7
```

Jika lokasi `ISCC.exe` custom:
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\02-build-setup.ps1 -Version 5.1.7 -InnoCompilerPath "C:\Path\To\ISCC.exe"
```

Output:
- `release\RyotaQC-V5-Setup-x64-v5.1.7.exe`

## 3) Build Portable
Untuk membuat paket USB secara lokal, jalankan langkah 1 dan 3 dengan versi yang sama dengan proyek. Inno Setup hanya diperlukan untuk langkah 2.

### Opsi cepat (direkomendasikan): folder portable
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\03-build-portable.ps1 -Version 5.1.7
```

Output:
- `release\portable\RyotaQC-V5-Portable-win-x64-v5.1.7\`

### Opsi tambahan: sekalian ZIP
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\03-build-portable.ps1 -Version 5.1.7 -CreateZip
```

Output tambahan:
- `release\portable\RyotaQC-V5-Portable-win-x64-v5.1.7.zip`

### Distribusi ke flashdisk

1. Ekstrak ZIP ke folder `RyotaQC` di komputer master. Isinya adalah **RyotaQC.exe**, **Uninstall RyotaQC.exe**, dan folder **App**. Salin folder `RyotaQC` tersebut ke flashdisk.
2. Klik dua kali **RyotaQC.exe** untuk membuka aplikasi. Folder `App` berisi program, tool QC, konfigurasi, dan penanda mode portable.
3. Saat dibuka, RyotaQC mengecek versi terbaru di GitHub Releases. Teknisi juga dapat membuka menu pengaturan untuk mengeceknya. Untuk rilis baru, pilih **Perbarui portable**. Aplikasi mengunduh ZIP portable dan memeriksa SHA-256, mengganti folder `App` pada salinan yang sedang berjalan, lalu membuka kembali RyotaQC. Pengaturan lokal dan file tambahan di `App` dibawa ke versi baru. Biarkan flashdisk terpasang hingga aplikasi terbuka lagi.
4. Setelah master diperbarui, tutup RyotaQC lalu salin paket lengkap ke flashdisk lain. Simpan laporan pribadi di luar folder program agar aman saat mengganti paket secara manual. Draf QC berada di `%LOCALAPPDATA%\RyotaQC` pada laptop masing-masing.
5. Untuk menghapus, tutup RyotaQC lalu buka **Uninstall RyotaQC.exe**. Periksa lokasi portable dan hasil deteksi instalasi Windows sebelum mengonfirmasi. Jika ada instalasi Setup, uninstaller Windows dibuka. Salinan portable beserta isi `App` dihapus setelah konfirmasi, termasuk jika proses uninstall Windows dibatalkan. File lain di luar paket tetap tersimpan.

Push ke branch pribadi membuat artefak **RyotaQC-Portable-USB** di GitHub Actions. Nama branch bebas selain `Production` dan `Development`. Unduh artefak dan buka ZIP portable di dalamnya. Workflow rilis untuk tag `v*` juga menyertakan ZIP portable dan checksum pada GitHub Release.

## Catatan penting
1. Folder `tools\` otomatis ikut ke paket release.
2. Portable besar karena isi tool installer.
3. Untuk nama Publisher trusted di Windows, tetap perlu code-signing certificate.
