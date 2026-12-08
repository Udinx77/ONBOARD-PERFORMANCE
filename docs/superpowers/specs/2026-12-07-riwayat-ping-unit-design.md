# Riwayat ping per unit

Status: menunggu persetujuan.

## Tujuan
User dapat melihat performa perangkat onboard (Radio, Display, PLE) pada satu unit, dan kapan perangkat itu RTO.

## Pendekatan
| | Isi | Hasil |
|---|---|---|
| A | Riwayat per unit: kapan putus, berapa lama | **Dipilih**, ditambah grafik garis |
| B | A + koordinat posisi terakhir | Tidak dipilih, perlu ubah collector dan query GPS |
| C | B + sebaran titik RTO | Tidak dipilih |

## Rancangan
- Halaman unit, dibuka dari panel unit di dashboard. Pilih tanggal (satu hari).
- Angka utama: persen scan dibalas dibanding target 98%, plus satu kalimat tentang RTO.
- Tombol Radio, Display, PLE memilih perangkat untuk grafik utama.
- Grafik utama: garis median waktu balas (`avg_rtt_ms`) per 5 menit. Garis putus saat RTO atau tidak ada balasan.
  - Arsir merah: RTO. Arsir garis miring: tidak dihitung (`excluded`).
  - Kursor, sentuhan, atau panah kiri dan kanan menampilkan rincian 5 menit itu.
- Di bawahnya tiga garis kecil, satu per perangkat: persen scan dibalas per 5 menit. Tanpa grafik batang.
- Daftar RTO: hanya kejadian selama `RED_AFTER_MINUTES` (5 menit) atau lebih, sama dengan status Red di dashboard. Kejadian yang bertumpuk di beberapa perangkat jadi satu baris.
- Gaya mengikuti dashboard yang ada: warna gelap, Inter dan JetBrains Mono.

## Data
Hanya membaca `ping_history` dan `downtime_history`. Collector dan skema database tidak berubah.

## Batasan
- Riwayat grafik sepanjang `PING_HISTORY_RETENTION_DAYS` (30 hari).
- Ketelitian waktu mengikuti jeda scan, sekitar 1 menit.

## Tidak termasuk
Lokasi, tren beberapa hari, ekspor, notifikasi.
