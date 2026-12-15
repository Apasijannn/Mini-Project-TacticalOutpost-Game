# Desain map "Blackout City" untuk Final Operation

Status: **disetujui 15 Desember 2026**. Aset belum diimpor, jadi ukuran dan posisi di bawah masih rencana.

## Tujuan

Mengganti Procedural Arena di pilihan map Final Operation dengan kota malam dari aset
[Demo City by Versatile Studio](https://assetstore.unity.com/packages/3d/environments/urban/demo-city-by-versatile-studio-mobile-friendly-269772).
Map tetap harus membuktikan rubrik EAS: performa pemain mengubah DDA, lalu DDA mengubah PCG.

**Termasuk:** satu perempatan kota, tiga jalur serangan, barikade, jalur belakang, dan supply yang diatur PCG.

**Tidak termasuk:** seluruh kota, gedung yang bisa dimasuki, kendaraan yang bisa dipakai, perubahan pada Mode 01, 02, dan 03.

## Pendekatan

| Pilihan | Kelebihan | Kekurangan |
|---|---|---|
| **Jalan dan gedung tetap, isi diatur PCG (dipilih)** | Bukti PCG dan DDA kuat, jalur mudah dijamin valid | Perlu menyiapkan slot barikade |
| Kota sepenuhnya tetap | Paling cepat | Bukti PCG di layout hilang |
| Seluruh kota dibangkitkan | Variasi terbesar | Model aset dibuat untuk satu kota, hasilnya rawan rusak |

## Layout

Ukuran rencana 128 × 92 m.

| Area | Isi |
|---|---|
| Tengah | Generator di perempatan terbuka |
| Barat | Jalan raya lebar, jalur utama zombie |
| Utara | Jalan di antara gedung, jalur utama zombie |
| Selatan | Jalan di bawah jalan layang, jalur utama zombie |
| Timur | Titik awal pemain dan VIPER, area parkir |

Nama jalur North, West, dan South dipertahankan supaya wave, fuse, dan blackout per jalur tetap bekerja.

Jalur belakang:

1. Gang barat laut, dari jalan utara ke jalan barat.
2. Kolong jalan layang, dari jalan selatan ke jalan barat.
3. Lorong timur laut, dari jalan utara ke sisi timur perempatan.

## Aturan PCG

Posisi slot disiapkan manual di scene. PCG memilih slot yang dipakai dari seed, nomor wave, dan difficulty.

| Parameter | Difficulty 0 | Difficulty 0,5 | Difficulty 1 |
|---|---:|---:|---:|
| Jalur belakang terbuka | 0 | 1 | 3 |
| Barikade pelindung | 9 | 7 | 5 |
| Supply di map | 4 | 3 | 2 |

- Layout disusun saat sesi dimulai dan diperbarui pada setiap jeda antar-wave.
- Barikade tidak muncul atau hilang dalam jarak 8 m dari pemain, VIPER, atau zombie.
- Seed, wave, dan difficulty yang sama menghasilkan pilihan awal yang sama. Slot yang tertahan karena ada pemain atau NPC di dekatnya bisa berbeda.
- Saat DDA dimatikan (F5), dipakai nilai difficulty 0,5.

## Validasi

Sebelum layout dipakai:

1. Ketiga jalur utama punya jalur NavMesh lengkap ke generator, untuk zombie biasa dan boss.
2. Pemain punya jalur lengkap ke generator.
3. Setiap supply bisa dicapai pemain.

Bila gagal, kandidat lain dicoba, maksimal 12 kali. Setelah itu dipakai susunan tanpa barikade tambahan. Titik taktis VIPER dihitung ulang setelah layout berubah. Panel F10/F11 menampilkan jumlah jalur terbuka, barikade, percobaan, dan alasan penolakan.

## Penyesuaian aset

- Konversi material ke URP.
- Tambah collider gedung, pagar, dan pilar. Aset hanya menyediakan collider jalan.
- Tutup bagian kota di luar perempatan dengan gedung dan barikade.
- Ganti cahaya bake di area main dengan lampu yang bisa dikendalikan sistem blackout. Batasi jumlah lampu yang menghasilkan bayangan.
- Bake NavMesh untuk zombie biasa dan boss. Barikade memotong NavMesh saat bermain, tanpa bake ulang.

## Perubahan di project

- Scene baru `Assets/Scenes/Final/BlackoutCity.unity`, dibuat dari salinan scene aset.
- `FinalMode.Map.Procedural` diganti `City`. Kartu map, laporan akhir, skor terbaik, dan grading warna mengikuti.
- Script baru untuk memuat kota dan mengatur slot PCG.
- Mode 02 tetap memakai Procedural Arena seperti sekarang.

## Status (15 Des 2026)

Sudah dibangun dan diuji otomatis; lihat bagian "Verifikasi Blackout City" di README. Tambahan di luar rancangan: hujan dan kabut jalan, langit badai dengan petir, lantai gedung terbakar sebagai penanda arah, bangkai pickup dan motor (Doomsday Pickup), barikade militer (DefenseLine, Sector Warzone), poster karantina dan grafiti, kabel listrik, puing dan sampah yang menumpuk di tepi dinding, jendela kota yang padam mengikuti HP generator.

## Selesai bila

- Kedua map Final Operation bisa dimainkan dari menu sampai kalah dan sampai evakuasi.
- 100 seed pada difficulty 0, 0,5, dan 1 lolos validasi jalur.
- Zombie, boss, pemain, VIPER, dan peluru tidak menembus gedung.
- Blackout benar-benar menggelapkan jalan, dan fuse menyalakan jalur yang dipilih.
- Mode 01, 02, dan 03 tidak berubah.
