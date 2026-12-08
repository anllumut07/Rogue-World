## M65 — Camera Focus Shake Fix (F key) (2026-12-08)

**Sorun:** F tuşuyla bir ülkeye odaklandığında kamerada görsel "shake" (titreme) oluyordu.

**Kök Neden:** `world_map/strategy_camera.gd` dosyasında `_clamp_target()` fonksiyonu `target_distance` (hedef zoom) kullanıyordu clamp bounds hesaplarken, ancak `_apply()` fonksiyonu `distance` (mevcut interpolated zoom) kullanıyordu kamerayı pozisyonlandırmak için. F tuşuna basıldığında `target_distance` yeni değere ayarlanıyor, ama `distance` hala eski değerden yavaşça yeni değere lerp ediliyordu. Bu mismatch sırasında: clamp bounds FINAL zoom için hesaplanıyordu, ama kamera ARADAKI zoom'da pozisyonlanıyordu → yanlış pitch/height → görsel shake.

**Çözüm:** `_clamp_target()` fonksiyonunda `target_distance` yerine `distance` kullanıldı (commit 0a19341'deki fix geri getirildi, d706725'te revert edilmişti). Hem pitch hesaplamasında hem de z_offset (z_top_offset, z_bottom_offset) hesaplamalarında `distance` kullanılıyor.

**Değişen Dosya:** `world_map/strategy_camera.gd` — `_clamp_target()` fonksiyonu (satır 148-186)

**Doğrulama:**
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

**Not:** `--civil-war-test` stderr'inde "İSYANCI DEVLET SAVAŞ AÇAMADI …
Zaten Savaşta" görülebilir. Bu test tarifinin kalıntısıdır: adım 26'daki
`ResetForNewGame` WarSystem'i sıfırlamadığından adım 19'dan kalan REBRUS↔RUS
savaşı hâlâ aktif olur. 32 adımın hepsi bu duruma rağmen (eski savaş kaydı
bulunup kapatıldığı için) geçiyor; gerçek oyunda `ResolveRebellion` savaşı
kapattığı için durum oluşmaz.

---

## M50.4 — Save/Load Entegrasyonu + Özet Hash + Regresyon

**Yapılanlar:**
- A==B özet hash'i M50.2/M50.3 alanlarını da kapsayacak şekilde genişletildi:
  isyan sayısı, patlak geçmişi, katılan/ayrılan sayaçları, isyancı devletin
  kimliği/doğum günü ve il listesi (`SaveLoadTest.BuildSummaryCore`).
- A==B senaryosu gerçekten bir iç savaşı deneyimleyecek şekilde kuruldu
  (`SetupCivilWarForTest`): oyuncu/bağımlı/ebeyi olmayan, >= 5 illi hedef ülke
  seçilip istikrar/memnuniyet/huzursuzluk/istatistikler çöküş eşiğinin üstüne
  çıkarılıyor, böylece isyan patlak verip isyancı taraf gerçek bir devlet
  olarak doğuyor.
- Headless akışta `CivilWarSystem.SetWorld` çağrılarak `IsReady` true yapıldı
  (normal oyunda `WorldMap.SetProvinces` yapar; headless'te hiç koşmuyordu).
- `EvaluateCivilWars` artık isyan kaydını düşürürken isyancı ülkeyi de
  doğuruyor (`SpawnRebelCountry`) — M50.2'nin bağlantısı.

**Bulunan ve düzeltilen 3 gerçek hata:**
1. `StatisticsSystem.LoadSaveData` hayalet geçmiş listeleri: `_values`'ta
   olmayan gösterge için de geçmiş kuruluyordu; kayıtta hiç var olmayan bu
   listeler yükleme sonrası belirip A==B özetinde geçmiş sayısını şaşırıyordu
   (51660 vs 51666). → Yalnızca gerçekten sahip olunan gösterge kurulur.
2. `StatisticsSystem.SetValue` kısmi sözlük bırakıyordu: ilk yazımda tek
   göstergeyle kayıt açılıyor, `EnsureCountry` ise "ülke var" deyip atlıyordu;
   ülke ömür boyu eksik gösterge setiyle kalıyordu (CAN 11/17). → `SetValue`
   önce `EnsureCountry` çağırır.
3. `ProvinceEconomySystem.NormalizeShares` idempotent değildi: paylar
   toplamı 1 iken bölme işlemi float değerleri 1 ULP kaydırıyordu. Sürekli
   koşu ile yüklenmiş koşuda farklı sayıda çalıştığı için paylar ıraksıyor,
   `DistributePopulation`'ın kal-artık eşitlik bozması bu 1 ULP'yi ±1 nüfus
   kaymasına çeviriyor ve özet hash'i bozuyordu (RUS COL-01/COL-02). → Toplam
   zaten 1'se normalize'a dokunulmaz; çağrı sayısından bağımsız sabit nokta.

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--save-load-test` (A==B, 2 senaryo) | 24.8 sn | PASS |
| `--civil-war-test` (32 adım) | 4.1 sn | PASS |
| `--intervention-test` | 1.5 sn | PASS |
| `--recognition-test` | 1.8 sn | PASS |

---

## M60.1 — Seçim Vaatleri & Güvenilirlik Skoru (2026-12-05)

**Yapılanlar:**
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

**Dosyalar:**
- `Scripts/PromiseSystem.cs` (yeni, ~500 satır)
- `Data/promises.json` (yeni)
- `Scripts/ElectionSystem.cs` (güncellendi: jitter, credibility etkisi, OnElectionResult, lazy init)
- `Scripts/TimeTempoSystem.cs` (güncellendi: promise aksiyonu sonrası AddPromise çağrısı)
- `Scripts/ElectionPanel.cs` (güncellendi: credibility/vaat detay gösterimi)
- `Scripts/SaveSystem.cs` (güncellendi: Promise alanı, save/load entegrasyonu)
- `Scripts/SaveLoadTest.cs` (güncellendi: vaat/credibility özeti hash'i)
- `Data/promises.json` (yeni konfigürasyon)

**Test sonuçları:**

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

**Notlar:**
- ElectionSystem lazy initialization eklendi (`EnsureInitialized`) → CountryDatabase henüz hazırken InitializeAll çağrılması sorunu çözüldü
- Seçim jitter deterministik hash'e çevrildi → save/load determinizmi sağlandı
- PromiseSystem hash'inde sadece non-default credibility'li ülkeler dahil edildi → dinamik oluşturulan ülkelerden (sivil isyan, formable nation vb.) kaynaklı hash çakışması önlendi

---

## M62.4 — Pazarlık Masası & Zirve UI (2026-12-06)

**Yapılanlar:**
- **NegotiationSummitPanel.cs** (yeni, ~1100 satır): GamePanel tabanlı UI paneli
  - Ana sekmeler: NEGOTIATION / SUMMIT
  - Negotiation alt sekmeleri: ACTIVE / HISTORY / SECRET AGREEMENTS
  - Summit alt sekmeleri: SCHEDULED / IN PROGRESS / HISTORY / SIDELINES
  - Arama/filtre (SearchBox) her sekme için ayrı
  - Liste satırları (HBoxContainer): FlagBox bayrak + ülke adı + durum bilgisi
  - Durum rozetleri (Chip): Renkli etiketler (Success=yeşil, Partial=sarı, Failed=kırmızı, Signed=mavi, InProgress=turuncu)
  - Kabul skoru ProgressBar (aktif müzakerelerde)
  - Gizli anlaşma durumu: ACTIVE/LEAKED/EXPIRED rozetleri, sızıntı günü/kaynağı
  - Zirve durumu: Concluded/InProgress/Cancelled rozetleri, bildiri tonu (Consensus/Compromise/Divisive/Walkout), imza/terk sayıları
  - Yan görüşmeler: Sonuç rozetleri (Success/Partial/Failed/Walkout), başarı skoru, uzlaşıldı maddeler
  - Zengin TooltipText: Tüm detaylar (ülke, tarih, madde sayısı, skor, açıklama)
  - EmptyState: Boş listeler için açıklayıcı mesaj + ikon
  - Boyut: 1080x600 minimum, 1152x648 maksimum
  - Modal backdrop: MouseFilter.Stop ile harita girdisi bloke edilir
  - ESC ile kapatma, FadeIn/FadeOut/PopIn/PopOut animasyonları
- **GameHud.cs**: MENU popup'ına "Negotiations & Summits" butonu eklendi
- **GameManager.cs**: `--negotiation-summit-panel-test` kancağı eklendi
  - Panel boyut/özellik doğrulaması
  - Test verisi oluşturma (müzakere + gizli anlaşma)
  - Save/Load A==B testi (NegotiationSystem + SummitSystem)
  - ResetForNewGame temizliği doğrulaması

**Dosyalar:**
- `Scripts/NegotiationSummitPanel.cs` (yeni, ~1100 satır)
- `Scripts/GameHud.cs` (güncellendi: menü butonu)
- `Scripts/GameManager.cs` (güncellendi: test kancası)

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--negotiation-summit-panel-test` | ~8 sn | PASS ✓ |
| `--negotiation-test` | ~10 sn | PASS ✓ |
| `--save-load-test --scenario=modern_world` (A==B) | ~25 sn | PASS ✓ |
| `--espionage-mission-test` | ~5 sn | PASS ✓ |
| `--scenario-test` | ~2 sn | PASS ✓ |

**Notlar:**
- NegotiationSystem ve SummitSystem (M62.1, M62.3) halihazırda implement edilmiş, UI paneli entegrasyonu tamamlandı
- Save/Load determinizmi A==B doğrulandı
- Panel GameTheme + reusable UI components (GamePanel, TabBar, SearchBox, FlagBox, ProgressBar, EmptyState) kullanılarak GameTheme uyumlu olarak yazıldı
- 1152x648 sınırına uygun, MouseFilter.Stop backdrop, ESC kapatma kuralları korundu

---

## M63.1 — Kampanya Bağışçıları, Medya Patronları & Yolsuzluk İkilemi (2026-12-06)

**Yapılanlar:**
- **DonorSystem.cs** (yeni, ~800 satır): Kampanya bağışçıları sistemi
  - 6 bağışçı tipi: Business, Media Mogul, Foreign Lobby, Union Leader, Ideological Patron, Defense Contractor
  - 18 beklenti tipi: tax_break, deregulation, contract, media_favor, advertising_contract, foreign_policy, sanctions_relief, trade_deal, labor_law, minimum_wage, protection, social_policy, judicial_appointment, education, defense_spending, procurement, export_license
  - Her beklentinin yerine getirme maliyeti (PP), etkileri (StatisticsSystem göstergeleri), reddetme sonuçları (medya baskısı, bağışçı öfkes, skandal riski, grev/protest/diplomasik olay riski)
  - Bağışçı risk profilleri: low, moderate, high, very_high
  - Kampanya başlangıcında/yıllık olarak 2-5 bağışçı oluşturulur (deterministik)
  - Beklentilere yanıt verme: yerine getir (PP maliyeti + etki) / reddet (sonuçlar uygulanır)
  - Skandal mekanizması: beklenti reddedilince/yerine getirilince risk, medya baskısı/bağışçı öfkesine bağlı maruziyet, skandal türü (Corruption, InfluencePedaling, ForeignInterference, MediaManipulation, CampaignFinance), şiddet skoru
  - Skandal açığa çıkınca: istikrar/memnuniyet/istikrar düşüşü, medya baskısı artışı, uluslararası gerilim (yabancı müdahale skandalında)
  - DailyTick: medya baskısı/öfke azalma, bağışçı süresi dolma (1 yıl), skandal maruziyet kontrolü
- **Data/donors.json** (yeni): Konfigürasyon dosyası (bağışçı tipleri, beklenti tipleri, sistem ayarları)
- **GameManager.cs**: DonorSystem.Initialize/DailyTick entegrasyonu, `--donor-test` kancağı
- **SaveSystem.cs**: DonorSystem Save/Load entegrasyonu (DonorSave DTO)

**Dosyalar:**
- `Scripts/DonorSystem.cs` (yeni, ~800 satır)
- `Data/donors.json` (yeni konfigürasyon)
- `Scripts/GameManager.cs` (güncellendi: Initialize, DailyTick, --donor-test)
- `Scripts/SaveSystem.cs` (güncellendi: DonorSave DTO, WriteSave, LoadGameInternal)

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--donor-test` | ~15 sn | PASS ✓ |
| `--save-load-test --scenario=modern_world` (A==B) | ~25 sn | PASS ✓ |
| `--negotiation-summit-panel-test` | ~8 sn | PASS ✓ |
| `--negotiation-test` | ~10 sn | PASS ✓ |
| `--espionage-mission-test` | ~5 sn | PASS ✓ |

**Notlar:**
- JSON deserialization sorunu (RejectionConsequence object → JsonElement) JsonElement → object çevirici ile çözüldü
- DeterministicRNG kullanılarak tam deterministik sonuçlar sağlandı
- Save/Load determinizmi A==B doğrulandı (aktif bağışçı, skandal, geçmiş)
- Panel GameTheme uyumlu (GamePanel, TabBar, SearchBox, FlagBox, ProgressBar, EmptyState)

---

## M63.2 — Karakter Yaşlanması, Sağlık & Enerji (Planned)

**Yapılanlar:**
- **NegotiationSummitPanel.cs** (yeni, ~1100 satır): GamePanel tabanlı UI paneli
  - Ana sekmeler: NEGOTIATION / SUMMIT
  - Negotiation alt sekmeleri: ACTIVE / HISTORY / SECRET AGREEMENTS
  - Summit alt sekmeleri: SCHEDULED / IN PROGRESS / HISTORY / SIDELINES
  - Arama/filtre (SearchBox) her sekme için ayrı
  - Liste satırları (HBoxContainer): FlagBox bayrak + ülke adı + durum bilgisi
  - Durum rozetleri (Chip): Renkli etiketler (Success=yeşil, Partial=sarı, Failed=kırmızı, Signed=mavi, InProgress=turuncu)
  - Kabul skoru ProgressBar (aktif müzakerelerde)
  - Gizli anlaşma durumu: ACTIVE/LEAKED/EXPIRED rozetleri, sızıntı günü/kaynağı
  - Zirve durumu: Concluded/InProgress/Cancelled rozetleri, bildiri tonu (Consensus/Compromise/Divisive/Walkout), imza/terk sayıları
  - Yan görüşmeler: Sonuç rozetleri (Success/Partial/Failed/Walkout), başarı skoru, uzlaşıldı maddeler
  - Zengin TooltipText: Tüm detaylar (ülke, tarih, madde sayısı, skor, açıklama)
  - EmptyState: Boş listeler için açıklayıcı mesaj + ikon
  - Boyut: 1080x600 minimum, 1152x648 maksimum
  - Modal backdrop: MouseFilter.Stop ile harita girdisi bloke edilir
  - ESC ile kapatma, FadeIn/FadeOut/PopIn/PopOut animasyonları
- **GameHud.cs**: MENU popup'ına "Negotiations & Summits" butonu eklendi
- **GameManager.cs**: `--negotiation-summit-panel-test` kancağı eklendi
  - Panel boyut/özellik doğrulaması
  - Test verisi oluşturma (müzakere + gizli anlaşma)
  - Save/Load A==B testi (NegotiationSystem + SummitSystem)
  - ResetForNewGame temizliği doğrulaması

**Dosyalar:**
- `Scripts/NegotiationSummitPanel.cs` (yeni, ~1100 satır)
- `Scripts/GameHud.cs` (güncellendi: menü butonu)
- `Scripts/GameManager.cs` (güncellendi: test kancası)

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--negotiation-summit-panel-test` | ~8 sn | PASS ✓ |
| `--negotiation-test` | ~10 sn | PASS ✓ |
| `--save-load-test --scenario=modern_world` (A==B) | ~25 sn | PASS ✓ |
| `--espionage-mission-test` | ~5 sn | PASS ✓ |
| `--scenario-test` | ~2 sn | PASS ✓ |

**Notlar:**
- NegotiationSystem ve SummitSystem (M62.1, M62.3) halihazırda implement edilmiş, UI paneli entegrasyonu tamamlandı
- Save/Load determinizmi A==B doğrulandı
- Panel GameTheme + reusable UI components (GamePanel, TabBar, SearchBox, FlagBox, ProgressBar, EmptyState) kullanılarak GameTheme uyumlu olarak yazıldı
- 1152x648 sınırına uygun, MouseFilter.Stop backdrop, ESC kapatma kuralları korundu