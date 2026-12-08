## HANDOFF - ModuleInitializer SIGSEGV Fixed + Export Tests Pass + height.bin Export Fix

### Hedef
Export edilen macOS app'i açılışta SIGSEGV ile çöküyordu (pc=0x0, null fonksiyon pointer). Crash stack'i: DomainAssembly::DoIncrementalLoad -> MethodTable::RunClassInitEx (RogueWorld.dll'in modül static initializer'ı) -> yönetilen kod -> null.

### Yapılanlar (SIGSEGV Fix)
1. **Hipotez kanıtlandı**: [ModuleInitializer] (AutoloadRegistrar.cs), GodotSharp native interop hazır olmadan Engine.RegisterSingleton() ve GD.Print() çağırıyordu. Editörde assembly geç yüklendiği için çalışıyordu ama export'ta çöküyordu.

2. **Fix uygulandı**:
   - `AutoloadRegistrar.cs`: [ModuleInitializer] attribute kaldırıldı, `RegisterSingletons()` static method'a taşındı
   - `Bootstrap.cs`: `InitializeSingletons()` artık `AutoloadRegistrar.RegisterSingletons()` çağırıyor
   - `AutoloadRegistrar.RegisterSingletons()`: singleton'ları kaydederken `root?.CallDeferred(Node.MethodName.AddChild, instance)` kullanıyor (busy setting up children hatasını önlemek için)
   - `Scenes/bootstrap.tscn`: GDScript yerine C# Bootstrap script'ini kullanıyor
   - `AudioSystemBridge.cs`: AudioSystem API'sine uygun olarak düzeltildi
   - Export preset: `bundle_identifier`, `universal` architecture, ETC2 ASTC etkin

3. **Export ve testler doğrulandı**:
   - Export başarılı: `./Godot_mono.app/Contents/MacOS/Godot --headless --path . --export-release "macOS" /Users/rogue/Desktop/RogueBuild/RogueWorld.app`
   - Export edilen app çalışıyor (SIGSEGV yok)
   - Log'da başarı göstergeleri:
     - `[Bootstrap] Starting C# bootstrap...`
     - `[BootstrapCS] Initializing C# singletons...`
     - `[AutoloadRegistrar] RegisterSingletons starting...`
     - `[AutoloadRegistrar] Registered GameManager singleton`
     - `[AutoloadRegistrar] Registered PanelBridge singleton`
     - `[AutoloadRegistrar] RegisterSingletons complete`
     - `[Bootstrap] Main menu loaded successfully`
   - **save-load-test PASS**: `SONUÇ: PASS ✓  (A == B)` — hem editör hem export
   - **balance-test PASS**: `SONUÇ: PASS ✓` — hem editör hem export

---

### Yeni Sorun: height.bin Export Edilmiyordu (8 Ara 2026)

**Sorun**: Export edilen macOS app'te `"height.bin boyutu beklenenden farklı (0 != 16777216)"` hatası, harita açılmıyordu.

**Hipotez**: `.bin` ham dosyaları export'a dahil edilmemiş (include_filter eksik).

**Doğrulama**:
- `export_presets.cfg` include_filter sadece `*.json, *.txt` içeriyordu
- `world_map/data/` altındaki `height.bin` (16MB), `ids.bin` (37MB), `borders.bin` (2.8MB), `albedo.bin` (0.6MB) export edilmiyordu
- Export log'unda .bin dosyaları görünmüyordu

**Fix**: `export_presets.cfg` içindeki 3 preset'in (Windows, Linux, macOS) `include_filter` alanına `*.bin` eklendi:
```
include_filter="*.json, *.txt, *.bin"
```

**Export log'unda doğrulama**:
```
[  62% ] savepack | Dosya Depolanıyor: res://world_map/data/albedo.bin
[  62% ] savepack | Dosya Depolanıyor: res://world_map/data/borders.bin
[  62% ] savepack | Dosya Depolanıyor: res://world_map/data/ids.bin
[  62% ] savepack | Dosya Depolanıyor: res://world_map/data/height.bin
```

**Test sonucu**: Export edilen app çalıştırıldı, log'da `"height.bin boyutu beklenenden farklı"` hatası **yok**. `WorldMapV5 ENABLED` ve `world_map.gd ENABLED` logları görüldü, harita başarıyla yüklendi.

---

### Export Bilgileri (Son Export)
- **Export dizini**: `/Users/rogue/Desktop/RogueBuild/RogueWorld.app`
- **DLL tarihi**: `RogueWorld.dll` — 8 Ara 03:04 (2026-12-08)
- **.pck boyutu**: 131 MB (height.bin, ids.bin, borders.bin, albedo.bin dahil)

### Kalanlar
- Hiçbiri, sorun çözüldü ve testler PASS

### Bilinen Hatalar
- Yok

### Sıradaki İlk Komut
- Normal geliştirmeye devam edilebilir (Milestone 60+)