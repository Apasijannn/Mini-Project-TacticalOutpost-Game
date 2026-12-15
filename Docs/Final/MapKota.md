# Desain map "Dead District" (dulu Blackout City) untuk Final Operation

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

## Revisi: Dead District, endless survival (15 Des 2026)

Map kota sekarang bernama **Dead District** dan berganti mode menjadi endless survival bergaya zombie Black Ops. Map Industrial tetap generator defense.

- **Tanpa generator.** Plaza tengah diisi stasiun ARMORY (peti senjata, karung pasir, genset, lampu kerja). Generator di scene game dimatikan hanya untuk kota.
- **Poin dan upgrade.** Poin didapat dari hit (+10), kill (100 + chain), headshot (+50), assist (+30), wave clear (+500), relay (+300), dan medali. Di dalam radius 4,2 m dari armory muncul tiga kartu upgrade, dibeli dengan tombol 3/4/5. Ada 9 upgrade: Armor, Hollow Points, Speed Loader, Max Ammo, Second Wind, Stamina, Trauma Kit, Scavenger, Brotherhood. Harganya naik per level.
- **Zombie memburu.** Mode Hunt membuat zombie selalu tahu posisi pemain. VIPER mengikuti pemain dan menjadi target kalau lebih dekat atau memprovokasi.
- **Zombie baru (wave 2+ dan 3+):** Female Zombie (pelempar ringan) dan Ghoul Thrower (pelempar berat). Keduanya melempar batu kecil (PolyOne Rocks) dengan lintasan balistik pada jarak 5–21 m, lalu menyerang jarak dekat.
- **PCG barikade realistis.** Kit hanya ditempatkan di permukaan datar (15 titik raycast, beda tinggi ≤ 9 cm, kemiringan < 14°). Volumenya diuji dengan CheckBox supaya tidak menembus dinding, prop, atau barikade lain. Prop statis builder digeser keluar dari prop lain (Separate), dan kerb tinggi atau atap mobil tidak lagi dihitung sebagai lantai.
- **Kendaraan padat.** Collider mobil dan motor memakai convex hull bodi asli, jadi atap dan kap bisa dipijak tanpa kaki tembus.

## Selesai bila

- Kedua map Final Operation bisa dimainkan dari menu sampai kalah dan sampai evakuasi.
- 100 seed pada difficulty 0, 0,5, dan 1 lolos validasi jalur.
- Zombie, boss, pemain, VIPER, dan peluru tidak menembus gedung.
- Blackout benar-benar menggelapkan jalan, dan fuse menyalakan jalur yang dipilih.
- Mode 01, 02, dan 03 tidak berubah.
