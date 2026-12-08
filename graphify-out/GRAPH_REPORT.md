# Graph Report - ONBOARD-PERFORMANCE-main  (2026-12-08)

## Corpus Check
- Corpus is ~39,831 words - fits in a single context window. You may not need a graph.

## Summary
- 505 nodes · 1069 edges · 30 communities (22 shown, 8 thin omitted)
- Extraction: 94% EXTRACTED · 6% INFERRED · 0% AMBIGUOUS · INFERRED: 59 edges (avg confidence: 0.86)
- Token cost: 186,575 input · 0 output

## Community Hubs (Navigation)
- Collector ping loop
- Project files and imports
- SQLite database service
- AppConfig settings
- Machine map from MineStar
- Availability rules in docs
- Scan exclusions and tests
- Solution and projects
- Availability and monthly reports
- Device status rule tests
- Unit history service tests
- Unit history drawer JS
- Device status row model
- Scan run records
- Device status design
- Ping history feature design
- Hourly availability board
- Session notes and deploy
- Availability requirements
- System architecture
- Unit priority and RTO
- IP network ranges
- SignalR npm dependency
- Status display labels
- Dashboard page route

## God Nodes (most connected - your core abstractions)
1. `AppConfig` - 94 edges
2. `DatabaseService` - 36 edges
3. `FmsOnboard.Core` - 24 edges
4. `DeviceStatusRuleTests` - 16 edges
5. `ExclusionTests` - 16 edges
6. `ReportExclusionTests` - 16 edges
7. `UnitHistoryTests` - 16 edges
8. `DateOnly` - 16 edges
9. `DeviceStatusRow` - 15 edges
10. `TelemetrySnapshotStore` - 15 edges

## Surprising Connections (you probably didn't know these)
- `Pelacakan Durasi RTO Persisten` --semantically_similar_to--> `rto_seconds dari server (BuildEnrichedDashboardRows, resolveUnitRto)`  [INFERRED] [semantically similar]
  README.md → docs/superpowers/specs/2026-12-04-status-perangkat-availability-design.md
- `Parameter konfigurasi (FAILURE_LOSS_THRESHOLD_PERCENT, RED_AFTER_MINUTES, dll)` --semantically_similar_to--> `Nilai bawaan baru AppConfig (99 dan 5)`  [INFERRED] [semantically similar]
  README.md → docs/superpowers/specs/2026-12-04-status-perangkat-availability-design.md
- `Aturan status scan (Reply, Intermittent, Putus < 5 menit, RTO)` --semantically_similar_to--> `Tabel aturan status (Green, Yellow, Orange, Red)`  [INFERRED] [semantically similar]
  RequirementsAvailability.md → docs/superpowers/specs/2026-12-04-status-perangkat-availability-design.md
- `Target minimum availability 98% per siklus 1 jam` --references--> `Papan baris perangkat, kolom jam (pendekatan B)`  [INFERRED]
  RequirementsAvailability.md → docs/superpowers/specs/2026-12-07-papan-availability-per-jam-design.md
- `CollectorWorker` --references--> `AppConfig`  [EXTRACTED]
  FmsOnboard.Collector/CollectorWorker.cs → FmsOnboard.Core/AppConfig.cs

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Dokumen yang mendefinisikan aturan status dan availability** — requirementsavailability_status_rules, docs_superpowers_specs_2026_12_04_status_perangkat_availability_design_status_rule_table, readme_config_parameters [INFERRED 0.85]
- **Fitur riwayat ping per unit: desain, implementasi, data** — docs_superpowers_specs_2026_12_07_riwayat_ping_unit_design_doc, docs_catatan_sesi_2026_12_08_unithistoryservice, docs_catatan_sesi_2026_12_08_unit_history_ui, docs_superpowers_specs_2026_12_07_riwayat_ping_unit_design_data_tables [INFERRED 0.85]
- **Alur pengecualian per waktu dari collector ke laporan** — docs_superpowers_plans_2026_12_05_akurasi_laporan_ensureexcludedoidsfresh, docs_superpowers_plans_2026_12_05_akurasi_laporan_applyexclusions, docs_superpowers_plans_2026_12_05_akurasi_laporan_excluded_seconds, docs_superpowers_plans_2026_12_05_akurasi_laporan_buildreport, docs_superpowers_plans_2026_12_05_akurasi_laporan_monthlyreportservice [EXTRACTED 1.00]
- **Alur riwayat ping unit: data, endpoint, drawer** — docs_superpowers_plans_2026_12_07_riwayat_ping_unit_unithistoryservice, docs_superpowers_plans_2026_12_07_riwayat_ping_unit_history_endpoint, docs_superpowers_plans_2026_12_07_riwayat_ping_unit_unit_history_js, docs_superpowers_plans_2026_12_07_riwayat_ping_unit_unit_history_css, docs_superpowers_plans_2026_12_07_riwayat_ping_unit_drawer [EXTRACTED 1.00]

## Communities (30 total, 8 thin omitted)

### Community 0 - "Collector ping loop"
Cohesion: 0.06
Nodes (12): FmsOnboard.Web, CollectorWorker, GpsMetricService, PingStat, AuthMiddleware, DashboardUpdaterService, TelemetryHub, TelemetrySnapshotStore (+4 more)

### Community 1 - "Project files and imports"
Cohesion: 0.06
Nodes (21): FmsOnboard.Tests, FmsOnboard.Core, FmsOnboard.Collector, Constants, UnitHistoryService, CyclePayloadTone, FmtPct, GetBool (+13 more)

### Community 2 - "SQLite database service"
Cohesion: 0.09
Nodes (5): DatabaseService, DailyAvailability, HourlyBoardTests, ReportDatesTests, DateOnly

### Community 3 - "AppConfig settings"
Cohesion: 0.05
Nodes (37): AppConfig, AllowedNetworks, AvailabilityKeepMonths, AvailabilityPurge, BaseDir, BreakEnd, BreakStart, CanaryIps (+29 more)

### Community 4 - "Machine map from MineStar"
Cohesion: 0.11
Nodes (19): MachineMapService, CachePayload, Rows, SavedAt, MapWatcher, Targets, RawCacheRow, D (+11 more)

### Community 5 - "Availability rules in docs"
Cohesion: 0.06
Nodes (34): ApplyExclusions, Halaman Awal Running, bd_daily (penanda hari BD), BuildReport, EnsureExcludedOidsFresh, availability_daily.excluded_seconds, GetAvailabilityDates, GetHourlyRdpAvailability (+26 more)

### Community 6 - "Scan exclusions and tests"
Cohesion: 0.14
Nodes (4): DelayRow, MachineTarget, ExclusionTests, ReportExclusionTests

### Community 7 - "Solution and projects"
Cohesion: 0.09
Nodes (24): FmsOnboard.Backup, net8.0, Microsoft.NET.Sdk, FmsOnboard.Collector, net8.0, FmsOnboard.Core, net8.0, Microsoft.NET.Sdk (+16 more)

### Community 8 - "Availability and monthly reports"
Cohesion: 0.15
Nodes (4): AvailabilityReportService, Agg, MonthlyReportService, DevAcc

### Community 9 - "Device status rule tests"
Cohesion: 0.18
Nodes (3): DeviceStatusDisplay, DeviceStatusDisplayTests, DeviceStatusRuleTests

### Community 11 - "Unit history drawer JS"
Cohesion: 0.32
Nodes (15): build(), chart(), close(), events(), init(), load(), move(), open() (+7 more)

### Community 12 - "Device status row model"
Cohesion: 0.15
Nodes (13): DeviceStatusRow, AvgRttMs, DeviceType, FailSince, IpAddress, IsAvailable, LastCheckedAt, MachineName (+5 more)

### Community 13 - "Scan run records"
Cohesion: 0.18
Nodes (9): ScanRun, CheckedCount, DurationSeconds, ErrorMessage, FinishedAt, Id, ScanStatus, StartedAt (+1 more)

### Community 14 - "Device status design"
Cohesion: 0.25
Nodes (8): Desain: status perangkat dan availability, Label tampil seragam di empat tempat, Nilai bawaan baru AppConfig (99 dan 5), Risiko: perangkat 1 dari 5 paket dihitung available, DatabaseService.SaveScanResults, Project FmsOnboard.Tests (xUnit), Parameter konfigurasi (FAILURE_LOSS_THRESHOLD_PERCENT, RED_AFTER_MINUTES, dll), Upgrade dari Aturan Status Lama (40 dan 15 menjadi 99 dan 5)

### Community 16 - "Ping history feature design"
Cohesion: 0.32
Nodes (7): Fitur riwayat ping per unit (implementasi), unit-history.js dan unit-history.css, UnitHistoryService.Build dan endpoint /api/units/{oid}/history, Tabel ping_history dan downtime_history, Riwayat ping per unit (desain), Grafik utama median waktu balas per 5 menit, Panel Detail Unit (Drawer)

### Community 17 - "Hourly availability board"
Cohesion: 0.25
Nodes (8): Papan baris perangkat, kolom jam (pendekatan B), Keadaan sel papan (target tercapai, gagal, tanpa sampel, istirahat, berjalan, belum terjadi), Desain: papan availability per jam, GetHourlyRdpAvailability dan /api/availability/hourly, Grafik garis Tren Availability Perangkat (renderRdpTrendChart, dihapus), Tata letak responsif papan (24 kolom, dua papan, dibalik), Laporan Availability Historis (/report/sqlite), Upgrade Perhitungan Delay dan BD

### Community 18 - "Session notes and deploy"
Cohesion: 0.29
Nodes (7): Branch feat/riwayat-ping-unit belum di-merge ke main, Masalah kecil yang ditunda, Cara deploy Web (publish, backup, web_new, update_web.bat), Catatan sesi 2026-12-07 sampai 2026-12-08, PC dev dan PC monitoring, Keputusan terbuka: angka persen harian di drawer, PC Deploy dengan CrowdStrike Falcon (UseAppHost=false, start_*.bat)

### Community 19 - "Availability requirements"
Cohesion: 0.33
Nodes (7): Tabel aturan status (Green, Yellow, Orange, Red), Daftar RTO (kejadian 5 menit atau lebih), Menentukan Availability setiap Perangkat Onboard, Waktu yang tidak dihitung (istirahat, delay/BD, gap scan), Rumus availability = uptime / (uptime + downtime), Aturan status scan (Reply, Intermittent, Putus < 5 menit, RTO), Target minimum availability 98% per siklus 1 jam

### Community 20 - "System architecture"
Cohesion: 0.33
Nodes (7): FmsOnboard.Collector, FmsOnboard.Core, FMS Onboard Monitoring (FMSONB), SQL Server MineStar (msmodel_rep/mshist_rep), SignalR Hub (/telemetryHub), SQLite Storage (monitoring.db), FmsOnboard.Web

### Community 21 - "Unit priority and RTO"
Cohesion: 0.50
Nodes (4): rto_seconds dari server (BuildEnrichedDashboardRows, resolveUnitRto), Pelacakan Durasi RTO Persisten, Indikator status OP, HS, R, D, P, G, Klasifikasi Prioritas Unit (Need Check, Monitoring, Breakdown, Normal)

### Community 23 - "SignalR npm dependency"
Cohesion: 0.67
Nodes (3): dependencies, @microsoft/signalr@^8.0.29, @microsoft/signalr

### Community 24 - "Status display labels"
Cohesion: 1.00
Nodes (3): DeviceStatusDisplay, Index.cshtml dashboard (legenda, statusLabel, resolveUnitRto), rto_seconds (durasi RTO dari server)

## Knowledge Gaps
- **128 isolated node(s):** `net8.0`, `Microsoft.NET.Sdk`, `net8.0`, `Microsoft.Extensions.Hosting (8.0.1)`, `Microsoft.NET.Sdk.Worker` (+123 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 177 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **8 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `AppConfig` connect `AppConfig settings` to `Collector ping loop`, `Project files and imports`, `SQLite database service`, `Machine map from MineStar`, `Scan exclusions and tests`, `Availability and monthly reports`, `Device status rule tests`, `Unit history service tests`, `Scan run records`, `Env config loading`, `IP network ranges`, `Dashboard page route`?**
  _High betweenness centrality (0.246) - this node is a cross-community bridge._
- **Are the 6 inferred relationships involving `AppConfig` (e.g. with `DeviceStatusRuleTests.DeviceStatusRuleTests()` and `ExclusionTests.ExclusionTests()`) actually correct?**
  _`AppConfig` has 6 INFERRED edges - model-reasoned connections that need verification._
- **What connects `net8.0`, `Microsoft.NET.Sdk`, `net8.0` to the rest of the system?**
  _128 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Collector ping loop` be split into smaller, more focused modules?**
  _Cohesion score 0.06313497822931785 - nodes in this community are weakly interconnected._
- **Why does `FmsOnboard.Core` connect `Project files and imports` to `Collector ping loop`, `Device status rule tests`?**
  _High betweenness centrality (0.061) - this node is a cross-community bridge._
- **Should `Project files and imports` be split into smaller, more focused modules?**
  _Cohesion score 0.0641025641025641 - nodes in this community are weakly interconnected._
- **Why does `DeviceStatusRow` connect `Device status row model` to `Project files and imports`, `SQLite database service`, `Device status rule tests`?**
  _High betweenness centrality (0.035) - this node is a cross-community bridge._