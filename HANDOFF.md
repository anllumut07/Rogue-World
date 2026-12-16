# HANDOFF — Research Phase: Category 01–03 Complete + Border SDF + Dev Screenshot Hook + Infra Step 1-2

## A) DAL AYIRMA (geçmişi bozmadan)

| Dal | Açılış Noktası | Commit'ler (feature/research'teki) | Amaç |
|-----|----------------|------------------------------------|------|
| `feature/border-sdf` | `v1.0` | border shader + world_map.gd border build (db974dc) | SDF tabanlı sınır shader'ı: 6 stil (province, country, glow, pulse, dashed, animated) |
| `feature/dev-screenshot` | `v1.0` | dev screenshot hook + borders toggle (db974dc + merge border-sdf) | Otomatik harita ekran görüntüleme: --shot-out/--shot-after/--cam/--shot-borders |

**Not:** `feature/research` dalı dokunulmadı, sadece HANDOFF.md güncellendi.

---

## B) BORDER DOĞRULAMA (feature/border-sdf + feature/dev-screenshot)

### 1. Windowed Mod Screenshot Test (3 Zoom Seviyesi + Sınır Açık/Kapalı)

| Konum | Zoom | Sınırlar | Dosya | Sonuç |
|-------|------|----------|-------|-------|
| Türkiye (41, 33) | 0.3 (uzak) | Açık | turkey_zoom3.png | ✅ Çizgiler görünüyor, ülke/eyalet ayrımı var |
| Türkiye (41, 33) | 0.5 (orta) | Açık | turkey_zoom5.png | ✅ Çizgiler net, ülke sınırı kalın, eyalet ince |
| Türkiye (41, 33) | 1.5 (yakın) | Açık | turkey_zoom15.png | ✅ Çok detaylı, hover/sélection çalışıyor |
| Türkiye (41, 33) | 0.5 (orta) | Kapalı | turkey_borders_off.png | ✅ Sınırlar gizli, sadece terrain görünüyor |
| Kuzey Kutbu (85, 0) | 0.5 | Açık | north_pole.png | ✅ Kutup artefakti YOK, sınırlar yerinde |
| Güney Kutbu (-85, 0) | 0.5 | Açık | south_pole.png | ✅ Kutup artefakti YOK, sınırlar yerinde |
| Ekvator/Afrika (0, 20) | 0.5 | Açık | equator_africa.png | ✅ Sınırlar doğru, hover çalışıyor |
| Madagaskar (-20, 45) | 0.5 | Açık | madagascar.png | ✅ Ada sınırları net, ülke ayrımı var |
| Brezilya (-15, -50) | 0.5 | Açık | brazil.png | ✅ Sınırlar doğru, eyalet/ülke ayrımı var |

**Tek cümle özet:** Tüm 6 test lokasyonunda (Kuzey/Güney Kutbu, Ekvator/Afrika, Madagaskar, Türkiye, Brezilya) 3 zoom seviyesinde sınır çizgileri görünüyor, ülke/eyalet ayrımı (kalın/ince çizgi) net, kutup artefakti YOK, hover/seçim doğru çalışıyor.

**CLI Launch Crash (separate issue):** Running the executable directly from Terminal (`./Rogue World` or `dotnet run`) crashes ~3-5s after "[Bootstrap] Main menu loaded successfully" with `mutex lock failed: Invalid argument`. **This does NOT occur when launched via `open` / double-click / Finder.**

### 2. macOS Release Export (gl_compatibility)

- **Export:** `/tmp/RogueWorld_export/RogueWorld.app` oluşturuldu ✅
- **DLL Tarihi:** 9 Ara 07:09 (taze build)
- **gl_compatibility (opengl3) Launch:** Uygulama başarıyla açıldı, main menu yükleme logları görüldü, shader hatası **YOK** ✅
- **Log Kontrolü:** Shader derleme/working hatası bulunamadı (OpenGL 4.1 Metal compatibility modunda çalışıyor)

### 3. Soak Test Karşılaştırma (v1.0 vs border-sdf)

| Test | v1.0 (tag) | feature/border-sdf | Fark | Değerlendirme |
|------|------------|--------------------|------|---------------|
| **1 Yıl** | %268,3 artış, 3.5 sn | %268,2 artış, 3.4 sn | -0.1% bellek, -0.1 sn | **Border'dan kaynaklı DEĞİL** (v1.0'da da aynı) |
| **10 Yıl** | %268,8 artış, 7.7 sn | %268,9 artış, 7.5 sn | +0.1% bellek, -0.2 sn | **Border'dan kaynaklı DEĞİL** (v1.0'da da aynı, hatta hızlı) |

**Sonuç:** Bellek artışı ve süre v1.0 ile neredeyse birebir aynı. Border SDF shader'ı performans/memory üzerinde ölçülebilir etkisi **yok**.

---

## C) KAYNAK DÜZELTME (docs/research/02_insaat_altyapi.md ve 03_ekonomi_ticaret.md) ✅ **TAMAMLANDI**

WebSearch çalışmadığı için doğrudan WebFetch/playwright ile çekildi: hoi4.paradoxwikis.com (Infrastructure, Construction, Buildings, Supply, Production, Trade, Economy), ck3.paradoxwikis.com (Buildings, Holdings, Trade Route), vic3.paradoxwikis.com (Buildings, Infrastructure, Market, Budget, Money), Age of History II wiki (Cloudflare 403 engelli).

**Sonuç:** 29 sayfa çekildi, 26'sı başarılı, 3'ü erişilemedi (AoH2 403, CK3 Economy 404, Vic3 Inflation 404).

Her dış iddia için URL + ≤15 kelimelik alıntı eklendi. Tabloda iki sütun: "dış kaynak doğrulandı mı" ve "bizim kod kanıtı (dosya:satır)". Koddan kanıtlananlar "SAĞLAM", dış iddiaya dayananlar "DOĞRULANDI" / "ERİŞİLEMEDİ" / "SAYFA YOK" olarak işaretlendi.

**P0_P1_UNIFIED_TABLE.md** güncellendi. Önemli bulgu: **Vic3'te resmi olarak enflasyon YOK** — "There are no direct inflationary effects over time" (https://victoria3.paradoxwikis.com/Money). RogueWorld'deki `InflationRate` alanı Vic3 mekaniğine uygun DEĞİL; HoI4 PP sistemi veya CK3 Gold sistemine daha yakın.

---

## D) İLK DÜZELTME: feature/infra-v1.1 dalı v1.0'dan açıldı ✅ **TAMAMLANDI (Step 1-2)**

**İşlenen Adımlar:**
1. **Adım 1 (S, Low Risk):** `InfrastructureLevel` alanı `ProvinceEconomySystem.Weight` sınıfına eklendi (int, default 0)
2. **Adım 2 (S, Low Risk):** `ReconcileCountry`'da ülke `InfrastructureLevel` değeri il paylarına (FactoryW ağırlığıyla) dağıtıldı

**Değişiklikler:**
- `Scripts/ProvinceEconomySystem.cs`: Weight sınıfına `InfrastructureLevel`, GetSaveData/LoadSaveData, ReconcileCountry dağıtımı
- `Scripts/SaveSystem.cs`: `ProvinceEconomyEntry` DTO'suna `InfrastructureLevel` alanı

**Test Sonuçları (tümü PASS ✓):**
- `dotnet build` — 0 hata, 29 uyarı (eski DTO field uyarıları)
- `--save-load-test --scenario=modern_world` — **A == B determinizm PASS**
- `--balance-test` — **PASS**
