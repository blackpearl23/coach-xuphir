# Coach Xuphir — Klien Unity (Fase 2)

Klien tampilan 3D untuk Game Server. Semua logika game (antrian, kartu, draft, event, pilihan
kalimat) tetap di server; Unity hanya menampilkan perintah server lewat WebSocket dan membalas
`turn.done` di akhir setiap giliran.

Visual masih **placeholder**: Coach = kapsul biru, avatar penonton = kapsul abu-abu dengan nametag,
ruangan = kotak dengan pintu, kursi, meja, Draft Board, dan Wall of Legend. Strukturnya dibuat supaya
model 3D asli tinggal dipasang (lihat [Mengganti placeholder](#mengganti-placeholder-dengan-model-3d-asli)).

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
| `display.json` di folder exe (atau di `unity/` saat di editor) | `{"server": "http://127.0.0.1:7420", "showDebug": false, "nativeWindow": false, "sfxVolume": 0.5, "musicVolume": 0.35}` |

- `-native`: paksa jendela 1080×1920 walau lebih tinggi dari layar. Tanpa flag ini, jendela diperkecil
  dengan rasio 9:16 tetap bila layar laptop lebih pendek. Argumen Unity `-screen-width/-screen-height` tetap berlaku.
- **F1**: overlay debug (FPS, status koneksi, giliran, `turn.done`, antrean suara, audio termuat).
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
| 0–5,5 | `turn.start` | pintu terbuka, avatar (jersey warna role + nametag nama & foto) jalan masuk lalu duduk; kamera dari arah pintu → wide |
| 5,5–13,5 | `introAtMs` (jam lokal) | close-up Coach, gestur menunjuk kamera, bubble + suara `introLineId`; avatar gugup |
| 13,5–21 | `card.reveal` | shot kartu: kartu berputar 1,5 putaran, frame tier menyala, 6 stat terisi satu per satu, OVR terakhir; kalimat `statLineId` bila masih muat sebelum detik 21 |
| 21–30 | `turn.result` | shot wide: reaksi Coach sesuai tier, banner hasil draft, cap tim di kartu, Draft Board menyala (pesaing berkedip saat bidding war), avatar selebrasi/lesu; Legend → shot Wall of Legend |
| ≥30 | animasi **dan suara Coach** selesai | **`turn.done` dikirim**; Pro ke atas berjalan ke samping Draft Board, lainnya keluar lewat pintu sambil avatar berikutnya masuk |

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
- Lip flap dari amplitudo AudioSource. Musik latar (opsional) di-duck -8 dB saat Coach bicara:
  isi slot `music` di PrefabCatalog. Efek suara sintetis sebagai placeholder (`Sfx.Override` untuk klip asli).

## Layout layar (zona aman TikTok)

Angka ada di `Core/HudLayout.cs` (piksel 1080×1920, kiri atas), dites di `HudLayoutTests`.

| Zona | Isi | Kotak |
| --- | --- | --- |
| Atas 0–180 | kosong (UI TikTok) | — |
| Atas-tengah | SCOUT XUPHIR + chip event aktif (hitung mundur) + bar energi + status sesi | x 150–930, y 188–424 |
| Kanan atas | ANTRIAN + jumlah, 5 nama teratas dengan role dan tanda PRIORITY/LANGSUNG | x 742–1060, y 430–750 |
| Kiri atas | ucapan gift | x 20–620, y 438–512 |
| Kiri tengah | TOP 3 SESI (nama, role · tier, OVR) | x 20–390, y 640–932 |
| Tengah | Coach, kartu (3D); banner hasil draft; bubble dialog | banner y 940–1036, bubble y 1044–1240 |
| Bawah (y ≥ 1248) | kosong (komentar, tombol gift) — hanya status koneksi untuk operator | — |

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
│       │   ├── Card/CardView.cs       kartu 3D + UI: foto, nama, role, 6 stat, OVR, tier, BOOSTED, cap tim
│       │   ├── Hud/HudView.cs         overlay layar
│       │   ├── Audio/                 AudioLibrary (klip dari server), CoachVoice, Sfx
│       │   └── Media/ImageCache.cs    foto profil & logo tim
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
`Tests/Model` (prefab Coach: semua tulang, tekstur wajah, material URP, pose tiap state diukur dengan posisi tangan/kepala).

**Uji 5 menit melawan simulasi** (PlayMode, `Tests/PlayMode/DisplaySoakTest.cs`; tanpa variabel lingkungan
test ini di-skip). Tutup editor project ini dulu (Unity tidak bisa membuka project yang sama dua kali):

```sh
PORT=7498 npm run sim:1h -- --realtime --minutes 8      # terminal 1
XUPHIR_SOAK_MINUTES=5 "C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe" -batchmode   -projectPath unity -runTests -testPlatform PlayMode -testResults soak.xml -gameServer http://127.0.0.1:7498
```

Lulus bila: ≥ 8 giliran, semua `turn.done` terkirim tanpa dipaksa, tidak ada reconnect, tidak ada error/warning
di Console, dan Coach bereaksi di setiap giliran. Log `[soak]` mencatat reaksi per tier.

## Belum diverifikasi / perlu dicek manusia

- Diverifikasi di salinan project dengan Unity 6000.7.1f1 batchmode: import glb + prefab, 87 test EditMode
  lulus, uji 5 menit PlayMode melawan simulasi lulus (8 giliran, 0 error/warning, Coach bereaksi tiap giliran),
  lembar pose dirender dan dicek. Tampilan di editor interaktif tetap perlu dilihat manusia.
- Komposisi kamera dan ukuran elemen 3D (kartu, nametag, Draft Board) dihitung dari angka, belum dilihat
  di layar: kemungkinan perlu disetel di prefab Room (anchor shot) setelah dilihat.
- Uji 60 fps selama 2 jam di laptop RTX 5070 sambil LIVE Studio berjalan belum dilakukan.
- Ikon role masih singkatan teks (JG/ROAM/GOLD/EXP/MID); ikon original (taring, perisai, busur, pedang, orb) menyusul bersama aset.
- Teks memakai uGUI Text bawaan (LegacyRuntime font), bukan TextMeshPro, supaya tidak butuh import TMP Essentials.
- Logo tim: `logo` di `teams.json` masih null, jadi Draft Board memakai kotak warna + nama tim.
