# Storyboard VT 5 — Untuk Apa Sarjana Kalau Belum Imo

30 Des 2026 · @Gerardo

Sketsa “wawancara kerja” 60 detik (9:16) untuk promo Live Scout Coach Xuphir. Seorang fresh graduate datang dengan IPK 3,9 tapi rank Epic; banner di dinding jadi punchline, lalu cerita dibelokkan oleh kartu Rookie dan Mode Orang Dalam.

## Konsep

**Kenapa 60 detik:** video yang lebih dari satu menit mendapat 63,8% lebih banyak watch time dibanding video 30–60 detik ([Buffer](https://buffer.com/resources/longer-tiktoks-get-more-views-data/)). Risikonya adalah bagian yang membosankan (dead time), karena untuk komedi rasio tonton tetap paling penting. Karena itu, ada pergantian beat setiap 7–8 detik, ditambah dua re-hook di detik 18 dan 44. Posisi ini mengikuti pola re-hook untuk video 60 detik di sekitar detik 15–20 dan 40–45 ([Socialkit](https://socialk.it/en/blog/tiktok-retention-watch-time-guide)).

**Tokoh:**

- Coach Xuphir.
- “Sarjana”: avatar `exp_a` dengan topi toga voxel dan map ijazah. Username fiktifnya `cumlaude_tapi_epic`, dan ia punya suara sendiri.
- “Sarjana 2”: avatar `exp_b` bertoga. Ia hanya muncul di shot terakhir untuk menutup loop.

**Konteks penonton:** “Imo” adalah Mythical Immortal, rank tertinggi Mobile Legends, yang dicapai mulai 100 bintang di tingkat Mythic ([VCGamers](https://www.vcgamers.com/news/?p=150065)). Jadi kalimat di banner terbaca sebagai lelucon antar-pemain. Perdebatan soal perlu atau tidaknya kuliah sedang ramai di TikTok ([Mojok](https://mojok.co/liputan/nyatanya-sarjana-memang-lebih-unggul-dan-lebih-untung/amp/)). Karena itu, yang ditertawakan cukup rank-nya, bukan gelar atau status kerja orang.

## Hook 5 detik pertama

Algoritma TikTok mengambil keputusan pertama di sekitar detik 1,5, dan sekitar 40% tontonan pertama diputar otomatis tanpa suara ([Opus](https://www.opus.pro/blog/viral-tiktoks-first-3-seconds-2026)). Jadi frame pertama sudah harus berisi teks besar, wajah, dan gerakan, tanpa intro. Video langsung dimulai di tengah adegan (snap start).

1. **0,0–1,5 s:** extreme close-up wajah Coach yang kaget, sudah di tengah teriakan: “…tiga koma sembilan?!” Teks putih tebal memenuhi sepertiga layar: **IPK 3,9 TAPI RANK EPIC??** Kamera sedikit bergetar.
2. **1,5–3,0 s:** whip pan ke dinding. Banner merah “Untuk Apa Sarjana Kalau Belum Imo” berayun, diiringi satu ketukan drum chiptune.
3. **3,0–5,0 s:** si Sarjana membeku di kursi, dan map ijazahnya jatuh pelan. Teks berganti: **POV: baru wisuda, langsung ngelamar jadi pro player.** Setelah itu cerita mundur ke awal, jadi penonton ingin tahu bagaimana ia bisa sampai di situ.

### Tiga versi hook untuk diuji

Buat tiga pembuka untuk isi video yang sama, lalu bandingkan retensi 3 detiknya di TikTok Studio. Cara ini dikenal sebagai metode 3-3-3 ([DEV](https://dev.to/wedgemethoddev/tiktok-hook-formulas-for-more-views-25-proven-patterns-that-stop-the-scroll-1ifn)).

| Versi | Frame pertama | Teks layar | Pemicu |
| --- | --- | --- | --- |
| A (utama) | Close-up Coach berteriak | IPK 3,9 TAPI RANK EPIC?? | Kejutan + kontras |
| B | Banner berayun memenuhi layar | Kalimat ini bikin satu kampus diam | Rasa penasaran |
| C | Kartu Rookie retak di tangan Coach | Wisuda kemarin, ditolak hari ini | Cerita terbuka |

## Storyboard per shot

Setiap shot memakai marker kamera dari `scout_room.glb`. Kolom Suara berisi id kalimat dari `bank-kalimat-promo-vt5.csv`. Kalimat berawalan **C** diucapkan Coach, berawalan **S** diucapkan Sarjana, dan **S2** diucapkan Sarjana 2.

| # | Waktu | Kamera | Visual | Teks layar | Suara | SFX / musik |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 0,0–1,5 s | Camera\_Coach, zoom 1,4×, goyang kecil | Wajah Coach kaget, mulut terbuka lebar | IPK 3,9 TAPI RANK EPIC?? | C `promo.vt5.coach.01` “Tiga koma sembilan?!” | Musik chiptune langsung di tengah lagu |
| 2 | 1,5–3,0 s | Whip pan ke Camera\_Wall | Banner merah berayun, neon berkedip sekali | (banner itu sendiri) | — | Whoosh + satu ketukan drum |
| 3 | 3,0–5,0 s | Camera\_Wide | Sarjana membeku di kursi, map ijazah jatuh | POV: baru wisuda, langsung ngelamar jadi pro player | — | Record scratch, musik terputus |
| 4 | 5–10 s | Camera\_Door | Teks “30 detik sebelumnya”. Pintu terbuka, Sarjana masuk dengan langkah tegap, map ijazah di dada | 30 detik sebelumnya… | S `promo.vt5.sarjana.01` “Selamat siang, Coach! Saya lulusan cumlaude!” | `door_open`, footstep cepat, musik masuk lagi |
| 5 | 10–14 s | Camera\_Wide | Sarjana duduk tegak dan menyodorkan map; Coach membuka dan membacanya | Komen: “exp, aku cumlaude kok” | C `promo.vt5.coach.02` “Oke. Cumlaude. Ketua himpunan. Magang tiga kali.” | Kertas dibalik |
| 6 | 14–18 s | Camera\_Coach | Coach mengangguk datar; tiga stempel kecil muncul di pojok: CUMLAUDE · ORGANISASI · MAGANG | (stempel satu per satu) | — | `sfx_stat_tick` per stempel |
| 7 | 18–22 s | Dolly in lambat ke Coach | **Re-hook 1.** Coach menutup map dan menatap kamera | Satu pertanyaan aja… | C `promo.vt5.coach.03` “Satu pertanyaan aja. Rank kamu apa?” | Musik turun, `sfx_card_question_pulse` |
| 8 | 22–26 s | Close-up Sarjana | Menunduk, keringat menetes | Epic V, Coach… | S `promo.vt5.sarjana.02` “Epic lima, Coach…” | Jangkrik 8-bit, `sfx_fakeout_fail` pelan |
| 9 | 26–33 s | Pan pelan dari Coach ke Camera\_Wall | Coach berdiri dan menunjuk banner tanpa bicara; banner menyala dan teks muncul per baris | UNTUK APA SARJANA / KALAU BELUM IMO | — | Dua ketukan drum keras |
| 10 | 33–40 s | Camera\_Card | Kartu berputar lalu terbuka: ROOKIE OVR 52 · MEK 41 · MAK **89** · ROT 50 · TFT 44 · MEN 47 · HPL 39 | ROOKIE · makronya 89, mekaniknya 41 | C `promo.vt5.coach.04` “Makro delapan sembilan. Jago teori. Praktiknya empat satu.” | `sfx_card_spin`, `sfx_reveal_rookie`, tick per stat |
| 11 | 40–44 s | Camera\_Wide | Sarjana lesu bangun untuk pergi, lalu berhenti dan merogoh saku | Eh, tunggu… | S `promo.vt5.sarjana.03` “Eh, tunggu dulu, Coach…” | Musik berhenti mendadak |
| 12 | 44–48 s | Camera\_Coach | **Re-hook 2.** Sarjana menyodorkan amplop; Coach melirik kiri-kanan dengan wajah orang dalam, menggosok tangan | Komen: “Coach, om saya titip salam” | S `promo.vt5.sarjana.04` (berbisik) “Om saya titip salam, Coach.” lalu C `mode.orang.dalam.naik.03` | `sfx_money_burst` |
| 13 | 48–52 s | Camera\_Card | Stempel emas ORANG DALAM menghantam kartu, uang hijau menyembur di atas kepala Coach, kartu berubah jadi PROSPECT OVR 61 | JALUR ORANG DALAM · PROSPECT | (lanjutan kalimat Coach) | `sfx_drafted_stamp`, `sfx_reveal_prospect` |
| 14 | 52–57 s | Camera\_Wall ke papan draft | Plakat DEWI menyala; kartu terbang ke papan dengan label AKADEMI | DEWI AKADEMI · “yang penting masuk” | C `mode.orang.dalam.draft.04` | `sfx_drafted_stamp` |
| 15 | 57–60 s | Camera\_Door | Coach berteriak “Next!”; pintu terbuka, Sarjana 2 bertoga mengintip; kartu CTA muncul | Udah Imo? Buktiin di live Coach Xuphir | C `promo.vt5.coach.05` “Next!” lalu S2 `promo.vt5.sarjana2.01` “Permisi, Coach… saya juga cumlaude.” | `door_open`, musik kembali ke titik awal |

Detik terakhir menyambung ke detik pertama: Sarjana 2 berkata “cumlaude”, lalu video berulang dan Coach langsung berteriak “Tiga koma sembilan?!”. Saat diputar ulang otomatis, adegannya terasa seperti cerita baru, jadi penonton terdorong untuk menonton lagi.

## Suara

Ada 10 kalimat baru di `bank-kalimat-promo-vt5.csv`, ditambah dua kalimat dari bank game yang sudah ada (`mode.orang.dalam.naik.03` dan `mode.orang.dalam.draft.04`). Kalimat promo tidak masuk `lines.json`, karena hanya dipakai untuk video.

| id | Pembicara | Teks | Gaya |
| --- | --- | --- | --- |
| promo.vt5.coach.01 | Coach | Tiga koma sembilan?! | Kaget, berteriak |
| promo.vt5.coach.02 | Coach | Oke. Cumlaude. Ketua himpunan. Magang tiga kali. | Datar, membaca pelan |
| promo.vt5.coach.03 | Coach | Satu pertanyaan aja. Rank kamu apa? | Pelan, serius, jeda sebelum bertanya |
| promo.vt5.coach.04 | Coach | Makro delapan sembilan. Jago teori. Praktiknya empat satu. | Menyindir, kering |
| promo.vt5.coach.05 | Coach | Next! | Lelah, keras |
| promo.vt5.sarjana.01 | Sarjana | Selamat siang, Coach! Saya lulusan cumlaude! | Bangga, terlalu percaya diri |
| promo.vt5.sarjana.02 | Sarjana | Epic lima, Coach… | Malu, pelan |
| promo.vt5.sarjana.03 | Sarjana | Eh, tunggu dulu, Coach… | Ragu, lalu licik |
| promo.vt5.sarjana.04 | Sarjana | Om saya titip salam, Coach. | Berbisik, licik |
| promo.vt5.sarjana2.01 | Sarjana 2 | Permisi, Coach… saya juga cumlaude. | Pemalu, sopan |

### Prompt desain suara Sarjana di VoxCPM

Coach tetap memakai `coach_ref.wav`. Suara kedua Sarjana dibuat dengan voice design, lalu hasil terbaiknya disimpan sebagai referensi supaya suaranya konsisten. Prompt ini sudah ada di dalam `generate_voice_promo.py`, dan bisa juga ditempel di web UI VoxCPM:

```
(Young Indonesian man around 22 years old, fresh university graduate, clear medium-high tenor voice, polite and a bit formal, eager and overconfident but easily embarrassed, speaks casual Jakarta-style Indonesian, clean studio recording, no background noise)Selamat siang, Coach! Saya lulusan cumlaude. Rank saya? Eh... nanti dulu ya, Coach.
```

```
(Young Indonesian man around 23 years old, shy and nerdy, soft slightly nasal voice, speaks quietly and politely in Indonesian, a little nervous, clean studio recording, no background noise)Permisi, Coach... saya juga mau daftar. Saya cumlaude, tapi rank saya rahasia.
```

Suara Sarjana sengaja dibuat lebih tinggi dan lebih muda dari bariton Coach, supaya dua pembicara langsung terdengar beda walaupun didengar dari speaker HP.

### Cara generate

Taruh `bank-kalimat-promo-vt5.csv` dan `generate_voice_promo.py` di folder VoxCPM, lalu jalankan di PowerShell:

```
.\.venv\Scripts\Activate.ps1
python generate_voice_promo.py design sarjana
python generate_voice_promo.py design sarjana2
```

Dengarkan 5 kandidat di folder `kandidat_sarjana\` dan `kandidat_sarjana2\`. Salin kandidat terbaik ke folder VoxCPM dengan nama `sarjana_ref.wav` dan `sarjana2_ref.wav`. Setelah itu:

```
python generate_voice_promo.py batch
```

Hasilnya tersimpan di `C:\Users\817933258\Documents\VoxCPM\audio\coach_xuphir\vt\vt5`. Kalau ada satu kalimat yang kurang pas, hapus file `.wav`-nya lalu jalankan `batch` lagi. Hanya file yang hilang yang dibuat ulang.

## Produksi

- **Mode rekam (PromoRecorder):** kartu dipaksa Rookie OVR 52 dengan stat persis seperti shot 10. Setelah itu Mode Orang Dalam dipaksa menaikkannya ke Prospect OVR 61, dan tim dipaksa DEWI Akademi.
- **Komentar di overlay** memakai username fiktif. Username penonton asli jangan dipakai tanpa izin.
- **Musik:** loop chiptune 60 detik yang ujungnya menyambung mulus ke awal.
- **Prop baru:** topi toga, map ijazah, dan amplop. Topi toga dipasang di tulang `head`, map dan amplop di `arm_lower_R`. Sarjana 2 (`exp_b`) memakai topi toga yang sama.

### Prompt Gemini untuk prop voxel

Lampirkan gambar Coach atau avatar pemain sebagai referensi gaya. Setelah gambarnya jadi, kirim ke chat untuk dibuatkan `.glb`.

```
Design a graduation cap (mortarboard) prop for a blocky voxel 3D game character,
Minecraft / Roblox-like low-res voxel look, chunky cubes, flat colors, simple shading.
Match the style of the attached character reference.
- Black square flat top board (#1E1E1E) with a short black cap base that fits a blocky head.
- One yellow-gold tassel (#F2C230) hanging from the center button over one side.
- No logos, no text, no university emblem.
Show it in 3 views side by side: front, 3/4 view, top view.
Plain solid white background, prop only, no character, no watermark.
```

```
Design a diploma folder prop for a blocky voxel 3D game character,
Minecraft / Roblox-like low-res voxel look, chunky cubes, flat colors, simple shading.
Match the style of the attached character reference.
- Closed hardcover folder, dark navy blue (#1F2A5A) with a thin gold border (#D4A83A).
- A simple plain gold circle emblem in the center of the cover, no text, no real university logo.
- Also show it opened: white certificate page inside with a few grey pixel lines, no readable text.
Show 3 views side by side: closed front, closed 3/4, opened.
Plain solid white background, prop only, no watermark.
```

```
Design a small envelope prop for a blocky voxel 3D game character,
Minecraft / Roblox-like low-res voxel look, chunky cubes, flat colors, simple shading.
Match the style of the attached character reference.
- White-cream envelope (#F2EDE0), slightly thick as if full, flap closed with a small red seal.
- A few green pixel banknote edges peeking out of the top (#46A050), no real currency design.
Show 2 views side by side: front and 3/4 view.
Plain solid white background, prop only, no text, no watermark.
```

## Titik retensi yang dicek setelah posting

Buka TikTok Studio, masuk ke Analytics, lalu lihat kurva retensi video.

| Detik | Momen | Kalau banyak yang pergi di sini |
| --- | --- | --- |
| 3 | Hook selesai | Ganti pembuka dengan versi B atau C |
| 10 | Sarjana baru duduk | Potong shot 4 menjadi 3 detik |
| 22 | Pertanyaan rank | Percepat shot 5–6 |
| 40 | Kartu Rookie selesai | Majukan amplop ke detik 38 |
| 57 | CTA | Normal; yang penting banyak yang menonton ulang |

## Caption dan waktu posting

- **Caption:** “IPK boleh 4, tapi rank kamu? 👀 Coach Xuphir nilai kamu LIVE \[hari, jam\] WIB. Komen role kamu!”
- **Hashtag:** #mobilelegends #mlbb #mlbbindonesia #wisuda #sarjana #scoutml
- **Waktu posting:** saat musim wisuda kampus atau pengumuman kelulusan, 2–3 jam sebelum live.
- **Komentar pertama yang di-pin:** “Jujur, rank kalian pas wisuda apa?”

## Catatan

Akhir cerita dengan Mode Orang Dalam sekaligus mempromosikan gift. Itu boleh, asal aturannya sama dengan yang berlaku saat live: gift paling jauh hanya menaikkan ke Prospect. Jangan pernah buat versi di mana gift menghasilkan Legend. Kalau butuh versi tanpa gift, akhiri cerita di shot 11: Sarjana keluar dengan lesu, dan Coach berkata “Ijazah diterima. Skill, nanti dulu.”
