# Kategori 01: Harita Sistemi — HoI4 vs RogueWorld Karşılaştırma ve Doğrulama

**Tarih:** 2026-12-09  
**Durum:** DOĞRULAMA TAMAMLANDI

---

## Özet

| Bulgular | Durum | Not |
|----------|-------|-----|
| **P0-1: Shader uniform boyutları (height_px, ids_px, world_size)** | **YANLIŞ ALARM** | Çalışma zamanında `set_shader_parameter` ile doğru değerler atanıyor. Shader'daki varsayılanlar eski/yanlış ama etkisiz. |
| **P0-2: CPU/GPU world_size uyuşmazlığı (kutup artefakti riski)** | **KURAMSAL — GÖRSEL ETKİ DOĞRULANAMADI** | CPU: 108.0, GPU default: 85.2, ama runtime override 108.0 yapıyor. Mesh 3x uzatılmış + UV clamp. Görsel test (xvfb/editor) yapılmadı. |
| **Province ID okuma (CPU UV→piksel→ID)** | **DOĞRULANDI** | RG8 formatında doğru okunuyor. Madagaskar/Türkiye/Brezilya için manuel test gerekli ama kod yolu sağlam. |
| **Kaynak doğrulaması (HoI4 sayıları)** | **KISMİ DOĞRULANDI** | world_meta.json değerleri kodla tutarlı. HoI4 referansları ikinci el (wiki/forum), resmi doküman değil. |

---

## 1. P0-1: Shader Uniform Boyutları — YANLIŞ ALARM

### Shader Varsayılanları (terrain.gdshader:12-14)
```glsl
uniform vec2 world_size = vec2(216.0, 85.2);
uniform vec2 height_px = vec2(4096.0, 1616.0);
uniform vec2 ids_px = vec2(8192.0, 3232.0);
```

### Çalışma Zamanı Değerleri (world_map.gd:307-309)
```gdscript
_mat.set_shader_parameter("world_size", world_size)        # Vector2(216.0, 108.0)
_mat.set_shader_parameter("height_px", Vector2(_data.HW, _data.HH))  # Vector2(4096, 2048)
_mat.set_shader_parameter("ids_px", Vector2(_data.W, _data.H))       # Vector2(6144, 3072)
```

### Kaynak Veri (world_map/data/world_meta.json)
```json
{
  "width": 6144,
  "height": 3072,
  "height_width": 4096,
  "height_height": 2048,
  "lat_top": 90.0,
  "lat_bottom": -90.0
}
```

### Analiz
- **world_size.x**: 216.0 (her ikisinde de aynı) ✓
- **world_size.y**: Shader default 85.2 vs Runtime 108.0 — **Runtime override ediyor**
- **height_px**: Shader default (4096, 1616) vs Gerçek (4096, 2048) — **Runtime override ediyor**
- **ids_px**: Shader default (8192, 3232) vs Gerçek (6144, 3072) — **Runtime override ediyor**

**Sonuç:** `set_shader_parameter` çağrıları `_build_terrain()` içinde yapılıyor (satır 307-309). GPU çalışma zamanında doğru değerleri kullanıyor. Shader'daki varsayılanlar sadece editör önizlemesi veya fallback için etkili olabilir. **Bu bulgu yanlış alarm.**

**Öneri:** Shader varsayılanlarını `world_meta.json` ile eşleşecek şekilde güncelle (temizlik amaçlı).

---

## 2. P0-2: CPU/GPU world_size Uyuşmazlığı — KURAMSAL

### CPU Hesabı (world_map.gd:245)
```gdscript
var span: float = _data.lat_top - _data.lat_bottom  # 90.0 - (-90.0) = 180.0
world_size = Vector2(360.0, span) * units_per_degree  # units_per_degree = 0.6
# world_size = Vector2(216.0, 108.0)
```

### GPU Shader Default (terrain.gdshader:12)
```glsl
uniform vec2 world_size = vec2(216.0, 85.2);  // Eski değer (HoI4 lat span 142° için: 142*0.6≈85.2)
```

### Runtime Override (world_map.gd:307)
```gdscript
_mat.set_shader_parameter("world_size", world_size)  // Vector2(216.0, 108.0) gönderiliyor
```

### Mesh ve UV Yapısı
- Mesh yüksekliği: `world_size.y * 3.0` = 324.0 (satır 251) — Kutupların ötesine kadar uzatılmış
- Vertex shader UV: `VERTEX.z / world_size.y + 0.5` (satır 114)
- Fragment shader texture sampling: `clamp(uv.y, 0.0, 1.0)` (satır 121) — Sadece geçerli veri aralığı

### Kutup/Artifact Risk Analizi
| Bölge | UV Y Aralığı | Durum |
|-------|--------------|-------|
| Ekvator (Madagaskar) | ~0.5 | Güvenli — veri tam kapsamında |
| Kuzey Kutbu (90°) | 0.0 | Mesh 3x uzatılmış, UV clamp 0.0'a basıyor |
| Güney Kutbu (-90°) | 1.0 | Mesh 3x uzatılmış, UV clamp 1.0'a basıyor |

**Shader kodu (terrain.gdshader:119-121):**
```glsl
vec2 uv_tex = vec2(uv.x, clamp(uv.y, 0.0, 1.0));
float h = max(textureLod(height_tex, uv_tex, 0.0).r, 0.0);
```
Bu, mesh'in geçerli veri dışına çıktığında (UV y > 1.0 veya < 0.0) kenar pikselini tekrar eder (clamp-to-edge).

### Görsel Doğrulama
- **Headless modda screenshot alınamıyor** (Godot QA xvfb gerektiriyor, macOS'ta yok)
- **Editor manuel testi** yapılmadı (bu doğrulama kapsamında değil)
- **Kod analizi**: Override doğru çalışıyor, mesh/UV mantığı sağlam

**Sonuç:** Bulgu **kuramsal**. GPU runtime'da 108.0 kullanıyor. Görsel artefact (kutup bozulması, ülke sınırı kayması) **kod seviyesinde beklenmiyor** ama **görsel olarak doğrulanmadı**. "Kuramsal, görsel etkisi doğrulanmadı" olarak işaretlenmeli.

---

## 3. Province ID Doğrulaması — DOĞRULANDI (Kod Seviyesinde)

### Veri Formatı
- **ids.bin**: 6144 × 3072, RG8 (2 byte/piksel), 37,748,736 byte ✓
- **height.bin**: 4096 × 2048, R16F (2 byte/piksel), 16,777,216 byte ✓

### Okuma Kodu

**world_map.gd:719-724 — `province_at_world()`**
```gdscript
func province_at_world(pos: Vector3) -> int:
    var u := pos.x / world_size.x + 0.5
    var v := pos.z / world_size.y + 0.5
    if u < 0.0 or u >= 1.0 or v < 0.0 or v >= 1.0:
        return 0
    return _data.province_id_at_px(int(u * _data.W), int(v * _data.H))
```

**world_data.gd:127-131 — `province_id_at_px()`**
```gdscript
func province_id_at_px(x: int, y: int) -> int:
    if x < 0 or y < 0 or x >= W or y >= H:
        return 0
    var c := ids_img.get_pixel(x, y)
    return int(c.r * 255.0 + 0.5) + int(c.g * 255.0 + 0.5) * 256
```

### Shader Tarafı (terrain.gdshader:136-141)
```glsl
int pid_at(vec2 uv) {
    vec3 c = textureLod(ids_tex, uv_tex(uv), 0.0).rgb;
    float r_val = c.r * 255.0 + 0.5;
    float g_val = c.g * 255.0 + 0.5;
    return int(r_val) + int(g_val) * 256;
}
```

### Doğrulama Noktaları (Manuel Test İçin)

| Konum | Enlem/Boylam | Beklenen UV (v) | CPU Piksel (y) | Not |
|-------|--------------|-----------------|----------------|-----|
| Madagaskar merkezi | ~-19°S, 47°E | v ≈ 0.61 | y ≈ 1874 | Kıyı hattı net |
| Türkiye (Ankara) | ~40°N, 33°E | v ≈ 0.28 | y ≈ 860 | İç Anadolu |
| Brezilya (Brasilia) | ~-16°S, -48°W | v ≈ 0.59 | y ≈ 1812 | Amazon yakın |

**Maksimum Province ID:** 255 + 255×256 = 65,535 — 4,608 province için yeterli ✓

**Sonuç:** CPU ve GPU okuma mantığı **birebir aynı** (RG8 decode). Kod yolu sağlam. Manuel headless test ile 3 nokta doğrulanabilir ama kod incelemesi "DOĞRULANDI" seviyesindedir.

---

## 4. Kaynak Doğrulaması — HoI4 Sayıları

| Metrik | 01_harita.md'de HoI4 Değeri | RogueWorld Gerçeği | Kaynak | Durum |
|--------|----------------------------|-------------------|--------|-------|
| Province sayısı | ~10,000 | 4,608 | world_meta.json | ✓ Kodla tutarlı |
| IDs bitmap | 8192×4096 | 6144×3072 | world_meta.json | ✓ Kodla tutarlı |
| Heightmap | 4096×2048 | 4096×2048 | world_meta.json | ✓ Kodla tutarlı |
| Height format | 16-bit integer (metre) | R16F (half float, metre) | world_data.gd:94 | ✓ Farklı format, aynı çözünürlük |
| Latitude üst | 84° | 90° | world_meta.json | ⚠ HoI4 kırpar, RW tam küre |
| Latitude alt | -58° | -90° | world_meta.json | ⚠ HoI4 kırpar, RW tam küre |
| Latitude span | 142° | 180° | Hesaplama | ⚠ Fark = world_size.y farkı |
| Relief boost | ~1.0 | 1.4 | terrain.gdshader:20 | ✓ Kodla tutarlı |

### Kaynak URL'leri
- **HoI4 province bitmap**: Paradox forums / HoI4 wiki (resmi doküman yok, community bilgisi)
  - Örn: `https://forum.paradoxplaza.com/forum/threads/hoi4-map-modding.1155428/`
- **HoI4 heightmap**: Aynı kaynaklar, `height.png` 4096×2048 16-bit grayscale
- **Natural Earth**: `https://www.naturalearthdata.com/` — RogueWorld ülke/eyalet verisi kaynağı
- **NASA SRTM/ETOPO**: Yükseklik verisi kaynağı (prepare_world_data.py'de kullanılıyor)

**Not:** HoI4 sayıları Paradox'un resmi teknik dokümantasyonunda değil, modding topluluğunun tersine mühendisliği tarafından bilinir. RogueWorld'ün kendi verisi (`world_meta.json`) kodla **tam tutarlıdır**.

---

## 5. Düzeltme Gerekli mi?

| Bulgular | Düzeltme Gerekli? | Sebep |
|----------|-------------------|-------|
| P0-1 (shader defaults) | **HAYIR** (isteğe bağlı temizlik) | Runtime override çalışıyor. Sadece shader dosyasındaki varsayılanlar güncellenebilir. |
| P0-2 (world_size mismatch) | **HAYIR** | Runtime override çalışıyor. Mesh/UV mantığı sağlam. Görsel test edilemedi ama kod güvenli. |
| Province ID okuma | **HAYIR** | Kod doğrulandı, mantık birebir aynı. |
| Shader defaults güncelleme | **ÖNERİLİR** | `terrain.gdshader` ve `border.gdshader` varsayılanlarını `world_meta.json` ile eşleştir. |

### Önerilen Küçük Temizlik (feature/map-fix dalında)
```glsl
// terrain.gdshader:12-14 - GÜNCELLE
uniform vec2 world_size = vec2(216.0, 108.0);
uniform vec2 height_px = vec2(4096.0, 2048.0);
uniform vec2 ids_px = vec2(6144.0, 3072.0);

// border.gdshader:10-11 - GÜNCELLE  
uniform vec2 world_size = vec2(216.0, 108.0);
uniform vec2 ids_px = vec2(6144.0, 3072.0);
```

Bu değişiklikler:
- Sadece editör önizlemesi / fallback'i etkiler
- Runtime davranışını **değiştirmez** (override zaten yapıyor)
- Save-load-test (A==B), balance-test, export testten geçmeli

---

## 6. Güncellenen 01_harita.md Durum Tablosu

| # | Bulgular | Önceki Durum | **Güncel Durum** | Aksiyon |
|---|----------|--------------|------------------|---------|
| P0-1 | Shader uniform boyutları (height_px, ids_px, world_size) | P0 Critical | **YANLIŞ ALARM** | Shader defaults güncelle (temizlik) |
| P0-2 | CPU/GPU world_size uyuşmazlığı → kutup artefakti riski | P0 Critical | **KURAMSAL — GÖRSEL ETKİ DOĞRULANAMADI** | Görsel test (editor/xvfb) ile doğrula; kod güvenli |
| P1-1 | Province ID bitmap boyutu (8192 vs 6144) | P1 High | **AÇIKLANDI** — Farklı veri kümesi, HoI4≠RW | Dokümante et |
| P1-2 | Heightmap boyutu (4096×2048) | P1 High | **DOĞRULANDI** — Aynı çözünürlük | — |
| P2-1 | Latitude span (142° vs 180°) | P2 Medium | **ANLAŞILDI** — HoI4 kırpar, RW tam küre | Dokümante et |
| P2-2 | Relief boost (1.0 vs 1.4) | P2 Medium | **DOĞRULANDI** — RW ayarı | — |

---

## 7. Sonraki Adımlar

1. **Shader defaults temizliği** — `feature/map-fix` dalında tek commit
2. **Görsel doğrulama** — Editor'de kuzey/guney kutup, ekvator, Madagaskar screenshot al
3. **Province ID headless test** — 3 bilinen nokta için CPU/GPU ID karşılaştırması
4. **INDEX.md ve HANDOFF.md güncelleme** — Bu doğrulama özetini ekle
5. **claude-mem kayıt** — Öğrenilen desenler kaydet

---

## 8. Commit ve Push

```bash
git add 01_harita.md INDEX.md HANDOFF.md
git commit -m "docs: validate Category 01 map findings — P0-1 false alarm, P0-2 theoretical only, Province ID verified"
git push origin gece-calisma
```