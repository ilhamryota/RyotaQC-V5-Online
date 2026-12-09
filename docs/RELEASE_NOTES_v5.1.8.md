# RyotaQC V5 EsteraOne v5.1.8

Pembaruan menyeluruh untuk memperbaiki keakuratan deteksi perangkat keras, menyempurnakan alat uji QC bawaan, menghadirkan edisi Installer Windows dan Portable USB dalam satu rilis resmi, serta merombak antarmuka menu About dan layar utama.

## Perbaikan Akurasi Hardware & Isolasi Portable
- **Deteksi Storage NVMe / SSD / HDD**: Membaca `MSFT_PhysicalDisk` (`MediaType`) agar SSD SATA dan M.2 tidak lagi terbaca sebagai HDD, menghilangkan fallback `default to SSD`, mengecualikan drive USB / flashdisk / SD card agar aman dipakai dari flashdisk portable, dan menstandarkan kapasitas komersial (`128 GB`, `256 GB`, `512 GB`, `1 TB`).
- **Pembacaan Model, Serial & VRAM**: Menarik nama model seri laptop (`Win32_ComputerSystemProduct.Version`) untuk ThinkPad/HP/Dell, menyaring string placeholder BIOS (`Default string`, `To be filled by O.E.M.`, `N/A`, `-`), membaca VRAM GPU di atas 4 GB dari registry 64-bit, dan menyeragamkan format angka dengan titik (`8.0 GB`).
- **Isolasi Installer vs Portable USB**: Memindahkan `app.log` serta file sementara battery health ke `%LOCALAPPDATA%\RyotaQC`, menjaga `appsettings.json` portable di `App\Config\` (aman jika read-only), mematikan pendaftaran startup Windows secara paksa di mode portable, mengabaikan cache `HDSentinel.sta` lama sebelum sesi berjalan, serta membersihkan folder `tools/remote/` dari paket rilis.

## Peningkatan Uji Komponen QC & Antrean ERP
- **Pratinjau & Edit Spek Hardware**: Panel sebelum **Kirim ke ERP** menampilkan dan mengizinkan koreksi CPU, RAM, Storage SSD, Storage HDD, VGA, Layar, serta SN BIOS.
- **Uji Komponen Lebih Cepat & Akurat**:
  - **Live Webcam Preview** langsung di dalam aplikasi via `FlashCap` (beserta pilihan kamera & tombol cadangan Windows Camera).
  - **Mic Test** dengan VU Meter langsung dan validasi amplitudo suara nyata agar mikrofon mati tidak lolos otomatis.
  - **Touchscreen Swipe** mendukung usap jari kontinu untuk mengecek 96 kotak dalam hitungan detik.
  - **Touchpad Test** membuka kembali pencatatan klik kanan dan membatasi elemen jejak garis agar tetap ringan.
  - **Battery Health & Report**: Mendukung pembacaan baterai ganda ThinkPad dan menjaga status Fail dari teknisi tidak tertimpa menjadi Pass.
- **Validasi ERP & Antrean Live**: Menambahkan tab **Antrean Live** di jendela Hubungkan ke ERP, memblokir unit berstatus `SOLD` sejak awal pencarian, mewajibkan kelengkapan parameter saat mengirim status `LULUS` (simpan parsial tetap bisa untuk `SERVICE`/`RETUR`/`RUNNING_TEST`), menyelaraskan kolom Kanban vs status database di `ryota-qc-hub`, serta memblokir SN duplikat aktif.

## Tampilan Utama, Audio SFX & Rombak Menu About
- **Salin SN & Mute SFX Sinkron**: Menambahkan ikon salin Serial Number pada kartu beranda, menyatukan tombol speaker yang tadinya bertumpuk, menyimpan status mute ke konfigurasi, serta membisukan seluruh efek suara navigasi dan menu saat Mute aktif tanpa mengganggu tes Audio/Mic QC.
- **Pencarian di System Information**: Kotak pencarian langsung memfilter CPU, RAM, Disk, GPU, dan detail sistem.
- **Redesign Menu About**: Tata letak 2 kolom modern menampilkan logo aplikasi yang bekerja penuh, badge edisi (`Installer x64` / `Portable USB`), profil author **IlhamRyota**, serta kontributor **Aji Eka** yang terhubung ke `https://github.com/jiekam`.

---
**Versi:** 5.1.8  
**Tanggal:** 09 Desember 2026  
**Rilis:** RyotaQC V5 EsteraOne v5.1.8
