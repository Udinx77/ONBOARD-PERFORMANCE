# FMS Onboard Monitoring (FMSONB)

Sistem pemantauan telemetri peragnkat onboard unit hauler dan loader di tambang batu bara secara real-time berbasis **C# (.NET 8)**, **ASP.NET Core Razor Pages**, dan **SignalR**. Aplikasi ini mengintegrasikan status operasional dan satelit GPS dari database replikasi **MineStar** (`msmodel_rep` & `mshist_rep`) dengan hasil pemantauan konektivitas jaringan (*ping*) perangkat onboard pada unit Hauler dan Loader.

---

## Arsitektur Sistem

Solusi `FMSONB` dibangun dengan pemisahan layanan antara proses pengumpulan data (*collector*) dan antarmuka web (*dashboard*) melalui database **SQLite** bersama serta siaran **SignalR**:

```text
+-----------------------+       +------------------------+
|  SQL Server MineStar  |       |  Perangkat Onboard     |
| (msmodel_rep/mshist)  |       |  (Radio, Display, PLE) |
+-----------+-----------+       +-----------+------------+
            |                               |
            v                               v
+--------------------------------------------------------+
|               FmsOnboard.Collector (.NET 8)            |
|  - Asynchronous ICMP Ping Scanner                      |
|  - Sinkronisasi Status Unit, Delay, BD & GPS Satelit   |
+---------------------------+----------------------------+
                            |
                            v
                 +--------------------+
                 |   SQLite Storage   |
                 |  (monitoring.db)   |
                 +----------+---------+
                            |
                            v
+--------------------------------------------------------+
|                  FmsOnboard.Web (.NET 8)               |
|  - SignalR Hub (/telemetryHub)                         |
|  - Live Telemetry Dark Dashboard & REST API            |
+--------------------------------------------------------+
```

---

## Struktur Proyek

```text
FMSONB/
├── FmsOnboard.sln                  # Solution utama .NET 8
├── FmsOnboard.Core/                # Model domain, AppConfig, dan akses data SQL/SQLite
├── FmsOnboard.Collector/           # Worker service pemindai ping ICMP & sinkronisasi SQL
└── FmsOnboard.Web/                 # Aplikasi web ASP.NET Core & SignalR Hub
    ├── Pages/
    │   └── Index.cshtml            # Dashboard Live Telemetry (Dark Mode)
    ├── wwwroot/
    │   └── js/signalr.min.js       # Client library SignalR lokal
    └── appsettings.json            # Konfigurasi koneksi & parameter ambang batas
```

---

## Cakupan Armada & Indikator Telemetri

Dashboard memantau unit aktif yang terdaftar memiliki IP perangkat onboard berdasarkan kode awalan (*prefix*) unit:

- **Loader**: `CB`, `HB`, `KB`
- **Hauler (HD)**: `CT`, `KT`

Setiap kartu unit menampilkan 6 indikator lingkaran (*circular status lamps*) secara real-time:

| Kode | Parameter | Sumber Data | Keterangan |
| :--- | :--- | :--- | :--- |
| **OP** | Operasional | MineStar | Status mesin aktif (`RUN`), mati (`OFF`), delay (`DLY`), atau breakdown (`BD`) |
| **HS** | Health / Delay | MineStar | Kondisi operasi normal atau nama kode delay aktif (`DelayClassName`) |
| **R** | Radio | Ping Collector | Status konektivitas jaringan dan *packet loss* perangkat Radio onboard |
| **D** | Display | Ping Collector | Status konektivitas jaringan dan *packet loss* perangkat Display onboard |
| **P** | PLE | Ping Collector | Status konektivitas jaringan dan *packet loss* perangkat PLE onboard |
| **G** | GPS Satelit | MineStar | Jumlah satelit GPS terhadap ambang `GpsRedBelow` dan `GpsYellowMax` |

### Klasifikasi Prioritas Unit

1. **Need Check**: Minimal satu perangkat onboard (`R`, `D`, atau `P`) mengalami *Request Time Out* (`Red`), disertai penghitung durasi RTO otomatis.
2. **Monitoring**: Terdapat degradasi jaringan (`Yellow` atau `Orange`) tanpa status `Red`.
3. **Breakdown**: Unit berada dalam status breakdown (`is_bd`) pada sistem MineStar.
4. **Normal**: Seluruh perangkat jaringan dan status operasional unit berjalan normal.

---

## Fitur Utama

- **Real-Time Live Telemetry**: Pembaruan status unit, ringkasan armada, dan peringatan status collector secara instan melalui WebSocket/SignalR (`/telemetryHub`).
- **Pelacakan Durasi RTO Persisten**: Menghitung durasi waktu putus koneksi (`RTO`) sejak pertama kali terdeteksi gagal ping.
- **Pengelompokan Segmen IP RTO**: Mengelompokkan seluruh IP perangkat yang mengalami RTO berdasarkan subnet VLAN (`/24`) beserta fitur salin cepat format tabel (TSV) untuk analisis di Excel.
- **Panel Detail Unit (Drawer)**: Menampilkan rincian alamat IP, status ping, persentase *availability*, *packet loss*, serta metrik **Cycle** dan **Payload (`>= 67t`)** khusus unit Hauler.
- **Laporan Availability Historis (`/report/sqlite`)**: Menghitung availability perangkat dengan mengecualikan jam istirahat operasional (`12:00-13:00`) serta unit berstatus delay, breakdown (`BD`), atau `IDWP`.

---

## Prasyarat Sistem

- **.NET 8.0 SDK** (untuk kompilasi) dan **ASP.NET Core Runtime 8.0 / Hosting Bundle** (untuk server deploy).
- **ODBC Driver for SQL Server** yang terpasang pada mesin host untuk akses read-only ke database replikasi MineStar (`msmodel_rep` dan `mshist_rep`).
- Konektivitas jaringan dari server collector menuju segmen VLAN perangkat onboard dan server SQL MineStar.

---

## Konfigurasi

Sesuaikan konfigurasi pada `appsettings.json` atau variabel lingkungan (`.env`) sebelum menjalankan aplikasi:

| Parameter | Deskripsi |
| :--- | :--- |
| `ConnectionStrings:MineStar` | String koneksi read-only ke SQL Server (`msmodel_rep` / `mshist_rep`) |
| `SqlitePath` | Path absolut file database SQLite bersama (misal `C:\FmsOnboard\data\monitoring.db`) |
| `GpsRedBelow` | Batas maksimum jumlah satelit GPS yang dikategorikan kritis (merah) |
| `GpsYellowMax` | Batas maksimum jumlah satelit GPS yang dikategorikan peringatan (kuning) |
| `SqlRefreshSeconds` | Interval siklus pembacaan data telemetri dari SQL Server (dalam detik) |
| `FAILURE_LOSS_THRESHOLD_PERCENT` | Batas packet loss yang masih dihitung available. Bawaan 99: satu balasan sudah cukup |
| `RED_AFTER_MINUTES` | Lama tanpa balasan sebelum status menjadi RTO. Bawaan 5 |

---

## Build & Deployment

Jalankan perintah berikut dari root direktori solusi (`FMSONB`):

### 1. Restore & Build (Development)
```powershell
dotnet restore FmsOnboard.sln
dotnet build FmsOnboard.sln -c Release
```

### 2. Publish ke Direktori Produksi
```powershell
# Publish aplikasi Web Dashboard
dotnet publish FmsOnboard.Web/FmsOnboard.Web.csproj -c Release -o C:\FmsOnboard\web

# Publish service Collector
dotnet publish FmsOnboard.Collector/FmsOnboard.Collector.csproj -c Release -o C:\FmsOnboard\collector

# Publish alat backup database
dotnet publish FmsOnboard.Backup/FmsOnboard.Backup.csproj -c Release -o C:\FmsOnboard\backup
```

#### PC Deploy dengan CrowdStrike Falcon
PC deploy tidak dapat menjalankan file `.exe` aplikasi. Hanya `dotnet.exe` milik Microsoft yang dipakai.

- Biarkan `UseAppHost=false` pada Web, Collector, dan Backup. Jangan publish self-contained atau single-file.
- Jalankan lewat `start_web.bat`, `start_collector.bat`, dan `start_backup.bat`. Ketiganya ikut ke folder publish.
- PC deploy membutuhkan ASP.NET Core Runtime 8.0.
- `query_machine_ips.sql` ikut ke folder publish Web dan Collector, dan menimpa versi lama di server bila file di source lebih baru. Jika Anda pernah mengubah query itu langsung di server, simpan dulu.
- `.env` dan `query_gps.sql` tidak ada di repository. Salin sendiri ke folder server.
- Publish di PC pengembangan, lalu **timpa** file di folder server. Jangan kosongkan foldernya: `.env`, file `.sql`, `machine_map_cache.json`, dan database harus tetap ada. Jika file `.bat` di server sudah Anda ubah sendiri, simpan dulu sebelum menimpa.
- `.env` di folder backup harus berisi `DB_FILE` yang menunjuk ke database yang sama dengan Collector. Jika tidak, backup gagal dengan pesan "Database tidak ditemukan".

### 3. Menjalankan Aplikasi
Pastikan `FmsOnboard.Collector` berjalan terlebih dahulu untuk mengisi data ping ke SQLite (`start_collector.bat`), kemudian jalankan `FmsOnboard.Web` (`start_web.bat`). Akses dashboard melalui browser pada alamat `http://<server-ip>:5001`. Backup database dijalankan dengan `start_backup.bat`.

### 4. Upgrade dari Aturan Status Lama
Aturan status lama memakai `FAILURE_LOSS_THRESHOLD_PERCENT=40` dan `RED_AFTER_MINUTES=15`. Nilai di `.env` mengalahkan nilai bawaan aplikasi.

1. Periksa file `.env` yang dipakai Web Dashboard **dan** yang dipakai Collector. Masing-masing aplikasi membaca `.env` dari folder tempat ia dijalankan. Jika salah satu dari dua setelan itu ada, ubah menjadi `99` dan `5`, atau hapus barisnya.
2. Publish ulang, lalu restart Collector dan Web Dashboard.
3. Catat tanggal pemasangan. Data sebelum tanggal itu dihitung dengan aturan lama, sehingga laporan yang melewati tanggal tersebut mencampur dua aturan.

### 5. Upgrade Perhitungan Delay dan BD
Laporan tidak lagi membuang unit seharian. Hanya menit saat unit delay atau BD yang tidak dihitung, sehingga angka laporan akan berubah.

- Collector dan Web Dashboard **wajib** diperbarui bersamaan. Web lama masih menghapus penanda BD dan mencatat semua unit tidak normal sebagai BD, dan collector lama tidak mencatat menit yang dikecualikan.
- Data yang tersimpan sebelum upgrade tidak punya catatan menit yang dikecualikan. Pada hari-hari itu, unit yang dulu dilewati tidak punya data tetapi tetap diharapkan penuh, sehingga coverage laporan lama bisa turun.
- Penanda BD yang tercatat sebelum upgrade bisa mencakup unit yang hanya delay biasa.
- Perangkat yang punya menit dikecualikan tetapi tidak punya data tidak dihitung sebagai target. Sisa harinya tetap masuk coverage.
- Jika SQL Server tidak terjangkau lebih dari 5 menit, daftar pengecualian dikosongkan dan semua unit dihitung normal.
