# Coach Xuphir — Live Scout MLBB

Game interaktif TikTok LIVE. Repo ini berisi:

- **Fase 1 — Inti tanpa visual**: Game Server, generator kartu, antrian dan gift, keyword, konfigurasi,
  simulator, dan Operator Panel.
- **Fase 2 — Unity dengan placeholder** di [`unity/`](unity/README.md): klien display 1080×1920 yang
  menampilkan giliran dari server dan membalas `turn.done`.

- **Event Bridge TikTok** di [`packages/bridge`](#event-bridge-tiktok-live): menyambungkan LIVE TikTok ke Game
  Server lewat `tiktok-live-connector`.

Spesifikasi: [PRD](PRD%20Coach%20Xuphir%20—%20Live%20Scout%20MLBB/PRD%20Coach%20Xuphir%20—%20Live%20Scout%20MLBB.md).

## Menjalankan

Butuh Node.js 24.

```sh
npm install
npm run build:panel     # build Operator Panel (disajikan server di http://localhost:7420)
npm run dev             # Game Server (tsx watch)
```

Saat mengembangkan panel: `npm run dev` di satu terminal dan `npm run dev:panel` di terminal lain
(http://localhost:5173, proxy ke server). Panel juga bisa dibuka dari HP di jaringan yang sama; alamat LAN
dicetak saat server mulai.

| Perintah | Fungsi |
| --- | --- |
| `npm test` | semua test (vitest): server + bridge |
| `npm run typecheck` | cek tipe server + panel + bridge |
| `npm run bridge -- --user <username>` | Event Bridge: LIVE TikTok → Game Server (lihat bawah) |
| `npm run sim:1h` | simulasi sesi 1 jam dengan jam virtual (beberapa detik) |
| `npm run sim:1h -- --realtime` | sesi 1 jam sungguhan + server, DB `data/sim.db` (panel/Unity bisa tersambung); **jangan bersamaan dengan `npm run dev`** (port 7420 bentrok → `[GAGAL START]`), atau pakai `PORT=7421` |
| `npm run unity:check` | kompilasi kode Unity melawan DLL Unity + test EditMode (tanpa editor, butuh .NET 8) |
| `npm run unity:test` | test EditMode Unity saja |
| `npm run unity:headless -- --minutes 60` | klien display tanpa grafis terhadap server yang sedang jalan |
| `npm run fixture:display` | buat ulang fixture pesan server untuk test Unity |
| `npx tsx packages/server/scripts/distribution.ts [n] [giftBoost] [eventBoost]` | tabel distribusi tier |

## Struktur

```
config/                 semua angka dan teks yang bisa diatur (tanpa ubah kode)
  config.yaml           durasi giliran, tier, bobot OVR, event, toggle
  teams.json            9 tim fiktif: nama, warna, rival, bobot draft, tier minimal tim incaran
  gifts.json            ambang koin gift kecil/besar, tabel boost, ukuran efek
  keywords.json         keyword dan alias role
  lines.json            bank kalimat Coach
  badwords.txt          filter nama tampilan
packages/shared         tipe + protokol WebSocket (server, panel, nanti Unity/bridge)
packages/server         Game Server (Node.js + TypeScript)
  src/card              generator kartu
  src/draft             hasil draft, tim incaran, bidding war, Draft Day
  src/keywords          parser keyword
  src/queue             antrian 3 lapis
  src/dialog            pemilihan kalimat
  src/moderation        ban + filter kata
  src/db                SQLite: sessions, legends, event_log, bans
  src/net               REST + WebSocket
  src/sim               simulator
  src/game.ts           orkestrator: sesi, giliran, gift, energi, event
  test/                 test kriteria penerimaan
packages/panel          Operator Panel (React + Vite)
packages/bridge         Event Bridge TikTok LIVE (tiktok-live-connector → /ws/bridge)
  src/map.ts            event TikTok → InboundEvent (chat, gift, like, follow, penonton)
  src/link.ts           sambungan ke Game Server: sambung ulang otomatis, antrean saat putus
data/                   coach.db (SQLite)
```

## Event Bridge TikTok LIVE

```sh
npm run dev                                  # terminal 1: Game Server
npm run bridge -- --user <username_tiktok>   # terminal 2: akun yang sedang LIVE (boleh pakai @ atau URL LIVE)
```

Di Operator Panel klik **Mulai sesi**; monitor menampilkan `tiktok: connected` begitu bridge tersambung ke LIVE.

- Chat → `chat` (keyword role seperti biasa), gift → `gift` dengan koin = harga gift × jumlah. Gift combo
  (mis. Rose ×5) dihitung sekali saat combo selesai, tidak dobel. Like → `like`, follow → `follow`,
  jumlah penonton → `viewers`. Chat lama sebelum bridge tersambung tidak diteruskan.
- Akun belum LIVE: dicoba lagi tiap 30 dtk. TikTok putus atau LIVE selesai: tersambung lagi otomatis.
  Game Server mati: event ditahan (maks 500) dan dikirim begitu server hidup lagi.
- `--dry-run` hanya menampilkan event (tanpa server), `-v` menampilkan setiap event, `--server` untuk
  Game Server di komputer lain (mis. `--server 192.168.1.5:7420`).
- `tiktok-live-connector` tidak resmi: membaca data webcast TikTok lewat jalur yang tidak didokumentasikan,
  jadi bisa berhenti bekerja bila TikTok berubah (perbarui paketnya). Ia memakai sign server Euler Stream;
  bila muncul batas permintaan, isi `EULER_API_KEY` (atau `--api-key`). Jangan commit API key.
- `gift.giftBoostEnabled` tetap `false` sampai aturan LIVE TikTok dicek.

## Endpoint

| Endpoint | Untuk |
| --- | --- |
| `ws://<host>:7420/ws/display` | Unity. Menerima `ServerToDisplay`, membalas `{"type":"turn.done","turnId":n}` |
| `ws://<host>:7420/ws/bridge` | Event Bridge. Kirim `InboundEvent` (chat/gift/like/follow/viewers) dan `{ kind: 'status', connected }` |
| `ws://<host>:7420/ws/operator` | Operator Panel (snapshot state) |
| `http://<host>:7420/api/display/bootstrap` | Unity saat tersambung: tim, tier, role, stat, label event, timeline, daftar kalimat + file audio |
| `http://<host>:7420/media/...` | file di folder `assets/` (audio kalimat Coach), dilindungi dari path traversal |
| `http://<host>:7420/api/...` | perintah panel; lihat `packages/server/src/net/server.ts` |

Semua tipe pesan ada di `packages/shared/src/index.ts`. Tambahan dari tabel PRD: `turn.skip` (operator
men-skip giliran), `session.start`/`session.end`, dan pesan giliran berisi array `players`/`cards`/`results`
supaya Double Scout (2 penonton per giliran) memakai pesan yang sama.

## Timeline giliran (server)

`turn.start` (0 dtk) → `card.reveal` (13,5 dtk) → `turn.result` (21 dtk) → di detik 30 server menunggu
`turn.done` dari Unity, maksimal 45 dtk sejak `turn.start`. Tanpa klien display yang tersambung, server
menutup giliran sendiri di detik 30. Unity mengirim `turn.done` setelah detik 30, setelah animasi selesai, dan
setelah Coach selesai membicarakan pemain itu (detail di [unity/README.md](unity/README.md#timeline-giliran-30-detik)).
Semua titik (termasuk timeout) ikut diskalakan bila durasi giliran diubah dari panel. Angkanya di
`config/config.yaml` (`turn`); `introAtMs` hanya dipakai Unity.

## Keputusan desain yang menyimpang atau menambah PRD

- **Giliran 30 detik, bukan 20.** Kalimat Coach terpanjang (intro dan komentar tim 7,5 dtk) tidak muat di
  timeline 20 dtk, sehingga avatar berikutnya masuk saat Coach masih bicara. Timeline: masuk 0–5,5, komentar
  5,5–13,5, reveal 13,5–21, hasil 21–30; timeout `turn.done` 45 dtk. Test logika tetap memakai angka PRD awal
  (`TEST_TURN` di `packages/server/test/helpers.ts`); timeline `config.yaml` dites terpisah, termasuk bahwa
  kalimat terpanjang tiap kategori muat di jendelanya.
- **Jitter dipantulkan, bukan di-clamp.** `base + jitter` dipantulkan di 0 dan 1 sebelum boost ditambahkan.
  Clamp membuat ujung distribusi bias (Legend ±3,4%); pantulan menjaga distribusi tepat sesuai tabel.
- **Tier minimal tim incaran** diturunkan dari kolom "Suka ambil" dan disimpan di `teams.json`
  (`minTierForTarget`): EPOS Pro, PPQ Rising Star, ONIK Legend, NAPI Rising Star, BEGITRON Rising Star,
  DEWI MPL Ready, GIKPAM Prospect, ALTERBOGE Rising Star, LIKUID Prospect.
- **Kategori `intro.scout`** di lines.json dipakai untuk permintaan `all`/`scout` (jatuh ke `intro.<role>` bila kosong).
- **Cooldown kalimat**: kalau semua kalimat di satu kategori masih cooldown, dipilih yang paling lama tidak diputar.
- **Skip sebelum hasil keluar** mengembalikan slot role penonton itu.
- **Gift tanpa slot role tersisa** hanya memicu efek dan ucapan terima kasih.

Peringatan konfigurasi (misal bank kalimat kurang dari jumlah minimal PRD) dicetak saat server mulai dan
ditampilkan di panel.
