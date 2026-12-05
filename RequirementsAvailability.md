# Menentukan Availability setiap Perangkat Onboard

## Aturan status

Satu scan mengirim 5 paket ping ke satu IP.

| Paket diterima | Status | Dihitung |
|---|---|---|
| 5 | Reply | Uptime |
| 1 sampai 4 | Intermittent | Uptime |
| 0, belum 5 menit berturut-turut | Putus < 5 menit | Downtime |
| 0, sudah 5 menit atau lebih | RTO | Downtime |

Downtime dihitung sejak scan gagal pertama. Satu paket yang diterima mengakhiri keadaan putus.

## Cara hitung

`availability = uptime / (uptime + downtime) x 100%`

Hasil satu scan berlaku sampai scan berikutnya.

Waktu yang tidak dihitung:

- Jam istirahat.
- Menit saat unit sedang delay atau BD. Sisa hari tetap dihitung.
- Jeda antar-scan yang lebih lama dari `MAX_OBSERVATION_GAP_SECONDS`.

## Availability Perangkat Onboard secara keseluruhan

- Minimum availability perangkat dalam 1 siklus (1 jam): 98%.
- Persentase availability perangkat R, D, dan P dihitung dari semua siklus.
