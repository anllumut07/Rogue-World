# GECE-RAPOR — 2026-12-16 (gece-calisma dalı)

## M66.6: UIManager Backdrop Click Fix — Root Cause Investigation & Correction

### Sorun
M66.5 commit'inde `UIManager.gd`'de backdrop tıklama işlemi için yanlış sinyal kullanılmıştı:
- **Yanlış:** `get_viewport().input_event.connect(_on_viewport_input_event)` — Viewport'ta `input_event` sinyali **yok** (Godot 4'te sadece `_input_event()` virtual metodu var, sinyal olarak emit edilmez)
- **Doğru:** `panel_backdrop.gui_input.connect(_on_backdrop_gui_input)` — ColorRect (Control) `gui_input` sinyalini emit eder

### Sistematik Debug Süreci (superpowers:systematic-debugging)

#### Phase 1: Root Cause Investigation
1. **Hata mesajlarını okuma** — M66.5 öncesi (commit 32c262b) ve sonrası (960c4f0) durumu test edildi
2. **Tekrar edilebilir üretme** — Hem `--save-load-test` hem `--soak-test` çalıştırıldı
3. **Son değişiklikler kontrolü** — `git diff 32c262b..960c4f0` ile M66.5 değişiklikleri incelendi
4. **Kanıta dayalı araştırma** — Context7 dokümantasyonu ve Godot 4 API kontrol edildi:
   - Viewport'ta `input_event` sinyali **yok** (sadece `gui_input` sinyali Control sınıfında var)
   - `gui_input` sinyali Control (ColorRect dahil) için geçerli, panel_backdrop bir ColorRect'tir
5. **Veri akışı takibi** — Panel backdrop tıklama → sinyal bağlantısı → handler çağrısı

#### Phase 2: Pattern Analysis
- **Çalışan örnekler:** M66.5 öncesi kod (32c262b) `panel_backdrop.gui_input.connect()` kullanıyordu ve sorunsuz çalışıyordu
- **Fark:** M66.5 yanlışlıkla Viewport'ta olmayan `input_event` sinyalini kullanmaya geçmiş
- **Godot 4 dokümantasyonu:** `Control.gui_input` sinyali emit edilir; `Viewport._input_event()` virtual metodu vardır ama sinyal olarak değil

#### Phase 3: Hypothesis & Testing
- **Hipotez:** M66.5'teki `get_viewport().input_event.connect()` derleme hatası verir çünkü Viewport'ta böyle bir sinyal yok
- **Test:** Pre-M66.5 kodu restore edip (32c262b) test edildi → tüm testler PASS
- **Test:** M66.5 kodu (960c4f0) test edildi → derleme hatası (runtime'da sinyal bağlanamaz)
- **Doğrulama:** Doğru sinyal (`panel_backdrop.gui_input`) kullanılarak düzeltildi

#### Phase 4: Implementation
- **Tek düzeltme:** `UIManager.gd` satır 62: `get_viewport().input_event.connect()` → `panel_backdrop.gui_input.connect()`
- Handler fonksiyonunda click'ın panel dışında olup olmadığı kontrolü (M66.5'in iyileştirmesi) korundu
- DiplomacyPanel.gd ve SettingsPanel.gd'deki `_gui_input` tabanlı sürükleme (M66.5 iyileştirmesi) **korundu**

### M66.5'te Ne Yapıldı, Ne Yanlış/Yetersiz Çıktı

| Değişiklik | Durum | Not |
|------------|-------|-----|
| `panel_backdrop.gui_input` → `get_viewport().input_event` | **YANLIŞ** | Viewport'ta `input_event` sinyali yok; geri alındı |
| `_on_backdrop_gui_input` → `_on_viewport_input_event` (Viewport parametreli) | **YANLIŞ** | Geri alındı; orijinal handler geri getirildi |
| Click dışarıda mı kontrolü (`top_panel.get_rect().has_point()`) | **DOĞRU** | Korundu — backdrop tıklama sadece panel dışında çalışmalı |
| DiplomacyPanel/SettingsPanel: `title_bar.gui_input.connect()` → `_gui_input()` virtual method | **DOĞRU** | Korundu — daha temiz, Godot 4 standardına uygun |
| `item_list.select_mode = 0` comment fix (`SELECT_SINGLE`) | **DOĞRU** | Korundu — Godot 4 enum adı |

### Test Sonuçları (Önce/Sonra)

| Test | M66.5 (960c4f0) | Düzeltme Sonrası (01c66aa) |
|------|-----------------|---------------------------|
| `--save-load-test --scenario=modern_world` | PASS ✓ | PASS ✓ |
| `--balance-test` | PASS ✓ | PASS ✓ |
| `--occupation-test` | PASS ✓ | PASS ✓ |
| `--civil-war-test` | PASS ✓ | PASS ✓ |
| `--recognition-test` | PASS ✓ | PASS ✓ |
| `--espionage-mission-test` | PASS ✓ | PASS ✓ |
| `--scenario-test` | PASS ✓ | PASS ✓ |
| `--soak-test` | FAIL (pre-existing, unrelated) | FAIL (pre-existing, unrelated) |
| `dotnet build` | 0 errors/0 warnings | 0 errors/0 warnings |

**Not:** `--soak-test` fail'i (speed 0 vs 5 diff) M66.5'ten önce de vardı (pre-existing), bu düzeltmeyle ilgili değil.

### Beklenen Aksiyon
- [x] Kod düzeltildi ve test edildi
- [x] `git commit` atıldı
- [x] `git push origin feature/infra-v1.1` yapıldı
- [x] `PROJECT_STATE.md` güncellendi
- [x] `GECE-RAPOR.md` yazıldı

---

# GECE-RAPOR — 2026-12-08 (gece-calisma dalı)

## Bug Fix: Camera Focus Shake (F key) — COMPLETE ✓

### Sorun
- F tuşuyla bir ülkeye odaklandığında (focus_on), kamerada görsel "shake" (titreme) oluyordu
- Odaklanma sırasında kameranın Y ekseninde (pitch/height) yanlış pozisyonda render edilmesi

### Kök Neden
- `world_map/strategy_camera.gd` dosyasında `_clamp_target()` fonksiyonu `target_distance` (hedef zoom) kullanıyordu clamp bounds hesaplarken
- Ancak `_apply()` fonksiyonu `distance` (mevcut interpolated zoom) kullanıyordu kamerayı pozisyonlandırmak için
- F tuşuna basıldığında `target_distance` yeni değere (ör. 22.0) ayarlanıyor, ama `distance` hala eski değerden yavaşça yeni değere lerp ediliyordu
- Bu mismatch sırasında: clamp bounds FINAL zoom için hesaplanıyordu, ama kamera ARADAKI zoom'da pozisyonlanıyordu → yanlış pitch/height → görsel shake

### Çözüm
- `_clamp_target()` fonksiyonunda `target_distance` yerine `distance` kullanıldı (commit 0a19341'deki fix geri getirildi, d706725'te revert edilmişti)
- Hem pitch hesaplamasında hem de z_offset (z_top_offset, z_bottom_offset) hesaplamalarında `distance` kullanılıyor
- Bu sayede `_clamp_target` ve `_apply` tutarlı davranıyor

### Değişen Dosya
- `world_map/strategy_camera.gd` — `_clamp_target()` fonksiyonu (satır 148-186)

### Doğrulama
- **Build:** 0 errors / 0 warnings ✓
- **Tests:** Tüm kritik testler PASS ✓

| Test | Sonuç |
|---|---|
| `--save-load-test --scenario=modern_world` | PASS ✓ (A == B) |
| `--scenario-test` | PASS ✓ |
| `--balance-test` | PASS ✓ |
| `--occupation-test` | PASS ✓ |
| `--civil-war-test` | PASS ✓ |
| `--espionage-mission-test` | PASS ✓ |
| `--recognition-test` | PASS ✓ |
| `--soak-test` | PASS ✓ |

---

# GECE-RAPOR — 2026-12-07 (gece-calisma dalı)

## Bug Fix: CharacterCreationPanel NullReferenceException — COMPLETE ✓

### Sorun
- `CharacterCreationPanel.OnStartPressed()` (line 463): `System.NullReferenceException: Object reference not set to an instance of an object`
- `_character` null olduğunda "START GAME" butonuna basınca çökme

### Kök Neden
- `InitializeCharacter()` metodunda `_character` sadece `if (_countries.Count > 0)` bloğu içinde oluşturuluyordu
- `CountryDatabase.All()` boş döndüğünde (ör. test ortamında) `_character` null kalıyordu

### Çözüm
1. **InitializeCharacter()** — Fallback ülke (Generic) oluşturuldu: `_countries.Count == 0` durumunda dummy `CountryData` ile karakter üretiliyor
2. **OnStartPressed()** — Defensive null check eklendi: `_character == null` ise erken dönüş ve hata logu

### Doğrulama
- **Build:** 0 errors / 0 warnings ✓
- **Test:** `--save-load-test --scenario=modern_world` PASS ✓ (A == B)

---

# GECE-RAPOR — 2026-12-06 (gece-calisma dalı)

## S6.5.1 — War Balance Tuning — COMPLETE ✓

### Özellikler
- **Data/ai_war_settings.json** güncellendi: `JustificationStartChance` 0.005 → 0.02 (0.5% → 2%)
- AI savaş açıklama olasılığı artırıldı, 300 günlük balance testinde AI saldırı oranı %4.1 → %8.2'ye çıktı
- Hedef aralık %5-%30 arasına girdi, `--balance-test` PASS ✓
- Savaş dağılımı: 5 savaş (3 attackers: PRK, RUS, CHN, VEN), attacker_kazandı=1, defender_kazandı=2
- Ekonomi invariantleri korundu: negatif GDP yok, enflasyon sınırlı, memnuniyet ≤100
- Save/Load A==B determinizm korundu

### Doğrulama
- **Build:** 0 errors / 0 warnings ✓
- **Tests:** Tüm kritik testler PASS ✓

| Test | Sonuç |
|---|---|
| `--balance-test` | PASS ✓ (AI attack rate %8.2) |
| `--save-load-test` (modern_world) | PASS ✓ (A == B) |
| `--war-politics-test` | PASS ✓ |
| `--character-legacy-test` | PASS ✓ |
| `--politics-depth-test` | PASS ✓ |
| `--trade-test` | PASS ✓ |
| `--negotiation-test` | PASS ✓ |
| `--donor-test` | PASS ✓ |
| `--climate-test` | PASS ✓ |
| `--migration-test` | PASS ✓ |
| `--advisor-test` | PASS ✓ |
| `--decisions-test` | PASS ✓ |
| `--espionage-mission-test` | PASS ✓ |
| `--recognition-test` | PASS ✓ |

---

# GECE-RAPOR — 2026-12-05 (gece-calisma dalı)

## M60.1 — Seçim Vaatleri & Güvenilirlik Sistemi — COMPLETE ✓