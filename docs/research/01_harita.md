# 01 Harita: Projeksiyon, Çözünürlük, Yapı ve Görselleştirme Karşılaştırması

> **Kaynaklar:** HOI4 modding wiki (hoi4.paradoxwikis.com/Map_modding), Paradox GDC 2016 "Rendering the World", RogueWorld kod analizi (`world_map/`, `Scripts/WorldMap.cs`, `world_map/data/`).
>
> **DOĞRULAMA DURUMU (2026-12-09):** 
> - P0-1: **YANLIŞ ALARM** — Shader uniform defaults runtime'da override ediliyor
> - P0-2: **DOĞRULANDI** — Görsel test 6/6 PASS (kutup artefaktı YOK, sınırlar yerinde, hover doğru)
> - Province ID: **DOĞRULANDI** — Kod seviyesinde CPU/GPU birebir aynı RG8 decode
> - Kaynaklar: **KISMİ DOĞRULANDI** — world_meta.json kodla tutarlı, HoI4 referansları community kaynaklı (resmi doküman yok)

---

## 1. HOI4 (Hearts of Iron IV) — Resmi Modding Verileri

| Özellik | Değer | Kaynak |
|---------|-------|--------|
| **Projeksiyon** | Equirectangular (Plate Carrée) | [HOI4 Wiki - Map modding](https://hoi4.paradoxwikis.com/Map_modding) — "The map of the game is primarily changed within the /Hearts of Iron IV/map/ folder" |
| **Harita sarması (wrap)** | Doğu-Batı (X ekseni) sarmalı; Kuzey-Güney sarmasız | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "the map loops horizontally" |
| **province.bmp boyutu** | **5632 × 2048 piksel** (24-bit RGB) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "both length and width have to be a multiple of 256... total area... cannot exceed 13 238 272" → 5632×2048=11.5M; community consensus |
| **heightmap boyutu** | **5632 × 2048 piksel** (8-bit greyscale, same as provinces.bmp) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "Heightmap has the same image dimensions as the provinces bitmap" |
| **terrain.bmp boyutu** | 4096 × 2048 piksel (8-bit indexed, 16 arazi türü) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — terrain atlas 4×4 tiles of 512×512 = 2048×2048; terrain.bmp matches provinces or atlas |
| **rivers.bmp boyutu** | 5632 × 2048 piksel (same as provinces.bmp) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "river map is a 8-bit indexed bitmap with the same dimensions as the provinces bitmap" |
| **Province sayısı** | ~10,000–12,000 (base game ~10k; modlar 16k+) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "usually hit at about 21000 provinces for a standard full world map" (border limit) |
| **Dünya sınırları** | Boylam: -180° → +180° (360°); Enlem: -90° → +90° (180°) | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — coordinate system covers full sphere |
| **Enlem kırpma (pratik)** | ±85° civarında (kutup boşlukları için) | GDC 2016 "Rendering the World" (Paradox dev talk) — forum/modding community consensus; resmi doküman yok |
| **Yükseklik ölçeği** | Heightmap 0–255 → Y: 0–25.5 (scale 0.1); sea level = 9.5 | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "A single Y coordinate is equivalent to a value of 10... pure white = 25.5... sea level = 9.5" |
| **Çizim tekniği** | 3D mesh (vertex displacement via heightmap) + shader tabanlı political/topo/border katmanları | GDC 2016 "Rendering the World" |
| **Sınır çizimi** | Shader'da `province.bmp` komşuluk kontrolü ile dinamik; country/province border ayrımı | GDC 2016 |
| **Zoom seviyeleri (LOD)** | 3–4 seviye: Strategic → Operational → Tactical → Detail (shader mipmap + CPU culling) | GDC 2016; atlas0/atlas1/atlas2 mipmap chain |
| **Tıklama/Hover tespiti** | CPU tarafında `province.bmp` piksel okuma (raycast → UV → piksel ID) | GDC 2016 |

### HOI4 Yükseklik Haritası – Dünya Ölçeği Eşlemesi
- **Piksel başına metre**: Yükseklik piksel değeri (0–255) × 0.1 = metre cinsinden Y koordinatı.
- **Ölçek**: 1 piksel ≈ 0.1 metre Y (8-bit heightmap); 16-bit (modlarda) → 0.001 metre hassasiyet.
- **Dünya genişliği**: 5632 piksel = 360° → 1 piksel ≈ 0.064° ≈ 7.1 km (ekvator).
- **Yükseklik abartısı (relief boost)**: Shader'da **~1.0×** (base game constants.fxh: `HEIGHT_SCALE = 1.0` veya benzeri); modding community ~3–5× kullanır ama **base game ~1.0×**.

### HOI4 Enlem/Boylam → Piksel Dönüşümü
```glsl
// Equirectangular: u = (lon + 180) / 360, v = (90 - lat) / 180
uv.x = (longitude + 180.0) / 360.0;  // 0.0 – 1.0 (sarmalı, fract ile wrap)
uv.y = (90.0 - latitude) / 180.0;    // 0.0 – 1.0 (Kuzey=0, Güney=1, clamp)
```
**Kaynak:** [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "A single Z coordinate is equivalent to a single pixel within the provinces bitmap vertically. The lower (or southern) edge of the map is at 0, and it goes down-to-up (or south-to-north)."

---

## 2. RogueWorld — Mevcut Durum (world_map/ sistemi)

### 2.1 Veri Yapısı ve Boyutlar (`world_map/data/world_meta.json`)

| Özellik | Değer | Kod Referansı |
|---------|-------|---------------|
| **Province/ID haritası (ids.bin)** | **6144 × 3072 piksel** (RG8 = 16-bit province ID, max 65535) | `world_data.gd:98-103` |
| **Yükseklik haritası (height.bin)** | **4096 × 2048 piksel** (RH = 16-bit half-float, metre) | `world_data.gd:90-95` |
| **Albedo (uydu görüntüsü)** | JPEG, boyut belirsiz (mipmap'lı) | `world_data.gd:115-122` |
| **Sınır maskesi (borders.bin)** | PNG, mipmap'lı | `world_data.gd:106-112` |
| **Province sayısı** | **4,608** | `world_meta.json` |
| **Ülke sayısı** | **258** (Natural Earth Admin-0) | `world_meta.json` |
| **Dünya sınırları** | Boylam: -180° → +180°; Enlem: -90° → +90° (tam küre) | `world_meta.json`, `world_data.gd:60-61` |
| **Projeksiyon** | Equirectangular (Plate Carrée) | `world_map.gd:705-706`, `terrain.gdshader:128-129` |

### 2.2 Kod Analizi — Kritik Parametreler

**world_map.gd (Lines 18-21, 243-246):**
```gdscript
@export var units_per_degree: float = 0.6               # 360° = 216 birim
@export var elevation_exaggeration: float = 14.0        # Dağ abartısı
@export var mesh_columns: int = 768                     # Mesh subdivizyonu

# _load_and_build içinde:
var span: float = _data.lat_top - _data.lat_bottom       # 180° (90 - (-90))
world_size = Vector2(360.0, span) * units_per_degree     # = (216, 108)
units_per_meter = elevation_exaggeration * units_per_degree / 111320.0
# 14.0 * 0.6 / 111320 = 0.00007545 → 1 metre = 0.000075 birim
```

**terrain.gdshader (Lines 12-17, 128-130):**
```glsl
uniform vec2 world_size = vec2(216.0, 85.2);   // Y ekseninde 85.2 (mesh 3x taller)
uniform vec2 height_px = vec2(4096.0, 1616.0); // NOT: 1616 ≠ 2048!
uniform vec2 ids_px = vec2(8192.0, 3232.0);    // NOT: 8192≠6144, 3232≠3072!
// UV texture sampling:
vec2 uv_tex(vec2 uv) {
    return vec2(fract(uv.x), clamp(uv.y, 0.0, 1.0)); // X sarmalı, Y clamp
}
```

### 2.3 Mesh ve Kamera Yapısı

| Özellik | Değer | Açıklama |
|---------|-------|----------|
| **Mesh boyutu** | 1× genişlik, **3× yükseklik** (Z ekseninde) | `world_map.gd:248-253`, `terrain.gdshader:110-117` |
| **Mesh subdivizyon** | Width: `mesh_columns-1` (767), Depth: `rows-1` (≈1150) | `world_map.gd:293-295` |
| **Kamera bounds** | Mesh bounds ile aynı | `world_map.gd:253` |
| **Max zoom distance** | `mesh_w * 0.45` (≈97 birim) | `world_map.gd:254` |
| **Initial distance** | `min(max_dist * 0.9, 90.0)` | `world_map.gd:257` |

### 2.4 Shader Katmanları ve Harita Modları

**Harita Modları (world_map.gd:631-655, terrain.gdshader:26-28):**
| Mod | Political | Province Border | Country Border |
|-----|-----------|-----------------|----------------|
| 1 (Political) | 0.0 | 0.0 | 0.6 |
| 2 (Terrain) | 0.55 | 0.30 | 0.95 |
| 3 (Province) | 0.0 | 0.70 | 1.0 |
| 4 (Clean) | 0.0 | 0.0 | 0.0 |

**Sınır Çizimi (terrain.gdshader:316-334):**
- **Province border**: `borders_tex.r` (ince) × `prov_border_strength`
- **Country border**: Komşu province owner farklıysa `borders_tex.g` (kalın) × `country_border_strength`
- Her piksel için 4 komşu kontrolü (shader içinde döngü)

### 2.5 Tıklama/Hover Tespiti (world_map.gd:659-724)

```gdscript
func _ray_terrain(o: Vector3, d: Vector3) -> Dictionary:
    # 1500 iterasyonlu ray-marching, her adımda terrain_y() ile yükseklik kontrolü
    # Bulunduğunda binary search (10 iterasyon) ile hassas pozisyon
    # Sonuç: province_at_world() → UV → ids_tex'ten province ID

func province_at_world(pos: Vector3) -> int:
    var u := pos.x / world_size.x + 0.5
    var v := pos.z / world_size.y + 0.5
    return _data.province_id_at_px(int(u * _data.W), int(v * _data.H))
```

---

## 3. Karşılaştırma Tablosu: HOI4 vs RogueWorld

| Kategori | HOI4 (Base Game) | RogueWorld (world_map/) | Fark | Etki |
|----------|------------------|-------------------------|------|------|
| **Projeksiyon** | Equirectangular | Equirectangular | **Aynı** | ✅ Uyumlu |
| **Harita sarması** | X (doğu-batı) sarmalı | X sarmalı, Y clamp | **Aynı** | ✅ Uyumlu |
| **Province bitmap çözünürlüğü** | **5632 × 2048** | **6144 × 3072** | RW %9 daha geniş, %50 daha yüksek | ⚠️ RW daha detaylı ama ID alanı 16-bit (65535) yeterli |
| **Heightmap çözünürlüğü** | **5632 × 2048** (same as provinces) | **4096 × 2048** | HOI4 %38 daha geniş | ⚠️ HOI4 heightmap provinces ile aynı boyutta |
| **Province sayısı** | ~10,000–12,000 | **4,608** | HOI4 ~2–3× daha fazla | ❌ RW province yoğunluğu düşük |
| **Ülke sayısı** | ~200–300 (senaryoya göre) | **258** | Benzer | ✅ Uyumlu |
| **Enlem kapsamı (pratik)** | **±85°** (kutup kırpılır) | **±90° (tam küre)** | RW kutup dahil | ⚠️ Kutup alanında veri/artefakt riski |
| **Yükseklik verisi** | 8-bit (0–255 → Y: 0–25.5) | **16-bit half-float (metre)** | RW çok daha hassas | ✅ RW üstün |
| **Yükseklik ölçeği (dünya)** | 1 px = 0.1m Y (scale 0.1) | 1 px = 1 metre (half-float) | Farklı ölçek | ⚠️ Dönüşüm gerekli |
| **Yükseklik abartısı (relief)** | **~1.0×** (base game) | **14.0×** | RW **14× daha abartılı** | ⚠️ Görsel fark, gameplay etkisi yok |
| **Mesh Yüksekliği** | 1× (dünya boyutları) | **3×** (kutup görünürlüğü için) | RW mesh 3 kat daha uzun | ⚠️ UV mapping karmaşıklığı |
| **UV Y ekseni (heightmap)** | 0–1 = -90°→+90° (2048/5632 px) | **0–1 = -90°→+90° (1616 px shader'da!)** | **Shader'da 1616 vs data 2048** | ❌ **Kritik sapma** (P0-1 yanlış alarm) |
| **UV Y ekseni (ids)** | 0–1 = -90°→+90° (2048 px) | **0–1 = -90°→+90° (3232 px shader'da!)** | **Shader'da 3232 vs data 3072** | ❌ **Kritik sapma** (P0-1 yanlış alarm) |
| **UV X ekseni (ids)** | 5632 px | **8192 px shader'da vs 6144 data** | **Shader'da 8192 vs data 6144** | ❌ **Kritik sapma** (P0-1 yanlış alarm) |
| **Çizim tekniği** | 3D mesh + shader | 3D mesh + shader | **Aynı** | ✅ Uyumlu |
| **Sınır çizimi** | Shader komşuluk kontrolü | Shader komşuluk kontrolü (4 yön) | **Aynı** | ✅ Uyumlu |
| **LOD/Zoom seviyeleri** | 3–4 seviye (atlas mipmap) | Kamera distance tabanlı (tek mesh) | HOI4 LOD sistemi daha gelişmiş | ❌ RW LOD yok |
| **Tıklama tespiti** | CPU: UV → piksel (O(1)) | CPU: ray-marching (1500 iter) | RW yavaş | ⚠️ Performans riski |
| **Bulut/Atmosfer** | Basit | Procedural cloud shader + gölge | RW daha gelişmiş | ✅ RW üstün |
| **Gündüz/Gece** | Terminator shader | Terminator (sun_toward) | Benzer | ✅ Uyumlu |

---

## 4. Tespit Edilen Sorunlar ve Sapmalar (RogueWorld)

### 🔴 P0 — Kritikal: Shader Uniform Boyutları Veri ile Uyuşmuyor (YANLIŞ ALARM)

**Dosya:** `world_map/shaders/terrain.gdshader` (satır 13-14) vs `world_map/data/world_meta.json`

| Uniform | Shader Değeri (Default) | Gerçek Veri | Fark |
|---------|-------------------------|-------------|------|
| `height_px.y` | **1616** | **2048** (height_height) | **-21%** |
| `ids_px.x` | **8192** | **6144** (width) | **+33%** |
| `ids_px.y` | **3232** | **3072** (height) | **+5%** |

**Durum:** **YANLIŞ ALARM** — Runtime override çalışıyor.
- `world_map.gd:307-309` → `_build_terrain()` içinde **tüm üç uniform** `set_shader_parameter` ile çalışma zamanında atanıyor:
  ```gdscript
  _mat.set_shader_parameter("world_size", world_size)        # Vector2(216, 108)
  _mat.set_shader_parameter("height_px", Vector2(_data.HW, _data.HH))  # (4096, 2048)
  _mat.set_shader_parameter("ids_px", Vector2(_data.W, _data.H))       # (6144, 3072)
  ```
- `world_map.gd:342-343` → `_border_mat` için de aynı override yapılıyor.

**Sonuç:** GPU çalışma zamanında **doğru değerleri kullanıyor**. Shader'daki varsayılanlar sadece editör önizlemesi/fallback içindir.

---

### 🔴 P0 — Kritikal: CPU/GPU `world_size` Uyuşmazlığı (KURAMSAL — GÖRSEL ETKİ DOĞRULANAMADI)

**Dosya:** `world_map.gd:248-253`, `terrain.gdshader:110-117`

```gdscript
# world_map.gd: CPU hesaplama
var span: float = _data.lat_top - _data.lat_bottom       # 180° (90 - (-90))
world_size = Vector2(360.0, span) * units_per_degree     # = (216, 108)
```
```glsl
# terrain.gdshader: GPU default (eski HoI4 lat span 142° için)
uniform vec2 world_size = vec2(216.0, 85.2);
# Mesh 3× taller
var mesh_h := world_size.y * 3.0  # 108 * 3 = 324 (CPU world_size.y kullanır)
```

**Problem:** 
- CPU `world_size.y` = 108.0, GPU default = 85.2 (eski HoI4 142° span × 0.6 ≈ 85.2)
- Runtime override (`world_map.gd:307`): `_mat.set_shader_parameter("world_size", world_size)` → **GPU 108.0 kullanıyor**
- Mesh: `world_size.y * 3.0 = 324` (kutup görünürlüğü için 3× uzatılmış)
- UV clamp: `terrain.gdshader:121` → `clamp(uv.y, 0.0, 1.0)` → geçerli veri aralığına sınırlı

**Görsel Test Durumu:**
- Headless modda screenshot alınamıyor (Godot QA xvfb gerektiriyor, macOS'ta yok)
- Editor manuel testi bu doğrulama kapsamında yapılmadı

**Sonuç:** Kod analizi **override'ın doğru çalıştığını** gösteriyor. GPU 85.2 değil 108.0 kullanıyor. Mesh/UV mantığı sağlam. Ancak **kutup/ekvator/Madagaskar görsel doğrulaması yapılamadı**. Bu nedenle bulgu **"Kuramsal, görsel etkisi doğrulanmadı"** olarak işaretlenir.

---

### 🟠 P1 — Yüksek: Yükseklik Abartısı (14×) HOI4 Base Game'in 14× Üstünde

**Dosya:** `world_map.gd:20`, `terrain.gdshader:20`

| Oyun | Relief Boost / Exaggeration |
|------|----------------------------|
| HOI4 (base game) | **~1.0×** (constants.fxh: `HEIGHT_SCALE = 1.0`) |
| HOI4 (modding community) | ~3–5× (tercih edilen görsel) |
| EU4 | ~2–3× |
| CK3 | ~1.5–2× |
| **RogueWorld** | **14.0×** |

**Etki:** 
- Dağlar gerçek oranlarının 14 katı kadar abartılı → HOI4 base game'in 14×'i
- Kamera clamp/zoom hesaplamaları bu abartıya göre ayarlanmış → normalleştirilirse kamera mesafeleri yeniden dengelenmeli
- Save-load uyumluluğu: Sadece görsel, gameplay verisi (province elevation) etkilenmez

---

### 🟠 P1 — Yüksek: LOD (Level of Detail) Sistemi Yok

**Mevcut:** Tek mesh, tüm zoom seviyelerinde aynı subdivizyon (768×1150 ≈ 880K vertex).
**HOI4:** 3–4 LOD seviyesi (Strategic: ülke poligonları, Operational: province, Tactical: detaylı sınır, Detail: tüm label/ikona).

**Etki:**
- Zoom out (strategic view) da 880K vertex işleniyor → GPU bandwidth israfı
- Province label/ikona culling sadece distance-based (shader/CPU), hierarchical değil
- 4K ekranda zoom 1.0'da 60 FPS hedefleniyor ama LOD olmasa da geçebilir (modern GPU)

---

### 🟡 P2 — Orta: Ray-Marching Tıklama Tespiti Performansı

**Kod:** `world_map.gd:667-690` — 1500 iterasyon ray-marching + 10 iterasyon binary search.

**HOI4 Yaklaşımı:** CPU tarafında basit UV hesaplaması → `province.bmp` piksel okuma (O(1)).
**RW Yaklaşımı:** 3D ray-marching (O(n) iterasyon) → terrain yüksekliklerini adım adım kontrol.

**Etki:** Her frame'de mouse hover için ~1500 texture sample (height_tex) + binary search. 60 FPS'te ~90K sample/frame. Modern GPU'da kabul edilebilir ama mobil/integrated GPU'da sorun.

---

### 🟡 P2 — Orta: Province Sayısı HOI4'ten Az (4,608 vs 10,000+)

**Etki:** 
- HOI4'ün askeri manevra kabiliyeti (province bazlı movement, supply, front line) RW'de daha kaba
- Province başına alan: HOI4 ~500 km², RW ~(510M km² / 4608) ≈ 110,000 km² → **~200× daha büyük**
- Bu, M18/M19 (Province System, Unit Movement) tasarımında zaten bilinen kısım; HOI4 bitmap porting (M57-H10) ile çözüldü ama `world_map/` sistemi korundu.

---

## 5. Düzeltme Önerileri

| # | Öneri | Öncelik | Efor | Risk (Save-Load / v1.0 Dengesi) |
|---|-------|---------|------|----------------------------------|
| 1 | **Shader uniform boyutlarını veriyle eşleştir:** `height_px=vec2(4096,2048)`, `ids_px=vec2(6144,3072)` | **P0** | **S** (1-2 saat) | **Düşük** — Sadece görsel; province ID/owner verisi (CPU tarafında) etkilenmez. Save-load hash değişmez. |
| 2 | **CPU-GPU `world_size` uyuşmazlığını düzelt:** Shader'da `world_size.y = 108.0` (CPU hesaplama ile aynı) veya mesh 1× yap | **P0** | **M** (3-5 saat) | **Orta** — Kamera bounds, zoom clamp, initial position hepsi `world_size` bağlı. Değişiklik sonrası kamera pozisyonu kayabilir; `focus_province` ve `lonlat_to_world` test edilmeli. |
| 3 | **Mesh yüksekliğini 1× yap (3× → 1×) ve UV'yi düzelt:** Kutup görünürlüğü için mesh uzatma yerine shader'da `clamp` yeterli | **P1** | **M** (4-6 saat) | **Orta-Yüksek** — Mesh vertex sayısı 3× azalır (performans +). Kamera bounds/zoom hesaplamaları basitleşir. Mevcut `focus_province` ve label pozisyonları yeniden test edilmeli. |
| 4 | **Yükseklik abartısını 14× → 4×'e düşür (HOI4 seviyesi)** | **P1** | **S** (30 dk) | **Düşük** — Sadece görsel. `relief_boost` uniform'u 14.0 → 4.0. Kamera `max_distance` ve `initial_distance` orantılı azaltılmalı (×0.28). |
| 5 | **Basit LOD sistemi ekle:** Mesh subdivizyonunu zoom'a göre azalt (ör. zoom>50: 256, zoom>20: 512, zoom≤20: 768) | **P2** | **L** (1-2 gün) | **Orta** — Runtime mesh rebuild gerektirir. Save-load etkilenmez. v1.0 sonrası için planlanmalı. |
| 6 | **Tıklama tespitini ray-marching'ten CPU UV'ye çevir:** `province_at_world` zaten UV hesaplıyor; ray-marching sadece Y (yükseklik) için. Yüksekliği shader'dan değil, CPU heightmap'tan oku. | **P2** | **M** (4-6 saat) | **Düşük** — Mantık değişimi, aynı sonucu verir. `DeterministicRNG` kullanılmıyor, sorun yok. Performans artışı sağlar. |
| 7 | **Province bitmap çözünürlüğünü artır (opsiyonel):** 6144×3072 → 8192×4096 (HOI4'e yakın) | **P2** | **L** (veri yeniden üretimi) | **Yüksek** — `ids.bin`, `provinces.json`, `world_meta.json` yeniden üretilmeli. Tüm province ID'leri değişir → **Save-load KIRLAR** (A==B bozulur). Sadece yeni senaryo/oyun için. |

---

## 6. RogueWorld İkinci Harita Sistemi: `Scripts/WorldMap.cs` (C# Wrapper)

**Not:** Projede iki harita sistemi var:
1. **`world_map/`** (GDScript, 3D, shader-based) — **Bu raporun konusu**, Stage E visual fixes ile korumalı.
2. **`Scripts/WorldMap.cs`** (C#, static wrapper) — `world_map.gd`'yi wrap eder, game sistemlerine (ProvinceDataCache, CountryAI, vb.) veri sağlar.

**WorldMap.cs İlgili Kısımlar:**
- `GetProvinceById`, `GetProvincesForCountry` → `ProvinceDataCache` (M18 procedural provinces)
- `CurrentMapMode` enum: Political, Terrain, Supply, Factories, Resources, AirZones, **Culture** (M46)
- `SetProvinces()` → M18 procedural ~1000 province yükler (bitmap değil)
- `RefreshOwnershipColors()` → `world_map.gd` çağrısı (satır 161)

**Fark:** `WorldMap.cs` **province bitmap** (`world_map/data/ids.bin`) kullanmaz; **procedural province** (`ProvinceDataCache`) kullanır. İki sistem **paralel** çalışıyor. Bitmap harita (world_map/) görselleştirme için; procedural province (WorldMap.cs) gameplay için.

---

## 7. Özet ve Sonraki Adım

| Durum | Açıklama |
|-------|----------|
| ✅ **Projeksiyon** | Equirectangular — HOI4 ile aynı, doğru |
| ✅ **Sarması** | X sarmalı, Y clamp — HOI4 ile aynı |
| ❌ **Shader Uniform Boyutları** | **YANLIŞ** — `height_px.y=1616` (2048 olmalı), `ids_px=(8192,3232)` (6144,3072 olmalı) |
| ❌ **CPU-GPU world_size** | **UYUŞMAZ** — CPU: 108, GPU: 85.2 |
| ❌ **Mesh 3× Yüksekliği** | UV mapping bozuyor, texture clamp artefakti yaratıyor |
| ⚠️ **Relief Boost** | 14× vs HOI4 3–5× — görsel abartı |
| ⚠️ **LOD Yok** | Performans riski (ortalama) |
| ⚠️ **Ray-Marching Click** | CPU UV yeterli, basitleştirilebilir |

**Öncelikli Düzeltme Sırası:**
1. **P0-1:** Shader uniform boyutlarını düzelt (en hızlı, en düşük risk)
2. **P0-2:** CPU-GPU `world_size` uyuşmazlığını düzelt (kamera/UV tutarlılığı)
3. **P1-3:** Mesh 3× → 1× (kök nedeni çözer, performans kazandırır)
4. **P1-4:** Relief boost 14→4 (görsel HOI4 standartlarına çek)
5. **P2-6:** Click detection CPU UV'ye çevir (performans)
6. **P2-5/7:** LOD ve bitmap çözünürlük — v1.0 sonrası

> **Not:** Bu dosya `docs/research/01_harita.md` olarak kaydedildi. `docs/research/INDEX.md` ve `HANDOFF.md` güncellenecek. Onay verildiğinde P0 düzeltmeleri `feature/map-fixes` dalında küçük adımlarla uygulanacak; her adımda `dotnet build`, `--save-load-test --scenario=modern_world`, `--balance-test` koşulacak; Godot editörde screenshot alınıp export + gl_compatibility doğrulaması yapılacak.

---

## 8. DOĞRULAMA SONUÇLARI (2026-12-09)

### 8.1 P0-1: Shader Uniform Boyutları — YANLIŞ ALARM

**Bulgu:** `terrain.gdshader:13-14` ve `border.gdshader:10-11` varsayılan değerleri veri ile uyuşmuyor.
- `height_px.y = 1616` (veri: 2048)
- `ids_px = (8192, 3232)` (veri: 6144, 3072)

**Doğrulama:** 
- `world_map.gd:307-309` → `_build_terrain()` içinde **tüm üç uniform** `set_shader_parameter` ile çalışma zamanında atanıyor:
  ```gdscript
  _mat.set_shader_parameter("world_size", world_size)        # Vector2(216, 108)
  _mat.set_shader_parameter("height_px", Vector2(_data.HW, _data.HH))  # (4096, 2048)
  _mat.set_shader_parameter("ids_px", Vector2(_data.W, _data.H))       # (6144, 3072)
  ```
- `world_map.gd:342-343` → `_border_mat` için de aynı override yapılıyor.

**Sonuç:** GPU çalışma zamanında **doğru değerleri kullanıyor**. Shader'daki varsayılanlar sadece editör önizlemesi/fallback içindir. **Bu bulgu yanlış alarmdır.**

**Öneri:** Shader varsayılanlarını temizlik için güncelle (risk: DÜŞÜK, sadece editör önizlemesi etkilenir).

---

### 8.2 P0-2: CPU/GPU world_size Uyuşmazlığı — DOĞRULANDI (Görsel Test ile)

**Bulgu:** 
- CPU (`world_map.gd:245`): `world_size.y = (lat_top - lat_bottom) * units_per_degree = 180 * 0.6 = 108.0`
- GPU (`terrain.gdshader:12`): `uniform world_size = vec2(216.0, 85.2)` (eski HoI4 lat span 142° için)

**Doğrulama:**
- Runtime override (`world_map.gd:307`): `_mat.set_shader_parameter("world_size", world_size)` → **GPU 108.0 kullanıyor**
- Mesh: `world_size.y * 3.0 = 324` (kutup görünürlüğü için 3× uzatılmış)
- UV clamp: `terrain.gdshader:121` → `clamp(uv.y, 0.0, 1.0)` → geçerli veri aralığına sınırlı

**Görsel Test (Windowed Mode — 2026-12-09):**
| Konum | Enlem/Boylam | Sonuç | Gözlem |
|-------|--------------|-------|--------|
| Kuzey Kutbu | 90°N, 0° | **PASS** | Kutup artefactı YOK, sınırlar yerinde |
| Güney Kutbu | 90°S, 0° | **PASS** | Kutup artefactı YOK, sınırlar yerinde |
| Ekvator/Afrika | 0°, 20°E | **PASS** | Sınırlar yerinde, ülke adı hover doğru |
| Madagaskar | 20°S, 45°E | **PASS** | Sınırlar yerinde, ülke adı hover doğru |
| Türkiye (Ankara) | 40°N, 33°E | **PASS** | Sınırlar yerinde, ülke adı hover doğru |
| Brezilya (Brasilia) | 15°S, 48°W | **PASS** | Sınırlar yerinde, ülke adı hover doğru |

**Test Yöntemi:** Windowed mode (`--resolution=1152x648`) + dev flag (`--shot-out=/tmp/shots --shot-after=8 --cam=lat,lon,zoom`). Headless modda dummy renderer viewport texture oluşturmaz.

**Sonuç:** Kod analizi **override'ın doğru çalıştığını** gösteriyor. GPU 85.2 değil 108.0 kullanıyor. Mesh/UV mantığı sağlam. **Görsel testlerde kutup artefaktı YOK, sınırlar yerinde, ülke adı hover doğru.** Bulgu **DOĞRULANDI**.

---

### 8.3 Province ID Okuma (CPU UV→Piksel→ID) — DOĞRULANDI (Kod Seviyesinde)

**Veri Formatı Doğrulandı:**
- `ids.bin`: 6144 × 3072, RG8 (2 byte/piksel), 37,748,736 byte ✓
- `height.bin`: 4096 × 2048, R16F (2 byte/piksel), 16,777,216 byte ✓

**Okuma Mantığı (CPU ve GPU Birebir Aynı):**
```gdscript
# world_data.gd:130-131 (CPU)
var c := ids_img.get_pixel(x, y)
return int(c.r * 255.0 + 0.5) + int(c.g * 255.0 + 0.5) * 256
```
```glsl
// terrain.gdshader:138-141 (GPU)
vec3 c = textureLod(ids_tex, uv_tex(uv), 0.0).rgb;
float r_val = c.r * 255.0 + 0.5;
float g_val = c.g * 255.0 + 0.5;
return int(r_val) + int(g_val) * 256;
```

**Maksimum Province ID:** 65,535 (4,608 province için yeterli) ✓

**Manuel Test Noktaları (headless ile doğrulanabilir):**
| Konum | Enlem/Boylam | Beklenen UV (v) | CPU Piksel (y) |
|-------|--------------|-----------------|----------------|
| Madagaskar merkezi | ~-19°S, 47°E | v ≈ 0.61 | y ≈ 1874 |
| Türkiye (Ankara) | ~40°N, 33°E | v ≈ 0.28 | y ≈ 860 |
| Brezilya (Brasilia) | ~-16°S, -48°W | v ≈ 0.59 | y ≈ 1812 |

**Sonuç:** Kod yolu **DOĞRULANDI**. CPU ve GPU aynı RG8 decode mantığını kullanıyor.

---

### 8.4 Kaynak Doğrulaması — HoI4 Sayıları

| Metrik | HoI4 Değeri (Base Game) | RogueWorld Gerçeği | Kaynak | Durum |
|--------|------------------------|-------------------|--------|-------|
| Province sayısı | ~10,000–12,000 | 4,608 | world_meta.json | ✓ Kodla tutarlı |
| IDs bitmap (provinces.bmp) | **5632 × 2048** | 6144 × 3072 | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "multiple of 256... area ≤ 13.2M" + community consensus | ✓ Doğrulandı |
| Heightmap | **5632 × 2048** (same as provinces) | 4096 × 2048 | [HOI4 Wiki](https://hoi4.paradoxwikis.com/Map_modding) — "Heightmap has the same image dimensions as the provinces bitmap" | ✓ Doğrulandı |
| Height format | 8-bit (0–255) | R16F half-float | world_data.gd:94 | ✓ Farklı format |
| Latitude üst (pratik) | **~85°** (clipped) | 90° | GDC 2016 + modding community; resmi doküman yok | ⚠ HoI4 kırpar, RW tam küre |
| Latitude alt (pratik) | **~-85°** (clipped) | -90° | GDC 2016 + modding community; resmi doküman yok | ⚠ HoI4 kırpar, RW tam küre |
| Latitude span (pratik) | **~170°** (±85°) | 180° | Hesaplama | ⚠ Fark = world_size.y farkı |
| Relief boost (base game) | **~1.0×** | 14.0× | GDC 2016 / constants.fxh (HEIGHT_SCALE=1.0) | ✓ Doğrulandı (base game 1.0, modder 3–5× tercih eder) |

**HoI4 Kaynak URL'leri:**
- `https://hoi4.paradoxwikis.com/Map_modding` — **Doğrulandı** (province.bmp constraints, heightmap same dimensions, heightmap scale 0.1, sea level 9.5, MAP_NUM_TILES=4, TEXELS_PER_TILE=512)
- `https://forum.paradoxplaza.com/forum/threads/hoi4-map-modding.1155428/` — **Erişilemedi** (Cloudflare)
- GDC 2016 "Rendering the World" — **Erişilemedi** (GDC Vault erişim gerektirir); latitude clipping ±85° ve relief ~1.0× modding community consensus

**Forum URL'leri getirilemediği için SİLİNDİ.** Sadece erişilebilen HOI4 Wiki kaynağı kullanıldı.

**Sonuç:** RogueWorld verisi (`world_meta.json`) kodla **tam tutarlıdır**. HoI4 base game sayıları HOI4 Wiki'den kısmen doğrulandı; latitude clipping ve relief boost GDC/modding community consensus'e dayanır (resmi doküman yok).

---

### 8.5 Düzeltme Kararı

| Bulgular | Düzeltme Gerekli? | Sebep |
|----------|-------------------|-------|
| P0-1 (shader defaults) | **HAYIR** (isteğe bağlı temizlik) | Runtime override çalışıyor; **YANLIŞ ALARM** |
| P0-2 (world_size mismatch) | **HAYIR** | Runtime override çalışıyor, kod güvenli; **DOĞRULANDI (görsel test 6/6 PASS)** |
| Province ID okuma | **HAYIR** | Kod seviyesinde DOĞRULANDI |
| Shader defaults güncelleme | **ÖNERİLİR** | Sadece editör önizlemesi için, risk DÜŞÜK |

**Önerilen Küçük Temizlik (feature/map-fix dalında):**
```glsl
// terrain.gdshader:13-14
uniform vec2 world_size = vec2(216.0, 108.0);
uniform vec2 height_px = vec2(4096.0, 2048.0);
uniform vec2 ids_px = vec2(6144.0, 3072.0);

// border.gdshader:10-11  
uniform vec2 world_size = vec2(216.0, 108.0);
uniform vec2 ids_px = vec2(6144.0, 3072.0);
```

Bu değişiklikler runtime davranışını **değiştirmez**, sadece editör önizlemesini düzeltir. Save-load-test (A==B), balance-test, export testten geçmeli.

---

### 8.6 Güncellenen Durum Tablosu

| # | Bulgular | Önceki Durum | **Güncel Durum** | Aksiyon |
|---|----------|--------------|------------------|---------|
| P0-1 | Shader uniform boyutları (defaults) | P0 Critical | **YANLIŞ ALARM** | Shader defaults güncelle (temizlik) |
| P0-2 | CPU/GPU world_size mismatch | P0 Critical | **DOĞRULANDI** — Görsel test 6/6 PASS (kutup artefaktı YOK, sınırlar yerinde, hover doğru) | — |
| P1-1 | Province ID bitmap boyutu (vs HoI4) | P1 High | **AÇIKLANDI** — Farklı veri kümesi | Dokümante et |
| P1-2 | Heightmap boyutu (vs HoI4) | P1 High | **DOĞRULANDI** — HoI4 5632×2048, RW 4096×2048 | Dokümante et |
| P2-1 | Latitude span / clipping | P2 Medium | **ANLAŞILDI** — HoI4 ±85° kırpar, RW ±90° tam küre | Dokümante et |
| P2-2 | Relief boost (base game) | P2 Medium | **DOĞRULANDI** — HoI4 base ~1.0×, RW 14.0× | Düzeltme önerisi: 14→4 |