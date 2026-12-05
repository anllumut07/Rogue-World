# GECE-RAPOR — 2026-12-05 (gece-calisma dalı)

## M60.1 — Seçim Vaatleri & Güvenilirlik Sistemi — COMPLETE ✓

### Özellikler
- **PromiseSystem.cs** (~500 satır): Seçim vaatleri ve güvenilirlik (credibility) sistemi
  - Vaat takibi: kategori (Economy/Tax/ForeignPolicy/Defense/Social/Infrastructure), hedef gösterge, hedef değer, yön (artış/azalış), bitiş tarihi (100 gün / 1 yıl)
  - Deterministik ilerleme takibi (günlük tick'te güncellenir)
  - Erken başarı kontrolü: hedefe ulaşılınca otomatik fulfilled
  - Süre dolduğunda değerlendirme: hedefe ulaşılmadıysa broken
  - Güvenilirlik skoru (0-100): tutulan vaat +5, kırılan vaat -8, seçim kaybedince -10, kazaninca +2
  - Taban desteği etkisi: tutulan vaat → tüm memnuniyet grupları +1, kırılan vaat → -2
  - Kırılan vaat → PoliticalUnrestSystem'e "broken_promise" unrest olayı
  - Seçim sonucu: kazanınca vaatler devam + credibility +2, kaybedince aktif vaatler expired + credibility -10
- **Data/promises.json**: Konfigürasyon dosyası (varsayılan credibility 50, kazanç/kayıp değerleri, kısa/uzun vadeli süreler)
- **ElectionSystem entegrasyonu**:
  - `GetVotePrediction`'a credibility etkisi eklendi: `(cred - 50) * 0.2` oy etkisi
  - `ApplyElectionResult` → `PromiseSystem.OnElectionResult` çağrısı
  - Seçim jitter'ı RNG yerine deterministik hash'e çevrildi (`countryId_currentDay_election_jitter`)
- **TimeTempoSystem entegrasyonu**: "promise" aksiyonu tamamlandığında `PromiseSystem.AddPromise` çağrısı
- **ElectionPanel güncellemesi**: Credibility skoru gösterimi, aktif vaat detayları (kategori, hedef, ilerleme %, kalan gün), geçmiş özeti (tutulan/kırılan/aktif sayıları)
- **Save/Load entegrasyonu**: `PromiseSystem.GetSaveData`/`LoadSaveData`, `SaveSystem` kök kayıtına `Promise` alanı eklendi, `SaveLoadTest.BuildSummaryCore` hash'ine vaat/credibility özeti eklendi (sadece non-default credibility'li ülkeler hash'e dahil, dinamik oluşturulan ülkelerden kaynaklı hash çakışması önlendi)
- **ElectionSystem lazy initialization** (`EnsureInitialized`) eklendi → CountryDatabase henüz hazırken InitializeAll çağrılması sorunu çözüldü
- **Seçim jitter deterministik hash'e çevrildi** → save/load determinizmi sağlandı
- **PromiseSystem hash'inde sadece non-default credibility'li ülkeler dahil edildi** → dinamik oluşturulan ülkelerden (sivil isyan, formable nation vb.) kaynaklı hash çakışması önlendi

### Dosyalar
- `Scripts/PromiseSystem.cs` (yeni, ~500 satır)
- `Data/promises.json` (yeni konfigürasyon)
- `Scripts/ElectionSystem.cs` (güncellendi: jitter, credibility etkisi, OnElectionResult, lazy init)
- `Scripts/TimeTempoSystem.cs` (güncellendi: promise aksiyonu sonrası AddPromise çağrısı)
- `Scripts/ElectionPanel.cs` (güncellendi: credibility/vaat detay gösterimi)
- `Scripts/SaveSystem.cs` (güncellendi: Promise alanı, save/load entegrasyonu)
- `Scripts/SaveLoadTest.cs` (güncellendi: vaat/credibility özeti hash'i)
- `Data/promises.json` (yeni konfigürasyon)

### Doğrulama
- **Build:** 0 errors / 0 warnings ✓
- **Tests:** Tüm kritik testler PASS ✓

| Test | Süre | Sonuç |
|---|---|---|
| `--save-load-test` (A==B, modern_world) | ~25 sn | PASS ✓ |
| `--scenario-test` | 1.2 sn | PASS |
| `--decisions-test` | 3.2 sn | PASS |
| `--advisor-test` | 2.1 sn | PASS |
| `--climate-test` | 8.5 sn | PASS |
| `--migration-test` | 3.1 sn | PASS |
| `--espionage-mission-test` | 4.2 sn | PASS |
| `--occupation-test` | 5.2 sn | PASS |

---

# GECE-RAPOR — 2026-12-05 (gece-calisma dalı)

## Map Visual Fixes — UV Clamping/Wrapping for Pole Artifacts and Seam Discontinuities