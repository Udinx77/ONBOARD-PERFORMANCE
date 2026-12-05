# Status Perangkat dan Availability Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Aturan status Reply, Intermittent, Putus, dan RTO menjadi perilaku bawaan aplikasi, teruji, dengan durasi RTO dari server.

**Architecture:** Aturan hidup lewat dua nilai bawaan di `AppConfig` yang sudah dipakai `DatabaseService.SaveScanResults`. Satu kelas kecil di Core memegang label tampil dan hitungan durasi RTO. Nilai status yang tersimpan tidak berubah.

**Tech Stack:** .NET 8, C#, SQLite (`Microsoft.Data.Sqlite`), Razor Pages, JavaScript di `Index.cshtml`, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-04-status-perangkat-availability-design.md`

## Global Constraints

- Target framework tetap `net8.0`.
- Nilai tersimpan `Green`, `Yellow`, `Orange`, `Red` tidak berubah. Tidak ada migrasi database.
- Label tampil: `Reply`, `Intermittent`, `Putus < N menit` (N = `RED_AFTER_MINUTES`), `RTO`. Status kosong tampil `N/A`.
- Nilai bawaan: `FAILURE_LOSS_THRESHOLD_PERCENT` = 99, `RED_AFTER_MINUTES` = 5.
- Test tidak membutuhkan SQL Server MineStar.
- Repository publik: tidak ada IP internal, password, atau data unit asli. Test memakai IP dokumentasi `192.0.2.x`.
- Akses dashboard tidak dibatasi. Tidak ada refactor di luar file yang disebut.
- Kerja di branch `feat/status-availability`. Commit lokal saja. Tidak ada push tanpa permintaan pemakai.
- Setiap pesan commit diakhiri baris `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.

## Review Focus

1. `.env` server masih berisi 40 dan 15: nilai `.env` harus tetap menang, dan pemasangan harus mengingatkan untuk mengubahnya (test di Task 1).
2. Collector berhenti lebih lama dari 180 detik saat perangkat mati: hitungan 5 menit mulai lagi, bukan langsung `Red` (test di Task 1).
3. `PING_COUNT` bukan 5, misalnya 1 balasan dari 10: tetap `Yellow` (test di Task 1).
4. Perangkat `Red` tanpa `fail_since` yang masuk akal: tampil `RTO` tanpa durasi, tidak `NaN` (test di Task 2 dan pemeriksaan di Task 3).
5. Satu unit dengan satu perangkat `Red` dan satu `Orange`: durasi dan daftar RTO hanya dari yang `Red` (pemeriksaan di Task 3).

---

### Task 1: Nilai bawaan aturan status dan project test

**Files:**
- Create: `FmsOnboard.Tests/FmsOnboard.Tests.csproj`
- Create: `FmsOnboard.Tests/DeviceStatusRuleTests.cs`
- Modify: `FmsOnboard.sln`
- Modify: `FmsOnboard.Core/AppConfig.cs:74-75` dan `:235-236`

**Interfaces:**
- Consumes: `DatabaseService.InitializeDb(string)`, `DatabaseService.SaveScanResults(AppConfig, double, double, List<MachineTarget>, Dictionary<string, PingStat>, string[])`, `DatabaseService.GetLatestStatusMap(string)`, `DatabaseService.ConnectDb(string)`, `AppConfig.FromEnv()`.
- Produces: project `FmsOnboard.Tests` yang dijalankan dengan `dotnet test FmsOnboard.Tests`.

- [ ] **Step 1: Siapkan SDK dan branch**

Mesin ini belum punya .NET SDK. Minta persetujuan pemakai, lalu pasang:

```powershell
winget install --id Microsoft.DotNet.SDK.8 -e
```

```powershell
git switch -c feat/status-availability
```

- [ ] **Step 2: Pastikan kode sekarang bisa dibangun**

Run: `dotnet build FmsOnboard.sln`
Expected: `Build succeeded`, 0 error. Jika gagal, berhenti dan laporkan errornya sebelum mengubah apa pun.

Run: `git status --short`
Expected: tidak ada folder `bin` atau `obj` yang muncul.

- [ ] **Step 3: Buat project test**

`FmsOnboard.Tests/FmsOnboard.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\FmsOnboard.Core\FmsOnboard.Core.csproj" />
  </ItemGroup>
</Project>
```

Run: `dotnet sln FmsOnboard.sln add FmsOnboard.Tests/FmsOnboard.Tests.csproj`

- [ ] **Step 4: Tulis test yang gagal**

`FmsOnboard.Tests/DeviceStatusRuleTests.cs`:

```csharp
using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

public sealed class DeviceStatusRuleTests : IDisposable
{
    // 2001-09-09 01:46:40 UTC, di luar jam istirahat bawaan.
    private const double T0 = 1_000_000_000;
    private const string Ip = "192.0.2.1";

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;
    private readonly AppConfig _cfg;

    public DeviceStatusRuleTests()
    {
        _cfg = new AppConfig { BaseDir = _dir, DbFile = Path.Combine(_dir, "test.db") };
        DatabaseService.InitializeDb(_cfg.DbFile);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private void Scan(double offset, int received, int sent = 5)
    {
        var targets = new List<MachineTarget> { new(1, "CT0001", "R", Ip) };
        var loss = (sent - received) / (double)sent * 100.0;
        var results = new Dictionary<string, PingStat>
        {
            [Ip] = new(Ip, sent, received, loss, received > 0 ? 10.0 : null)
        };
        DatabaseService.SaveScanResults(_cfg, T0 + offset, T0 + offset, targets, results, []);
    }

    private DeviceStatusRow Row() => DatabaseService.GetLatestStatusMap(_cfg.DbFile)[(1L, "R", Ip)];

    private (double Up, double Down) Totals()
    {
        using var conn = DatabaseService.ConnectDb(_cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SUM(uptime_seconds), SUM(downtime_seconds) FROM availability_daily";
        using var rdr = cmd.ExecuteReader();
        rdr.Read();
        return (rdr.GetDouble(0), rdr.GetDouble(1));
    }

    [Fact]
    public void FiveOfFive_IsGreenAndAvailable()
    {
        Scan(0, 5);
        Assert.Equal("Green", Row().Status);
        Assert.True(Row().IsAvailable);
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(1, 5)]
    [InlineData(1, 10)]
    public void PartialReply_IsYellowAndAvailable(int received, int sent)
    {
        Scan(0, received, sent);
        Assert.Equal("Yellow", Row().Status);
        Assert.True(Row().IsAvailable);
    }

    [Fact]
    public void FirstScanWithNoReply_IsOrangeAndUnavailable()
    {
        Scan(0, 0);
        Assert.Equal("Orange", Row().Status);
        Assert.False(Row().IsAvailable);
    }

    [Fact]
    public void NoReply_TurnsRedAtFiveMinutes()
    {
        for (var t = 0; t <= 240; t += 60) Scan(t, 0);
        Assert.Equal("Orange", Row().Status);
        Scan(300, 0);
        Assert.Equal("Red", Row().Status);
    }

    [Fact]
    public void ReplyAfterRed_ClearsFailSince()
    {
        for (var t = 0; t <= 300; t += 60) Scan(t, 0);
        Assert.Equal("Red", Row().Status);
        Scan(360, 1);
        Assert.Equal("Yellow", Row().Status);
        Assert.Null(Row().FailSince);
    }

    [Fact]
    public void DowntimeStartsAtFirstFailedScan()
    {
        Scan(0, 5);
        Scan(60, 0);
        Scan(120, 0);
        Assert.Equal((60.0, 60.0), Totals());
    }

    [Fact]
    public void GapLongerThanLimit_RestartsOutageTimer()
    {
        Scan(0, 0);
        Scan(60, 0);
        Scan(660, 0);
        Assert.Equal("Orange", Row().Status);
        Assert.Equal(T0 + 660, Row().FailSince);
        for (var t = 720; t <= 900; t += 60) Scan(t, 0);
        Assert.Equal("Orange", Row().Status);
        Scan(960, 0);
        Assert.Equal("Red", Row().Status);
    }

    [Fact]
    public void FromEnv_UsesNewDefaults_AndEnvStillWins()
    {
        const string loss = "FAILURE_LOSS_THRESHOLD_PERCENT";
        const string red = "RED_AFTER_MINUTES";
        var oldLoss = Environment.GetEnvironmentVariable(loss);
        var oldRed = Environment.GetEnvironmentVariable(red);
        try
        {
            Environment.SetEnvironmentVariable(loss, null);
            Environment.SetEnvironmentVariable(red, null);
            Assert.Equal(99.0, AppConfig.FromEnv().FailureLossThresholdPercent);
            Assert.Equal(5, AppConfig.FromEnv().RedAfterMinutes);

            Environment.SetEnvironmentVariable(loss, "40");
            Environment.SetEnvironmentVariable(red, "15");
            Assert.Equal(40.0, AppConfig.FromEnv().FailureLossThresholdPercent);
            Assert.Equal(15, AppConfig.FromEnv().RedAfterMinutes);
        }
        finally
        {
            Environment.SetEnvironmentVariable(loss, oldLoss);
            Environment.SetEnvironmentVariable(red, oldRed);
        }
    }
}
```

- [ ] **Step 5: Jalankan test, pastikan gagal karena aturan lama**

Run: `dotnet test FmsOnboard.Tests`
Expected: FAIL pada `PartialReply_IsYellowAndAvailable` (kasus 1 dari 5 dan 1 dari 10), `NoReply_TurnsRedAtFiveMinutes`, `ReplyAfterRed_ClearsFailSince`, `GapLongerThanLimit_RestartsOutageTimer`, dan `FromEnv_UsesNewDefaults_AndEnvStillWins`. Sisanya lulus.

- [ ] **Step 6: Ubah nilai bawaan di `FmsOnboard.Core/AppConfig.cs`**

`FailureLossThresholdPercent` menjadi `99.0` dan `RedAfterMinutes` menjadi `5`, di deklarasi properti (`:74-75`) dan di nilai cadangan `EnvDouble` / `EnvInt` (`:235-236`).

- [ ] **Step 7: Jalankan test, pastikan lulus**

Run: `dotnet test FmsOnboard.Tests`
Expected: semua PASS.

- [ ] **Step 8: Commit**

```bash
git add FmsOnboard.sln FmsOnboard.Tests FmsOnboard.Core/AppConfig.cs
git commit -m "feat: count any reply as available and mark RTO after 5 minutes"
```

---

### Task 2: Label tampil dan durasi RTO di sisi server

**Files:**
- Create: `FmsOnboard.Core/DeviceStatusDisplay.cs`
- Create: `FmsOnboard.Tests/DeviceStatusDisplayTests.cs`
- Modify: `FmsOnboard.Core/DatabaseService.cs:1082-1090`
- Modify: `FmsOnboard.Core/AvailabilityReportService.cs:512` dan `:617`
- Modify: `FmsOnboard.Web/Program.cs:166`
- Modify: `FmsOnboard.Web/Pages/SqliteReport.cshtml:1762`

**Interfaces:**
- Consumes: project test dari Task 1.
- Produces, di namespace `FmsOnboard.Core`:
  - `public static class DeviceStatusDisplay`
  - `public static string Label(string? status, int redAfterMinutes)`
  - `public static double? RtoSeconds(string? status, double? failSince, double lastCheckedAt)`
  - Field baru `rto_seconds` (angka atau null) pada tiap objek `ping.R`, `ping.D`, `ping.P` di data dashboard.

- [ ] **Step 1: Tulis test yang gagal**

`FmsOnboard.Tests/DeviceStatusDisplayTests.cs`:

```csharp
using FmsOnboard.Core;

namespace FmsOnboard.Tests;

public class DeviceStatusDisplayTests
{
    [Theory]
    [InlineData("Green", 5, "Reply")]
    [InlineData("Yellow", 5, "Intermittent")]
    [InlineData("Orange", 5, "Putus < 5 menit")]
    [InlineData("Orange", 7, "Putus < 7 menit")]
    [InlineData("Red", 5, "RTO")]
    [InlineData("N/A", 5, "N/A")]
    [InlineData(null, 5, "N/A")]
    public void Label_MapsStoredStatus(string? status, int minutes, string expected) =>
        Assert.Equal(expected, DeviceStatusDisplay.Label(status, minutes));

    [Theory]
    [InlineData("Red", 1000.0, 1300.0, 300.0)]
    [InlineData("Orange", 1000.0, 1060.0, null)]
    [InlineData("Red", null, 1300.0, null)]
    [InlineData("Red", 1400.0, 1300.0, null)]
    public void RtoSeconds_OnlyForRedWithValidStart(string status, double? failSince, double lastChecked, double? expected) =>
        Assert.Equal(expected, DeviceStatusDisplay.RtoSeconds(status, failSince, lastChecked));
}
```

- [ ] **Step 2: Jalankan test, pastikan gagal**

Run: `dotnet test FmsOnboard.Tests`
Expected: gagal build, `DeviceStatusDisplay` belum ada.

- [ ] **Step 3: Implementasikan `DeviceStatusDisplay` di `FmsOnboard.Core/DeviceStatusDisplay.cs`**

`Label` memetakan empat nilai tersimpan sesuai Global Constraints. Nilai lain dikembalikan apa adanya, null menjadi `N/A`. `RtoSeconds` mengembalikan `lastCheckedAt - failSince` hanya jika status `Red`, `failSince` terisi, dan tidak lebih besar dari `lastCheckedAt`.

- [ ] **Step 4: Jalankan test, pastikan lulus**

Run: `dotnet test FmsOnboard.Tests`
Expected: semua PASS.

- [ ] **Step 5: Pakai di tiga tempat**

- `DatabaseService.cs`, objek `pingObj[dtype]` di `BuildEnrichedDashboardRows`: tambah `["rto_seconds"]` dari `RtoSeconds(dev.Status, dev.FailSince, dev.LastCheckedAt)`.
- `AvailabilityReportService.cs`: tanda tangan menjadi `BuildPdfBytes(Dictionary<string, object?> report, int redAfterMinutes)`, dan teks kolom STATUS (`:617`) memakai `Label(dev["status"]?.ToString(), redAfterMinutes)`. Satu-satunya pemanggil, `Program.cs:166`, meneruskan `RedAfterMinutes` dari `AppConfig` yang tersedia di sana.
- `SqliteReport.cshtml:1762`: isi badge memakai `DeviceStatusDisplay.Label(d.Status, Cfg.RedAfterMinutes)`. Kelas CSS tetap `@badgeCls`.

- [ ] **Step 6: Bangun dan test**

Run: `dotnet build FmsOnboard.sln`
Expected: `Build succeeded`.

Run: `dotnet test FmsOnboard.Tests`
Expected: semua PASS.

- [ ] **Step 7: Commit**

```bash
git add FmsOnboard.Core/DeviceStatusDisplay.cs FmsOnboard.Core/DatabaseService.cs FmsOnboard.Core/AvailabilityReportService.cs FmsOnboard.Tests/DeviceStatusDisplayTests.cs FmsOnboard.Web/Program.cs FmsOnboard.Web/Pages/SqliteReport.cshtml
git commit -m "feat: show Reply, Intermittent and RTO labels and send RTO duration"
```

---

### Task 3: Dashboard memakai label baru dan durasi dari server

**Files:**
- Modify: `FmsOnboard.Web/Pages/Index.cshtml:683-686` (legenda), `:718-731` dan `:752-798` (RTO), `:1030` (kolom Status), `:1110-1112` (timer)

**Interfaces:**
- Consumes: `DeviceStatusDisplay.Label` dan field `rto_seconds` dari Task 2.
- Produces: fungsi JavaScript `statusLabel(status)` yang mengembalikan label sesuai Global Constraints.

- [ ] **Step 1: Ubah legenda**

Empat item legenda status memakai `FmsOnboard.Core.DeviceStatusDisplay.Label("Green" | "Yellow" | "Orange" | "Red", Cfg.RedAfterMinutes)`. Warna tidak berubah. Item `Tidak ada IP / N/A` tidak berubah.

- [ ] **Step 2: Ubah kolom Status pada detail unit**

Tambah `const RED_AFTER_MINUTES = Number(@Cfg.RedAfterMinutes);` di dekat `GPS_RED_BELOW`, tambah `statusLabel(status)`, lalu baris `:1030` menampilkan `escapeHtml(statusLabel(d.status))`.

- [ ] **Step 3: Sederhanakan `resolveUnitRto(u)`**

Tetap mengembalikan `null` jika tidak ada perangkat `Red` di R, D, P. Jika ada, ambil nilai `rto_seconds` positif terbesar dari perangkat `Red`. Hasil: `{ label, detail }` berbentuk `RTO 2j 5m` dan `RTO 2j 5m (R)`. Tanpa nilai durasi: `RTO` dan `RTO (R)`.

Hapus `RTO_STORAGE_KEY`, `rtoSinceMap`, blok pembacaan `localStorage`, `saveRtoMap`, dan `setInterval` 15 detik di `:1110-1112`.

- [ ] **Step 4: Pastikan sisa kode lama hilang**

Run: `git grep -nE "rtoSinceMap|saveRtoMap|RTO_STORAGE_KEY|down_since|last_ok_utc" -- FmsOnboard.Web/Pages/Index.cshtml`
Expected: tidak ada hasil.

- [ ] **Step 5: Periksa di browser dengan data buatan**

Run: `dotnet run --project FmsOnboard.Web`, buka halaman utama. Tanpa SQL Server tidak ada data yang masuk, jadi isi lewat console:

```js
allUnits = [{ OID: 1, Name: "CT0001", MachineStatus: 1, ping: {
  R: { ip: "192.0.2.1", status: "Red", rto_seconds: 7500, loss_pct: 100 },
  D: { ip: "192.0.2.2", status: "Orange", rto_seconds: null, loss_pct: 100 },
  P: { ip: "192.0.2.3", status: "Yellow", loss_pct: 40 } } }];
renderGrid(); openDrawer(1);
```

Expected: subjudul detail memuat `RTO 2j 5m (R)`; kolom Status berisi `RTO`, `Putus < 5 menit`, `Intermittent`; legenda berisi empat label baru; console tanpa error.

Lalu jalankan `allUnits[0].ping.R.rto_seconds = null; renderDrawerContent(1);`
Expected: `RTO (R)`, tanpa `NaN`.

Jika aplikasi tidak mau start tanpa SQL Server, catat pesannya dan laporkan langkah ini belum terverifikasi.

- [ ] **Step 6: Commit**

```bash
git add FmsOnboard.Web/Pages/Index.cshtml
git commit -m "fix: take RTO duration from the server on the dashboard"
```

---

### Task 4: Dokumen dan pemeriksaan akhir

**Files:**
- Modify: `RequirementsAvailability.md`
- Modify: `README.md:106-112`

**Interfaces:**
- Consumes: aturan dari Task 1 dan label dari Task 2.
- Produces: tidak ada antarmuka kode.

- [ ] **Step 1: Tulis ulang `RequirementsAvailability.md`**

Isinya: tabel aturan dari bagian "Aturan" di spec; rumus `availability = uptime / (uptime + downtime) x 100%`; pengecualian waktu (istirahat, unit delay atau BD, jeda antar-scan lebih dari `MAX_OBSERVATION_GAP_SECONDS`); target minimum 98% per siklus satu jam; persentase R, D, P dihitung dari semua siklus. Aturan latensi 25 ms dihapus.

- [ ] **Step 2: Tambah dua baris pada tabel konfigurasi `README.md`**

| Parameter | Deskripsi |
|---|---|
| `FAILURE_LOSS_THRESHOLD_PERCENT` | Batas packet loss yang masih dihitung available. Bawaan 99: satu balasan sudah cukup |
| `RED_AFTER_MINUTES` | Lama tanpa balasan sebelum status menjadi RTO. Bawaan 5 |

Baris lain di tabel itu tidak diubah.

- [ ] **Step 3: Pemeriksaan akhir**

Run: `dotnet build FmsOnboard.sln`
Expected: `Build succeeded`.

Run: `dotnet test FmsOnboard.Tests`
Expected: semua PASS.

Run: `git status --short`
Expected: hanya file yang disebut di rencana ini dan folder `docs/`.

- [ ] **Step 4: Commit**

```bash
git add RequirementsAvailability.md README.md docs/superpowers
git commit -m "docs: record the device status and availability rule"
```

- [ ] **Step 5: Serahkan langkah pemasangan kepada pemakai**

1. Cek `.env` di server. Jika ada `FAILURE_LOSS_THRESHOLD_PERCENT` atau `RED_AFTER_MINUTES`, ubah menjadi 99 dan 5, atau hapus barisnya.
2. Publish ulang, lalu restart collector dan web.
3. Catat tanggal pemasangan. Data sebelum tanggal itu dihitung dengan aturan lama.
4. Di jaringan server, buka dashboard di dua browser pada waktu berbeda dan pastikan durasi RTO sama.
