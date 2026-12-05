# RogueWorld Çalışma Kuralları

- Harita problemi çözüldü ve harita sistemi şu an çalışır durumdadır.
- **HARİTA KORUMA KURALI:** `world_map/`, `Shaders/`, `Scripts/WorldMap.cs` dosyalarına ve çalışan harita render, shader, UV, katman veya kamera kodlarına KESİNLİKLE dokunma.
- **AKTİF SENARYO:** Historical (`historical_1936`) senaryosu oyundan tamamen kaldırılmıştır. Oyunda YALNIZCA `modern_world` senaryosu vardır; `--save-load-test` ve tüm yeni sistemler yalnızca `modern_world` için çalıştırılır/tasarlanır.
- Geliştirmeye başlamadan önce `TODO.md` dosyasında en son hangi milestone'da kalındığını kontrol et; sıradaki tamamlanmamış (`[ ]`) görevden itibaren tek tek ilerle (`S6.5` export/ses/QA görevleri sonraya bırakılır, oyun mekanikleri için **Milestone 60+** sırayla yapılır).
- `dotnet build` (0 error / 0 warning) ve ilgili headless test + `--save-load-test --scenario=modern_world` (A==B) geçmeden bir sonraki alt göreve geçme.
- HER ZAMAN TÜRKÇE CEVAP VER.
