# PRD Coach Xuphir — Live Scout MLBB

Dec 21, 2026 · @Gerardo

## Ringkasan produk

Coach Xuphir adalah game interaktif untuk TikTok LIVE. Penonton menulis role MLBB di komentar, lalu Coach Xuphir (karakter 3D) “men-scout” mereka. Hasilnya berupa kartu pemain dengan 6 stat dan OVR, satu tier, dan keputusan draft ke salah satu dari 9 tim fiktif. Satu giliran berlangsung sekitar 20 detik.

MVP dibangun langsung dalam 3D dengan Unity. Pembangunnya build agent (AI coding), jadi spesifikasi di bawah dibuat eksplisit dan bisa diuji.

**Tujuan**

- Membuat format live yang bisa diulang setiap hari tanpa wajah host, dengan engagement datang dari penonton yang melihat nama mereka sendiri dinilai.
- Mendorong komentar (keyword role), like (bar energi), dan gift (prioritas antrian dan boost).
- Menghasilkan momen yang layak dipotong untuk Shorts/Reels, terutama reveal kartu Legend.

**Metrik sukses** (target awal, disesuaikan setelah 5 sesi pertama)

| Metrik | Cara ukur | Target awal |
| --- | --- | --- |
| Komentar keyword per menit | event log server | ≥ 10 |
| Rata-rata penonton serentak | TikTok LIVE analytics | ≥ 50 |
| Durasi tonton rata-rata | TikTok LIVE analytics | ≥ 2 menit |
| Gift per jam (koin) | event log server | dipantau, belum ada target |
| Kartu Legend per sesi | event log server | 1–3, sebagai pemicu klip |

## Konsep, persona, dan aturan IP

**Coach Xuphir** adalah kepala scout liga fiktif. Kepribadiannya galak tapi lucu: suka roasting halus, nyeletuk soal kebiasaan buruk pemain rank (farming kelamaan, tidak mau rotasi, salah build), tetapi ikut senang saat menemukan bakat. Ia tidak pernah menghina fisik, SARA, atau hal di luar game.

Settingnya adalah “Ruang Scouting” milik liga fiktif. Kedua istilah ini memakai nama karangan sendiri.

**Aturan IP (wajib untuk build agent)**

- Tidak memakai aset Moonton atau MPL: hero, skin, ikon, logo MLBB, logo MPL, musik, maupun font khas game.
- Tidak memakai nama, foto, atau gamertag pro player asli.
- Ikon role dibuat original: Jungle = taring/cakar, Roam = perisai, Gold = busur, EXP = pedang, Mid = orb sihir.
- Istilah umum game (Jungler, Roamer, Gold Lane, EXP Lane, Mid Lane, rotasi, makro) boleh dipakai.
- Nama dan lore 9 tim ditulis sebagai parodi/satire skena MPL ID. Logo dan warnanya **harus original dan tidak meniru** logo atau warna tim MPL asli, karena beberapa nama mirip tim nyata. Kalau ada komplain, nama tim cukup diganti di file konfigurasi tanpa mengubah kode.

## Gameplay loop

Satu giliran scout berlangsung 20 detik dan selalu mengikuti urutan yang sama:

1. **Panggil dan masuk ruangan (0–5 dtk)**: pintu Ruang Scouting terbuka, lalu avatar pemain berjalan masuk dan duduk di kursi depan meja Coach. Avatarnya memakai jersey warna role, dengan nametag berisi nama dan foto profil TikTok penonton di atas kepala. Kamera mengikuti dari arah pintu.
2. **Komentar coach (5–9 dtk)**: bubble dialog dan suara, dipilih dari bank kalimat sesuai role.
3. **Reveal kartu (9–15 dtk)**: kartu berputar, frame tier menyala, stat terisi satu per satu, OVR muncul terakhir.
4. **Reaksi dan draft (15–20 dtk)**: Coach bereaksi sesuai tier, keputusan draft ditampilkan bersama logo tim, lalu avatar pemain bereaksi. Pro ke atas: selebrasi lalu berdiri di samping Draft Board. Rookie dan Dark System: lesu lalu jalan keluar. Top 3 dan Wall of Legend ikut diperbarui.
5. Giliran berikutnya diambil dari antrian. Avatar baru bisa mulai masuk saat avatar sebelumnya keluar, supaya tidak ada jeda kosong. Kalau antrian kosong, Coach memutar *idle filler* (ajakan komentar) setiap 20–30 detik.

**Keyword komentar** (tidak peka huruf besar/kecil, harus berupa kata utuh di mana saja dalam komentar):

| Keyword | Role | Catatan |
| --- | --- | --- |
| `jungle` | Jungler | alias: `jg` |
| `roam` | Roamer | alias: `roamer` |
| `gold` | Gold Lane | alias: `mm` |
| `exp` | EXP Lane | alias: `explane` |
| `mid` | Mid Lane | alias: `midlane` |
| `all` / `scout` | acak | role diundi dari role yang belum dipakai penonton itu di sesi ini |

Kalau satu komentar berisi beberapa keyword role, yang dipakai adalah keyword role pertama; begitu juga untuk keyword tim. Daftar alias disimpan di konfigurasi.

**Keyword tim**: penonton menyebut tim incarannya. Keyword tim boleh dipakai sendiri (role diundi seperti `scout`) atau digabung dengan role, misalnya `jungle epos`.

| Keyword | Tim |
| --- | --- |
| `epos` | EPOS |
| `ppq` | PPQ |
| `onik` | ONIK |
| `napi` | NAPI |
| `begitron` | BEGITRON |
| `dewi` | DEWI |
| `gikpam` | GIKPAM |
| `alterboge` | ALTERBOGE |
| `likuid` | LIKUID |

Aturan tim incaran:

- Kalau tier hasilnya cukup untuk tim itu (lihat kolom “Suka ambil” di lore tim), tim incaran yang mendraft pemain. Undian tim dilewati.
- Kalau tier tidak cukup, tim incaran menolak dengan dialog khusus (`team.<tim>.reject`, contoh: “ONIK nolak. Kamu bukan dari PH, maaf.”), lalu hasil dilanjutkan dengan undian tim biasa.
- Untuk Legend, tim incaran selalu ikut bidding war dan punya peluang menang 50%.
- Dark System tetap “Poke nih dasar Dark System”, dan tim incaran ikut menyindir.
- Keyword tim tidak menambah slot. Batas tetap 1 kartu per role per sesi.

**Batas per penonton**

- 1 kartu per role per sesi, jadi maksimal 5 kartu per orang per sesi.
- `all`/`scout` memakai salah satu slot role yang tersisa. Kalau semua slot habis, komentar diabaikan dan Coach sesekali menyindir (“Kamu udah 5 role, mau jadi pelatih sekalian?”).
- Satu penonton hanya boleh punya 1 entri di antrian dalam satu waktu. Komentar berikutnya diabaikan sampai gilirannya selesai.
- Sesi = satu kali live, dimulai dan diakhiri oleh operator.

## Sistem kartu

Kartu menggabungkan dasar tetap per penonton dan role (dari hash) dengan bonus acak per sesi. Hasilnya, orang yang sama selalu punya “jati diri” yang mirip, tetapi tiap live tetap ada kejutan.

**Stat** (skala 30–99): Mekanik, Makro, Rotasi, Teamfight, Mental, Hero Pool, dan **OVR**.

**Bobot OVR per role (%)**

| Stat | Jungle | Roam | Gold | EXP | Mid |
| --- | --- | --- | --- | --- | --- |
| Mekanik | 25 | 10 | 30 | 20 | 20 |
| Makro | 15 | 25 | 10 | 15 | 20 |
| Rotasi | 25 | 25 | 10 | 15 | 20 |
| Teamfight | 15 | 20 | 25 | 25 | 20 |
| Mental | 10 | 10 | 15 | 15 | 10 |
| Hero Pool | 10 | 10 | 10 | 10 | 10 |

```latex
\mathrm{OVR} = \operatorname{round}\Big(\sum_{s} w_{\text{role},s} \cdot \text{stat}_s\Big)
```

**Tier dan rarity**

| Tier | Peluang dasar | Rentang OVR | Warna frame |
| --- | --- | --- | --- |
| Dark System | 5% | 30–39 | hitam retak, glitch merah |
| Rookie | 20% | 40–59 | abu-abu |
| Prospect | 27% | 60–69 | perunggu |
| Rising Star | 22% | 70–79 | perak |
| Pro | 15% | 80–87 | emas |
| MPL Ready | 8% | 88–94 | ungu |
| Legend | 3% | 95–99 | hitam-emas animasi |

**Algoritma generator** (deterministik dan bisa diuji)

1. `base = hash01(userId + ":" + role)`: angka tetap 0–1 dari SHA-256. Pakai `userId` TikTok, bukan `uniqueId`, karena username bisa diganti.
2. `jitter = rng(sessionId + userId + role)` dalam rentang ±0,06. Hasilnya bonus acak per sesi yang bisa direplay.
3. `u = clamp(base + jitter + giftBoost + eventBoost, 0, 0,9999)`.
4. Tier = posisi `u` pada distribusi kumulatif di tabel tier (0–0,05 Dark System, 0,05–0,25 Rookie, …, 0,97–1 Legend).
5. OVR target = interpolasi `u` di dalam rentang OVR tier tersebut.
6. Stat mentah = OVR target + offset profil role (stat berbobot besar lebih tinggi) + noise ±8 dari hash. Stat lalu diskalakan ulang supaya rumus OVR menghasilkan tepat OVR target, dan di-clamp ke 30–99.
7. Satu stat dengan nilai tertinggi diberi label *signature* (misal “Rotasi 97”) untuk dialog coach.

**Uji wajib**: simulasi 100.000 kartu harus menghasilkan distribusi tier dalam ±0,5 poin persen dari tabel. Input yang sama (userId, role, sessionId, boost) harus menghasilkan kartu yang identik.

## Hasil draft dan 9 tim

Tier menentukan jenis hasil, sedangkan tim penerima diundi dengan bobot preferensi tiap tim (seed dari hash, jadi bisa direplay).

| Tier | Hasil | Teks di layar |
| --- | --- | --- |
| Dark System | Di-poke, dicap beban tim | “Poke nih dasar Dark System” |
| Rookie | Tidak lolos | “Coba lagi musim depan” |
| Prospect | Masuk akademi 1 tim | “Masuk Akademi \[TIM\]” |
| Rising Star | Akademi atau trial tim utama | “Trial di \[TIM\]” |
| Pro | Di-draft sebagai cadangan tim utama | “DRAFTED — \[TIM\] (bench)” |
| MPL Ready | Di-draft sebagai starter | “DRAFTED — \[TIM\] (starter)” |
| Legend | Perebutan: 2–3 tim berebut, satu menang | “BIDDING WAR! \[TIM\] menang” + masuk Wall of Legend |

**Lore tim** (satire skena MPL ID; dipakai untuk dialog coach dan bobot draft)

| Tim | Identitas | Suka ambil | Rival |
| --- | --- | --- | --- |
| EPOS | Tim veteran, sudah pernah juara EmWan tapi sekarang karatan | Pro, MPL Ready | PPQ |
| PPQ | Tim money milking, juaranya lokal doang, tapi pemainnya auto cuan dari streaming | penonton yang sering gift atau like | EPOS |
| ONIK | Dinasti juara tapi digendong pemain PH (Filipina); fansnya cewek-cewek pecinta seblak | Legend saja di tim utama | ALTERBOGE |
| NAPI | Newcomer yang mendadak jago banget | Rising Star, Pro | BEGITRON |
| BEGITRON | Tim berbasis data, semua keputusan pakai statistik | Stat Makro/Rotasi tinggi | NAPI |
| DEWI | Tim mewah dengan GH (gaming house) glamor, tapi tidak pernah menang | MPL Ready, Legend (belanja mahal) | GIKPAM |
| GIKPAM | Tim pelengkap, tapi penuh bakat muda | Prospect, Rising Star | DEWI |
| ALTERBOGE | Tim kekeluargaan, jago tapi blundernya sering kumat | Rising Star dengan Mental tinggi | ONIK |
| LIKUID | Tim eksperimen, suka draft yang aneh-aneh | role acak (`all`/`scout`) | BEGITRON |

**Contoh dialog berbasis lore**: “EPOS tertarik. Piala EmWan-nya udah berdebu, butuh darah baru.” · “PPQ ambil! Siap-siap jadwal streaming kamu lebih padat dari jadwal scrim.” · “ONIK nolak. Kamu bukan dari PH, maaf.” · “DEWI ambil kamu. Selamat, GH-nya mewah. Pialanya? Nanti dulu.” · “ALTERBOGE ambil, kamu jadi keluarga. Siap ikut kumat blunder bareng?” · Dark System: “Poke nih dasar Dark System. Tim mana pun yang dapet kamu, itu musibah.”

Nama tim, identitas, warna, logo, dan bobot preferensi disimpan di `teams.json` supaya bisa diganti tanpa mengubah kode.

## Antrian, gift, like, dan event

**Antrian** punya tiga lapis prioritas. Di dalam tiap lapis urutannya FIFO.

| Lapis | Cara masuk | Posisi |
| --- | --- | --- |
| P2 — Langsung | gift besar | discout tepat setelah giliran yang sedang berjalan |
| P1 — Priority | gift kecil | di depan semua entri P0 |
| P0 — Normal | komentar keyword | di belakang |

- Penonton yang sudah di P0 lalu mengirim gift akan naik ke lapis yang sesuai tanpa kehilangan role yang diminta.
- Gift tanpa komentar keyword: penonton dimasukkan dengan role `scout`.
- Entri P0 kedaluwarsa setelah 20 menit (bisa diatur), supaya penonton yang sudah pergi tidak dipanggil.
- Panjang antrian tampil di layar bersama 5 nama teratas.

**Pemetaan gift** dibuat berdasarkan nilai koin, bukan nama gift, dan disimpan di `gifts.json`. Ambang awal: gift kecil = 1–98 koin, gift besar = ≥ 99 koin. Setiap gift juga memicu efek kosmetik (konfeti, Coach kaget, suara khusus) yang skalanya mengikuti nilai koin.

**Boost tier dari gift** (fitur berisiko, lihat Risiko)

- `giftBoost` = tambahan ke nilai `u` sesuai koin pada giliran itu, dengan batas maksimum +0,05.
- Boost tidak pernah menjamin tier tertentu, dan Legend tetap butuh `u ≥ 0,97`.
- Kartu yang kena boost diberi label kecil “BOOSTED” supaya transparan.
- Fitur ini bisa dimatikan dengan flag `giftBoostEnabled` di konfigurasi, dan nilai default saat peluncuran adalah `false` sampai aturan TikTok sudah dicek.

**Like = bar energi Coach**

- Setiap like menambah energi. Ambang penuh bisa diatur (awal: 2.000 like).
- Bar penuh memicu satu event acak dari daftar di bawah, lalu bar kembali kosong.

**Event** (dipicu bar energi atau oleh operator secara manual)

| Event | Durasi | Efek |
| --- | --- | --- |
| Happy Hour Legend | 3 menit | `eventBoost` +0,03 untuk semua giliran, gratis untuk semua orang |
| Coach Ngamuk | 3 menit | dialog roasting level tinggi, musik dan lampu berubah merah |
| Draft Day | 5 menit | semua kartu Pro ke atas langsung diperebutkan 2 tim |
| Double Scout | 2 menit | satu giliran memproses 2 penonton sekaligus (split screen) |
| Musim Baru | manual saja | reset Top 3 sesi; Wall of Legend tetap |

## Dialog dan suara

Semua suara Coach berasal dari bank kalimat yang di-generate dengan TTS satu kali sebelum live, dengan target minimal 300 kalimat untuk MVP. Nama penonton tidak diucapkan, hanya tampil di bubble, sehingga tidak ada TTS real-time dan tidak ada jeda.

**Kategori bank kalimat**

| Kategori | Kapan diputar | Jumlah minimal |
| --- | --- | --- |
| `intro.<role>` | langkah 2, sesuai role | 15 per role |
| `react.<tier>` | langkah 4, sesuai tier | 15 per tier |
| `stat.high.<stat>` / `stat.low.<stat>` | stat ≥ 90 atau ≤ 40 | 5 per stat per arah |
| `team.<tim>` | saat draft ke tim itu, atau saat tim incaran menolak (\`team.\<tim>.reject\`) | 5 per tim |
| `rival` | Legend diperebutkan 2 tim rival | 10 |
| `gift.small` / `gift.big` | ucapan terima kasih | 10 / 10 |
| `event.<nama>` | event mulai dan berakhir | 4 per event |
| `idle` | antrian kosong | 25 |
| `limit` | penonton kehabisan slot role | 8 |

**Format data** (`lines.json`)

```json
{"id": "react.rookie.07", "category": "react.rookie", "text": "Mekanik kamu kayak lagi main pakai sarung tangan tinju.", "audio": "audio/react_rookie_07.ogg", "weight": 1, "cooldownTurns": 30}
```

Kalimat yang sudah diputar tidak boleh terulang sebelum `cooldownTurns` giliran lewat. Pemilihan memakai bobot acak.

**Mode kalimat**: setiap kalimat punya field `mode` bernilai `aman` atau `pedas`. Kalimat `pedas` (candaan dewasa) hanya boleh dipilih saat event Coach Ngamuk aktif. Di luar event itu, server hanya memilih kalimat `aman`. Operator Panel menyediakan toggle `allowSpicy` (default nyala). Kalau toggle dimatikan, kalimat pedas tidak pernah muncul, termasuk saat Coach Ngamuk.

**Contoh gaya (galak tapi lucu)**

- Jungle intro: “Jungler ya? Semoga bukan yang farming sampai menit 12 terus nanya ‘kok kalah?’”
- Gold intro: “Gold lane. Tolong, jangan bilang kamu build full crit lawan tim tank.”
- Roam intro: “Roamer. Posisi yang paling sering disalahin, paling jarang dipuji. Saya hormat.”
- React Rookie: “Bakatnya ada... cuma lagi cuti panjang.”
- React Pro: “Nah, ini baru ngobrol. Saya mulai senyum, jangan bilang siapa-siapa.”
- React Legend: “BERHENTI SEMUA! Tutup pintunya! Jangan sampai tim lain lihat anak ini!”
- Stat low Mental: “Mental 38. Kalah first blood langsung AFK ke dapur ya?”
- Idle: “Sepi amat. Ketik role kamu, saya nilai. Jujur. Kadang terlalu jujur.”

**Suara**: satu voice TTS bahasa Indonesia yang konsisten (misal ElevenLabs), format `.ogg` 48 kHz, dengan loudness dinormalisasi ke -16 LUFS. Musik latar memakai lisensi royalty-free dan di-*duck* -8 dB saat Coach bicara.

## Visual 3D (Unity)

Klien visual dibuat dengan Unity 6 LTS dan URP, berjalan sebagai aplikasi Windows. Resolusinya 1080×1920 (vertikal) dengan target 60 fps di laptop RTX 5070.

**Scene: Ruang Scouting**

- Meja Coach dengan laptop, papan taktik peta 3 lane (versi original, bukan peta MLBB), dan kursi gaming.
- **Draft Board** di dinding belakang: 9 logo tim yang menyala saat tim itu mengambil pemain.
- **Wall of Legend**: dinding berisi bingkai kartu Legend (maksimal 30 terbaru, sisanya tersimpan di database).
- Lampu ambient berubah warna sesuai event: normal hangat, Coach Ngamuk merah, Happy Hour emas.

**Coach Xuphir**: karakter stylized chibi original dengan rig Humanoid. Animasi minimal untuk MVP: idle, berbicara (lip flap dari amplitudo audio), kaget, tepuk tangan, geleng-geleng, facepalm, menunjuk kamera, berdiri heboh (Legend), dan duduk santai (idle filler).

**Avatar pemain (penonton)**: satu model chibi generik yang sama untuk semua penonton, dibedakan lewat warna jersey per role dan nametag (nama + foto profil TikTok). Animasi minimal: jalan masuk, duduk, gugup menunggu, selebrasi, lesu, dan jalan keluar. Pintu Ruang Scouting dan kursi pemain di depan meja Coach ditambahkan ke scene.

**Kamera**: Cinemachine dengan 5 shot, yaitu pintu masuk (avatar pemain datang), wide ruangan, close-up Coach, kartu (reveal), dan Wall of Legend (setelah Legend). Perpindahan shot mengikuti timeline giliran 20 detik.

**Kartu pemain** (objek 3D dengan UI di permukaannya)

- Foto profil TikTok penonton (avatar URL dari event), nama tampilan, dan ikon role.
- 6 stat dalam bentuk bar, OVR besar di pojok, dan label tier.
- Frame sesuai warna tier, dengan partikel untuk MPL Ready dan Legend.
- Setelah draft, logo tim dicap ke kartu.

**Layout layar (zona aman TikTok)**

| Zona | Isi |
| --- | --- |
| Atas (0–180 px) | dibiarkan kosong untuk UI TikTok (nama akun, tombol follow) |
| Atas-tengah | judul “SCOUT XUPHIR” + event aktif + bar energi |
| Kanan atas | antrian: jumlah + 5 nama teratas, dengan tanda Priority |
| Kiri tengah | Session Top 3 (nama, role, OVR) |
| Tengah | Coach, bubble dialog, kartu |
| Bawah (± 35% layar) | dibiarkan relatif kosong karena tertutup komentar dan tombol gift TikTok |

## Arsitektur teknis

Semua logika game ada di Game Server. Unity hanya bertugas menampilkan, sehingga gameplay bisa diuji tanpa Unity dan tanpa live.

![Diagram: Satu Game Server jadi pusat semua event dan state (arsitektur · 6 komponen, satu server pusat)](images/chart-de85cc312531b753.png)

+ TikTok LIVE · penonton
+ Event Bridge · tiktok-live-connector
+ Game Server (highlighted) · Node.js, antrian, kartu
+ Unity Client · render 3D + audio
+ Operator Panel · kontrol + simulator
+ SQLite · data permanen
+ LIVE Studio · tangkap layar Unity
+ TikTok LIVE → Event Bridge: komentar, gift, like
+ Event Bridge → Game Server: event
+ Game Server → Unity Client: WebSocket
+ Unity Client → LIVE Studio
+ Game Server → SQLite
+ Operator Panel → Game Server: perintah
+ LIVE Studio → TikTok LIVE: stream kembali ke TikTok

Event TikTok masuk lewat bridge ke server. Server mengirim perintah tampilan ke Unity, lalu layar Unity ditangkap LIVE Studio dan disiarkan kembali.

**Komponen dan stack**

| Komponen | Stack | Tanggung jawab |
| --- | --- | --- |
| Event Bridge | Node.js + `tiktok-live-connector` (tidak resmi) | membaca chat, gift, like, follow; normalisasi ke format internal; reconnect otomatis |
| Game Server | Node.js + TypeScript | parser keyword, antrian, generator kartu, state machine giliran, event, pemilihan dialog |
| Penyimpanan | SQLite (`better-sqlite3`) | Wall of Legend, statistik sesi, event log |
| Unity Client | Unity 6 LTS, URP, C# | scene, animasi, kartu, audio; patuh pada perintah server |
| Operator Panel | web lokal (React/Vite) | kontrol live, simulator, monitor |
| Konfigurasi | `config.yaml`, `teams.json`, `gifts.json`, `lines.json` | semua angka dan teks yang bisa diatur |

**Data permanen** (sesuai keputusan: hanya Wall of Legend dan statistik sesi)

- `sessions`: id, mulai, selesai, total komentar, total like, total koin gift, jumlah scout, puncak penonton.
- `legends`: id, userId, nama tampilan, avatar URL, role, 6 stat, OVR, tim, sessionId, waktu.
- `event_log`: sessionId, waktu, tipe (chat/gift/like/follow/scout/event), payload JSON. Dipakai untuk statistik dan replay.
- Slot role per penonton dan Top 3 sesi cukup disimpan di memori dan hilang saat sesi berakhir.

**Pesan WebSocket server → Unity** (JSON, field `type`)

| type | Isi utama |
| --- | --- |
| `turn.start` | userId, nama, avatarUrl, role, lineId intro |
| `card.reveal` | 6 stat, OVR, tier, signature stat, boosted |
| `turn.result` | hasil draft, tim, tim pesaing (Legend), lineId reaksi |
| `queue.update` | panjang antrian, 5 entri teratas + lapis prioritas |
| `leaderboard.update` | Session Top 3 |
| `legend.add` | entri baru Wall of Legend |
| `energy.update` | persentase bar energi |
| `event.start` / `event.end` | nama event, durasi |
| `fx.gift` | nama pengirim, nilai koin, ukuran efek |
| `coach.say` | lineId (idle, terima kasih, limit) |

Unity membalas dengan `turn.done` di akhir setiap giliran, dan server baru melanjutkan setelah balasan itu datang (dengan timeout 30 detik). Dengan begitu animasi tidak pernah terpotong.

## Panel operator dan setup siaran

**Panel operator** (halaman web lokal di laptop, bisa juga dibuka dari HP di jaringan yang sama)

- **Antrian**: pause/lanjut, skip giliran berjalan, hapus entri, pindahkan entri ke atas.
- **Moderasi**: ban/blacklist username (komentar dan gift orang itu diabaikan; daftar disimpan permanen), filter kata kasar pada nama tampilan.
- **Event manual**: tombol untuk setiap event di tabel event, ditambah “Mulai sesi” dan “Akhiri sesi”.
- **Simulator**: kirim komentar, gift (pilih nilai koin), dan like palsu dengan username buatan; mode “badai” untuk uji beban (misal 50 komentar/detik).
- **Monitor**: status koneksi TikTok dan Unity, komentar per menit, koin per jam, giliran ke berapa, serta 20 event terakhir.
- **Toggle konfigurasi**: `giftBoostEnabled`, ambang bar energi, dan durasi giliran.

**Rekomendasi setup siaran**

1. Utama: **TikTok LIVE Studio** di laptop Windows. Unity dijalankan dalam mode jendela 1080×1920 (atau ditampilkan diskalakan), lalu ditangkap dengan *Game/Window capture*. Ini aplikasi resmi TikTok untuk desktop, jadi tidak perlu stream key.
2. Alternatif: **OBS + stream key** kalau akunmu sudah punya akses stream key. Keuntungannya, scene dan audio bisa diatur lebih bebas.
3. Audio Unity dikirim lewat output default. Mikrofon tidak dipakai (faceless), jadi sumber mic di LIVE Studio dimatikan supaya tidak ada noise.
4. Sebelum live pertama, cek syarat terbaru akses LIVE dan LIVE Studio di akunmu (minimal follower, umur akun, region), karena syaratnya bisa berubah.
5. Laptop dipasang ke charger, mode performa tinggi, Unity dibatasi 60 fps, dan koneksi kabel atau Wi-Fi stabil dengan upload ≥ 10 Mbps.

## Fase pengerjaan

1. **Fase 1 — Inti tanpa visual**: Game Server, generator kartu beserta uji distribusi, antrian, konfigurasi, simulator, dan Operator Panel. Selesai kalau satu sesi simulasi 1 jam berjalan tanpa error.
2. **Fase 2 — Unity MVP**: scene Ruang Scouting, Coach dengan 9 animasi, kartu, UI layout, audio dari bank kalimat, dan protokol WebSocket. Selesai kalau simulator menggerakkan Unity penuh selama 1 jam.
3. **Fase 3 — Live beta**: Event Bridge tersambung ke TikTok, 3–5 live uji di jam sepi, lalu tuning durasi, ambang gift, dan ambang energi dari event log.
4. **Fase 4 — Fitur lanjutan**:
   - **Duel 2 kartu**: dua penonton dengan role yang sama diadu OVR plus satu stat acak; pemenang tampil di Top 3.
   - **Web publik lihat kartu**: halaman berisi Wall of Legend dan pencarian kartu terakhir per username. Dengan fitur ini, koleksi kartu per penonton perlu disimpan.
   - **Auto-clip momen Legend**: server menandai timestamp Legend, dan replay buffer OBS/LIVE Studio menyimpan klip 20 detik untuk Shorts/Reels.
   - Bar energi sudah ada di MVP; event tambahan menyusul.

## Risiko

| Risiko | Dampak | Mitigasi |
| --- | --- | --- |
| Gift menaikkan peluang tier bisa dianggap mekanik mirip judi oleh TikTok | live dibatasi atau akun kena sanksi | `giftBoostEnabled=false` saat peluncuran; cek aturan LIVE TikTok; gift tetap untuk prioritas dan efek |
| `tiktok-live-connector` tidak resmi dan bisa rusak saat TikTok berubah | event tidak masuk | bridge terpisah dan mudah diganti (misal ke TikFinity/webhook); status koneksi di panel |
| Nama dan lore tim parodi mirip tim MPL asli (termasuk sindiran soal pemain PH dan fans) | komplain merek | logo dan warna original; nama di `teams.json` mudah diganti |
| Aset atau nama game asli terselip | konten di-mute atau di-report | checklist aset original sebelum rilis |
| Nama tampilan penonton berisi kata kasar | tampil di layar | filter kata + blacklist di panel |
| Laptop kepanasan saat render 3D + streaming | frame drop | batas 60 fps, kualitas URP medium, pantau suhu |

## Kriteria penerimaan

- [ ] Komentar `jungle`, `roam`, `gold`, `exp`, `mid`, `all`, `scout` (dan aliasnya) masuk antrian dengan benar; satu orang maksimal 5 kartu per sesi.
- [ ] Input yang sama menghasilkan kartu identik; distribusi 100.000 kartu tanpa boost sesuai tabel tier ±0,5 poin persen.
- [ ] OVR sama dengan hasil rumus bobot role untuk setiap kartu.
- [ ] Gift kecil menaikkan entri ke P1, gift besar langsung discout setelah giliran berjalan.
- [ ] Satu giliran selesai dalam 20 ± 1 detik, termasuk adegan avatar masuk ruangan, dan animasi tidak pernah terpotong.
- [ ] Kartu Legend tersimpan di SQLite dan tetap muncul di Wall of Legend setelah aplikasi direstart.
- [ ] Panel bisa pause/skip, ban, memicu setiap event, dan menjalankan simulator.
- [ ] Unity stabil 60 fps selama 2 jam di laptop RTX 5070 sambil LIVE Studio berjalan.
- [ ] Tidak ada aset, logo, atau nama pro player MLBB/MPL asli di build.
