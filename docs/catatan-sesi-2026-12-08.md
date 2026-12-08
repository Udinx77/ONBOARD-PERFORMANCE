# Catatan sesi 2026-12-07 sampai 2026-12-08

Catatan ini memindahkan pengetahuan sesi kerja ke komputer lain. Tidak berisi password atau connection string.

## Mesin
- PC dev: `P105010008579`, source di `C:\ONBOARD-PERFORMANCE-main`.
- PC monitoring: `BMP105010007073`, deploy di `C:\FmsOnboard` (`collector`, `web`, `backup`, `data`, `run.bat`, `update_web.bat`).
- Web dashboard: `http://BMP105010007073:5001`. Database SQLite: `C:\FmsOnboard\data\monitoring.db`.
- WinRM dan RPC ke PC monitoring ditolak. Proses di sana tidak bisa dihentikan dari PC dev, hanya file yang bisa disalin lewat `\\BMP105010007073\c$`.

## Cara deploy Web
1. `dotnet publish FmsOnboard.Web -c Release -o <folder>`.
2. Backup `C:\FmsOnboard\web` ke `C:\FmsOnboard\backup\web_<waktu>`.
3. Salin hasil publish ke `C:\FmsOnboard\web_new`, tanpa `.env`, `web.config`, dan `start_web.bat`.
4. Di PC monitoring jalankan `C:\FmsOnboard\update_web.bat`: menghentikan `dotnet FmsOnboard.Web.dll`, menyalin `web_new` ke `web`, menghapus `web_new`, lalu membuka jendela "FMS Web" baru.

`.env` tidak ikut publish. Bila folder deploy kehilangan `.env`, `data`, atau file `.sql`, aplikasi gagal jalan walau build lulus.

## Status
- Fitur riwayat ping per unit ada di branch `feat/riwayat-ping-unit` (commit `1cb0215`, `a855e0c`, `817c2a3`), belum di-merge ke `main`. Repo tidak punya remote. Commit dan merge dikerjakan sendiri oleh user.
- Build `817c2a3` sudah berjalan di PC monitoring sejak 2026-12-08. Backup web sebelumnya: `C:\FmsOnboard\backup\web_20261208_0818`. Collector tidak diubah.

## Fitur riwayat ping per unit
- Data: `UnitHistoryService.Build` di `FmsOnboard.Core`, endpoint `GET /api/units/{oid}/history?date=YYYY-MM-DD`. Hanya membaca `ping_history` dan `downtime_history`.
- Tampilan: `wwwroot/js/unit-history.js` dan `wwwroot/css/unit-history.css`, dipanggil dari `openDrawer` dan `closeDrawer` di `Pages/Index.cshtml`. Drawer selebar `min(960px, 100vw)`.
- RTO = putus `RED_AFTER_MINUTES` (5) menit atau lebih. Scan dihitung dibalas bila `packet_loss_pct < 99`.
- User menolak grafik batang dan tampilan "AI slop". Gaya mengikuti dashboard: gelap, Inter dan JetBrains Mono, satu aksen `#38bdf8`, merah RTO `#e65c6e`.

## Keputusan yang masih terbuka
- Angka persen harian besar tidak dipakai di drawer. Tabel detail hanya menunjukkan hari ini, jadi tanggal lalu tidak punya angka persen harian. Belum dikonfirmasi user.

## Masalah kecil yang ditunda
- Durasi RTO yang masih berlangsung memakai jam browser.
- Tanggal di luar rentang yang diketik manual menghasilkan 400, dan "Coba lagi" mengulang tanggal yang sama.
- Teks rincian `aria-live` ditulis ulang tiap refresh 60 detik.
- Batas `max` tanggal tidak bergeser lewat tengah malam sampai drawer dibuka ulang.
- Nama zona waktu format Windows di `TIMEZONE_NAME` membuat `Intl` error di drawer.
- Belum ada test untuk RTO yang masih berlangsung sejak kemarin, dan endpoint belum punya test otomatis.
- Query riwayat memakai index sampai `(machine_oid, device_type)`, belum `checked_at`.
