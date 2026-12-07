# RyotaQC V5 EsteraOne v5.1.7 — Persistensi Checklist 2 Arah & Pencarian Via Serial Number

Pembaruan RyotaQC V5 Online dan Ryota QC Hub agar progres QC tetap tersimpan saat aplikasi ditutup/dibuka kembali serta mendukung pencarian langsung berbasis Serial Number (SN).

## 1. Persistensi 2 Arah (Tutup & Buka Ulang Tanpa Reset ke 0)
- **Hidratasi Otomatis dari Database ERP**: Saat menghubungkan unit (`Via No PO`, `Via Kode Unit`, maupun `Via Serial Number`), aplikasi langsung menarik data checklist `qcData.tests`, nilai persentase (`Storage Health`, `Battery Health`, `Battery Report`, `Skor Fisik`), `Tipe/Model`, dan `Kelengkapan` dari EsteraOne ERP sehingga progres sebelumnya otomatis terisi.
- **Draft Lokal & Sesi Terakhir (`%LocalAppData%\RyotaQC`)**: Setiap perubahan checklist, catatan, dan unit aktif langsung tersimpan lokal per unit (`drafts/<kode>.json`) serta `last_session.json`. Jika aplikasi ditutup sebelum klik **Kirim ke ERP**, saat dibuka ulang seluruh progres dan koneksi unit otomatis dipulihkan.
- **Isolasi Ganti Unit**: Saat berpindah ke unit yang berbeda, state unit sebelumnya disimpan lalu layar di-reset bersih sebelum memuat data unit baru.

## 2. Menu Dedicated Pencarian "Via Serial Number"
- Jendela **Hubungkan ke ERP** kini menyediakan tab **Via Serial Number** di samping **Via No PO** dan **Via Kode Unit**.
- Endpoint `/api/v1/qc/unit-info/:code?mode=sn` pada `Ryota QC Hub` mencocokkan `serialNumber` secara presisi dengan prioritas unit aktif (`QC_QUEUE` / `QC_PROCESS`) dan menampilkan detail `Kode Unit`, `Pra-QC Code`, `No PO`, `Tujuan`, serta `Status` sebelum koneksi dikonfirmasi.

---
**Versi:** 5.1.7  
**Tanggal:** 07 Desember 2026  
**Rilis:** RyotaQC V5 EsteraOne v5.1.7
