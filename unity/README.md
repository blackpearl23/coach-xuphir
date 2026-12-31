# Coach Xuphir — Klien Unity (Fase 2)

Klien tampilan 3D untuk Game Server. Semua logika game (antrian, kartu, draft, event, pilihan
kalimat) tetap di server; Unity hanya menampilkan perintah server lewat WebSocket dan membalas
`turn.done` di akhir setiap giliran.

Coach dan 10 avatar pemain memakai model blocky Blockbench (lihat [Model Coach](#model-coach-blockbench--gltf)
dan [Avatar pemain](#avatar-pemain-10-model-blocky)). Ruangan masih **placeholder**: kotak dengan pintu, kursi,
meja, Draft Board, dan Wall of Legend. Strukturnya dibuat supaya model 3D asli tinggal dipasang (lihat
[Mengganti placeholder](#mengganti-placeholder-dengan-model-3d-asli)).

## Menjalankan

Prasyarat: Unity **6000.7.1f1** (Unity 6.7 LTS) dengan Windows Build Support, URP (sudah ada di project).

1. Jalankan Game Server dari root repo, salah satu:
   - live/manual: `npm run build:panel && npm run dev` lalu buka Operator Panel `http://localhost:7420`, klik **Mulai sesi**, pakai Simulator.
   - simulasi otomatis 1 jam: `npm run sim:1h -- --realtime` (sesi + komentar/gift/like palsu + event terjadwal).
2. Buka folder `unity/` di Unity Hub, buka scene `Assets/Scenes/Main.unity`, tekan **Play**.
   Di Game view pilih resolusi 1080×1920 (tambahkan lewat dropdown resolusi bila belum ada).
   Rasio lain tetap aman: kamera dan HUD di-letterbox ke 9:16.
3. Scene tidak perlu disusun: `GameRoot` dibuat otomatis saat scene apa pun dimuat, lalu membangun
   ruangan, Coach, kartu, HUD, dan audio, dan menyambung ke `http://127.0.0.1:7420`.

**Build Windows**: menu **Coach Xuphir → Build Windows** menghasilkan `unity/Build/CoachXuphirDisplay.exe`
(jendela 1080×1920, run in background, satu instance). Dari baris perintah:

```sh
Unity.exe -batchmode -projectPath unity -executeMethod CoachXuphir.EditorTools.CoachXuphirMenu.BuildWindows -quit
```

### Pengaturan klien

| Cara | Contoh |
| --- | --- |
| Argumen exe | `CoachXuphirDisplay.exe -server http://192.168.1.10:7420 -debug -native -fps 60` (`-gameServer` = sama, aman juga untuk Unity Editor) |
| Variabel lingkungan | `XUPHIR_SERVER=http://192.168.1.10:7420` |
| `display.json` di folder exe (atau di `unity/` saat di editor) | `{"server": "http://127.0.0.1:7420", "showDebug": false, "nativeWindow": false, "voiceVolume": 1, "sfxVolume": 1, "musicVolume": 1}` (volume awal 0..1, diganti slider Operator Panel begitu tersambung)` |

- `-native`: paksa jendela 1080×1920 walau lebih tinggi dari layar. Tanpa flag ini, jendela diperkecil
  dengan rasio 9:16 tetap bila layar laptop lebih pendek. Argumen Unity `-screen-width/-screen-height` tetap berlaku.
- **F1**: overlay debug (FPS, status koneksi, giliran, `turn.done`, antrean suara, audio termuat, waktu render potret avatar, SFX aktif/maks/cooldown, volume Voice/SFX/Music).
- Saat koneksi putus, status tampil di pojok kiri bawah dan klien menyambung ulang otomatis (0,5 → 5 detik).
- Console menulis `WS connected to ws://…`, `WS disconnected, retry in Xs`, dan `WS ← <tipe>` untuk setiap
  pesan (matikan dengan `-quietLog` atau `"logMessages": false`). Overlay F1 menampilkan ● status WS,
  alamat, pesan terakhir + umurnya, panjang antrean, serta kotak zona aman (cyan) di dalam bingkai 1080×1920.

### Unity diam (antrean 0, energi 0%)?

1. **Port 7420 sudah dipakai.** `npm run dev` dan `npm run sim:1h -- --realtime` sama-sama memakai port 7420.
   Bila `npm run dev` masih jalan, simulasi gagal start dengan pesan `[GAGAL START] Port 7420 sudah dipakai`
   (tertulis di bawah peringatan `[config]`), dan Unity tersambung ke server dev yang **belum punya sesi**.
   Hentikan `npm run dev` (Ctrl+C), lalu jalankan simulasi saja. Atau pakai port lain:
   `PORT=7421 npm run sim:1h -- --realtime` + Unity dengan `XUPHIR_SERVER=http://127.0.0.1:7421`
   atau `"server"` di `unity/display.json`.
2. **Sesi belum dimulai.** Simulasi memulai sesi sendiri. Dengan `npm run dev`, klik **Mulai sesi** di
   Operator Panel (`http://localhost:7420`); sampai itu HUD menulis "Tersambung …, tapi sesi belum dimulai".
3. Di Unity Editor jangan pakai argumen `-server` (Editor memakainya untuk cluster rendering);
   pakai `-gameServer` atau `XUPHIR_SERVER`.

## Timeline giliran 30 detik

PRD awal memakai 20 detik; diperpanjang ke 30 detik supaya kalimat Coach terpanjang (7,5 detik) muat.
Angkanya di `config/config.yaml` (`turn`), dikirim ke Unity lewat bootstrap, dan ikut diskalakan bila operator
mengubah durasi giliran.

| Detik | Pemicu | Yang tampil |
| --- | --- | --- |
| 0–5,5 | `turn.start` | pintu terbuka, avatar (model sesuai role + nametag nama & ikon role) JalanMasuk lewat lajur masuk lalu Duduk; kamera dari arah pintu mengikuti avatar → wide |
| 5,5–13,5 | `introAtMs` (jam lokal) | close-up Coach, gestur menunjuk kamera, bubble + suara `introLineId`; avatar GugupMenunggu |
| 13,5–21 | `card.reveal` | shot kartu: kartu berputar 1,5 putaran, frame tier menyala, 6 stat terisi satu per satu, OVR terakhir; kalimat `statLineId` bila masih muat sebelum detik 21 |
| 21–30 | `turn.result` | shot wide: reaksi Coach sesuai tier, banner hasil draft, cap tim di kartu, Draft Board menyala (pesaing berkedip saat bidding war), reaksi avatar sesuai tier lalu keluar (Pro ke atas mampir sebentar di samping Draft Board); Legend → shot Wall of Legend |
| ≥30 | animasi **dan suara Coach** selesai | **`turn.done` dikirim**; avatar berikutnya masuk lewat lajur masuk sementara avatar lama keluar lewat lajur keluar |

Aturan balasan (`TurnSequencer`, diuji di `Tests/Editor/TurnSequencerTests.cs`):

- `turn.done` tidak pernah dikirim sebelum durasi giliran lewat, tidak sebelum animasi kartu/hasil selesai,
  dan tidak selama Coach masih membicarakan pemain itu (kalimat giliran sedang diputar atau masih antre).
  Jadi avatar berikutnya tidak masuk dan kamera tidak pindah di tengah kalimat.
- Bila animasi/suara belum selesai, balasan dipaksa paling lambat 1,5 detik sebelum timeout server
  (`doneTimeoutMs` 45 detik → paling lambat detik 43,5).
- Semua titik, termasuk timeout, ikut diskalakan bila operator mengubah durasi giliran (sama seperti server).
- `turn.skip` dan koneksi putus membatalkan giliran tanpa `turn.done`.

### Suara

- Klip diambil dari Game Server: `GET /media/<audio>` sesuai field `audio` di `config/lines.json`
  (folder `assets/`). Semua klip dimuat di latar setelah tersambung; format mengikuti ekstensi (.wav/.ogg/.mp3).
- Satu suara Coach (`VoiceScheduler`): kalimat giliran memotong idle/terima kasih; kalimat tambahan
  (stat, tim/tolak/rival, sapaan pemain kedua Double Scout) hanya diputar bila masih muat di jendelanya,
  teksnya tetap tampil di banner. Terima kasih gift saat giliran berjalan hanya diputar bila selesai
  sebelum titik timeline berikutnya.
- Lip flap dari amplitudo AudioSource. Musik latar (opsional): isi slot `music` di PrefabCatalog.

### AudioMixer dan efek suara (paket SFX chiptune)

- File: `Assets/Audio/SFX/sfx/sfx_*.wav` (25 klip, urutan dan timing di `BACA-DULU.txt`). Import otomatis
  Decompress On Load, Preload Audio Data, Force To Mono (`SfxImportRules`). Folder demo dipindah ke
  `Assets/Audio/SFX/demo~` (diabaikan Unity, tidak masuk build; tetap bisa didengar dari Explorer).
- **Menu Coach Xuphir → Audio → Siapkan SFX + Mixer** (juga otomatis saat editor dibuka bila belum ada):
  - `Resources/CoachXuphir/CoachXuphirMixer.mixer`: Master › Voice (suara Coach), SFX (−6 dB), Music. Volume grup
    di-expose `VoiceVolume`/`SfxVolume`/`MusicVolume`. Duck Volume di SFX dan Music, sidechain dari Send di Voice:
    threshold −30 dB, attack 50 ms, release 300 ms, ratio dipilih supaya suara Coach (±−16 dBFS) menurunkan
    SFX ±4 dB dan Music ±8 dB. Bila mixer tidak bisa men-duck, SfxPlayer/CoachVoice men-duck dari kode dengan angka sama.
  - `Resources/CoachXuphir/SfxLibrary.asset`: id = nama file tanpa `sfx_`; per id volume, pitch acak
    (`ovr_counter_tick` ±0,08, `stat_tick` ±0,04), cooldown (`stat_tick` 0,05 dtk, `ovr_counter_tick` 0,03 dtk).
    Nilai yang sudah disetel di Inspector tidak ditimpa. Satu id boleh punya banyak klip (`clips`): dipilih acak,
    tidak pernah klip yang sama dua kali berturut-turut; volume acak (`volumeRandom`) dan cooldown per sumber
    (`cooldownPerSource`, per avatar) juga per id.
  - Langkah kaki: `Assets/Audio/SFX/footsteps/footstep_wood_01..11.wav` → satu id `footstep_wood` (11 klip),
    pitch 0,94–1,06, volume 0,85–1,0, cooldown 0,12 dtk **per avatar** (Double Scout: dua langkah tetap terdengar).
    `demo_jalan_masuk_lalu_keluar_lesu.wav` dipindah ke `footsteps/demo~` (tidak masuk build).
  - Pintu: `sfx/sfx_door_open.mp3` → `door_open` (volume 0,9). `door_close` belum ada file: entri kosong,
    dilewati tanpa error. Taruh `sfx/sfx_door_close.wav` (atau .mp3) lalu jalankan menu ini: klipnya terisi sendiri,
    tanpa ubah kode (TODO di `SfxId.Placeholders`).
  - **Buat Ulang Mixer** menghapus dan membuat mixer lagi.
- `SfxPlayer` (singleton): `Play(id)`, `PlayAt(id, delay)`, `Stop(id)`; pool 12 AudioSource 2D di grup SFX, dibuat
  sekali, tanpa alokasi per Play; bila semua sibuk, yang paling lama dipakai ulang (tercatat "dicuri" di F1).
- Volume: slider **Voice / SFX / Music** di Operator Panel → Konfigurasi. Disimpan di database server (tabel
  `settings`, default `audio:` di `config/config.yaml`) dan dikirim ke Unity lewat pesan `audio.volume`
  (juga saat tersambung). Slider dikalikan level dasar mixer (SFX tetap −6 dB di bawah Voice).
- Dipanggil dari: CardRevealSequence (lihat bawah), cap tim `drafted_stamp`, gift `gift_small`/`gift_big`,
  bar energi penuh `energy_full` (server mengosongkan bar saat penuh, jadi terdeteksi sebagai turun ke 0),
  pintu dan langkah kaki (lihat bawah).

### Langkah kaki dan pintu

- `PlayerAnimator.FootDown(animator, kiri)`: dihitung dari fase ayunan kaki prosedural, tepat saat kaki melewati titik
  terendahnya (ayunan melewati nol, kaki tegak). Hanya saat berjalan (JalanMasuk, keluar), tidak saat duduk/diam.
  Tanpa timer tetap: irama ikut kecepatan jalan, jadi keluar **Lesu** (Rookie/Dark System) lebih lambat.
- `AvatarFootsteps` (dipasang otomatis per avatar oleh pool): setiap FootDown → `footstep_wood` lewat SfxPlayer,
  Lesu −4 dB, pan stereo −0,3 (kiri layar) … +0,3 (kanan layar).
- Pintu: `door_open` tepat saat DoorLeaf mulai berputar 0→80°; lama animasi buka = panjang klip (±1,5 dtk).
  `door_close` saat mulai kembali ke 0 (sekarang dilewati, klip belum ada); lama tutup = panjang klipnya, 0,8 dtk
  sampai klip ada. Dipicu ulang sebelum selesai: suara yang masih berbunyi tidak diputar lagi.
- Pintu dibuka **lebih awal**: ±1,5 dtk (panjang klip) sebelum avatar sampai di ambang, dihitung dari jarak dan
  kecepatan jalan. Kalau pintu belum ≥ 75% terbuka saat avatar tinggal 0,8 m, avatar berhenti sebentar di depannya.
  PlayerStage hanya menutup otomatis pintu yang dibukanya sendiri (tombol manual CoachTest tetap terbuka).

## Layout layar (zona aman TikTok)

Angka ada di `Core/HudLayout.cs` (piksel 1080×1920, kiri atas), dites di `HudLayoutTests`.

| Zona | Isi | Kotak |
| --- | --- | --- |
| Atas 0–180 | kosong (UI TikTok) | — |
| Atas-tengah | SCOUT XUPHIR + chip event aktif (hitung mundur) + bar energi + status sesi | x 150–930, y 188–424 |
| Kanan atas | ANTRIAN + jumlah, 5 nama teratas dengan role dan tanda PRIORITY/LANGSUNG | x 742–1060, y 430–750 |
| Kiri atas | ucapan gift | x 20–620, y 438–512 |
| Kiri tengah | TOP 3 SESI (nama, role · tier, OVR) | x 20–390, y 640–932 |
| Tengah | Coach, kartu (3D); banner hasil draft | banner y 940–1036 |
| Area kursi (atas zona komentar) | bubble dialog Coach — sengaja di sini supaya tidak menutupi Coach dan pemain; saat LIVE bisa tertimpa komentar penonton | x 60–1020, y 1262–1442 |
| Bawah (y ≥ 1460) | kosong (komentar, tombol gift) — hanya status koneksi dan debug F1 untuk operator | — |

Lampu ambient mengikuti event: normal hangat, Coach Ngamuk merah berkedip, Happy Hour emas.

## Struktur

```
unity/
├── Assets/
│   ├── Scenes/Main.unity              scene kosong (kamera, lampu, volume URP); GameRoot dibuat otomatis
│   ├── Settings/                      aset URP dari template Unity 6.7
│   └── CoachXuphir/
│       ├── Core/                      C# murni tanpa UnityEngine (bisa dites di luar Unity)
│       │   ├── Json.cs                parser/penulis JSON
│       │   ├── Protocol.cs            model pesan server → Unity + turn.done
│       │   ├── Bootstrap.cs           data /api/display/bootstrap (tim, tier, kalimat, timeline)
│       │   ├── DisplayConnection.cs   HTTP bootstrap + WebSocket + sambung ulang
│       │   ├── TurnSequencer.cs       timeline giliran dan kapan turn.done dikirim
│       │   ├── VoiceScheduler.cs      prioritas dan jendela suara Coach
│       │   └── HudLayout.cs           zona HUD
│       ├── Runtime/
│       │   ├── App/                   GameRoot, ClientSettings, ScreenSetup (jendela 9:16), PrefabCatalog
│       │   ├── Turn/TurnPresenter.cs  adegan per fase giliran
│       │   ├── Views/                 kontrak view + placeholder + versi Animator untuk model asli
│       │   ├── Scene/                 RoomView, DraftBoard, WallOfLegend, avatar, nametag, kamera 5 shot, lampu, konfeti
│       │   ├── Card/PlayerCardView.cs kartu glb (player_card.glb): potret avatar, OVR, role, nama, tier, 6 stat, cap tim
│       │   ├── Card/AvatarPortraitRenderer.cs  studio potret avatar (layer Portrait, 2 slot RT)
│       │   ├── Hud/HudView.cs         overlay layar
│       │   ├── Audio/                 AudioLibrary (klip dari server), CoachVoice, Sfx
│       │   └── Media/ImageCache.cs    logo tim (Draft Board)
│       ├── Resources/CoachXuphir/Shaders/   shader placeholder (tidak bergantung varian URP)
│       ├── Editor/CoachXuphirMenu.cs  menu: prefab placeholder, player settings, build
│       └── Tests/Editor/              test EditMode (NUnit) + fixture pesan server asli
└── Tools~/                            (diabaikan Unity)
    ├── Check/                         cek kompilasi tanpa editor + runner test
    └── HeadlessDisplay/               klien display tanpa grafis untuk uji protokol vs server sungguhan
```

## Model Coach (Blockbench → glTF)

Sumber: `Assets/Characters/` (`coach_xuphir.glb`, `coach_atlas.png`, `faces/face_*.png`, file `.bbmodel`).
Diimpor dengan paket **glTFast** (`com.unity.cloud.gltfast` 6.22.0).

- **Otomatis**: saat editor membuka project dan `CoachXuphir.prefab` belum ada, prefab dibuat sendiri.
  Manual: menu **Coach Xuphir → Model Coach → Buat Prefab CoachXuphir (+ scene CoachTest)**.
  Hasilnya `Assets/Characters/CoachXuphir.prefab`, material `Assets/Characters/Materials/CoachAtlas|CoachFace.mat`
  (URP Lit, tekstur di Base Map), slot `coach` di PrefabCatalog (kapsul biru tidak dipakai lagi), dan
  `Assets/Scenes/CoachTest.unity`.
- Semua tekstur di `Assets/Characters` otomatis Point filter, tanpa kompresi, tanpa mipmap, readable
  (`CharacterTextureImport`). Menu **Terapkan Setelan Tekstur Pixel Art** memaksa ulang.
- Coach duduk di belakang meja menghadap kamera (model 1,89 m, pinggul di dudukan 0,55 m).

| Komponen | Isi |
| --- | --- |
| `FaceController` | 6 ekspresi (Normal, Bicara, Kaget, Senang, Kecewa, Marah) → `face_*.png`. `SetExpression(e, detik)` lalu kembali ke ekspresi dasar (Marah selama Coach Ngamuk). Lip flap dari RMS AudioSource (threshold, gain, attack/release di Inspector). Kedip acak 0,1 detik: piksel mata ditimpa warna kulit + garis, dibuat dari kode. |
| `CoachAnimator` | animasi prosedural (tanpa Animator/Mixamo): rotasi lokal body, head, arm_upper/lower L/R, leg L/R; crossfade 0,2 detik. State Idle, Bicara, Kaget, TepukTangan, Geleng, Facepalm, Menunjuk, Heboh, DudukSantai; durasi/amplitudo/kecepatan per state di Inspector (`tunings`). Plus lihat-ke-titik, condong ke depan, angguk. |
| `BlockyCoachView` | menghubungkan keduanya ke `CoachViewBase` (dipakai `TurnPresenter`). |

Reaksi per event (`Core/CoachReactions.cs`, dites di `CoachReactionsTests`):

| Event | Coach |
| --- | --- |
| `turn.start` | melihat ke pintu mengikuti avatar, lalu Bicara + Normal saat intro |
| `card.reveal` | condong ke depan, melihat kartu; wajah pratinjau tier menjelang akhir |
| `turn.result` darksystem | Facepalm + Marah |
| rookie | Geleng + Kecewa |
| prospect / rising | Normal + angguk kecil |
| pro | TepukTangan + Senang |
| mpl | Menunjuk + Kaget → Senang |
| legend | Heboh (berdiri, tangan ke atas, 2 lompatan) + Kaget → Senang |
| Coach Ngamuk aktif | ekspresi dasar Marah |
| antrean kosong ≥ 2,5 detik | DudukSantai |

**Scene `CoachTest`**: buka `Assets/Scenes/CoachTest.unity`, Play. Tombol untuk setiap state, ekspresi,
tier, plus lihat pintu/kartu, condong, angguk, Ngamuk, suara uji (lip flap), kedip, ganti kamera.
Tidak menyambung ke server.

**Lembar pose**: menu **Coach Xuphir → Model Coach → Render Lembar Pose** menyimpan `states.png`,
`faces.png`, `room.png` ke `Temp/CoachPoseSheet/`.

## Avatar pemain (10 model blocky)

Sumber: `Assets/Characters/Players/` (`player_<id>.glb`, `faces/face_<id>_*.png`, atlas; lihat `BACA-DULU.txt`).
Semua original, tanpa aset MLBB/MPL. 2 varian per role: jungle, roam, gold, exp, mid.

- **Otomatis**: saat editor membuka project dan `Resources/CoachXuphir/AvatarCatalog.asset` belum ada.
  Manual: menu **Coach Xuphir → Avatar Pemain → Buat Prefab + AvatarCatalog**. Hasilnya:
  - material URP `Assets/Characters/Players/Materials/PlayerAtlas_<id>|PlayerFace_<id>.mat` (Base Map terisi);
  - prefab `Assets/Characters/Players/<id>/Player_<id>.prefab` (PlayerAnimator, PlayerFace, BlockyPlayerView, anchor nametag);
  - `AvatarCatalog` (id, role, prefab, 4 wajah: normal, senang, kecewa, kaget).
- PNG otomatis Point filter, tanpa kompresi, tanpa mipmap (aturan yang sama dengan Coach).

| Komponen | Isi |
| --- | --- |
| `AvatarSelector` (Core) | pilih varian dari hash FNV-1a `userId` di antara 2 avatar role itu: userId sama → avatar sama. `scout`/`all` memakai role yang diundi server di `turn.start`. |
| `PlayerAvatarPool` | 10 instance dibuat sekali di awal, semua nonaktif; maks 2 aktif; tanpa Instantiate/Destroy per giliran. Varian pilihan sedang dipakai → varian lain role itu → avatar bebas mana pun. Saat dikembalikan: pose, ekspresi, dan nametag direset. Setiap keputusan ditulis ke Console: `[CoachXuphir] Avatar giliran N slot S: nama (uid) role R, diminta X → id [hash …]; aktif n/2`. |
| `PlayerAnimator` | prosedural di atas `BlockyAnimator` (basis yang sama dengan `CoachAnimator`): Idle, JalanMasuk, Duduk, GugupMenunggu, Selebrasi, Lesu, Kaget. Langkah, ayunan kaki/lengan, lama duduk/berdiri, tinggi lompat, serta durasi/amplitudo/kecepatan per state di Inspector. |
| `PlayerFace` | 4 ekspresi lewat MaterialPropertyBlock (`_BaseMap`), bisa sementara (`SetExpression(e, detik)`). |
| `PlayerStage` | jadwal masuk/duduk/gugup/reaksi/keluar, lajur masuk (z −0,8) dan lajur keluar (z −0,2) terpisah, satu "gerbang" pintu supaya tidak bertabrakan. |
| `Nametag` | nama + ikon role original dalam bingkai warna role (tanpa foto TikTok); selalu menghadap kamera dan digeser agar tetap di zona aman. |

Reaksi per tier (`Core/PlayerReactions.cs`, dites di `PlayerAvatarTests`):

| Tier | Wajah | Gerak |
| --- | --- | --- |
| Legend | Kaget → Senang | Kaget, lalu Selebrasi, mampir di samping Draft Board, keluar |
| MPL / Pro | Senang | Selebrasi, mampir di samping Draft Board, keluar |
| Rising / Prospect | Normal, lalu Senang sebentar | berdiri, keluar biasa |
| Rookie / Dark System | Kecewa | Lesu, keluar lebih lambat |

Catatan desain:
- Avatar tidak menetap di samping Draft Board karena maksimal 2 aktif; ia berhenti ±1 detik lalu keluar.
- Double Scout memakai 2 kursi berdampingan. Bila 2 avatar giliran lama belum keluar, yang baru menunggu di
  luar pintu; yang lama dipercepat dan dilepas begitu tidak terlihat kamera (paling lambat 2,5 detik).

**Scene `CoachTest`** punya panel **Pemain** (tombol di pojok): dropdown avatar, tombol per state animasi
dan per ekspresi, dan "simulasi giliran" per tier (masuk → gugup → reaksi → keluar), plus kamera Pemain.

**Lembar pose**: menu **Coach Xuphir → Avatar Pemain → Render Lembar Pose** menyimpan `lineup.png`,
`states.png`, `faces.png`, `room.png` ke `Temp/PlayerPoseSheet/`.

## Kartu pemain dan potret avatar

Semua gambar di kartu memakai avatar blocky pemain; foto profil TikTok tidak dipakai (field `avatarUrl` dari
server diabaikan klien).

- **Prefab kartu otomatis** dari `Assets/UI/Cards/player_card.glb` + `card_slots.json` (menu **Coach Xuphir → Kartu →
  Buat Prefab Kartu**) → `Assets/UI/Cards/Generated/PlayerCard.prefab`, didaftarkan ke `PrefabCatalog.card`.
  Menu **Pakai Kartu Cadangan** kembali ke kartu placeholder lama.
- Warna per tier: `Resources/CoachXuphir/CardTiers/CardTier_<tier>.asset` (`CardTierStyle`: warna utama, glow,
  gradasi latar potret, vignette). Aset yang sudah ada tidak ditimpa, jadi bebas disetel di Inspector.
- Slot: `Slot_portrait` = potret avatar, `Slot_photo` = crop kepala 128² dalam bingkai warna role,
  `Slot_role` = ikon + JG/RM/GL/EXP/MID, lalu OVR, nama (maks 14 huruf + "..."), tier, 6 stat (MEK/MAK/ROT kiri,
  TFT/MEN/HPL kanan, bar dinamis, ≥ 90 emas, stat unggulan berdenyut) dan cap tim.

| Komponen | Isi |
| --- | --- |
| `AvatarPortraitRenderer` | studio tersembunyi (layer `Portrait`, tidak terlihat kamera utama) di y −300: kamera sempit, 1 lampu lembut, latar gradasi warna tier + vignette. Avatar dan ekspresi sama dengan yang dipilih `AvatarSelector`/pool; badan diputar 15°, kepala menghadap kamera; kepala ±60% tinggi gambar di tengah atas. Pool 2 slot (potret 512² + kepala 128²) = 4 RenderTexture tetap. Render ulang hanya bila avatar/ekspresi/tier berubah: sekali saat kartu muncul, sekali saat ekspresi berganti (4,2–4,6 dtk). `Warmup()` saat start supaya render pertama tidak tersendat (~2 ms per render sesudahnya). |
| `PlayerCardView` | kartu glb dengan CardRevealSequence (di bawah). |
| `LegendCardRenderer` | render kartu Legend lengkap 512×768 untuk Wall of Legend (memakai potret slot bila masih ada, kalau tidak render sementara). |

**CardRevealSequence** (`Core/CardRevealTimeline.cs`, 6 dtk dasar). Animasi dan suara dihitung dari angka yang sama:
setiap frame posisi kartu = f(t, timeline), dan SFX diputar dari daftar cue timeline itu. Ubah satu konstanta
`Base…` → animasi dan SFX bergeser bersama. Bila jendela reveal server lebih pendek, semua waktu diskalakan sama rata.

| dtk | Animasi | SFX |
| --- | --- | --- |
| 0.0 | kartu terbang dari meja Coach | `card_whoosh_in` |
| 0.6 | sisi "?" berdenyut | `card_question_pulse` |
| 1.2–2.8 | spin melambat, angka OVR berganti seperti mesin slot | `card_spin` + `ovr_counter_tick` tiap angka berganti (Legend: spin 3 dtk, `card_spin_slowmo_legend` + `legend_riser` bersamaan, timeline diskalakan ke 6,75 dtk) |
| 2.8 | flip menghadap depan, kilatan, OVR asli, glow tier | `card_flip_flash` + `reveal_<tier>` |
| 3.0 | 6 stat satu per satu, jeda 0,15 dtk | `stat_tick` (`stat_tick_high` bila ≥ 90) |
| 4.2 | cap pita tier, ekspresi potret berganti | `tier_stamp` |
| 4.6 | kartu mengecil ke samping (kartu tunggal; kamera ke wide) | `card_to_side` |
| Dark System 4.6 | kartu pecah jadi 36 kubus, lalu cap merah "POKE NIH" | `darksystem_shatter`, `poke_stamp` |
| fake-out 3.05 | glow emas selama spin padam setelah flip | `fakeout_fail` |
| turn.result | logo tim dicap | `drafted_stamp` |

Fake-out diputuskan klien (server tidak tahu): Rookie/Prospect, ±25%, deterministik dari userId + OVR.

**Scene `CoachTest`**, panel **Audio** (tombol "Panel: …" sampai Audio): tombol tiap SFX (abu-abu = placeholder),
"Reveal + suara per tier" (7 tier), "Fake-out (Rookie)", "Suara Coach (uji duck)" (suara uji + `card_spin` 0,3 dtk
kemudian, dengarkan SFX turun), meter level Voice/SFX (RMS sumber + gain grup) dan statistik SfxPlayer.

**Scene `CoachTest`**, panel Ruangan → "Langkah kaki dan pintu": **Jalan masuk**, **Jalan keluar lesu** (masuk dulu
bila kursi kosong), **Buka pintu**, **Tutup pintu**, **Double Scout jalan bersamaan** (dua masuk lalu keluar, satu
Lesu satu biasa). Console mencatat jumlah langkah, yang berbunyi, langkah saat duduk (harus 0) dan frame menunggu pintu.

**Scene `CoachTest`**, panel Ruangan → "Kartu dan potret avatar": **Kartu acak**, **Kartu Legend**, dan
**Render potret (280 PNG)** = 10 avatar × 4 ekspresi × 7 tier ke `unity/Screenshots/portraits/`
(`<avatar>_<ekspresi>_<tier>.png`).

**Lembar kartu**: menu **Coach Xuphir → Kartu → Render Lembar Kartu** menyimpan `cards.png` (7 tier),
`portraits.png`, `heads.png`, `expressions.png`, `legend_wall.png` ke `Temp/CardSheet/`.

## Ruang Scouting (scout_room.glb)

Sumber: `Assets/Environment/scout_room.glb` (1 voxel = 5 cm; lihat `BACA-DULU.txt`). Menggantikan ruangan kotak placeholder.

- **Otomatis** saat editor membuka project dan `Assets/Environment/Generated/ScoutRoom.prefab` belum ada.
  Manual: menu **Coach Xuphir → Ruangan → Buat Prefab ScoutRoom**. Kembali ke kotak: **… → Pakai Ruangan Placeholder**.
  Hasilnya di `Assets/Environment/Generated/`:
  - `Textures/*.png`: 4 gambar dari glb (Whiteboard, Monitor, 2 contoh foto), Filter Point, tanpa kompresi/mipmap;
  - `Materials/*.mat`: 72 material URP Lit (nama sama dengan glb; warna = faktor glb apa adanya, emission menyala untuk neon/lampu);
  - `ScoutRoom.prefab` (didaftarkan di `PrefabCatalog.room`) dan `ScoutRoomVolume.asset` (Bloom ringan).
- Koordinat: marker glTF (x, y, z) → Unity (x, y, −z). Kamera di −Z, Draft Board di +Z, pintu di +X, Wall of Legend di −X.

| Bagian | Isi prefab |
| --- | --- |
| Posisi | Coach di `Marker_CoachSeat`. Pemain duduk **di depan meja, berhadapan dengan Coach** (seperti layout awal): `PlayerChair` dipindah ke kanan depan meja, salinannya (`PlayerChair2`) di kiri untuk pemain kedua Double Scout. Kartu di `Marker_CardReveal`, digeser ke tengah (split ±0,34 m). |
| Jalur | `DoorOutside → DoorInside →` belakang kursi `→` lorong tengah antara kedua kursi `→` geser ke kursi. Keluar = jalur yang sama terbalik. Pintu + lorong dipakai satu avatar sekali waktu; yang keluar didahulukan. |
| Pintu | `Door/DoorLeaf` berputar Y lokal 0 → 80° (ke dalam ruangan) saat pemain datang/pergi, lalu tertutup lagi begitu tidak ada yang lewat. `Light_Hallway` 0,5 → 2,4 saat terbuka. Di balik pintu ada lorong sungguhan 2 m (lantai, dinding krem, plafon, plint, lampu plafon, poster, tanaman) yang dibangun `ScoutRoomSetup`. Blok "Hallway" padat dari glb (30 cm, tempat `Marker_DoorOutside` berada, sehingga pemain terlihat keluar dari tembok) dibuang dari mesh Door (salinan mesh di `Generated/Meshes`). |
| Kamera | 5 `CinemachineCamera` (`CM_Wide/Door/Coach/Card/Wall`) dari `Camera_<Nama>_Pos/_Target` (Card digeser ke tengah bersama kartunya, supaya tidak terhalang kursi kanan). Wide FOV 50 dari 7,6 m di depan Coach, tinggi 2 m (shot utama/idle; lebih dekat dari `Camera_Wide_Pos` asli dan FOV ±70 di permintaan, supaya framing-nya seperti layout awal; 6,2 m terlalu sempit karena kursi voxel lebih besar), Door 55 (ikut pemain), Coach 40, Card 50 (FOV disesuaikan ukuran kartu), Wall 50 (ke bingkai terbaru). |
| Cahaya | Point Light hangat di `Light_Desk`, Spot Light di `Spotlight_01..04` ke kolom bingkai, `Light_Ceiling` biru redup, Volume Bloom. Ruangan dibuat terang seolah ada jendela besar di belakang kamera: directional light hangat (intensitas 1,5, arah `sunEuler` (32,−12,0) menuju Draft Board) plus ambient terang netral (0,62/0,62/0,66), keduanya diatur di `ScoutRoomFx` dan diterapkan `LightingRig.UseRoom`. Ngamuk/Happy Hour mewarnai keduanya sebesar `moodTint` 0,55. Semua realtime tanpa bake; lampu meja dan matahari berbayang lembut. |
| Draft Board | `Plaque_01..09`; tim → plakat dari field `plaque` di `config/teams.json` (bila dobel/kosong: plakat bebas pertama). Tim draft → plakat menyala + `Bulb` berkedip 2 detik. Quad logo di `LogoAnchor` (muncul bila `logo` tim diisi). |
| Wall of Legend | `Frame_01..12 > Picture`. Legend baru → bingkai kosong berikutnya diisi render kartu lengkap dengan potret avatar (`LegendCardRenderer`, 512×768, Bilinear), disimpan ke `<persistentDataPath>/WallOfLegend/` (PNG + `index.txt`), dimuat lagi setelah restart. Penuh → bingkai tertua diganti. Contoh foto Frame_01/Frame_08 dikosongkan saat start. |
| Papan map + banner | Papan map/strategi = node `Whiteboard` (dinding belakang kiri). Diturunkan 0,35 m (7 voxel) sebagai override di prefab (glb tidak diubah); `TrophyShelf` + `Trophy` ikut turun 0,40 m supaya trofi tidak menyentuh papan. `Banner_Motto` (pivot di rantai, Quad anak 1,30 × 0,44 m, rasio 2262:763) tergantung 2 cm di bawah `Neon_Back`, 1 cm di depan dinding, ±0,24 m di atas papan. Material `Generated/Materials/BannerMotto.mat`: URP Unlit, opaque + Alpha Clipping 0,5 (bukan Transparent), warna putih = gambar tampil 100% tanpa terpengaruh lampu (Unlit tidak punya slot emissive; boost HDR di atas 1 memicu Bloom dan membuat teks kabur). Tekstur `Assets/Art/Room/*.png` diatur otomatis oleh `RoomArtImportRules` (Default, Alpha Is Transparency, Max 2048, Compressed HQ, Bilinear, Mip Maps, Clamp). Ayunan `BannerSway` Z ±0,5° periode 4 dtk, nyala/mati lewat `room.bannerSway` di `config/config.yaml` (dikirim server di bootstrap). |
| Event | Coach Ngamuk: `Siren_CoachNgamuk` aktif berkedip + neon merah. Happy Hour: `DiscoBall_HappyHour` berputar + neon emas + confetti. Selesai → normal. Sirene/disco nonaktif saat start. |

Penyimpangan dari spesifikasi (disengaja):
- **Kursi pemain** tidak di posisi glb (samping meja) tapi di depan meja berhadapan dengan Coach; `WalkMid`,
  `PlayerSeatApproach` dan `DoubleScoutSeat2` tidak dipakai. Kursi kedua = salinan `PlayerChair`.
- **Selebrasi** tidak berjalan ke `Marker_DraftBoardStand`: celah antara meja dan dinding 50 cm, tubuh avatar 84 cm.
  Pemain berdiri di depan kursinya menghadap Draft Board ±1 detik lalu keluar.
- **Gantungan jas** dan **tempat sampah** dipindah ke pojok depan kiri karena menghalangi lajur dari pintu.
- Lajur pintu digeser 6 cm dari marker supaya tubuh tidak menyerempet daun pintu yang terbuka.
- Panel `Hallway` di balik pintu dianggap latar bercahaya (dilewati di luar pintu), bukan dinding.
- Timeline tetap 30 detik (bukan 20).

**Scene `CoachTest`** punya panel **Ruangan** (tombol "Panel" diklik 2×): tombol tiap shot, buka/tutup pintu,
Normal/Ngamuk/Happy Hour, "Draft tim acak", "Isi Wall of Legend" (folder simpan terpisah `WallOfLegend-CoachTest`),
"Kosongkan Wall", dan giliran 1 pemain / Double Scout di ruangan asli.

**Screenshot Game view dengan HUD** (1080×1920, Wide/Coach/Card, tersambung ke server/simulasi; dilewati bila
`XUPHIR_SHOT_DIR` kosong):

```bash
XUPHIR_SHOT_DIR=D:/shots XUPHIR_SHOT_NAME=sesudah XUPHIR_SHOT_WAIT=20 "C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe" -batchmode -projectPath unity -runTests -testPlatform PlayMode -testFilter GameViewShots -testResults shots.xml -gameServer http://127.0.0.1:7498
```

Hasil: `sesudah_wide.png`, `sesudah_coach.png`, `sesudah_card.png`.

**Lembar shot**: menu **Coach Xuphir → Ruangan → Render Lembar Shot** menyimpan `Temp/RoomShotSheet/room_shots.png`
(5 shot + Ngamuk + Happy Hour).

## Mengganti placeholder dengan model 3D asli

Logika giliran hanya memakai kelas dasar berikut, jadi model asli tidak butuh perubahan kode:

| Objek | Kelas dasar | Sudah tersedia untuk model asli | Yang perlu diisi |
| --- | --- | --- | --- |
| Coach | `CoachViewBase` | `AnimatorCoachView` | Animator Controller dengan trigger `Idle, Talk, Surprised, Clap, ShakeHead, Facepalm, PointCamera, StandHype, SitRelaxed` (9 animasi PRD); float `TalkLevel` dan/atau blendshape mulut untuk lip flap; anchor kepala |
| Avatar penonton | `PlayerAvatarViewBase` | `AnimatorAvatarView` | trigger `Idle, Walk, Sit, Nervous, Celebrate, Sad`; float `Speed`; renderer jersey (warna di-set lewat `_BaseColor`); anchor nametag di atas kepala |
| Ruangan | `RoomView` (komponen biasa) | — | anchor: engsel pintu, titik luar/dalam pintu, 2 kursi + titik antara, posisi Coach, kartu (tunggal, 2 split, posisi hasil), 3 titik berdiri dekat Draft Board, 4 shot kamera; `DraftBoardView` dan `WallOfLegendView` dengan bidang permukaannya |
| Kartu (opsional) | `CardViewBase` | `CardView` | kosongkan untuk kartu bawaan |

Langkah:

1. Menu **Coach Xuphir → Buat Prefab Placeholder**. Hasilnya `Assets/CoachXuphir/Prefabs/Placeholder/`
   (Room, Coach, PlayerAvatar + material) dan `Assets/CoachXuphir/Resources/CoachXuphir/PrefabCatalog.asset`
   yang menunjuk ke prefab itu. Mulai saat ini GameRoot memakai prefab dari katalog.
2. Buat prefab model asli (rig Humanoid + Animator Controller), tambahkan `AnimatorCoachView` /
   `AnimatorAvatarView`, isi anchor di Inspector. Untuk ruangan, tambahkan `RoomView` ke prefab ruangan
   dan seret anchor (bisa menyalin anchor dari prefab Room placeholder).
3. Pilih `PrefabCatalog` dan ganti slot yang ingin diganti. Slot yang dikosongkan kembali ke placeholder kode.

Konvensi arah: kamera berada di sisi -Z ruangan; permukaan papan/dinding/kartu menghadap -Z lokal
(sumbu +Z menjauhi penonton). Coach menghadap kamera lewat rotasi `CoachSpot`. Material model asli memakai
URP/Lit biasa; lampu event mengatur warna directional light dan ambient, jadi ikut berubah.

Kamera saat ini adalah `CameraDirector` (5 shot: pintu, wide, close-up Coach, kartu, Wall of Legend) dengan
pose dari anchor RoomView. Bila ingin Cinemachine, ganti komponen itu saja; `TurnPresenter` hanya memanggil `Cut(shot)`.

## Pengujian

| Perintah (dari root repo) | Isi |
| --- | --- |
| `npm run unity:test` | test EditMode di `Assets/CoachXuphir/Tests/Editor` dijalankan dengan .NET (tanpa Unity) |
| `npm run unity:check` | kompilasi Core, Runtime, dan Editor melawan DLL Unity 6000.7.1f1 + uGUI dari source paket, warning = error; lalu `unity:test` |
| `npm run unity:headless -- --minutes 60` | klien display tanpa grafis (kode Core yang sama) tersambung ke server yang sedang jalan, misal `npm run sim:1h -- --realtime`; melaporkan panjang giliran dan `turn.done` |
| `npm run fixture:display` | buat ulang fixture pesan asli dari server untuk `ProtocolTests` |

Di Unity: **Window → General → Test Runner → EditMode → Run All** menjalankan test yang sama, ditambah
`Tests/Model`:
- prefab Coach: semua tulang, tekstur wajah, material URP, pose tiap state diukur dengan posisi tangan/kepala;
- avatar pemain (`PlayerModelTests`): katalog 10 avatar / 2 per role, semua tulang, wajah terload, material URP,
  pose (duduk, jalan, selebrasi, lesu, kaget), pool 10 instance / maks 2 aktif, userId sama → avatar sama,
  reset saat dikembalikan;
- ruangan (`ScoutRoomTests`): material URP + tekstur Point, skala 5 cm, posisi marker, jalur keluar = masuk terbalik,
  pintu 80° ke dalam, 5 shot + CinemachineCamera, lampu + Bloom, 9 plakat + mapping `teams.json`, 12 bingkai,
  sirene/disco nonaktif, dan **jalur masuk/keluar/selebrasi tidak menembus collider dinding/meja/kursi**
  (kotak tubuh 0,44 × 0,78 × 0,50 m per lapis, toleransi 3 cm);
- kartu & potret (`CardPortraitTests`): CardTierStyle tiap tier, prefab kartu di katalog, semua slot di 7 Front,
  isi kartu sama dengan data `card.reveal`, nama dipotong 14 huruf, kepala tiap avatar di dalam frame potret
  (tinggi ±60%, tengah atas), semua avatar menghasilkan potret tanpa error dengan pool RT tetap.
- audio (`SfxAudioTests`): semua id SfxLibrary punya klip kecuali `door_close`, tidak ada id duplikat, pitch/cooldown,
  `footstep_wood` 11 klip (pitch/volume acak, cooldown per avatar), acak tanpa klip sama berturut-turut (1000 percobaan,
  lewat `PickNext` dan lewat SfxPlayer), `door_close` kosong dilewati tanpa error, lama buka pintu = panjang klip,
  pan stereo, setelan import wav/mp3 + langkah kaki, demo tidak di Assets, mixer Master › Voice/SFX/Music dengan SFX −6 dB + 2 Duck Volume + 2 Send,
  pool 12 AudioSource 2D di grup SFX tanpa sumber baru, Play tanpa alokasi GC, cooldown dan placeholder dilewati;
- timeline reveal (`CardRevealTimelineTests`, juga di `unity:test`): waktu dasar 0/0.6/1.2/2.8/3.0/4.2/4.6,
  stat tiap 0,15 dtk, Legend slow-mo + riser, penskalaan menggeser animasi dan SFX sama rata, Dark System, fake-out.

PlayMode tanpa server (`CardRevealPlayTests`): setiap SFX reveal berbunyi ≤ 0,12 dtk dari waktu animasinya
(pro, legend, dark system, fake-out), kartu ke samping, pecah + POKE NIH, glow padam, slider volume masuk ke mixer.

PlayMode tanpa server (`ScoutRoomPlayTests`): pintu 0→80→0 + lampu lorong, Ngamuk/Happy Hour/Normal,
plakat menyala 2 detik, Wall of Legend tersimpan lalu dimuat lagi oleh ruangan baru.

PlayMode tanpa server (`FootstepDoorPlayTests`): Double Scout masuk (pintu ≥ 75% terbuka saat dilewati, `door_open`
saat sudut < 2°, langkah kedua avatar terdengar, sinkron ≤ 1 frame dari kaki menapak, sunyi saat duduk), keluar Lesu
(−4 dB), pintu tertutup lagi; pintu dipicu ulang di tengah klip tidak mengulang suara, `door_close` dilewati.

**Uji soak melawan simulasi** (PlayMode, `Tests/PlayMode/DisplaySoakTest.cs`; tanpa variabel lingkungan
test ini di-skip). Tutup editor project ini dulu (Unity tidak bisa membuka project yang sama dua kali):

```sh
PORT=7498 npm run sim:1h -- --realtime --minutes 13     # terminal 1
XUPHIR_SOAK_MINUTES=10 "C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe" -batchmode   -projectPath unity -runTests -testPlatform PlayMode -testResults soak.xml -gameServer http://127.0.0.1:7498
```

Lulus bila:
- jumlah giliran ≥ menit × 2 − 2, semua `turn.done` terkirim tanpa dipaksa, tidak ada reconnect;
- tidak ada error di Console; Coach bereaksi di setiap giliran;
- setiap giliran ada avatar masuk dan keluar, dan pilihan avatarnya tercatat;
- avatar aktif tidak pernah lebih dari 2;
- tidak ada frame avatar menembus dinding/meja/kursi (`RoomView.solids`);
- pintu tidak pernah dibiarkan terbuka > 6 detik tanpa ada yang lewat, dan tertutup di akhir;
- setiap bingkai Wall of Legend punya PNG tersimpan;
- render potret maks 3× per kartu per giliran dan RenderTexture potret tetap 4.
- SFX diputar tiap giliran, pool tetap 12 AudioSource, tidak ada suara yang "dicuri" (pool tidak pernah penuh), maks 10 bersamaan;
- langkah kaki berbunyi tiap giliran, 0 langkah saat duduk/diam, 0 tidak sinkron, telat ≤ 0,1 dtk dari kaki menapak;
- fps rata-rata ≥ 55 (target 60).

Tambahkan `XUPHIR_WALL_FOLDER=WallOfLegend-Soak` supaya legend simulasi tidak mengisi Wall of Legend asli.

Log `[soak]` mencatat reaksi per tier dan avatar per giliran.

## Belum diverifikasi / perlu dicek manusia

- Diverifikasi di salinan project dengan Unity 6000.7.1f1 batchmode: import glb + prefab Coach dan 10 avatar,
  122 test EditMode lulus, uji 10 menit PlayMode melawan simulasi lulus (18 giliran, 24 avatar masuk termasuk
  Double Scout, avatar aktif maks 2, 0 dipaksa/reconnect/warning, Coach bereaksi tiap giliran), lembar pose
  Coach dan pemain dirender dan dicek. Tampilan di editor interaktif tetap perlu dilihat manusia.
- Ruang Scouting diverifikasi di salinan project (batchmode): prefab dibangun dari glb, 134 test EditMode + 4 test
  PlayMode ruangan lulus, soak 10 menit lulus dengan kursi di depan meja (18 giliran, 24 avatar, 0 frame tembus benda,
  pintu dibuka 30× dan selalu tertutup lagi ≤ 0,2 dtk, legend dari run sebelumnya dimuat lagi + 1 baru, 60 fps), lembar shot dirender
  dan dicek. 60 fps di RTX 5070 dengan LIVE Studio belum diukur.
- Komposisi kamera dan ukuran elemen 3D (kartu, nametag, Draft Board) dihitung dari angka, belum dilihat
  di layar: kemungkinan perlu disetel di prefab Room (anchor shot) setelah dilihat.
- Uji 60 fps selama 2 jam di laptop RTX 5070 sambil LIVE Studio berjalan belum dilakukan.
- Ikon role di nametag adalah pola piksel original 12×12 dari kode (taring, perisai, busur, pedang, orb).
- Teks memakai uGUI Text bawaan (LegacyRuntime font), bukan TextMeshPro, supaya tidak butuh import TMP Essentials.
- Logo tim: `logo` di `teams.json` masih null, jadi plakat Draft Board hanya warna tim (quad logo tersembunyi).
