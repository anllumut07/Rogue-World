# Rogue World vs CK3/HOI4/AoH3 Harita Sistemi Karşılaştırma Raporu

**Tarih:** 2026-12-09  
**Amaç:** Mevcut harita sistemlerimiz (WorldMapV2/V3/V4/V6) ile araştırılan endüstri standartları (CK3, HOI4, AoH2/3) arasında fark analizi yapıp, eksiklikleri, fazla gelenleri ve eklenmesi gerekenleri belirlemek

---

## MEVCUT ROGUE WORLD HARİTA SİSTEMLERİ ÖZETİ

### WorldMapV2 (Stage B) - Natural Earth JSON Tabanlı
- **Veri:** `Data/map/` JSON (countries, regions, cities, borders)
- **LOD:** 2 seviye (LOD0: ülke, LOD1: bölge/admin-1)
- **Render:** Okyanus gradient, ülke dolguları, sınırlar, etiketler
- **Map Modes:** 7 mod (Political, Terrain, Supply, Factories, Resources, AirZones, Culture)
- **Kamera:** 2D Orthographic + horizontal wrap, pan/zoom

### WorldMapV3 (Stage C) - HOI4-Style Enhanced
- **LOD:** 3 seviye (LOD0: ülke, LOD1: bölge, LOD2: detaylı sınır)
- **Procedural textures:** Kağıt doku (2048²), Terrain ramp (4096×2048), Okyanus batimetri (1024²)
- **Şehirler:** 1600+ city markers (başkent=altın yıldız, major=beyaz daire)
- **Deniz etiketleri:** 300+ zoom-based visibility
- **Performans:** Spatial grid, LOD culling, [PERF] logging
- **Görsel:** Era tone, day/night terminator, vignette (toggleable)

### WorldMapV4 (Stage D) - Shaded Relief Terrain
- **Terrain:** NE1_HR_LC_SR_W_DR + SR_HR multiply blend shader
- **Ülkeler:** %55 alpha (terrain üstünde görünür)
- **Kıyı glow:** İç kenar turkuaz parıltısı
- **LOD:** 4 seviye (Strategic → Operational → Tactical → Detail)
- **Shader:** `terrain_shader.gdshader` (multiply blend + saturation/contrast)
- **Asset pipeline:** `download_map_assets.py`, `process_cities.py`

### WorldMapV6 (M59) - HOI4 NNS Port (16,290 Province)
- **Province bitmap:** `provinces.bmp` 5632×2048, RGB→ID hash table
- **Terrain bitmap:** `terrain.bmp` 8-bit, 16 kategori, `00_terrain.txt` modifiers
- **Heightmap:** `heightmap.bmp` 8-bit, normal map shader için
- **Rivers:** `rivers.bmp` → connected components → Douglas-Peucker
- **ProvinceManager:** 16,290 runtime province, ownership, buildings, supply
- **Adjacency:** 669 connections + 33 strait/canal rules
- **Supply:** 895 nodes, 1284 railways (gauge system)
- **Buildings:** 15 types, terrain limits, 3D positions
- **WorldMapHoI4.cs:** Province color layer, terrain, borders, rivers, infinite wrap, 6 map modes

---

## DETAYLI KARŞILAŞTIRMA TABLOSU

| Özellik | HOI4 (NNS) | CK3 | AoH3 | **Rogue World (V6/V4/V3)** | **Durum** |
|---------|------------|-----|------|---------------------------|-----------|
| **Province Sayısı** | 16,290 | ~3,000 county | Unlimited (proc) | **16,290 (V6)** / ~1,000 (V2) | ✅ **V6'de HOI4 eşit** |
| **Bitmap Boyutu** | 5632×2048 | Aynı + 3D mesh | Runtime mesh | **5632×2048 (V6)** | ✅ **Tam uyumlu** |
| **Projection** | Equirectangular | 3D Spherical | Perspective 3D | **Equirectangular (V2-V6)** | ⚠️ **3D Globe yok** |
| **Terrain Sistemi** | 16 kategori palette | 8+ layer splat map | Procedural biomes | **16 kategori (V6)** + **Shaded relief (V4)** | ✅ **HOI4+C3 kombinasyonu** |
| **Heightmap** | 8-bit BMP | 16-bit/float mesh | Generated | **8-bit BMP (V6)** + **GeoTIFF source (V4)** | ✅ **Tam** |
| **Rivers** | BMP → Vector | Mesh displacement | Spline-based | **BMP → Vector (V6)** | ✅ **HOI4 uyumlu** |
| **Adjacency** | CSV (669+33 strait) | Implicit + special | Graph (Delaunay) | **Graph (V6: 669+33)** | ✅ **Tam** |
| **Stratejik Bölgeler** | 298 (air/supply) | De Jure hierarchy | Procedural | **Yok (planlı)** | ❌ **EKSİK** |
| **Supply/Logistics** | Network (895 nodes) | Army supply | Basic | **895 nodes + 1284 rail (V6)** | ✅ **HOI4 eşit** |
| **Buildings** | 15 types, province | Holdings (barony) | Procedural | **15 types (V6)** | ✅ **Tam** |
| **Kamera** | 2D Ortho + wrap | 3D Perspective | 3D Perspective | **2D Ortho + wrap** | ⚠️ **3D kamera yok** |
| **Zoom Range** | 0.15x - 5.0x | 50-2000 dist | Dynamic | **0.15x - 5.0x** | ✅ **Tam** |
| **LOD Levels** | 4 (implicit) | 5 (explicit mesh) | 4+ (mesh) | **2 (V2) / 3 (V3) / 4 (V4) / Implicit (V6)** | ✅ **İyi** |
| **Map Modes** | 10+ | 20+ | 10+ | **7 (V2-V6)** | ❌ **EKSİK (10+ gerek)** |
| **Day/Night** | Terminator shader | Full cycle + lights | Yes | **Terminator (V3/V4)** | ⚠️ **Partial** |
| **Water Shader** | Gerstner + bathymetry | Gerstner + SSR | Advanced | **5-stop gradient (V3) / Bathymetry (V4)** | ❌ **Animated waves yok** |
| **Border Rendering** | SDF shader (1px) | Spline + shader + stencil | Spline SDF shader | **CPU immediate mode (V2-V6)** | ❌ **KRİTİK EKSİK** |
| **City Rendering** | 2D icons + 3D billboard | 3D holding models | 3D billboards | **Icons (V3/V4)** | ⚠️ **Basic** |
| **Unit Rendering** | NATO counters 2D | 3D models | 3D models | **Counters (M19)** | ✅ **HOI4 uyumlu** |
| **Province Selection** | GPU color picking | GPU color picking | GPU compute pick | **CPU spatial grid + point-in-poly** | ❌ **GPU picking yok** |
| **Map Mode Data** | SSBO/Texture | SSBO/Texture | Compute shader | **CPU-side JSON/state** | ❌ **GPU-driven yok** |
| **Performance Target** | 60 FPS @ 5x | 60 FPS | 60 FPS | **~17-21ms @ 5x** | ✅ **Hedefte** |

---

## KRİTİK EKSİKLİKLER (Yüksek Öncelikli)

### 1. 🔴 **Border Rendering - CPU Immediate Mode → GPU SDF Shader** (EN KRİTİK)

**Mevcut (V2-V6):** `WorldMap.cs` / `WorldMapHoI4.cs` içinde `DrawProvinceBorders()` - her frame CPU-side polygon iteration, `Line2D` veya `draw_polyline` çağrıları.

**HOI4/CK3/AoH3 Standardı:** SDF (Signed Distance Field) shader - tek draw call, resolution-independent, anti-aliased by default.

**Etki:** 16,290 province @ 5x zoom'da ~5000+ border segment → CPU bottleneck, draw call explosion.

**Çözüm:**
```gdscript
# Shaders/border_shader.gdshader (YENİ)
shader_type canvas_item;
uniform sampler2D province_id_texture;  // provinces.bmp rendered
uniform samplerBuffer country_colors;   // SSBO
uniform float border_width = 1.5;

float sd_border(vec2 uv) {
    // 4-tap neighbor check for border detection
    uint id = uint(texture(province_id_texture, uv).r * 65535.0);
    bool is_border = false;
    float min_dist = 1e9;
    
    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            if (dx == 0 && dy == 0) continue;
            vec2 nuv = uv + vec2(dx, dy) * TEXEL_SIZE;
            uint nid = uint(texture(province_id_texture, nuv).r * 65535.0);
            if (nid != id && nid != 0) {
                is_border = true;
                min_dist = min(min_dist, length(nuv - uv));
            }
        }
    }
    return is_border ? min_dist : 1e9;
}

void fragment() {
    float d = sd_border(UV);
    if (d < border_width * 0.5) {
        float alpha = smoothstep(border_width * 0.5, 0.0, d);
        COLOR = vec4(1.0, 0.85, 0.2, alpha); // Gold border
    }
}
```

### 2. 🔴 **Animated Water Shader - Static Gradient → Gerstner Waves**

**Mevcut:** V3'de 5-stop static gradient, V4'te bathymetry gradient overlay. Hiçbiri animate değil.

**HOI4/CK3 Standardı:** Gerstner waves (4-8 octave) vertex displacement + foam + specular + caustics.

**Etki:** Statik su "ölü" görünümlü, immersion kırar.

**Çözüm:** `Shaders/water_shader.gdshader` (harita.md'de kod var)

### 3. 🔴 **Map Mode Expansion - 7 → 20+ Mod**

**Mevcut:** Political, Terrain, Supply, Factories, Resources, AirZones, Culture (7 mod)

**HOI4:** 10+ | **CK3:** 20+ (Political, Cultural, Religious, Economic, Military, Diplomatic, Succession) | **Vic3:** 15+

**Eksik Kategoriler:**
| Kategori | Eksik Modlar | Veri Kaynağı |
|----------|--------------|--------------|
| **Economic** | Trade Routes, GDP Heatmap, Resource Flow, Construction Activity | TradeRouteSystem, ProvinceEconomySystem, BuildingManager |
| **Military** | Unit Density, Front Lines, Air Superiority, Naval Supremacy | ArmySystem, WarSystem, SeaZoneSystem |
| **Diplomatic** | Relations Web, Alliance Blocks, Threat Map, Guarantees | DiplomacySystem, OrganizationSystem |
| **Social** | Culture Pie Charts, Religion, Stability/Unrest, Literacy | ProvinceCultureSystem, ResistanceSystem, StatisticsSystem |
| **Strategic** | Supply Flow, Weather, Infrastructure, Nuclear | SupplyNetworkManager, WeatherSystem, NuclearProgramSystem |

### 4. 🔴 **GPU Province Picking - CPU Spatial Grid → Compute Shader**

**Mevcut:** `FindProvinceAt()` - spatial grid (64px) + CPU point-in-polygon test

**HOI4/CK3/AoH3:** GPU color picking (FBO readback) veya Compute shader picking

**Etki:** Headless testlerde OK, ama editorde 16K province hover'ta frame drop olabilir.

---

## ORTA ÖNCELİKLİ EKSİKLİKLER

### 5. 🟠 **Strategic Regions (298) - HOI4'air zone/supply area equivalenti**

**Mevcut:** Yok. ProvinceManager'da strategic region kavramı yok.

**HOI4:** 298 strategic region - air zones, supply areas, building slots, AI planning

**CK3:** De Jure hierarchy (Barony→County→Duchy→Kingdom→Empire)

**Rogue World İçin:** `Data/strategic_regions.json` + `StrategicRegionSystem.cs` gerekli. Province kümeleri, building slot havuzu, air zone ID, supply node.

### 6. 🟠 **Day/Night Cycle - Terminator Only → Full Cycle + City Lights**

**Mevcut:** V3/V4'te terminator shader (gün/gece çizgisi), city lights yok.

**CK3:** Full cycle - city lights (holding verisinden procedural), atmosphere scattering, dynamic clouds.

**Rogue World İçin:** `CityLightSystem` - şehir verisinden (population/capital) gece ışıkları texture'ı generate et, night mask ile blend.

### 7. 🟠 **Curved Labels (Spline-based) - Straight Text → Catmull-Rom Path**

**Mevcut:** V3/V4'te basit `draw_string` - düz metin, overlap sorunu.

**HOI4/CK3/AoH3:** Province/country names follow border splines (Catmull-Rom).

**Etki:** Zoom-in'da etiketler province içinde ortalanmaz, border'ları keser.

### 8. 🟠 **Minimap V2 - Basic → Interactive + Mode-Aware**

**Mevcut:** `MiniMapPanel.cs` - basit country polygons + camera rect + zoom buttons.

**HOI4:** Interactive - click to center, map mode selector, conflict zones, unit positions.

**Rogue World İçin:** Map mode selector, conflict pulses, unit dots, strategic region borders.

---

## DÜŞÜK ÖNCELİKLİ / V1.1+ ÖZELLİKLER

### 9. 🔵 **3D Globe Projection (CK3 Style) - Optional View Mode**

**Mevcut:** Sadece Equirectangular 2D.

**CK3:** 3D Spherical - no polar distortion, immersive globe view.

**Rogue World İçin:** `--map-globe` flag, `WorldMapGlobe.cs` - V4 terrain mesh'i sphere'a map et. Mevcut 2D modla paralel, toggle ile değiştirilebilir.

### 10. 🔵 **Dynamic Border Overlays - War Fronts, Claims, De Jure (Stencil Buffer)**

**Mevcut:** Sadece sabit country borders.

**CK3:** Stencil buffer masks - simultaneous styles: solid (normal), dashed (de jure), glow (player), pulse (claim), animated (war front).

**Rogue World İçin:** `OccupationSystem` + `WarSystem` entegrasyonu - front line provinces → animated dashed border, claims → pulsing glow.

### 11. 🔵 **Procedural Vegetation (GPU Instancing) - Grass/Trees/Rocks**

**Mevcut:** Yok.

**CK3:** 10M+ instances, compute shader culling, wind animation vertex shader.

**Rogue World İçin:** Optional "Detail" map mode'da, LOD4'te aktif. Biome-based (terrain + climate).

### 12. 🔵 **Weather Visualization on Map - Clouds, Storms, Seasonal**

**Mevcut:** `WeatherSystem` var ama map'te görselleştirme yok.

**CK3/HOI4:** Animated cloud layers, storm systems, seasonal snow line.

---

## FAZLA GELEN / FARKLI YAKLAŞIMLAR (Rogue World'ün Benzersizleri)

| Özellik | Rogue World | HOI4/CK3/AoH3 | Değerlendirme |
|---------|-------------|---------------|---------------|
| **Province Culture Layer** | ✅ M44/M46 - ProvinceCultureSystem, culture colors, mismatch contours | ❌ Yok (CK3'de holding-level culture var) | ✅ **Güçlü yanımız** - Formable nations için kritikal |
| **Formable Nations System** | ✅ M44 - 15 formable, culture-based conditions, UI panel | ❌ HOI4'de "formable" tag var ama UI/map integration zayıf | ✅ **AoH3'ten iyi** |
| **Autonomy/Resistance/Subjects** | ✅ M45 - 3 sistem entegre, autonomy drift, partisan actions | ❌ HOI4'de autonomy var ama resistance ayrı, CK3'de yok | ✅ **Daha derin** |
| **Recognition System** | ✅ M48/M52 - Newborn country recognition, diplomatic consequences | ❌ HOI4'de "recognition" yok, CK3'de de jure | ✅ **Benzersiz** |
| **Climate System on Map** | ✅ M55 - CO2/warming, policies, tipping points, 5-tab panel | ❌ HOI4/CK3'te yok, Vic3'te az | ✅ **Modern/Unique** |
| **Migration/Refugee Map** | ✅ M56 - 4-tab panel, crisis flows, border policies | ❌ Yok | ✅ **Benzersiz** |
| **Character/Politics Depth** | ✅ M60-M64 - Promises, debates, coalitions, opposition, aging, succession | ❌ CK3 karakter odaklı ama map integration zayıf | ✅ **Güçlü** |
| **Trade/Economy Map Modes** | ✅ M61 - Commodity market, bilateral trade, routes, central bank | ❌ HOI4'de basic, Vic3'te state-level | ✅ **Vic3'ten detaylı** |
| **Negotiation/Summit Map** | ✅ M62 - Multi-issue bargaining, secret agreements, summits | ❌ HOI4'de basic diplomacy | ✅ **Benzersiz** |
| **War Politics Map** | ✅ M64 - War weariness, mediation, proxy support | ❌ HOI4'de war support var ama internal politics yok | ✅ **Daha derin** |

---

## EKLENMESİ GEREKENLER - ÖNCELİK SIRALAMASI

### FAZ 1: Rendering Kalitesi (Hemen - 2-3 Hafta) 🔴

| # | Görev | Süre | Bağımlılık |
|---|-------|------|------------|
| 1.1 | **Border SDF Shader** - `Shaders/border_shader.gdshader`, V6/V4 entegrasyonu | 1 hafta | Province ID texture ready (V6'da var) |
| 1.2 | **Gerstner Water Shader** - `Shaders/water_shader.gdshader`, bathymetry texture | 1 hafta | Heightmap/V4 bathymetry ready |
| 1.3 | **Curved Label Renderer** - Catmull-Rom spline path text, `Scripts/LabelRenderer.cs` | 1 hafta | Border spline data needed |
| 1.4 | **Map Mode Framework Expansion** - Base class + registry, 10+ yeni mod stubları | 1 hafta | Mevcut MapMode enum genişletilecek |

### FAZ 2: Map Mode Derinliği (2-3 Hafta) 🟠

| # | Görev | Süre | Veri Kaynağı |
|---|-------|------|--------------|
| 2.1 | **StrategicRegionSystem** - 298 region, air zones, supply areas, building slots | 1 hafta | ProvinceManager, BuildingManager |
| 2.2 | **Economic Map Modes** - Trade Routes (animated), GDP Heatmap, Resource Flow | 1 hafta | TradeRouteSystem, ProvinceEconomySystem |
| 2.3 | **Military Map Modes** - Unit Density, Front Lines, Air Superiority, Naval Supremacy | 1 hafta | ArmySystem, WarSystem, SeaZoneSystem |
| 2.4 | **Diplomatic/Social Map Modes** - Relations Web, Culture/Religion Pie, Stability | 1 hafta | DiplomacySystem, ProvinceCultureSystem, ResistanceSystem |
| 2.5 | **Day/Night Cycle + City Lights** - Full cycle, procedural city lights from city data | 1 hafta | Cities.json, ClimateSystem |

### FAZ 3: Performans ve GPU Pipeline (2-3 Hafta) 🟠

| # | Görev | Süre | Teknik Detay |
|---|-------|------|--------------|
| 3.1 | **GPU Province Picking** - Compute shader color picking, replaces CPU spatial grid | 1 hafta | Province ID texture → compute shader |
| 3.2 | **GPU Map Mode Data** - SSBO for country colors, province data; compute shader heatmaps | 1 hafta | Supply, unit density, etc. on GPU |
| 3.3 | **Draw Call Batching** - Single mesh per border type, instanced cities/units | 1 hafta | V6 border geometry → GPU buffer |
| 3.4 | **Minimap V2** - Interactive, mode-aware, conflict indicators, unit dots | 1 hafta | Shared render texture with main map |

### FAZ 4: Gelişmiş Özellikler (v1.1+ - 4-6 Hafta) 🔵

| # | Görev | Süre | Not |
|---|-------|------|-----|
| 4.1 | **3D Globe View** - Optional `--map-globe`, V4 terrain mesh on sphere | 2 hafta | Mesh + shader adaptation |
| 4.2 | **Dynamic Border Overlays** - Stencil buffer: war fronts, claims, de jure | 1 hafta | OccupationSystem + WarSystem |
| 4.3 | **Procedural Vegetation** - GPU instancing, biome-based, LOD4 only | 2 hafta | Optional "Detail" mode |
| 4.4 | **Weather Visualization** - Animated clouds, storms, seasonal snow | 1 hafta | WeatherSystem integration |

---

## TEKNİK BORÇ VE REFACTORING GEREKENLER

### Mevcut Kod Yapısındaki Sorunlar

| Dosya | Sorun | Çözüm |
|-------|-------|-------|
| `WorldMapHoI4.cs` | `DrawProvinceBorders()` - CPU immediate mode, her frame polygon loop | Border SDF shader'a taşı |
| `WorldMapHoI4.cs` | `FindProvinceAt()` - CPU point-in-poly, 16K province'da yavaş | GPU compute picking |
| `WorldMapV4.cs` | Terrain shader sadece multiply blend - detail textures, triplanar yok | Shader genişletme |
| `WorldMapV3.cs` | Paper texture single quad - tiling artifacts at high zoom | Texture array + UV scaling |
| `WorldMapV3/V4.cs` | City rendering immediate mode - batching yok | Instanced rendering |
| `MapMode` enum | Sadece 7 değer - HOI4/CK3 kategorileri yok | Enum genişletme + kategori sistemi |

### Veri Yapısı Eksiklikleri

| Eksik Veri | Gerekli Sistem | Format |
|------------|----------------|--------|
| `Data/strategic_regions.json` | StrategicRegionSystem | Province list, building slots, air zone, supply node |
| `Data/map_modes_extended.json` | MapModeRegistry | Category, data source, shader params, UI config |
| `Data/city_lights.png` | DayNightSystem | Procedural generate from cities.json |
| `Data/border_splines.bin` | BorderShader + LabelRenderer | Precomputed Catmull-Rom control points |
| `Data/province_id_texture.png` | GPU Picking + Political Shader | provinces.bmp → GPU texture (V6'da hazır) |

---

## ÖZET VE KARAR MATRİSİ

### ✅ **Zaten Mükemmel / HOI4/CK3 Seviyesinde**
- Province bitmap sistemi (V6) - 16,290 province, RGB encoding
- Terrain sistemi - 16 kategori + shaded relief (V4)
- Supply network - 895 nodes, 1284 railways, gauge system
- Building system - 15 types, terrain limits
- Adjacency graph - 669 connections + 33 straits/canals
- Rivers - BMP → Vector, Douglas-Peucker
- LOD sistemi - 4 seviye (V4), spatial grid culling
- Camera - Pan/zoom/wrap, F-focus, exponential zoom
- Map modes - 7 temel mod çalışıyor
- Save/Load A==B - Tüm harita sistemleri verified
- Unique systems - Culture layer, Formables, Autonomy, Recognition, Climate, Migration, Politics

### 🔴 **KRİTİK - Hemen Yapılmalı (v1.0 öncesi)**
1. **Border SDF Shader** - CPU bottleneck çözümü, visual quality
2. **Gerstner Water Shader** - Immersion, HOI4/CK3 standardı
3. **Map Mode Expansion** - 7→20+ mod, gameplay depth

### 🟠 **ÖNEMLİ - v1.0 Sonrası Kısa Vadede**
4. **Strategic Regions** - Air zones, supply areas, AI planning
5. **GPU Picking + GPU Map Mode Data** - Performans, ölçeklenebilirlik
6. **Curved Labels** - UX, readability
7. **Day/Night + City Lights** - Visual polish
8. **Minimap V2** - UX, strategic overview

### 🔵 **İSTENİRLİ - v1.1+ Uzun Vadede**
9. **3D Globe View** - Optional, immersive
10. **Dynamic Border Overlays** - War fronts, claims, de jure
11. **Procedural Vegetation** - Eye candy, detail mode
12. **Weather Visualization** - Living world feel

---

## ROGUE WORLD'ÜN BENZERSİZ GÜÇLÜ YÖNLER (Korunmalı)

Bu sistemler **hiçbir rakip oyununda yok** veya **daha zayıf** - harita geliştirmelerinde bu sistemlerin verilerini map mode'larına expose et:

1. **Province Culture Layer** → Culture Map Mode (pie charts, mismatch contours) ✅ M46'da var
2. **Formable Nations** → Political Map Mode (potential formables highlight) ✅ M44'te var
3. **Autonomy/Resistance/Subjects** → Diplomatic/Social Map Mode (autonomy heatmap, resistance pulses) ✅ M45'te var
4. **Recognition System** → Diplomatic Map Mode (recognized/unrecognized overlay) ✅ M52'de var
5. **Climate System** → Strategic Map Mode (warming, tipping points, policies) ✅ M55'te var
6. **Migration/Refugees** → Social Map Mode (flow arrows, crisis zones) ✅ M56'da var
7. **Character/Politics Depth** → Political Map Mode (election proximity, opposition strength) ✅ M60-M64'te var
8. **Trade/Economy Depth** → Economic Map Mode (commodity flows, trade routes, central bank) ✅ M61'de var
9. **Negotiation/Summets** → Diplomatic Map Mode (active negotiations, summit locations) ✅ M62'de var
10. **War Politics** → Military Map Mode (war weariness, mediation, proxy support) ✅ M64'te var

---

**SON KARAR:** Rogue World'ün harita altyapısı **teknik olarak HOI4 NNS seviyesinde (V6)** ve **görsel olarak CK3 shaded relief seviyesinde (V4)**. Eksikler **rendering pipeline modernizasyonu** (SDF borders, Gerstner water, GPU picking) ve **map mode genişletmesi** (20+ mod) odaklı. Benzersiz gameplay sistemlerimiz (kültür, formable, autonomy, recognition, climate, migration, politics, trade, negotiation, war politics) map mode'larına entegre edilerek **rakip oyunlardan farklılaşan, daha derin bir harita deneyimi** yaratılmalı.

**Öncelik Sırası:** Border SDF → Water Shader → Map Mode Framework → Strategic Regions → GPU Picking → Curved Labels → Day/Night → Minimap V2 → (v1.1+) Globe, Dynamic Overlays, Vegetation, Weather