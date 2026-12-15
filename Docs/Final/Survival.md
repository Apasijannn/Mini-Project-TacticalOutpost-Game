# BLACKOUT • Mode 04 • Endless Survival

Pilih **Final Operation**, lalu **Industrial Outpost** untuk tata letak tetap atau **Procedural Arena** untuk arena yang dibangkitkan dari seed. Jaga pemain dan generator tetap hidup. Nomor wave terus bertambah. Setelah boss wave 3 selesai, pemain boleh memilih evakuasi atau terus mengumpulkan skor.

> **Dead District:** di map kota, mode ini menjadi endless survival tanpa generator dan tanpa ekstraksi. Upgrade dibeli di ARMORY dengan poin (tombol 3/4/5 saat berdiri di dekatnya). Kartu perk gratis per wave hanya ada di map Industrial. Detail ada di MapKota.md.

## Kontrol tambahan

| Tombol | Hasil |
|---|---|
| Shift dua kali sambil maju | Sprint cepat selama 1,65 detik, dapat dipakai lagi setelah 4 detik |
| C atau Ctrl saat sprint | Slide selama 0,55 detik |
| Maju + Space | Naik ke permukaan rendah jika ruang cukup. Jika tidak, lakukan lompatan biasa |
| 3 / 4 / 5 | Pilih satu dari tiga upgrade selama jeda. Opsi pertama otomatis diambil saat waktu habis |
| G / H / J | Perintahkan VIPER bertahan di titik, memperbaiki generator, atau kembali memilih aksi sendiri |
| Tahan V dekat VIPER | Tolong VIPER yang tumbang selama 1,5 detik |
| Tahan T di lingkaran oranye | Selesaikan relay selama 1,5 detik untuk memperbaiki generator dan memulihkan HP |
| E / F dekat generator | Gunakan fuse untuk perbaikan atau memberi daya ke jalur |
| Tahan X di lingkaran biru | Evakuasi selama 3 detik. Keluar dari area atau melepas tombol membatalkan progres |
| Enter / B pada laporan | Main lagi atau kembali ke menu |

Tombol Head Bob di pengaturan juga mengatur pantulan kamera saat mendarat. Radio memakai 14 klip suara sintetis berbahasa Inggris dan teks di layar. Nada konfirmasi dan musik ritmis dibuat saat permainan dimulai.

## Urutan demo EAS

1. **Tunjukkan variasi yang valid.** Tekan F10. Catat seed, event, anggaran, jumlah musuh, dan jumlah titik valid. F11 membuka titik taktis dan log lama. Bandingkan dua seed. Arena prosedural membangkitkan tata letak. Kedua map membangkitkan event, titik, dan pilihan upgrade.
2. **Perlihatkan pembacaan performa.** Main satu wave. Tunjukkan hit, total percobaan, damage, kehilangan HP generator dan eliminasi. Bar survival dan grid menunjukkan nilai normalisasi yang semakin tinggi saat kerusakan semakin rendah. Pratinjau berikutnya dihitung setiap setengah detik. Perubahan dikunci ketika banner wave berikutnya muncul.
3. **Buktikan lebih dari satu keluaran.** Bandingkan jumlah, jeda dasar spawn, peluang drop dan pilihan event. Tekan F5 untuk mematikan atau mengaktifkan adaptasi. Gunakan F6 atau F7 untuk demonstrasi manual perubahan 0,2. Pisahkan hasil uji manual dari perubahan otomatis. Musuh yang sudah muncul tetap memakai konfigurasi awalnya.
4. **Perlihatkan pengambilan keputusan.** Biarkan VIPER menggunakan Auto. Dekati ancaman, lalu lihat perubahan skor Support dan Intercept. Saat grid kehilangan HP dan area cukup aman, Repair menjadi lebih menarik. Perintah manual mengesampingkan pilihan Utility. Baris bawah F10 menampilkan satu NPC aktif beserta peran, state, target dan ingatan.
5. **Perlihatkan konsekuensi.** Lanjutkan dari wave 3 ke 4. Contoh tekanan rendah memberi lebih banyak dukungan. Tekanan tinggi menambah kuota pengejar dan memperpanjang ingatan. Perhatikan pilihan upgrade, relay, hujan dan boss. Tunjukkan bahwa pemain dapat melewati titik evakuasi tanpa mengakhiri run.
6. **Bandingkan model.** Gunakan F12 sambil F10 terbuka. Amati RULE, BLEND dan NEXT. F9 menulis tabel perbandingan tiga persona sintetis dalam ExperimentResults.md. Jalur Editor memakai Docs/Final, batch memakai Library/SurvivalQA, build memakai Application.persistentDataPath. CSV sesi menyimpan skor aturan, skill dan difficulty. Baris evaluasi pertama adalah inisialisasi wave 1.

## Aturan yang menjaga gameplay tetap valid

- Tiga definisi wave dipakai bergiliran dengan eskalasi dasar yang dibatasi. Maksimal 64 musuh reguler per wave. Spawn menunggu saat 18–34 kontak masih hidup sesuai tekanan. Boss merupakan tambahan satu atau dua kontak pada siklus ketiga. Waktu spawn berubah dari kontak awal ke eskalasi dan puncak. Jika waktu pertahanan habis, sisa musuh tetap ada selama jeda. Hanya wave tanpa sisa yang masuk hitungan cleared.
- Event diundi memakai seed, nomor wave dan difficulty. Penolakan mempertimbangkan wave minimum, anggaran, pengulangan, dua event berat berurutan dan larangan Horde pada wave boss. Clear Night menjadi cadangan. Posisi relay dan ekstraksi harus lolos NavMesh dan pemeriksaan jalur lengkap dari pemain. Marker berbeda harus berjarak sedikitnya 7 meter. Bila jalur ekstraksi belum ditemukan, permainan memeriksanya lagi.
- Tiga opsi diundi tanpa pengulangan. Bobot Engineer naik saat grid rusak, Medic dan Second Wind saat HP rendah. Second Wind hanya menampung satu penyelamatan. Bonus bertingkat dibatasi tiga, lalu pilihan pemulihan sekali pakai atau poin menjaga jumlah opsi.
- VIPER mengingat ancaman di sekitar pemain dan grid, memakai skor Utility dengan hysteresis, serta dapat diperintah. Musuh memakai persepsi, ingatan, navigasi, dan state machine. Screamer meneruskan lokasi terakhir ketika melihat pemain. Breacher lebih memilih grid. Boss memakai fase enrage. Screamer dan Breacher adalah peran pada model yang sudah ada.
- Generator dan HP pemain menentukan kekalahan. Best score disimpan per map secara lokal di luar batch. Skor contoh dari pengujian otomatis tidak mewakili pencapaian pemain.

## Model ML dan batas bukti

Model Random Forest berisi 11 pohon dengan kedalaman maksimal 4. Inputnya empat nilai ternormalisasi dari DdaModel.Score dengan urutan akurasi, ketahanan pemain, ketahanan generator dan laju eliminasi. Target pelatihan adalah kelas skill laten simulasi, dibagi pada 0,35 dan 0,65. Tujuannya memperkirakan kelas dari pengamatan yang berisik. Setiap sampel mewakili satu pemain simulasi independen.

Tools/Integration/TrainSurvival.py menggunakan NumPy dan scikit-learn untuk melatih pada 4.800 sampel dan menguji 1.200 sampel terpisah dengan seed 713. Macro-F1 simulasi 0,7602. Matriks di bawah memakai baris kelas target dan kolom kelas prediksi.

| Kelas | Struggling | Balanced | Dominating |
|---|---:|---:|---:|
| Struggling | 360 | 73 | 0 |
| Balanced | 54 | 200 | 65 |
| Dominating | 1 | 79 | 368 |

Unity memuat Resources/SurvivalForest.json dan menghitung rata-rata probabilitas daun tiap pohon. Nilai model = 0,5 × P(Balanced) + P(Dominating). Skor gabungan berisi 80% aturan dan 20% model sebelum EMA serta pembatas langkah. Bila sampel belum mencapai 10 detik, belum ada percobaan atau kerusakan, model hilang atau F12 dimatikan, hanya aturan yang dipakai. Saat F5 mati, adaptasi performa berhenti dan tekanan perilaku kembali netral. Variasi siklus, event dan perk tetap berjalan.

Ini klasifikasi terawasi. Tidak ada pelatihan selama bermain maupun RL. Data riil masih perlu dikumpulkan dengan label independen dan pemisahan per pemain sebelum mengklaim akurasi pada pemain manusia.

## Catatan uji Play Mode

Seed Industrial 713 diuji dengan waktu dipercepat, eliminasi debug, dan interaksi otomatis. Jumlah reguler wave 1 hingga 7 adalah 24, 36, 52, 34, 48, 64, 38. Wave 3 memiliki satu boss dan wave 6 memiliki dua. Setelah menerima damage dan kehilangan HP generator, difficulty turun dari 0,500 ke 0,435. Pada pergantian selanjutnya naik menjadi 0,635 lalu 0,784. Wave 7 memilih Supply Drop setelah menolak dua kandidat berat berturut-turut dan satu pengulangan. Evakuasi mengakhiri sesi di wave 7 setelah enam wave bersih. Seed Procedural 2026 diuji sampai VIPER tumbang dan pemain kalah.

Skor, waktu, akurasi dan kill pada preview berasal dari pengujian otomatis. Angka itu tidak mengukur keseimbangan permainan. Uji ini tidak mencakup semua seed, sesi berjam-jam, kontrol manual lengkap atau build standalone.
