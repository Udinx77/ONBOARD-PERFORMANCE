# Desain: papan availability per jam

Ukuran: perubahan kecil. Menggantikan grafik garis "Tren Availability Perangkat" di `/report/sqlite`.

## Maksud

Pembaca harus langsung tahu jam berapa, dan perangkat mana (Radio, Display, PLE), yang tidak mencapai 98%. Syaratnya ada di `RequirementsAvailability.md`: minimal 98% per siklus 1 jam. Dashboard juga tidak boleh terlihat seperti hasil template AI.

## Tujuan

- Jam di bawah 98% terlihat tanpa hover.
- Jam tanpa data, jam istirahat, dan jam yang belum terjadi terlihat berbeda dari jam yang punya angka.
- Terbaca di layar HP tanpa geser ke samping.

## Bukan tujuan

- Mengubah cara hitung. Nilai sel tetap `ping berhasil / total ping` dalam satu jam, tanpa menit istirahat, delay, dan BD.
- Mengubah kartu donat, tabel ranking, warna ambang 90% dan 75% di halaman, atau dashboard live.
- Menambah pengaturan baru di `.env`.

## Yang dihindari

- Gradasi banyak warna. Hasil per jam hanya dua: mencapai target atau tidak.
- Angka dibulatkan sehingga 97.96 terbaca 98.0.
- Library grafik baru.

## Batasan

- Razor Pages dengan CSS dan JavaScript di dalam halaman, tema gelap yang sudah ada.
- Data dari `GET /api/availability/hourly`, diperbarui seperti sekarang (15 detik dan lewat SignalR).
- Format angka mengikuti halaman: titik sebagai desimal.

## Pendekatan

| | Cara | Untung | Rugi |
|---|---|---|---|
| A | Grafik garis diperbaiki (garis 98%, putus di jam kosong) | Paling murah | Tiga garis tetap bisa menumpuk |
| **B** | **Papan: baris perangkat, kolom jam** | **Menjawab langsung "kapan dan di mana gagal"** | **Bentuk tren kurang terasa** |
| C | Tiga grafik kecil | Tren jelas | Membandingkan antar-perangkat lambat |

Dipilih pemakai: **B**.

## Rancangan

Bagian ini usulan pelaksana, kecuali bentuk papan itu sendiri.

**Isi sel**

| Keadaan | Tampilan |
|---|---|
| 98% atau lebih | Angka, tanpa warna isi |
| Di bawah 98% | Angka tebal, isi merah |
| Jam sudah lewat, tanpa sampel | Tanda `–` |
| Jam yang seluruhnya istirahat | `Istirahat`, arsir |
| Jam yang sedang berjalan | Angka, garis tepi putus-putus |
| Jam belum terjadi | Kosong |

- Angka sel dipotong ke 1 desimal, tidak dibulatkan. Nilai 100 ditulis `100`.
- Target dibandingkan dengan nilai 2 desimal dari API.
- Ujung tiap baris menulis jumlah jam yang gagal, misalnya `3 dari 11 jam`. Jam yang sedang berjalan tidak ikut dihitung.
- Klik, ketuk, atau fokus keyboard pada sel menampilkan satu baris rincian di bawah papan: jam, perangkat, nilai 2 desimal, jumlah ping perangkat itu.
- Warna hijau dan kuning tidak dipakai di papan ini.

**Tata letak**

| Lebar panel | Susunan |
|---|---|
| 1040 px ke atas | 24 kolom jam, 3 baris perangkat |
| 600 sampai 1039 px | Dua papan: 00–11 dan 12–23 |
| Di bawah 600 px | Dibalik: jam menjadi baris, perangkat menjadi kolom. Jam yang belum terjadi tidak ditampilkan |

**Perubahan data**

`GetHourlyRdpAvailability` (`FmsOnboard.Core/DatabaseService.cs`) menambah ke hasilnya: target 98, penanda jam istirahat per jam, dan jumlah ping per perangkat. Penanda istirahat mengikuti `BREAK_START` dan `BREAK_END`.

**Pembersihan**

CSS dan JavaScript grafik lama (`.trend-line*`, `renderRdpTrendChart`) dihapus.

## Cara memeriksa

- Test xUnit untuk tambahan data: jam istirahat dan jumlah ping per perangkat.
- Diperiksa di browser pada lebar 1440, 900, dan 375 px dengan salinan database berisi data contoh.
- 42 test yang ada tetap lulus.
