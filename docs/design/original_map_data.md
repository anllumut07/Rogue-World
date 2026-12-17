# Orijinal Harita Verisi Planı — M59 "No Compromise No Surrender" Port Değişimi

**Durum:** M59 kodu (`ProvinceBitmapLoader`, `TerrainBitmapLoader`, `HeightmapLoader`, `RiversLoader`, `ProvinceManager`, `WorldMapHoI4`) **tamamen orijinal** ve testlerden geçiyor (`--save-load-test` A==B PASS)  
**Sorun:** Veri dosyaları (`Data/map/hoi4_style/`) **HOI4 "No Compromise No Surrender" mod portu** — Paradox EULA / mod lisansı ticari yayını yasaklar  
**Hedef:** Yayın öncesi **tüm harita verilerini orijinal/alternatif kaynaklarla değiştirmek**; kod **değişmez** (sadece veri kaynağı değişir)

---

## Mevcut Veri Envanteri (Değişmesi Gerekenler)

| Dosya | Boyut | Kaynak | Lisans Riski |
|---|---|---|---|
| `Data/map/hoi4_style/provinces.png` | 186 KB | HOI4 mod province bitmap (24-bit RGB → ProvinceID) | **YASAK** — Paradox asset |
| `Data/map/hoi4_style/definition.csv` | 7 KB | HOI4 mod province tanımı (ID;R;G;B;name;water;coastal) | **YASAK** — Paradox veri |
| `Data/map/hoi4_style/terrain.png` | ~8 MB | HOI4 mod terrain bitmap (8-bit palette) | **YASAK** |
| `Data/map/hoi4_style/heightmap.png` | 8.2 MB | HOI4 mod heightmap (8-bit grayscale) | **YASAK** |
| `Data/map/hoi4_style/rivers.png` | 44 KB | HOI4 mod rivers bitmap | **YASAK** |
| `Data/map/hoi4_style/states/*.txt` (244 dosya) | ~7.8 MB | HOI4 mod state tanımları (id, name, owner, capital, provinces) | **YASAK** |
| `Data/map/hoi4_style/adjacencies.csv` | 8.7 KB | HOI4 mod komşuluk grafiği | **YASAK** |
| `Data/map/hoi4_style/strategic_regions/*.txt` | - | HOI4 mod stratejik bölgeler | **YASAK** |
| `Data/map/hoi4_style/default.map` | 843 B | HOI4 mod map config | **YASAK** |
| `Data/map/hoi4_style/world_map_base.png` | 10 MB | HOI4 mod base texture | **YASAK** |
| `Data/map/hoi4_style/terrain.png` | 11 MB | HOI4 mod terrain texture | **YASAK** |

**Kod dosyaları (DEĞİŞMEZ):**
- `Scripts/ProvinceBitmapLoader.cs` — `provinces.png` + `definition.csv` yükler, RGB→ID hash, centroid hesaplar
- `Scripts/TerrainBitmapLoader.cs` — `terrain.png` + `00_terrain.txt` yükler, color index→TerrainCategory mapping
- `Scripts/HeightmapLoader.cs` — `heightmap.png` yükler, elevation/normal map
- `Scripts/RiversLoader.cs` — `rivers.png` yükler, river segment extraction (Douglas-Peucker)
- `Scripts/ProvinceManager.cs` — Runtime province state (owner, units, buildings, supply, weather), adjacency, straits, supply network
- `Scripts/WorldMapHoI4.cs` — Visual render: province color, terrain, heightmap shading, rivers, borders, infinite wrap, 6 map mode
- `Scripts/GameManager.cs` — `--map-v6` flag, `WorldMapHoI4` + `ProvinceManager` init

---

## 3 Seçenek — Karşılaştırma

| Kriter | **Seçenek A: Procedural Üretici (Kod Tabanlı)** | **Seçenek B: Natural Earth Tabanlı (Veri Tabanlı)** | **Seçenek C: Elle Çizim / Hibrit** |
|---|---|---|---|
| **Açıklama** | Algoritmik province/terrain/heightmap/river/state üretimi (seed tabanlı, deterministik) | Natural Earth public domain verileri (Admin-0/Admin-1, rivers, populated places) → pipeline ile province/state/terrain üretimi | Temel harita Natural Earth'ten, province/state sınırları elle/editor'de çizim, terrain/heightmap procedural |
| **İş Yükü (Kişi-Gün)** | ~25-35 gün | ~15-20 gün | ~20-30 gün |
| **Kod Değişikliği** | Yüksek — yeni generator sınıfları, pipeline, testler | Orta — mevcut `analyze_hoi4_map.py` pipeline genişletme, loader'lar aynı kalır | Orta-Yüksek — editor tool + pipeline |
| **Determinizm** | Mükemmel (seed → aynı harita her zaman) | İyi (veri sabit, pipeline deterministik) | İyi (veri sabit) |
| **Görsel Kalite** | Riskli — doğal görünüm zor | Yüksek — gerçek dünya coğrafyası | En Yüksek — sanatsal kontrol |
| **Oyun Dengesi** | Riskli — province sayısı/dağılımı/sınırlar dengelemesi zor | İyi — gerçek ülke/eyalet yapısı oynanabilir | En İyi — tasarımcı dengeleyebilir |
| **Province Sayısı Kontrolü** | Parametre ile (ör. 16000-17000) | Veri setine bağlı (~3000-5000 admin-1) — **province bölme gerekir** | Tam kontrol |
| **Terrain/Heightmap** | Procedural noise (Perlin/Simplex/Worley) + erosion simülasyonu | Natural Earth shaded relief + SRTM elevation data → terrain sınıflandırma | Hybrid: base Natural Earth, detail procedural |
| **River/Strait** | Procedural drainage basin | Natural Earth rivers + lake/coastal → strait kuralları | Hybrid |
| **State/Strategic Region** | Clustering algoritması (province gruplama) | Admin-1 Grenzen → state, clustering → strategic region | Elle/editor |
| **Blender Asset Entegrasyonu** | Koddan texture bake | Blender'da Natural Earth verisi import → texture paint | Blender'da tam kontrol |
| **Yasal Risk** | **YOK** — tam orijinal | **DÜŞÜK** — Natural Earth public domain (CC0) | **YOK** — orijinal çizim |
| **Test Kolaylığı** | Seed parametreli testler | Sabit veri seti → deterministik test | Sabit veri → deterministik |
| **Performans (Yükleme)** | Yüksek (CPU generate) | Düşük (sadece parse) | Düşük |
| **Gelecek Genişletilebilirlik** | Yüksek (parametreler, mod support) | Orta (veri seti güncelleme) | Düşük (elle) |

---

## Seçenek A Detayı — Procedural Üretici

### Pipeline Aşamaları

```
1. Seed → DeterministicRNG
2. Continental Plates (Tektonik plak simülasyonu) → Heightmap (Perlin + Fault lines)
3. Erosion Simulation (Hidrolojik erozyon, thermal weathering) → Rivers, Lakes, Deltas
4. Climate Zones (Latitude + Elevation + Prevailing winds) → Biome/Terrain classification
5. Province Seeding (Poisson Disk / Lloyd Relaxation) → ~16,290 province, centroid, adjacency
6. Province Graph (Delaunay Triangulation + Dual → Voronoi) → Adjacencies.csv
7. State Clustering (Hierarchical / K-means / Graph partitioning) → ~300-400 state, strategic regions
8. Country Assignment (Historical / Modern / Random scenarios) → definition.csv (RGB ID mapping)
9. Texture Baking (Blender Python API) → provinces.png, terrain.png, heightmap.png, rivers.png, world_map_base.png
10. Validation (Save/Load A==B, province count, connectivity, no enclaves/exclaves unless intended)
```

### Ana Sınıflar (Yeni)

| Sınıf | Sorumluluk |
|---|---|
| `ProceduralMapGenerator.cs` | Ana orchestrator — seed alır, tüm aşamaları sıralı çalıştırır, çıktı dosyalarını `Data/map/original/` yazır |
| `PlateTectonics.cs` | Plak sınırları, yarımaya kuşağı, dağ zincirleri, okenoğrafi |
| `ErosionSimulator.cs` | Hydraulic erosion, thermal weathering, sediment transport → river network |
| `ClimateModel.cs` | Köppen-Geiger benzeri sınıflandırma, precipitation/temperature map |
| `ProvinceSeeder.cs` | Poisson disk sampling, Lloyd relaxation, Voronoi/Delaunay, adjacency |
| `StateClusterer.cs` | Graph partitioning (METIS/KaHIP benzeri basit implementasyon), strategic region hierarchy |
| `CountryAssigner.cs` | Senaryo bazlı ülke atama, core/claim, definition.csv RGB hash |
| `TextureBaker.cs` | Blender Python API ile texture atlas bake (headless Blender) |
| `MapValidator.cs` | Topoloji kontrolleri, province sayısı, connectivity, balance metrikleri |

### Blender Entegrasyonu

```python
# blender_bake.py — Headless Blender script
import bpy, json, sys

# 1. Load generated data (JSON from ProceduralMapGenerator)
# 2. Create mesh for provinces (Voronoi cells)
# 3. Paint province ID colors (RGB hash) → provinces.png
# 4. Paint terrain categories (palette) → terrain.png
# 5. Paint heightmap (normalized elevation) → heightmap.png
# 6. Paint rivers (width-based) → rivers.png
# 7. Composite base texture (satellite style) → world_map_base.png
# 8. Export all as PNG (5632×2048 or configurable)
```

---

## Seçenek B Detayı — Natural Earth Tabanlı

### Veri Kaynakları (Hepsi Public Domain / CC0)

| Veri Seti | Dosya | Kullanım |
|---|---|---|
| **Admin-0 Countries** | `ne_10m_admin_0_countries.shp` | Ülke sınırları, definition.csv name/owner |
| **Admin-1 States/Provinces** | `ne_10m_admin_1_states_provinces.shp` | State sınırları (~4,500 unit) → province bazında subdivide |
| **Rivers/Lake Centerlines** | `ne_10m_rivers_lake_centerlines.shp` | River bitmap, strait/canal kuralları |
| **Populated Places** | `ne_10m_populated_places.shp` | Şehirler, capital assignment |
| **Shaded Relief (Grayscale)** | `SR_50M.tif` | Heightmap base, terrain classification |
| **Land/Ocean Mask** | `ne_10m_land.shp` | Coastal province detection |
| **Urban Areas** | `ne_10m_urban_areas.shp` | Province population weighting |

### Pipeline (Mevcut `analyze_hoi4_map.py` Genişletmesi)

```
1. Download Natural Earth shapefiles (script: tools/map_data/download_ne.py)
2. Admin-1 → Province subdivision:
   - Her admin-1 poligonu → küçük province'lara böl (grid/recursive split)
   - Hedef: ~16,000 province (HOI4 ölçeği)
   - Centroid, adjacency (shared border length > threshold)
3. Admin-0 → Country assignment (definition.csv owner)
4. Rivers → Rasterize to bitmap (8-bit, width class)
5. Shaded Relief → Heightmap (8-bit grayscale, normalized)
6. Elevation + Climate → Terrain classification (16 kategori)
7. State clustering: Admin-1 + province groups → state.txt
8. Strategic regions: Country/continent grouping → strategic_region.txt
9. Texture bake (Blender) → provinces.png, terrain.png, heightmap.png, rivers.png
10. Validation + Export to Data/map/original/
```

### Province Subdivision Algoritması

```python
def subdivide_admin1_to_provinces(admin1_polygon, target_province_count):
    """
    Admin-1 poligonunu ~N province'ye böler.
    Yöntem: Constrained Delaunay triangulation + recursive split
    """
    # 1. Poligon bounding box'a grid koy (ör. 0.1° × 0.1°)
    # 2. Grid hücrelerini poligonla kesiştir → aday province'lar
    # 3. Küçük hücreleri birleştir (area < min_area) → komşu ile merge
    # 4. Centroid hesapla, adjacency (shared edge > 1km)
    # 5. RGB ID hash ata (definition.csv)
```

---

## Seçenek C Detayı — Elle Çizim / Hibrit (Öneri: **Seçenek B + C Karma**)

### Neden Karma?

- Natural Earth **Admin-1 ~4,500** — HOI4 province sayısı **~16,000**'ın 1/3'ü
- Province subdivision **otomatik + denetlenmeli** — tam elle çizim 16K province için imkansız
- State/Strategic region **elle/editor** — gameplay dengesi için kritik
- Terrain/Heightmap **Natural Earth base + procedural detail** — gerçekçi + oyun içi variety

### Önerilen Yaklaşım: **"Natural Earth Base + Procedural Subdivision + Editor Refinement"**

| Aşama | Yöntem | Araç |
|---|---|---|
| **1. Base Geography** | Natural Earth Admin-0/1, Rivers, Relief, Cities | `tools/map_data/ne_pipeline.py` |
| **2. Province Subdivision** | Procedural (grid + constrained Delaunay + Lloyd) → **JSON export** | `ProvinceSubdivider.cs` (headless test ile) |
| **3. Province/State Editor** | Godot Editor tool: province birleştir/böl, state çiz, strategic region tanımla | `MapEditorPlugin` (Godot EditorScript/Plugin) |
| **4. Terrain/Heightmap** | Natural Earth relief base + procedural noise detail (Perlin octaves) | `TerrainGenerator.cs` + Blender bake |
| **5. Rivers/Straits** | Natural Earth rivers rasterize + procedural tributaries | `RiverGenerator.cs` |
| **6. Country/Scenario Assignment** | CSV/JSON definiert → definition.csv, state owner | `ScenarioAssigner.cs` |
| **7. Texture Bake** | Blender headless → tüm PNG'ler | `blender_bake.py` |
| **8. Validation** | `--map-v6` + `--save-load-test` + `--balance-test` | Mevcut testler |

### Editor Tool Tasarımı (`MapEditorPlugin`)

```csharp
// Godot EditorPlugin — Tools menüsünde "Map Editor" açar
[Tool]
public partial class MapEditor : EditorPlugin
{
    // Province layer: Click → select province (ID göster)
    //   - Merge: 2+ province seç → "Merge" butonu → yeni province, adjacency güncelle
    //   - Split: 1 province seç → "Split" → poligon çiz (polygon draw tool) → 2+ province
    // State layer: Province'leri grupla → State tanımla (name, owner, capital)
    // Strategic Region layer: State'leri grupla → StrategicRegion tanımla
    // Validation: "Check Topology" — enclaves, orphan provinces, disconnected graphs
    // Export: "Save to Data/map/original/" — JSON + CSV yaz
}
```

---

## Karşılaştırma Özeti ve Öneri

| Boyut | A: Procedural | B: Natural Earth | **C: Karma (ÖNERİ)** |
|---|---|---|---|
| **Yasal Güvenlik** | ✅ Tam orijinal | ✅ Public domain | ✅ Public domain + orijinal edit |
| **Görsel Gerçekçilik** | ⚠️ Riskli | ✅ Yüksek | ✅ En Yüksek |
| **Oyun Dengesi** | ⚠️ Otomatik dengeleme zor | ✅ Gerçek dünya yapısı | ✅ Tasarımcı kontrolü |
| **Province Sayısı** | ✅ Parametreli | ⚠️ Subdivision gerekir | ✅ Subdivision + edit |
| **Geliştirme Süresi** | 25-35 gün | 15-20 gün | **18-24 gün** |
| **Kod Değişikliği** | Yüksek (yeni generator'lar) | Orta (pipeline genişletme) | **Orta (pipeline + editor tool)** |
| **Test/Determinizm** | ✅ Seed-based | ✅ Sabit veri | ✅ Sabit veri + editor snapshot |
| **Blender Entegrasyonu** | Koddan texture | Blender bake | Blender bake |
| **Mod Support Gelecekte** | ✅ Kolay (seed değiş) | ⚠️ Veri seti güncelle | ⚠️ Editor snapshot |

---

## Seçilen Yol: **Seçenek C (Karma) — Uygulama Planı**

### Faz 1: Veri Pipeline (Hafta 1-2)
- [ ] `tools/map_data/download_ne.py` — Natural Earth shapefiles indir (Admin-0, Admin-1, Rivers, Relief, Cities)
- [ ] `tools/map_data/ne_pipeline.py` — Shapefile parse → GeoJSON intermediate
- [ ] `ProvinceSubdivider.cs` — Admin-1 → ~16K province subdivision (headless test ile doğrulama)
- [ ] Çıktı: `Data/map/original/provinces_subdivided.json` (provinceId, polygon, centroid, neighbors, admin1_parent)

### Faz 2: Editor Tool (Hafta 2-3)
- [ ] `MapEditorPlugin` (Godot EditorPlugin) — Province merge/split, state/strategic region çizim
- [ ] Validation: topology check, province count, connectivity
- [ ] Export: `Data/map/original/provinces_final.json`, `states/*.txt`, `strategic_regions/*.txt`, `definition.csv`, `adjacencies.csv`

### Faz 3: Terrain/Heightmap/Rivers (Hafta 3-4)
- [ ] `TerrainGenerator.cs` — Natural Earth relief base + Perlin detail → 16 terrain category, heightmap
- [ ] `RiverGenerator.cs` — Natural Earth rivers + procedural tributaries → river bitmap
- [ ] `blender_bake.py` — Headless Blender: provinces.png, terrain.png, heightmap.png, rivers.png, world_map_base.png
- [ ] Doğrulama: `--map-v6` yükleme, visual inspection

### Faz 4: Senaryo / Test (Hafta 4)
- [ ] `ScenarioAssigner.cs` — `historical_1936` / `modern_world` için country ownership, core/claim
- [ ] `--save-load-test --scenario=historical_1936` A==B PASS
- [ ] `--balance-test` / `--soak-test` PASS
- [ ] `CREDITS.md` güncelle: Natural Earth attribution + "Map data generated from public domain sources with original refinements"

---

## Kod Değişikliği Etkisi (Minimum)

| Loader | Mevcut Kod | Değişiklik |
|---|---|---|
| `ProvinceBitmapLoader` | `provinces.png` + `definition.csv` | **YOK** — dosya yolu `Data/map/original/` olacak |
| `TerrainBitmapLoader` | `terrain.png` + `00_terrain.txt` | **YOK** — palette `00_terrain.txt` orijinal kategori listesiyle güncellenir |
| `HeightmapLoader` | `heightmap.png` | **YOK** |
| `RiversLoader` | `rivers.png` | **YOK** |
| `ProvinceManager` | `adjacencies.csv`, `states/*.txt`, `strategic_regions/*.txt` | **YOK** — dosya yolu değişir |
| `WorldMapHoI4` | Tüm PNG/CSV | **YOK** — dosya yolu değişir |
| `GameManager` | `--map-v6` flag | **YOK** |

**Tek değişiklik:** `GameManager.cs` içinde map data path constant'i `Data/map/hoi4_style/` → `Data/map/original/` (veya `ScenarioSystem.ActiveMapDataPath`)

---

## Riskler ve Mitigasyon

| Risk | Olasılık | Etki | Mitigasyon |
|---|---|---|---|
| Province subdivision algorithm enclaves üretir | Orta | Yüksek | Editor tool ile manuel düzeltme; validation step |
| Natural Earth Admin-1 boundaries HOI4 state'lerle uyumsuz | Düşük | Orta | State clustering algoritması admin-1'yi referans almaz, province gruplarından çıkarır |
| Blender headless bake CI/CD'de çalışmaz | Düşük | Orta | Local bake → PNG'ler repo'ya commit (binary, ama küçük ~20MB toplam) |
| Terrain classification 16 kategoriye sığmaz | Düşük | Düşük | Kategori sayısı artırılabilir (max 255 — 8-bit palette) |
| Province sayısı 16,290'a tam ulaşmaz | Orta | Düşük | ±5% tolerans; gameplay etkisi yok |

---

## Karar Bekleniyor

| # | Soru | Seçenekler |
|---|---|---|
| **1** | Bu plan onay mı? | **Evet / Hayır / Revize** |
| **2** | Hangi fazdan başlasın? | **Faz 1 (Pipeline)** — diğerleri sıralı bağımlı |
| **3** | Blender bake local mi, CI'da mı? | **Local** (PNG'ler repo'ya commit) / CI (Blender headless kuruluysa) |
| **4** | Editor tool Godot EditorPlugin mi, ayrı araç mı? | **EditorPlugin** (mevcut proje içinde, Tools menüsü) |
| **5** | Province subdivision algoritması: Grid-based mı, Delaunay mı? | **Constrained Delaunay + Lloyd Relaxation** (daha doğal sınırlar) |

---

**Not:** M59 **koduna dokunmaz** — sadece `Data/map/hoi4_style/` → `Data/map/original/` veri değişimi. Tüm loader'lar path constant üzerinden çözümler. Bu belge sadece **veri değişim planıdır**, kod tasarımı değildir.