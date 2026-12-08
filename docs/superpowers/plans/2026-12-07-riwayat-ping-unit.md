# Riwayat Ping Unit di Drawer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Klik card unit di dashboard membuka drawer yang langsung menampilkan riwayat ping Radio, Display, dan PLE unit itu untuk satu hari.

**Architecture:** Satu kelas Core baru membaca `ping_history` dan `downtime_history` lalu mengembalikan sampel mentah dan kejadian RTO. Satu endpoint Web meneruskannya sebagai JSON. Satu file JS dan satu file CSS statis menggambar riwayat di drawer yang sudah ada; agregasi per 5 menit dilakukan di browser, sama seperti contoh yang sudah disetujui.

**Tech Stack:** .NET 8, Microsoft.Data.Sqlite, xUnit, ASP.NET Core minimal API, Razor Pages, JavaScript tanpa framework, SVG.

**Spec:** `docs/superpowers/specs/2026-12-07-riwayat-ping-unit-design.md`

**Contoh tampilan yang disetujui user:** `C:\Users\P-Akhmad.h\AppData\Local\Temp\claude\s\782274693482\scratchpad\hist\make_mockup.py` (HTML, CSS, dan JS di dalam string `page`). Data contohnya memakai menit relatif; versi produksi memakai detik Unix.

## Global Constraints

- Hanya membaca database. Collector, skema SQLite, dan tabel tidak berubah.
- Perangkat hanya `R`, `D`, `P`. Nama tampilan: Radio, Display, PLE.
- RTO = baris `downtime_history` dengan durasi `>= RedAfterMinutes * 60` detik (default 5 menit). Kejadian yang belum selesai memakai waktu sekarang sebagai akhirnya.
- Sampel dibalas = `packet_loss_pct < 99` (sama dengan `FAILURE_LOSS_THRESHOLD_PERCENT=99` di deploy).
- Agregasi grafik: tiap 5 menit, median `avg_rtt_ms` dari sampel yang dibalas.
- Tanggal mengikuti zona waktu `AppConfig.Timezone`; rentang tanggal yang sah sama dengan `TryResolveReportDate` di `Program.cs`.
- Gaya mengikuti dashboard: variabel warna di `Index.cshtml` (`--bg-card`, `--border-subtle`, `--text-*`, `--accent: #38bdf8`, `--crit` `#e65c6e`), font Inter dan JetBrains Mono.
- Tanpa grafik batang. Tanpa label huruf besar, tanpa emoji, tanpa tanda seru.
- Tombol minimal 44px tinggi. Tidak ada geser horizontal pada lebar 375px.
- Animasi hanya satu (garis tergambar dari kiri), mati di `prefers-reduced-motion: reduce`.
- Teks antarmuka bahasa Indonesia, kalimat biasa, label tanpa titik di akhir.

## Review Focus

- Unit tanpa sampel hari itu (unit baru, collector mati): drawer menampilkan "Belum ada data ping untuk tanggal ini", bukan grafik kosong atau error.
- Kejadian RTO yang mulai kemarin dan masih berlangsung: tetap muncul, dipotong di awal hari.
- Drawer ditutup atau unit lain dibuka sebelum fetch selesai: respons lama tidak boleh menimpa unit yang sedang dibuka.
- SignalR memanggil `renderDrawerContent` setiap beberapa detik: riwayat tidak boleh di-fetch ulang atau digambar ulang tiap panggilan.
- Endpoint dengan `oid` yang tidak ada: 200 dengan sampel kosong, bukan 500.

---

### Task 1: Data riwayat ping per unit

**Files:**
- Create: `FmsOnboard.Core/UnitHistoryService.cs`
- Modify: `FmsOnboard.Web/Program.cs` (endpoint baru, letakkan setelah `/api/availability/hourly`)
- Test: `FmsOnboard.Tests/UnitHistoryTests.cs`

**Interfaces:**
- Consumes: `DatabaseService.ConnectDb(string)`, `DatabaseService.LocalTs(TimeZoneInfo, DateOnly, TimeOnly)`, `DatabaseService.InitializeDb(string)`, `TryResolveReportDate` di `Program.cs`.
- Produces:
  - `public static Dictionary<string, object?> UnitHistoryService.Build(AppConfig cfg, long oid, DateOnly date, double nowTs)`
  - Kunci hasil:
    - `"date"`: `"yyyy-MM-dd"`
    - `"start"`: `double`, detik Unix tengah malam lokal `date`
    - `"end"`: `double`, `min(tengah malam berikutnya, nowTs)`
    - `"devices"`: `Dictionary<string, object?>` dengan kunci `"R"`, `"D"`, `"P"` selalu ada. Nilai tiap kunci: `Dictionary<string, object?>` berisi
      - `"samples"`: `List<double?[]>`, tiap elemen `[checked_at, avg_rtt_ms atau null, packet_loss_pct, excluded (0 atau 1)]`, urut `checked_at` naik, hanya `start <= checked_at < end`
      - `"rto"`: `List<double?[]>`, tiap elemen `[started_at, ended_at atau null]`, urut `started_at` naik
  - Endpoint `GET /api/units/{oid:long}/history?date=yyyy-MM-dd`: `date` kosong berarti hari ini. Tanggal tidak sah memberi 400 `{ error }`. Exception memberi 500 lewat `Results.Problem("Gagal memuat riwayat unit.")` dan log error, mengikuti pola endpoint `hourly`.

Kondisi RTO: `machine_oid = oid`, `device_type` sama, `started_at < end`, `(ended_at IS NULL OR ended_at > start)`, dan `(COALESCE(ended_at, nowTs) - started_at) >= RedAfterMinutes * 60`.

- [ ] **Step 1: Tulis test yang gagal** di `FmsOnboard.Tests/UnitHistoryTests.cs`, pola sama dengan `HourlyBoardTests` (`[Collection("db")]`, DB temp, `SqliteConnection.ClearAllPools()` di `Dispose`). Isi tabel lewat `INSERT` langsung. Pakai `Timezone = TimeZoneInfo.Utc` supaya tengah malam mudah dihitung; `Day = 2001-09-09`, `T0 = LocalTs(Utc, Day, 00:00)`.
  - `ReturnsOnlyThisUnitsSamplesForTheDay`: sampel unit 1 di `T0+60` (rtt 20, loss 0, excluded 0), `T0+120` (rtt NULL, loss 100, excluded 1), satu di `T0-60` (kemarin), satu milik unit 2 di `T0+60`. Hasil `R.samples` untuk unit 1 tepat dua elemen: `[T0+60, 20, 0, 0]` dan `[T0+120, null, 100, 1]`. `D.samples` dan `P.samples` kosong.
  - `KeepsOnlyOutagesOfRedAfterMinutesOrMore`: `RedAfterMinutes = 5`. Downtime R `[T0+100, T0+399]` (299 detik) dan `[T0+1000, T0+1300]` (300 detik). Hasil `R.rto` hanya `[T0+1000, T0+1300]`.
  - `IncludesOpenAndCrossMidnightOutages`: downtime R `[T0-600, T0+600]` dan `[T0+5000, NULL]`, `nowTs = T0+5400`. Hasil `R.rto` = `[T0-600, T0+600]` lalu `[T0+5000, null]`.
  - `DropsOpenOutageShorterThanRedAfterMinutes`: downtime R `[T0+5000, NULL]`, `nowTs = T0+5100`. Hasil `R.rto` kosong.
  - `EndIsNowForTodayAndMidnightForPastDays`: `nowTs = T0+3600` memberi `end = T0+3600`; `nowTs = T0+200000` memberi `end = T0+86400`. `start = T0` keduanya.
  - `UnknownUnitReturnsEmptyDevices`: tanpa data, ketiga kunci ada dengan `samples` dan `rto` kosong.
- [ ] **Step 2: Jalankan test, pastikan gagal karena `UnitHistoryService` belum ada.**
  Run: `dotnet test FmsOnboard.Tests --filter UnitHistoryTests`
- [ ] **Step 3: Implementasi `UnitHistoryService.Build`** dengan dua query berparameter (`$oid`, `$start`, `$end`, `$now`, `$min`). Jangan memuat seluruh `ping_history`; filter `machine_oid` dan rentang waktu di SQL supaya indeks `idx_ping_history_device_time` terpakai.
- [ ] **Step 4: Jalankan test, pastikan lulus.** Lalu seluruh suite: `dotnet test` (sebelumnya 47 lulus).
- [ ] **Step 5: Tambah endpoint di `Program.cs`.** Build: `dotnet build FmsOnboard.sln` tanpa warning baru.
- [ ] **Step 6: Commit** `feat: data riwayat ping per unit`.

---

### Task 2: Riwayat di drawer unit

**Files:**
- Create: `FmsOnboard.Web/wwwroot/js/unit-history.js`
- Create: `FmsOnboard.Web/wwwroot/css/unit-history.css`
- Modify: `FmsOnboard.Web/Pages/Index.cshtml` (tautan CSS/JS di `<head>`, lebar `.drawer`, wadah `#drawerHistory`, panggilan di `openDrawer` dan `closeDrawer`)

**Interfaces:**
- Consumes: endpoint dari Task 1 dan bentuk JSON-nya.
- Produces (global di `unit-history.js`):
  - `UnitHistory.open(oid)`: kosongkan dan isi `#drawerHistory` untuk unit itu dengan tanggal hari ini, lalu fetch.
  - `UnitHistory.close()`: hentikan refresh dan abaikan respons yang masih berjalan.
  - Zona waktu diambil dari `data-timezone` pada `#drawerHistory` (isi Razor: `@Cfg.TimezoneName`), batas RTO dari `data-red-after` (`@Cfg.RedAfterMinutes`).

Isi `#drawerHistory`, di bawah tabel detail yang sudah ada, urut:
1. Judul `Riwayat sambungan` dan `<input type="date">` berlabel `Tanggal` (default hari ini, `max` hari ini, `min` hari ini dikurangi 29 hari).
2. Satu kalimat ringkasan RTO, sama logikanya dengan contoh (`summary()`): jumlah kejadian, terlama, dan apakah mengenai lebih dari satu perangkat. Angka persen besar dari contoh tidak dipakai, karena tabel detail di atasnya sudah memuat availability.
3. Tombol Radio, Display, PLE (`aria-pressed`), tanpa angka persen.
4. Panel grafik utama: baris rincian (`aria-live="polite"`), lalu SVG garis median waktu balas per 5 menit, arsir merah RTO dengan label `RTO`, arsir garis miring untuk 5 menit yang mayoritas `excluded`, sumbu y kelipatan 50 minimal 100 dengan satuan `ms`, titik terakhir berlabel nilainya. Garis putus pada 5 menit tanpa balasan dan saat RTO dimulai (lihat `runs` dan `p.t` di contoh). Kursor, sentuhan, dan panah kiri/kanan menggerakkan penanda dan rincian.
5. Judul `Scan dibalas tiap 5 menit, garis atas 100% dan garis bawah 0%` dan tiga baris tombol garis kecil (Radio, Display, PLE). Perangkat terpilih berwarna `--accent`, lainnya `--text-muted`, RTO diarsir merah. Klik baris memilih perangkat itu.
6. Judul `Kejadian RTO` dan daftar kejadian, kejadian yang bertumpuk antarperangkat digabung jadi satu baris (`events` di contoh), terbaru di atas, `masih berlangsung` untuk yang belum selesai.

Jarak label sumbu x: pilih langkah terkecil dari 30, 60, 120, 180, 240 menit yang menghasilkan paling banyak 8 label (4 bila lebar SVG < 600px).

Keadaan:
- Memuat: `Memuat riwayat` (grafik lama tidak ditampilkan untuk unit lain).
- Gagal: `Riwayat gagal dimuat.` dan tombol `Coba lagi`.
- Kosong (ketiga perangkat tanpa sampel): `Belum ada data ping untuk tanggal ini.`

Perilaku:
- `openDrawer` memanggil `UnitHistory.open(oid)`; `closeDrawer` memanggil `UnitHistory.close()`. `renderDrawerContent` tidak menyentuh `#drawerHistory`, supaya pembaruan SignalR tidak menggambar ulang riwayat.
- Saat tanggal = hari ini, fetch ulang tiap 60 detik selama drawer terbuka, tanpa animasi masuk ulang dan tanpa mengubah perangkat terpilih.
- Setiap fetch membawa token; respons yang tokennya bukan token terakhir dibuang.
- Grafik digambar ulang saat lebar drawer berubah (`ResizeObserver`).
- `.drawer` melebar menjadi `width: min(960px, 100vw)`.
- Semua teks dari data dimasukkan lewat `textContent` atau di-escape.

- [ ] **Step 1: Buat `unit-history.css` dan `unit-history.js`** dengan mengadaptasi CSS dan JS contoh. Semua kelas diberi awalan `uh-` supaya tidak bentrok dengan CSS dashboard.
- [ ] **Step 2: Ubah `Index.cshtml`** sesuai daftar Files. Ingat `@` di CSS Razor ditulis `@@`; karena CSS ada di file statis, aturan ini hanya berlaku untuk teks yang tetap di `.cshtml`.
- [ ] **Step 3: Build** `dotnet build FmsOnboard.sln` tanpa warning baru, `dotnet test` tetap lulus.
- [ ] **Step 4: Commit** `feat: riwayat ping di drawer unit`.

Verifikasi di browser dilakukan controller setelah task ini, dengan database salinan dari PC monitoring.
