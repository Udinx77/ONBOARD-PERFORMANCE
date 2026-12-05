# Desain: status perangkat dan availability

Tanggal: 4 Desember 2026. Status: disetujui pemakai pada 5 Desember 2026.

## Maksud

Angka availability dan status di dashboard harus mengikuti satu aturan yang disepakati. Saat ini kode, dokumen `RequirementsAvailability.md`, dan harapan pemakai berbeda satu sama lain, dan durasi RTO di dashboard bisa berbeda di tiap layar.

## Aturan

Satu scan mengirim 5 paket ping ke satu IP.

| Paket diterima | Nilai tersimpan | Label tampil | Dihitung |
|---|---|---|---|
| 5 | `Green` | Reply | Uptime |
| 1 sampai 4 | `Yellow` | Intermittent | Uptime |
| 0, belum 5 menit berturut-turut | `Orange` | Putus < 5 menit | Downtime |
| 0, sudah 5 menit atau lebih | `Red` | RTO | Downtime |

Downtime dihitung sejak scan gagal pertama. Satu paket yang diterima mengakhiri keadaan putus.

Cara hitung tidak berubah: `availability = uptime / (uptime + downtime) x 100%`. Hasil satu scan berlaku sampai scan berikutnya. Jam istirahat, unit delay atau BD, dan jeda antar-scan lebih dari `MAX_OBSERVATION_GAP_SECONDS` tetap tidak dihitung.

Perangkat G dalam mode ping mengikuti aturan yang sama. Mode satelit tidak berubah.

## Tujuan

1. Aturan di atas menjadi perilaku bawaan aplikasi.
2. Durasi RTO sama di semua browser dan berasal dari data server.
3. Label status di layar dan laporan memakai istilah yang sama.
4. Aturan status dilindungi test otomatis.
5. Dokumen requirement cocok dengan kode.

## Bukan tujuan

- Menghitung ulang data lama.
- Memperbaiki daftar unit BD yang terhapus, halaman "Awal Running", dan pengecualian unit delay untuk seharian. Ketiganya menjadi pekerjaan berikutnya.
- Menambah kolom persentase Intermittent di laporan.
- Upgrade ke .NET 10.
- Laporan kepatuhan 98% per jam, notifikasi, dan fitur baru lain.

## Yang harus dihindari

- Mengubah nilai status yang tersimpan di database.
- Membatasi akses dashboard. Section lain memakai dashboard yang sama.
- Refactor di luar bagian yang disebut di bawah.

## Batasan

- Target framework tetap `net8.0`.
- Mesin pengembangan belum punya .NET SDK. Pemasangan SDK dilakukan hanya setelah disetujui.
- Test tidak boleh membutuhkan SQL Server MineStar.
- Repository bersifat publik. Tidak ada IP, password, atau data unit asli di kode, test, atau dokumen.

## Pendekatan

| | Isi | Untung | Rugi |
|---|---|---|---|
| A | Ubah `.env` server saja | Tanpa ubah kode, mudah dibatalkan | Durasi RTO tetap salah, label lama, instalasi baru memakai aturan lama, tanpa test |
| **B (dipilih)** | Default kode, durasi RTO dari server, label, test, dokumen | Aturan konsisten dan teruji | Perlu .NET SDK dan publish ulang |
| C | B ditambah tiga bug akurasi laporan | Laporan lebih benar dalam satu rilis | Perubahan besar, aturan delay masih perlu dibahas |

B dipilih pemakai pada 4 Desember 2026. A tidak memperbaiki durasi RTO, padahal aturan ini bergantung pada status RTO. C mencampur pekerjaan yang bisa dirilis terpisah.

## Perubahan

### 1. Nilai bawaan (`FmsOnboard.Core/AppConfig.cs`)

- `FailureLossThresholdPercent`: 40 menjadi 99.
- `RedAfterMinutes`: 15 menjadi 5.

Keduanya diubah di deklarasi properti dan di nilai cadangan pembacaan environment. Nama setelan tidak berubah.

### 2. Durasi RTO

- `FmsOnboard.Core/DatabaseService.cs`, `BuildEnrichedDashboardRows`: untuk perangkat berstatus `Red` yang punya `fail_since`, kirim `rto_seconds = last_checked_at - fail_since`. Durasi memakai waktu cek terakhir, jadi tidak terus bertambah saat collector mati.
- `FmsOnboard.Web/Pages/Index.cshtml`, `resolveUnitRto`: pakai `rto_seconds` saja. Durasi unit adalah nilai terbesar di antara R, D, dan P.
- Hapus penyimpanan waktu di `localStorage` (`rtoSinceMap`, `saveRtoMap`), pembacaan field yang tidak pernah dikirim server, dan `setInterval` 15 detik yang hanya melayani timer tersebut.

Perilaku yang dipertahankan: jika collector berhenti lebih lama dari `MAX_OBSERVATION_GAP_SECONDS`, hitungan putus dimulai lagi dari awal.

### 3. Label

Nilai `Green`, `Yellow`, `Orange`, dan `Red` tetap dipakai di database dan sebagai kelas warna. Hanya teks tampil yang berubah, di empat tempat:

- Legenda dashboard (`Index.cshtml`).
- Kolom Status pada detail unit (`Index.cshtml`).
- Badge status di halaman laporan (`SqliteReport.cshtml`).
- Kolom STATUS di PDF (`AvailabilityReportService.cs`).

Angka pada label "Putus < 5 menit" mengikuti `RED_AFTER_MINUTES`. Status `N/A` tetap `N/A`. Pemetaan label ditulis sekali di sisi C# dan sekali di JavaScript dashboard.

Tiga tempat selain legenda adalah keputusan penyusun desain, supaya istilah tidak bercampur.

### 4. Dokumen

- `RequirementsAvailability.md`: ganti aturan latensi 25 ms dengan tabel aturan di atas. Target minimum 98% per siklus satu jam tetap tertulis.
- `README.md`: jelaskan `FAILURE_LOSS_THRESHOLD_PERCENT` dan `RED_AFTER_MINUTES` beserta nilai bawaannya.

### 5. Test

Project baru `FmsOnboard.Tests` (xUnit), masuk ke `FmsOnboard.sln`. Test memanggil `DatabaseService.SaveScanResults` dengan SQLite sementara dan nilai bawaan `AppConfig`.

| Kasus | Harapan |
|---|---|
| Terima 5 dari 5 | `Green`, available |
| Terima 4 dari 5 dan 1 dari 5 | `Yellow`, available |
| Terima 0, scan gagal pertama | `Orange`, tidak available |
| Terima 0 tiap 60 detik | `Orange` sampai detik 240, `Red` pada detik 300 |
| Membalas lagi setelah `Red` | `Yellow` atau `Green`, `fail_since` kosong |
| Scan detik 0 membalas, detik 60 dan 120 tidak | Uptime 60 detik, downtime 60 detik |

Kasus "1 dari 5" dan "`Red` pada detik 300" harus gagal sebelum nilai bawaan diubah.

## Pemasangan di server

1. Cek `.env` di server. Jika ada `FAILURE_LOSS_THRESHOLD_PERCENT` atau `RED_AFTER_MINUTES`, ubah menjadi 99 dan 5, atau hapus barisnya. Nilai di `.env` mengalahkan nilai bawaan.
2. Publish ulang, lalu restart collector dan web.
3. Catat tanggal pemasangan. Data sebelum tanggal itu dihitung dengan aturan lama, sehingga laporan yang melewati tanggal tersebut mencampur dua aturan.

## Risiko

- Perangkat yang hanya menerima 1 atau 2 paket kini dihitung available. Pada satu scan data lama (816 perangkat), availability naik dari 66,9% menjadi 70,6% tanpa perubahan jaringan.
- Perangkat yang terus menerima 1 dari 5 paket akan tercatat 100% available. Tanpa persentase Intermittent di laporan, kondisi ini hanya terlihat dari status.

## Kriteria selesai

- `dotnet build` berhasil dan semua test lulus.
- Dua browser yang dibuka pada waktu berbeda menampilkan durasi RTO yang sama.
- Empat tempat pada bagian Label menampilkan istilah baru.
- Pemeriksaan pada perangkat asli dilakukan di jaringan server. Mesin pengembangan tidak bisa menggantikannya.

## Diserahkan ke pelaksana

Nama fungsi bantu, susunan file test, dan cara menguji perhitungan `rto_seconds` tanpa SQL Server.
