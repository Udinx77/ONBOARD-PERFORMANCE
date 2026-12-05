# Akurasi Laporan Availability Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Status:** pending approval (menunggu persetujuan pemakai). Revisi 3 disetujui Architect dan Critic pada putaran ketiga.

**Goal:** Memperbaiki tiga bug akurasi laporan: daftar BD harian yang terhapus, halaman "Awal Running" yang hanya menampilkan hari ini, dan unit delay yang hilang seharian.

**Architecture:** Pengecualian dilakukan satu kali, per waktu, saat collector menulis data. Waktu yang dikecualikan disimpan terpisah (`excluded_seconds`), sehingga laporan tidak perlu membuang unit dan coverage tetap benar. `bd_daily` hanya menjadi penanda bahwa unit pernah breakdown pada tanggal itu.

**Tech Stack:** .NET 8, C#, SQLite, Razor Pages, xUnit.

## Keputusan pemakai

5 Desember 2026: "Waktu delay saja". Hanya menit saat unit delay atau BD yang tidak dihitung. Sisa hari tetap masuk laporan.

## Akar masalah (diverifikasi Architect dan Critic pada commit 117268f)

1. `SaveScanResults` dan `SaveGpsSamples` sudah melewati akumulasi untuk unit yang dikecualikan. `BuildReport`, `MonthlyReportService`, halaman laporan, dan cycle/payload lalu membuang unit yang sama untuk seluruh periode.
2. `EnsureExcludedOidsFresh` menghapus `bd_daily` hari ini setiap refresh, sementara web menulis ke tabel yang sama.
3. Semua unit yang tidak normal dicatat sebagai BD. Menghapus `DELETE` saja akan membuat laporan lampau membuang hampir semua unit.
4. `SqliteReport.cshtml` mencari kolom `date`, `day`, atau `report_date`. Kolom sebenarnya `local_date`.
5. `GetHourlyRdpAvailability` membaca `ping_history`, yang tidak menyimpan status pengecualian per sampel.

## RALPLAN-DR

**Prinsip**

1. Pengecualian per waktu diterapkan satu kali, saat data ditulis.
2. Data tersimpan tidak dihitung ulang.
3. Diff sekecil mungkin; pengecualian ganda dihapus.
4. Setiap perbaikan diawali test yang gagal, tanpa SQL Server.
5. Semua keluaran memakai aturan yang sama, untuk availability maupun coverage.

**Pendorong keputusan:** angka laporan benar; perubahan kecil; bisa diuji tanpa SQL Server.

**Pilihan**

| Pilihan | Isi | Untung | Rugi |
|---|---|---|---|
| A | Hapus pengecualian tingkat unit; tambah `ping_history.excluded`; target dan coverage ditentukan dari `bd_daily` | Satu kolom | Coverage menghitung menit delay; unit mesin mati tanpa data tetap jadi target |
| **A2 (dipilih)** | A, tetapi tambah `availability_daily.excluded_seconds` dan hitung coverage dari situ | Coverage benar; logika target berbasis `bd_daily` tidak diperlukan | Kolom kedua; lebih banyak test |
| B | Tabel interval pengecualian, hitung ulang dari `ping_history` | Bisa menghitung ulang riwayat | Jauh lebih besar; `ping_history` hanya 30 hari |
| C | Hanya hapus `DELETE FROM bd_daily` | Satu baris | Ditolak: laporan lampau membuang hampir semua unit |
| D | BD sungguhan membuang unit seharian | Mirip laporan lama | Ditolak pemakai |

## ADR

- **Keputusan:** A2.
- **Pendorong:** keputusan pemakai; collector sudah mengecualikan per waktu.
- **Alternatif:** A, B, C, D.
- **Alasan:** pada A, menit delay masih dihitung sebagai waktu yang diharapkan, dan unit dengan `IS_ACTIVE = 0` menurunkan coverage setiap hari karena query mapping tidak menyaringnya. A2 menyelesaikan keduanya dengan satu kolom.
- **Konsekuensi:** angka laporan berubah karena unit tidak lagi dibuang; data lama bernilai `excluded = 0` dan `excluded_seconds = 0`; collector dan web harus diperbarui bersamaan.
- **Tindak lanjut:** tidak ada yang wajib. IP bawaan SQL Server di kode repo publik tetap menjadi temuan terpisah.

## Global Constraints

- Target framework tetap `net8.0`. Tidak ada paket baru.
- Rumus `availability = uptime / (uptime + downtime)` dan aturan status tidak berubah.
- Waktu yang diharapkan per perangkat per hari = `max(0, period_seconds - excluded_seconds)`. Coverage = observed / diharapkan.
- Perangkat dihitung sebagai target jika `observed_seconds > 0` atau `excluded_seconds = 0`. Aturan target hanya memengaruhi jumlah target; waktu yang diharapkan dijumlahkan dari semua perangkat ber-IP, target atau bukan.
- Jumlah uptime dan downtime selalu memuat semua data tersimpan.
- Test tidak membutuhkan SQL Server, membuat `new AppConfig { BaseDir, DbFile }`, dan semua kelas yang menyentuh database diberi `[Collection("db")]`. IP test memakai `192.0.2.x`.
- Repository publik: tidak ada IP internal, password, atau data unit asli.
- Perubahan skema hanya menambah kolom dengan nilai bawaan.
- Kerja di branch `fix/report-accuracy`, commit lokal, tanpa push. Pesan commit diakhiri `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.

## Review Focus

1. Database lama tanpa kedua kolom, dan collector serta web start bersamaan: kolom ditambahkan sekali, tidak ada yang gagal start (Task 1).
2. SQL Server gagal lebih dari 5 menit: daftar pengecualian dikosongkan, bukan menahan unit selamanya (Task 1).
3. Unit dikecualikan seharian (BD atau mesin mati): `N/A`, bukan target, dan menit yang dikecualikan tidak masuk waktu yang diharapkan (Task 2).
4. Unit tanpa data tanpa pengecualian (collector mati): tetap target, coverage turun (Task 2).
5. "Awal Running" pada database kosong atau berisi tanggal sesudah hari ini: halaman tidak error (Task 3).

---

### Task 1: Penyimpanan pengecualian, penanda BD, dan grafik per jam

**Files:**
- Modify: `FmsOnboard.Core/DatabaseService.cs`
- Modify: `FmsOnboard.Core/FmsOnboard.Core.csproj` (`InternalsVisibleTo FmsOnboard.Tests`)
- Create: `FmsOnboard.Tests/ExclusionTests.cs`
- Modify: `FmsOnboard.Tests/DeviceStatusRuleTests.cs` (`[Collection("db")]`)

**Interfaces (produces):**
- `public static bool IsBreakdown(long? delayCat, long? delayCls, string? delayName)`
- `internal sealed record DelayRow(long Oid, bool IsActive, long? DelayCategory, long? DelayClass, string DelayName)`
- `internal static void ApplyExclusions(AppConfig cfg, IEnumerable<DelayRow> rows, long? nowSec = null)`: menetapkan daftar pengecualian, mencatat waktu sukses ke field baru `_lastExclusionSuccessSec` (jam sekarang bila `nowSec` kosong), mencatat unit breakdown ke `bd_daily` hari ini, tidak pernah menghapus.
- `EnsureExcludedOidsFresh`, di baris pertama dan sebelum pembatas 15 detik: kosongkan daftar bila `_lastExclusionSuccessSec` lebih tua dari 300 detik. Field `_lastExcludedRefreshSec` yang lama mencatat waktu percobaan, bukan sukses, sehingga tidak boleh dipakai untuk ini.
- Kolom `ping_history.excluded INTEGER NOT NULL DEFAULT 0` dan `availability_daily.excluded_seconds REAL NOT NULL DEFAULT 0`.
- `DailyAvailability` mendapat anggota terakhir `double ExcludedSeconds = 0`.

- [ ] **Step 1: Tulis test yang gagal** di `ExclusionTests.cs` (SQLite sementara; `Dispose` memanggil `ApplyExclusions(cfg, [])`; `T0 = 1_000_000_000`, yaitu 2001-09-09 01:46:40 UTC):
  - `IsBreakdown_OnlyRealBreakdowns`: true untuk `(165096025,null,null)`, `(165096022,null,null)`, `(null,165097066,null)`, `(null,165097069,null)`, `(null,null,"IDWP shift")`, `(null,null,"Breakdown engine")`; false untuk `(null,null,"Antri")`, `(1,2,"Refueling")`, `(null,null,null)`.
  - `InitializeDb_AddsColumnsToOldDatabase`: buat `ping_history` dan `availability_daily` versi lama (semua kolom yang ada sekarang, termasuk yang dipakai index), panggil `InitializeDb` dua kali; tiap kolom baru ada tepat satu.
  - `ExcludedInterval_IsStoredApart`: unit 1 delay "Antri"; scan `T0` dan `T0+60` membalas; uptime 0, observed 0, `excluded_seconds` 60.
  - `ApplyExclusions_RecordsOnlyBreakdown_AndNeverDeletes`: baris unit 1 "Antri" dan unit 2 kelas 165097066, lalu `ApplyExclusions(cfg, [])`; `bd_daily` hari ini hanya memuat unit 2.
  - `StaleExclusions_ExpireOnNextScan`: `ApplyExclusions(cfg, [unit 1 "Antri"], sekarang - 301)`, lalu scan `T0` dan `T0+60` tanpa memanggil fungsi kedaluwarsa dari test; uptime 60, `excluded_seconds` 0. Test ini melewati jalur `SaveScanResults` yang sama dengan produksi.
  - `HourlyChart_SkipsOnlyExcludedSamples`: unit 2 "Antri"; scan dua unit di `T0`; `ApplyExclusions(cfg, [])`; scan di `T0+60`; `GetHourlyRdpAvailability(cfg, 2001-09-09)` jam 1 bernilai `samples = 3`.
- [ ] **Step 2: Jalankan** `dotnet test FmsOnboard.Tests`. Expected: gagal build, anggota baru belum ada.
- [ ] **Step 3: Implementasikan.**
  - `InitializeDb`: tambah kolom bila `PRAGMA table_info` belum memuatnya; abaikan hanya error "duplicate column".
  - `EnsureExcludedOidsFresh`: bagian ODBC hanya membaca baris menjadi `DelayRow`, lalu memanggil `ApplyExclusions`. Hapus `DELETE FROM bd_daily`. Tulis ke `Console.Error`: kegagalan refresh pada `catch`, pengosongan daftar basi (hanya bila daftar belum kosong), dan kegagalan tulis `bd_daily`.
  - `SplitIntervalByLocalDay` mendapat parameter `bool excluded`: jika true, hanya `excluded_seconds` yang bertambah. Di `SaveScanResults` dan `SaveGpsSamples`, syarat "tidak dikecualikan" dikeluarkan dari `if` dan diteruskan sebagai parameter.
  - `SaveScanResults`: isi `ping_history.excluded`.
  - `GetDailyAvailabilityMap`: baca `excluded_seconds`.
  - `GetHourlyRdpAvailability`: filter `excluded = 0` di query; hapus pemakaian daftar unit. `last_update` kini mengikuti sampel terakhir yang tidak dikecualikan.
  - `BuildEnrichedDashboardRows`: hapus `RecordBdDay`, `bdOids`, `excludedOids`, dan penugasan `_excludedAvailabilityOids`; unit IDWP tetap tidak ditampilkan; `is_bd` memakai `IsBreakdown`.
  - `IsBreakdown` dipanggil dengan nama delay gabungan di refresh. Komentar satu baris menjelaskan ID: kategori dan kelas breakdown di MineStar.
- [ ] **Step 4: Jalankan** `dotnet test FmsOnboard.Tests`. Expected: semua PASS.
- [ ] **Step 5: Commit** `fix: store excluded time per scan and keep breakdown days`

---

### Task 2: Laporan tidak lagi membuang unit

**Files:**
- Modify: `FmsOnboard.Core/AvailabilityReportService.cs`, `FmsOnboard.Core/MonthlyReportService.cs`
- Modify: `FmsOnboard.Core/DatabaseService.cs` (hapus `GetExcludedOidsForDate` dan parameter `forceRefresh`)
- Modify: `FmsOnboard.Web/Pages/SqliteReport.cshtml`, `FmsOnboard.Web/Pages/Index.cshtml`, `FmsOnboard.Web/Program.cs`
- Create: `FmsOnboard.Tests/ReportExclusionTests.cs`

**Interfaces:**
- Consumes: `ApplyExclusions`, `RecordBdDay`, `GetBdDays`, `DailyAvailability.ExcludedSeconds`.
- Produces: tiap objek perangkat di `BuildReport` memuat `excluded_seconds` dan `expected_seconds`; objek `overall` laporan bulanan juga memuat `expected_seconds`. Kunci `excluded` pada baris unit berarti "tercatat di `bd_daily` pada tanggal itu".

- [ ] **Step 1: Tulis test yang gagal.** Mapping dari `machine_map_cache.json` sementara: `{"saved_at":0,"rows":[{"OID":"1","Name":"CT0001","R":"192.0.2.1"},{"OID":"2","Name":"CT0002","R":"192.0.2.2"}]}`. Tanggal 2001-09-09, `period_seconds` 82800.
  - Skenario S: scan kedua unit di `T0` dan `T0+60`; lalu unit 2 dikecualikan lewat `ApplyExclusions`; scan di `T0+120`; `RecordBdDay(db, "2001-09-09", [2])`.
  - `Daily_BreakdownUnitStillCounts` (skenario S): `overall.combined.uptime_seconds` 180, `target_count` 2, `expected_seconds` 165540, `excluded_count` 1.
  - `Daily_FullyExcludedUnit_IsNotATarget`: unit 2 `IsActive = false` sejak awal, scan `T0` dan `T0+60`: `target_count` 1, `unit_availability_pct` unit 2 null, `expected_seconds` 165540.
  - `Daily_UnitWithoutData_RemainsATarget`: hanya unit 1 yang discan: `target_count` 2, `expected_seconds` 165600. (Test penjaga; sudah lulus sebelum perubahan kecuali nama kunci baru.)
  - `Monthly_BreakdownDayStillCounts` (skenario S, bulan `2001-09`): uptime gabungan 180, `bd_days` unit 2 = 1, `expected` gabungan sama dengan `30 * 82800 * 2 - 60`.
- [ ] **Step 2: Jalankan test.** Expected: `Daily_BreakdownUnitStillCounts`, `Daily_FullyExcludedUnit_IsNotATarget`, dan `Monthly_BreakdownDayStillCounts` FAIL.
- [ ] **Step 3: Implementasikan.**
  - `BuildReport`: penanda dari `GetBdDays(date, date)`; hitung `expected_seconds` per perangkat; agregat R, D, P, dan G memakai aturan target dan jumlah `expected_seconds` (menggantikan `periodSeconds * targets`, termasuk blok gabungan dan GPS); `coverage_pct` unit dan perangkat ikut; `active_unit_count` = unit yang punya minimal satu perangkat target; `excluded_count` = unit bertanda BD.
  - `MonthlyReportService`: baca `excluded_seconds`; hapus penyaringan `bdDays` di `dayType` (`:130`) dan di jumlah keseluruhan (`:170`); ganti `ExpAll`/`ExpNet` dengan satu nilai per perangkat, jumlah `max(0, harian - excluded_seconds)`; `observed_days` hanya menghitung hari dengan observed > 0; hapus penambahan daftar hari ini; `bd_days` dan `bd_units` tetap dari `bd_daily`.
  - `SqliteReport.cshtml`: `ExpectedSeconds` menjumlahkan `expected_seconds` perangkat (menggantikan tebakan dari `coverage_pct` dan 86400); `latestTargetCount` dari `active_unit_count` laporan hari terakhir; `uAgg.Excluded` true bila BD pada tanggal mana pun dalam periode; hapus dua `if (u.Excluded) continue;`; peringkat terendah memuat unit yang punya angka, atau yang tidak punya satu pun menit dikecualikan dalam periode (jumlahkan `excluded_seconds` R, D, P per unit), supaya radio mati tanpa data tetap terlihat; hapus pembuangan truk pada ringkasan cycle/payload; teks "BD/Antri Terkini" menjadi "Unit sempat BD (hari terakhir)".
  - `Program.cs` cycle-payload: hapus pembuangan truk.
  - Hapus `GetExcludedOidsForDate`.
  - Teks di `Index.cshtml` (footer dan caption) serta judul PDF "Excluded BD": menyatakan bahwa **menit** saat delay atau BD tidak dihitung, dan jumlah unit yang sempat BD.
- [ ] **Step 4: Jalankan** `dotnet build FmsOnboard.sln` dan `dotnet test FmsOnboard.Tests`. Expected: build sukses, semua PASS.
- [ ] **Step 5: Commit** `fix: stop dropping whole units for temporary delays`

---

### Task 3: Halaman "Awal Running"

**Files:**
- Modify: `FmsOnboard.Core/DatabaseService.cs`, `FmsOnboard.Core/AvailabilityReportService.cs`
- Modify: `FmsOnboard.Web/Pages/SqliteReport.cshtml`
- Create: `FmsOnboard.Tests/ReportDatesTests.cs`

**Interfaces (produces):** `public static SortedSet<DateOnly> GetAvailabilityDates(string dbPath, DateOnly upTo)`; `BuildReport(AppConfig cfg, DateOnly reportDate, Dictionary<long, MachineInfo>? machineMap = null)`.

- [ ] **Step 1: Tulis test yang gagal.**
  - `Dates_ReturnsEveryStoredDayUpToLimit`: data pada 2001-09-09 dan 2001-09-10, satu baris 2001-09-12; `upTo` 2001-09-11 menghasilkan tepat dua tanggal.
  - `Dates_EmptyDatabase_ReturnsEmpty`.
  - `BuildReport_UsesGivenMachineMap`: tanpa berkas cache, laporan terbentuk dan `unit_count` 1.
- [ ] **Step 2: Jalankan test.** Expected: gagal build.
- [ ] **Step 3: Implementasikan.**
  - `GetAvailabilityDates`: `SELECT DISTINCT local_date FROM availability_daily WHERE local_date <= $upTo`.
  - Halaman: ganti blok `sqlite_master` dan `PRAGMA table_info` dengan satu panggilan; bila kosong pakai hari ini; muat mapping sekali dengan `LoadMachineMapForReport` dan teruskan ke setiap `BuildReport`.
- [ ] **Step 4: Jalankan** build dan test. Expected: sukses, semua PASS.
- [ ] **Step 5: Commit** `fix: show every stored day on the since-first-run report`

---

### Task 4: Dokumen dan pemeriksaan akhir

**Files:** Modify `RequirementsAvailability.md`, `README.md`

- [ ] **Step 1:** `RequirementsAvailability.md`: ganti "Unit yang sedang delay atau BD." dengan "Menit saat unit sedang delay atau BD. Sisa hari tetap dihitung." `README.md`, bagian Upgrade: angka laporan akan berubah; perangkat yang punya menit dikecualikan tetapi tanpa data tidak dihitung sebagai target, walaupun sisa harinya tetap masuk coverage; collector dan web **wajib** diperbarui bersamaan (web lama masih menghapus penanda BD; collector lama tidak mengisi kolom pengecualian).
- [ ] **Step 2: Pemeriksaan halaman tanpa SQL Server.** Buat folder sementara di scratchpad berisi `machine_map_cache.json` (isi seperti Task 2). Jalankan dari folder itu dengan `SQL_CONNECTION_STRING=Driver={tidak-ada};`, `DB_FILE=<folder>\monitoring.db`, `FLASK_HOST=127.0.0.1`, `FLASK_PORT=5071`, perintah `dotnet D:\ONB\FmsOnboard.Web\bin\Debug\net8.0\FmsOnboard.Web.dll`. Sesudah database terbentuk, isi `availability_daily` untuk dua tanggal lampau (unit 2 dengan `excluded_seconds` 3600) dan `bd_daily` untuk unit 2. Buka `http://127.0.0.1:5071/report/sqlite`. Expected: "(2 hari)", unit 2 berlabel BD tetap punya angka dan ikut ringkasan, console browser tanpa error (console server boleh mencatat peringatan ODBC). Tidak ada koneksi ke SQL Server mana pun.
- [ ] **Step 3:** `dotnet build FmsOnboard.sln`, `dotnet test FmsOnboard.Tests`, `git status --short`. Expected: sukses; hanya file rencana ini.
- [ ] **Step 4: Commit** `docs: explain per-time exclusion in reports`

## Eksekusi

Berurutan dalam satu sesi. Task 1 sampai 3 menyentuh file yang sama, sehingga tim paralel akan saling menimpa.
