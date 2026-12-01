# RogueWorld – Gerçek Dünya Haritası (Godot 4.x)

Gerçek veriler üzerine kurulu, fotogerçekçi strateji haritası:

- **Görüntü:** NASA Blue Marble uydu görüntüsü (batimetri dahil) + gerçek yükseklik verisi (SRTM/GEBCO tabanlı) → 3D rölyef, dağ gölgeleri, vadi/sırt karartması, kar/kaya karışımı, yakın plan prosedürel kaya detayı
- **Okyanus:** derinliğe göre renk, dalga normalleri, güneş parıltısı, kıyı köpüğü
- **Atmosfer:** gerçek zamanlı bulut katmanı + yere düşen bulut gölgeleri, sis, ACES tonemap, SSAO, bloom, 4x MSAA
- **Siyasi harita:** ~4.600 gerçek eyalet (Natural Earth admin-1), ~250 ülke, antialiasli ince sınırlar, sahibi değişince otomatik güncellenen ülke sınırları, hover/seçim vurgusu
- **Oyun verisi:** her eyalet için ad, alan (km²), ortalama yükseklik, arazi türü, kıyı bilgisi, komşu listesi

## 1) Veriyi hazırla (bir kereye mahsus, 5–15 dk)

Python 3 kurulu olmalı.

```
pip install numpy pillow
python tools/prepare_world_data.py
```

Script şunları kendisi indirir (~150 MB, `tools/cache/` içine saklar, tekrar indirmez):
Blue Marble (NASA), Natural Earth sınırları (GitHub), yükseklik karoları (AWS Terrain Tiles).
`data/` klasörüne 7 dosya yazar.

**Blue Marble otomatik inmezse** (NASA adresleri değişebiliyor): Visible Earth’ten
"Blue Marble Next Generation w/ Topography and Bathymetry" 21600×10800 **JPEG** dosyasını (herhangi bir ay) indir,
`tools/cache/` içine koy (adı `world.topo.bathy...jpg` kalsın) ya da
`python tools/prepare_world_data.py --bm-file "C:\yol\dosya.jpg"` yaz.

Seçenekler: `--width 6144` (daha hafif), `--zoom 6` (daha detaylı yükseklik, 4× indirme), `--lat-top / --lat-bottom` (kırpma; varsayılan 84°K – 58°G).

## 2) Godot'a ekle
1. `world_map` klasörünü projenin `res://` köküne kopyala → `res://world_map/`
2. `res://world_map/world_map.tscn` aç → F6
3. Ana sahnene eklemek için "Instantiate Child Scene". (Kendi Camera3D / ışık / WorldEnvironment'ını kapat; bu sahne kendininkini getirir.)

İlk açılışta ~5–10 sn yükleme ekranı görürsün (8192×3232 doku çözülüyor).

## Kontroller
WASD/Oklar kaydır (SHIFT hızlı) · Tekerlek yakınlaş (imlece doğru) · Orta/Sağ tuş sürükle · Sol tık seç · Esc seçimi kaldır · F odaklan
**1** Gerçekçi · **2** Siyasi · **3** Eyalet sınırları · **4** Temiz (sınırsız) · B sınırlar · C bulut · L yazılar

## Ayarlar (WorldMap düğümü → Inspector)
`mesh_columns` (zayıf kart: 1024, güçlü: 2048) · `elevation_exaggeration` (dağ abartısı) · `sun_azimuth_deg / sun_elevation_deg` ·
`cloud_coverage`, `cloud_shadow_strength`, `clouds_enabled` · `relief_boost` · `saturation` · `start_lon / start_lat`

Daha da kaliteli için Project Settings: Rendering → Textures → Default Filters → Anisotropic Filtering = 16x.
Renderer: **Forward+** (Compatibility'de SSAO/glow çalışmaz).

## Oyun koduna entegrasyon
```gdscript
@onready var world = $WorldMap

func _ready():
    world.map_ready.connect(_on_map_ready)
    world.province_selected.connect(_on_province_selected)

func _on_map_ready():
    var tr = world.find_country_by_a3("TUR")          # ülke id
    var capital = world.get_country(tr)["capital"]    # eyalet id
    world.focus_province(capital)

func _on_province_selected(id: int):
    var p = world.get_province(id)   # {id, name, country, owner, area_km2, elev_mean, terrain, coastal, neighbors, ...}

# Fetih: sahibini değiştir (renk + ülke sınırları anında güncellenir)
world.set_province_owner(province_id, new_country_id)
```
Diğer: `province_at_world(Vector3)`, `province_world_position(id)`, `lonlat_to_world(lon, lat)`, `find_province_by_name("Ankara")`, `set_country_color(id, Color)`, `set_sun(az, el)`.

## Dışa aktarma (Export)
Export → Resources → "Filters to export non-resource files" kısmına şunu ekle: `world_map/data/*`

## Dosyalar
- `world_map.gd` ana düğüm · `world_data.gd` veri yükleyici · `strategy_camera.gd` kamera
- `shaders/terrain.gdshader` arazi+okyanus+siyasi katman · `shaders/clouds.gdshader` bulutlar
- `tools/prepare_world_data.py` veri hazırlayıcı (`tools/.gdignore` sayesinde Godot bu klasörü taramaz)

## Bilinenler
- Godot 4.0+ gerekir (3.x'te çalışmaz). Veriler Natural Earth'ün fiili sınırlarını gösterir.
- Yükseklik verisi ~10 km çözünürlüktedir; yakın planda ince detay prosedürel eklenir.
- Admin-1 sayısı ülkeler arasında dengesiz (ABD/Rusya eyalet, bazı küçük ülkeler tek parça); oyun için eyalet birleştirme/bölme gerekebilir.
