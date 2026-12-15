# Mode Final Project — Tactical Outpost: BLACKOUT (MODE 04)

Panduan Mode 4 terbaru ada di [Endless Survival dan demo EAS](Survival.md). Pemain bisa memilih Industrial Outpost atau Blackout City (kota hujan malam dari aset Demo City, layout barikade digenerate ulang tiap wave; lihat [MapKota.md](MapKota.md)). Siklus wave berulang sampai kalah atau berhasil evakuasi.

```text
Player Performance ──► Dynamic Difficulty Adjustment ──► PCG (event wave) + parameter wave/zombie + bobot Utility AI sekutu ──► Perubahan gameplay
 (akurasi, damage diterima,   (skor performa → skill EMA →     (jumlah zombie, interval spawn, HP/speed zombie,
  HP generator hilang, kill)    difficulty, maxStep 0,2)         bobot varian, drop chance, event, perilaku sekutu)
```

Rincian di bawah mendokumentasikan sistem dasar Mode 4. Perubahan survival, model ML, kontrol, dan batas uji ada di panduan terbaru.

## Cara mencoba

1. Play → **START OPERATION** → **MODE 04 FINAL OPERATION**.
2. Pilih map lalu tekan **F10** untuk melihat AI Director.
3. Tag biru di atas sekutu: callsign + aksi Utility AI + HP.
4. Di **Industrial Outpost**, tong yang terbakar meledak setelah tiga hit. Kilatan dan bola api diikuti percikan serta asap. Makin dekat ke tong, makin kuat getaran kamera dan makin keras suaranya. Matikan **Head Bob** di Settings untuk mengurangi getaran.
   Setelah ledakan, bara dan asap tipis mereda dalam sekitar 8 detik. Bangkai tong yang penyok dan robek serta bekas hangus di tanah bertahan sampai wave berakhir. Bangkai tidak menghalangi pemain atau zombie.

| Tombol | Fungsi |
|---|---|
| F10 / F11 / F12 | AI Director, detail titik dan log, aktifkan atau nonaktifkan model |
| F5 | DDA on/off (off = tekanan netral, event dan eskalasi siklus tetap aktif) |
| F6 / F7 | Paksa difficulty +0,2 / −0,2 (demo) |
| F9 | Eksperimen otomatis → `Docs/Final/ExperimentResults.md` |
| F8 → F1..F4 | Debug bawaan game (spawn / kill-all) |
| ENTER (setelah kalah) | Ulangi seed yang sama, difficulty diturunkan `retryRelief` (0,15) |

Parameter: **Tactical Outpost → Final → Create or Select Profile** (`Resources/Final/Final_Profile.asset`).

## 1. DDA (Dynamic Difficulty Adjustment)

**Indikator** (`PerformanceTracker`, dari event yang sudah ada, tanpa mengubah script player):

| Indikator | Sumber | Normalisasi (0 = buruk, 1 = bagus) | Bobot |
|---|---|---|---:|
| Akurasi | `FpsWeapon.OnFired / OnHit` | 15% → 0, 60% → 1 (< 10 tembakan = 0,5) | 0,30 |
| Damage diterima / menit | `PlayerHealth.OnHealthChanged` | 1 − dmg/60 | 0,25 |
| HP generator hilang / menit | `GeneratorHealth.OnDamaged` | 1 − loss/150 | 0,25 |
| Kill / menit (player saja) | `EnemyHealth.AnyDied` | kill/20 | 0,20 |

Dua aturan tambahan menjaga skor tetap masuk akal:

- **HP kritis:** HP terendah pemain selama wave membatasi skor. HP 25% atau kurang membatasi skor di 0,30. Batas ini naik bertahap dan hilang pada HP 60%. Akurasi tinggi tidak lagi menutupi pemain yang nyaris mati.
- **Pemain pasif:** kurang dari 10 tembakan, skor damage dan generator dibatasi menuju 0,5. Hasil kerja VIPER tidak lagi dihitung penuh sebagai kemampuan pemain.

Cek cepat: **Tactical Outpost → Final → Check DDA Score**.

**Model** (`DdaModel`): `performance` → `skill = lerp(skill, performance, 0,6)` → `difficulty += clamp(skill − difficulty, ±0,2)`. Evaluasi tiap awal wave (performa wave sebelumnya). Pratinjau bergulir tiap 0,5 detik mengisi definisi wave berikutnya sebelum banner muncul.

**Output** (easy → hard):

| Parameter | Easy (0) | Hard (1) | Diterapkan ke |
|---|---:|---:|---|
| Jumlah zombie | ×0,75 | ×1,30 | `WaveDirector.waves[i].perSide` |
| Interval spawn | 0,60 s | 0,30 s | `WaveDirector.spawnInterval` |
| HP zombie | ×0,85 | ×1,20 | config clone per zombie |
| Speed zombie | ×0,90 | ×1,10 | config clone per zombie |
| Jarak pandang zombie | ×0,80 | ×1,20 | config clone per zombie |
| Cooldown serangan zombie | ×1,20 | ×0,80 | config clone per zombie |
| Drop chance | 40% | 18% | `DropManager.normalDropChance` |
| Bobot varian | walker dominan | runner/skinless/bloater naik | `EnemyCatalog` runtime |
| Bobot Utility AI sekutu | support/repair naik | intercept naik | `AllyBrain` |
| Budget event PCG | kecil | besar | `WaveEventPlanner` |

## 2. PCG event dan titik taktis

**a. Event wave** (`WaveEventPlanner`): weighted random (bobot bergeser oleh difficulty) + budget + generate-and-test, seeded `System.Random` per wave.

| Event | Cost | Mulai wave | Efek |
|---|---:|---:|---|
| Clear Night | 0 | 1 | — |
| Supply Drop | −0,5 | 1 | 4 ammo/medkit di sekitar generator |
| Dense Fog | 1 | 1 | Fog exponential |
| Blackout | 1,5 | 2 | Lampu 25%, ambient 40%, sight zombie ×0,7 |
| Frenzy | 2 | 2 | Run speed zombie ×1,2, cooldown ×0,8 |
| Horde Rush | 2,5 | 2 | Zombie ×1,3, interval ×0,6 |

Aturan: **MinWave**, **Budget** (`0,5 + 0,75·(wave−1) + 2·difficulty`), **NoRepeat**, **NoHeavyStreak** (cost ≥ 2 tidak berturut-turut), **FinalNoHorde**. Difficulty < 0,35 → Supply Drop tambahan (assist).

**b. Titik taktis sekutu** (`TacticalPoints`): 160 kandidat seeded di cincin 5–18 m sekitar generator → tes NavMesh, jarak dari attack point zombie, jalur ke generator → skor (pandangan ke lane, cover, pandangan ke generator, jarak) → top-8 dengan spacing 4 m. Hanya posisi, tidak membuat objek di map.

### Fuse cadangan

Satu fuse diterbitkan tiap jeda antar-wave. Dekat generator, **E** memulihkan hingga 180 HP, atau arahkan pandangan ke jalur **North**, **West**, atau **South** lalu tekan **F** untuk memasang fuse di jalur itu. Saat grid stabil, fuse menunggu di **STANDBY**. Lampu jalur menyala penuh selama 25 detik sejak listrik mulai terganggu. Hanya satu fuse jalur yang bisa dipasang pada satu waktu.

## 3. Game AI — NPC sekutu "VIPER" (Utility AI)

Model Insurgent dan AK-47 diambil dari player (clone), pose dihitung dengan IK dua-tulang seperti `FpsBody`.

| Aksi | Skor |
|---|---|
| DEFEND | 0,35 (+0,15 bila tidak ada ancaman) → titik taktis terbaik |
| INTERCEPT | w_intercept × (zombie dalam 9 m dari generator / 4) → titik taktis yang melihat generator & dekat ancaman |
| SUPPORT | w_support × ((1−HP player)^1,5 × 0,9 + zombie dekat player/4 × 0,6) → di samping player |
| REPAIR | w_repair × (1−HP generator) × 1,6 × (aman ? 1 : 0,15) → `GeneratorHealth.Repair()` |
| RETREAT | HP sendiri < 45%: (1 − HP/0,45) × 1,2 → titik paling jauh dari zombie |

Dievaluasi tiap 0,3 detik, hysteresis +0,1. Lapisan tembak paralel: target = zombie dengan skor ancaman tertinggi yang terlihat (dekat generator, dekat player, boss, bela diri). Tembakan sekutu membuat zombie menoleh (`EnemyBrain.AllyNoise`, `DamageSource`), zombie bisa menyerang sekutu. HP 0 → DOWN 15 detik → kembali di generator.

Gunakan **G** untuk menjaga titik yang dibidik, **H** untuk memperbaiki generator, **J** untuk kembali ke Auto, atau **K** untuk mengikuti pemain. Saat Follow aktif, VIPER berhenti beberapa meter dari pemain. Perintah lain menggantikan Follow. Setelah selesai memperbaiki generator atau tumbang, VIPER kembali ke Auto.

## Verifikasi versi awal sebelum Endless Survival

- Compile Unity 6000.3.23f1: 0 error.
- Smoke test Play Mode otomatis (`Tactical Outpost → Final → Smoke Test`): mode Final berjalan 3 wave sampai selesai, difficulty 0,50 → 0,70 → 0,79, zombie 24 → 40 → 56, event terpilih tiap wave, sekutu menembak dan pindah aksi; Mini Project tetap 24 zombie wave 1, `Allies = 0`.
- Belum: uji main manual penuh dengan input player, standalone build.

## Verifikasi Blackout City

- `PcgSession.ValidateCity(100)` di Play Mode: 300/300 layout lolos (difficulty 0 / 0,5 / 1), 0 fallback, 100 layout berbeda per difficulty, seed sama memberi hash sama. Hasil: [CityLayoutResults.md](CityLayoutResults.md).
- Laporan NavMesh editor: 7 titik masuk per jalur (zombie dan boss), 3 jalur flank, dan pemain punya jalur lengkap ke generator.
- Smoke test kota (`Tactical Outpost → Final → Smoke Test (Blackout City)`): wave 1→3, DDA 0,50→0,56→0,58, layout diperbarui tiap wave, VIPER aktif, tanpa exception. Uji tanpa kill otomatis: zombie mencapai dan merusak generator, layar GRID LOST menampilkan BLACKOUT CITY.
- Belum: uji main manual penuh dan evakuasi di kota, standalone build, uji ulang pada D3D12 (Editor sempat crash GPU di D3D12, uji kota dilakukan dengan `-force-d3d11`).

## File

- `Assets/TacticalOutpost/Gameplay/Scripts/Final/`: `FinalMode`, `FinalProfile`, `FinalSession`, `PerformanceTracker`, `DdaModel`, `WaveEventPlanner`, `TacticalPoints`, `AllyBrain`, `AllyBody`, `IAllyTarget`, `FinalDebugView`, `FinalExperiments`
- `Assets/TacticalOutpost/Editor/`: `FinalSetup`, `FinalSmokeTest`
- Kota: `Final/CityMap.cs`, `PCG/PcgSession.City.cs`, scene `Assets/Scenes/Final/BlackoutCity.unity`, pembangun scene `Tools/SceneAuthoring/BlackoutCityBuilder.cs` + `city_textures.py`
- `Docs/Final/`: README, MapKota.md, CityLayoutResults.md, ExperimentResults.md, SessionLog.csv (1 baris per evaluasi, untuk analisis EAS)
