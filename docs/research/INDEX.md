# Research Index — RogueWorld vs Popular Strategy Games

| # | Kategori | Dosya | Durum | Özet |
|---|----------|-------|-------|------|
| 01 | **Harita** | `01_harita.md` | ✅ **Tamamlandı + Doğrulandı** | Projeksiyon, çözünürlük, province/heightmap boyutları, yükseklik ölçeği, UV mapping, shader uniform uyuşmazlıkları, mesh 3× yükseklik sorunu, tıklama tespiti, LOD eksikliği. **P0-1: YANLIŞ ALARM (runtime override çalışıyor)**, **P0-2: DOĞRULANDI — görsel test 6/6 PASS (kutup artefaktı YOK, sınırlar yerinde, hover doğru)**, Province ID: **DOĞRULANDI** |
| 02 | **İnşaat ve Altyapı** | `02_insaat_altyapi.md` | ✅ **Tamamlandı** | Bina slotları (HoI4 12+6, CK3 1–4, Vic3 ürün başına), inşaat kuyruğu (HoI4 15 fabrika/çizgi, Vic3 Construction Sector), fabrika türleri (3+1), kaynak zinciri (6 ham vs 50+ mal), altyapı/supply/market access, il devri ekonomisi (M47.2 Weight kal-artık). **P0: Altyapı binası etkisiz (TODO M7), il slot limiti yok**, P1: Market Access/Upgrade/Development eksik, P2: Synthetic/Nuclear, Vic3 Construction Sector |
| 03 | **Ekonomi ve Ticaret** | `03_ekonomi_ticaret.md` | ✅ **Tamamlandı** | Kaynak modeli (6 stratejik vs 50+ mal), ticaret yolları (konvoy+SeaZone vs Market Access), fiyat mekanizması (dinamik ithalat fiyatı vs world market price), bütçe (YOK vs Vic3 Government Budget), enflasyon (veri alanı var ama inaktif vs Price Level). **P1: Bütçe sistemi yok, enflasyon inaktif, world market price yok, vergi/borç yok**, P2: Market Access, Trade Agreement, Bond, Konvoy detaylandırma |
| 04 | Askeri | `04_askeri.md` | ⏳ Bekliyor | — |
| 05 | Savaş | `05_savas.md` | ⏳ Bekliyor | — |
| 06 | Diplomasi ve İç Politika | `06_diplomasi_ic_politika.md` | ⏳ Bekliyor | — |
| 07 | Zaman ve AI | `07_zaman_ai.md` | ⏳ Bekliyor | — |
| 08 | Arayüz ve Oyuncu Deneyimi | `08_arayuz_ux.md` | ⏳ Bekliyor | — |

## Genel Notlar
- Her kategori ayrı dosya; `docs/research/NN_kategori.md` formatında.
- Format: Oyun başına somut sayılar/formüller → RogueWorld karşılığı (kod dosyası+satır) → Fark tablosu → Düzeltme önerileri (P0/P1/P2, efor, risk).
- Kaynağın URL'si her iddiada yazılı; bulunamayan "kaynak bulunamadı" olarak işaretli.
- Düzeltmeler uygulanmaz; sadece raporlanır. Onay verildiğinde feature/* dalında küçük adımlarla uygulanır.
- Her adımda: `dotnet build` (0/0), `--save-load-test --scenario=modern_world` (A==B), `--balance-test` (PASS), Godot editörde screenshot + export/gl_compatibility doğrulaması.

## Son Güncelleme
**2026-12-09** — Kategori 01 (Harita) tamamlandı ve doğrulandı (P0-2 görsel test 6/6 PASS). `HANDOFF.md` güncellendi.
**2026-12-09** — Border SDF shader (`feature/border-sdf`) + Dev screenshot hook (`feature/dev-screenshot`) eklendi ve doğrulandı. 6 lokasyon × 3 zoom = 18 test PASS. Soak test v1.0 vs border-sdf: performans/bellek farkı yok. Export gl_compatibility: shader hatası YOK.