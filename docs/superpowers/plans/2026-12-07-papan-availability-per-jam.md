# Papan Availability Per Jam Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Mengganti grafik garis per jam di `/report/sqlite` dengan papan yang menunjukkan jam dan perangkat di bawah 98%.

**Architecture:** `GetHourlyRdpAvailability` menambah field; halaman merender tabel HTML dari JSON itu dalam tiga susunan menurut lebar panel.

**Tech Stack:** .NET 8, Razor Pages, SQLite, JavaScript tanpa library, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-07-papan-availability-per-jam-design.md`

## Global Constraints

- Cara hitung nilai sel tidak berubah. Tanpa library baru, tanpa pengaturan `.env` baru.
- Target `98.0`. Angka sel dipotong ke 1 desimal; titik sebagai desimal.
- Susunan: panel >= 1040 px 24 kolom; 600–1039 px dua papan; < 600 px dibalik.
- Folder ini bukan repo git, jadi tidak ada langkah commit.

## Review Focus

- Tanggal tanpa sampel sama sekali: papan tetap tampil dengan pesan, bukan error.
- Pembaruan 15 detik: sel yang dipilih dan fokus keyboard tidak hilang.
- `BREAK_START`/`BREAK_END` tidak pas di jam bulat: jam yang terkena sebagian tetap menampilkan angka.
- API gagal: data terakhir tetap tampil dengan keterangan gagal.
- 97.96 tidak boleh tampil sebagai 98.0.

---

### Task 1: Data per jam

**Files:** Modify `FmsOnboard.Core/DatabaseService.cs` (`GetHourlyRdpAvailability`); Test `FmsOnboard.Tests/HourlyBoardTests.cs`.

**Interfaces:** Produces JSON `target: double`, `current_hour: int?` (null jika bukan hari ini), dan per jam `is_break: bool`, `nR: long`, `nD: long`, `nP: long`.

- [ ] Tulis test untuk field di atas, jalankan, pastikan gagal.
- [ ] Tambah field, jalankan `dotnet test`, pastikan semua lulus.

### Task 2: Papan di halaman

**Files:** Modify `FmsOnboard.Web/Pages/SqliteReport.cshtml` (CSS `.trend-*`, markup section tren, `renderRdpTrendChart`).

**Interfaces:** Consumes field dari Task 1.

- [ ] Ganti CSS, markup, dan script grafik dengan papan.
- [ ] Periksa di browser pada 1440, 900, dan 375 px dengan data contoh, termasuk lima butir Review Focus yang bisa dilihat.
