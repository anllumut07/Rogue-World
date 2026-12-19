using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Teknoloji sistemi (M5): JSON'dan teknoloji ağacını yükler (aktif senaryonun technologies.json),
/// araştırma slotlarını yönetir, günlük araştırma ilerlemesini işler, tamamlanan teknolojilerin
/// modifikatörlerini (construction_speed, factory_output, research_speed...) uygular.
/// Statik sınıf; GameManager günlük tick'inde çağrılır.
/// </summary>
public static class TechnologySystem
{
    // M17.1: yol aktif senaryodan; senaryo değişince ResetForScenario cache'i temizler
    private static string CurrentPath => ScenarioSystem.ActiveTechnologiesPath;

    // Teknoloji tanımı (JSON'dan yüklenir)
    public class Technology
    {
        public string Id = "?";
        public string Name = "?";
        public string Description = "";
        public string Category = "Infantry";
        public string Tree = "";                // M65.1: doktrin ağacı (Land/Naval/Air/Strategic) — boş = normal tech
        public int Era = 1936;
        public int Cost = 100;                  // temel araştırma günü
        public List<string> Prerequisites = new();
        public List<string> Effects = new();            // UI gösterim metinleri
        public Dictionary<string, float> Modifiers = new(); // makine etkileri (toplanır)
    }

    // Aktif araştırma (kuyruk öğesi)
    public class ActiveResearch
    {
        public Technology Tech;
        public float ProgressDays;         // biriken araştırma günü
        public float DaysRemaining => Tech.Cost - ProgressDays;
        public float ProgressPercent => Tech.Cost > 0 ? 100f * ProgressDays / Tech.Cost : 0f;
    }

    // ===== Durum =====
    private static readonly Dictionary<string, Technology> _all = new();
    private static readonly HashSet<string> _researched = new();
    private static readonly List<ActiveResearch> _active = new();
    private static readonly Dictionary<string, float> _modifiers = new(); // toplanmış modifikatörler
    private static readonly HashSet<string> _skippedTechs = new(); // M65.1: yapısal hatalı tech'ler
    private static readonly HashSet<string> _implementedEffects = new(); // M65.2a: hangi modifier anahtarları tüketici sistemlerde gerçekten bağlanmış
    private static bool _loaded;
    private static bool _initialized;
    private static bool _strictValidation = false; // M65.1: --strict-tech-validation bayrağı
    public static bool SkipDoctrineInitialization = false; // M65.2a: test için doktrin tech yüklemeyi atla

    // M65.2b: Doctrine XP storage — countryId -> (tree -> XP)
    private static readonly Dictionary<string, Dictionary<string, int>> _doctrineXPByTree = new();

    // M65.2a: Balance test variant filter - persists across RecalculateAllCountryTechModifiers calls
    private static string _balanceVariantFilter = "none";
    public static string BalanceVariantFilter
    {
        get => _balanceVariantFilter;
        set
        {
            _balanceVariantFilter = value;
            GD.Print($"[TechSystem] BalanceVariantFilter set to: {value}");
        }
    }

    // Helper: check if we should skip doctrine initialization (called from Initialize)
    private static bool ShouldSkipDoctrineInitialization()
    {
        if (SkipDoctrineInitialization) return true;
        var args = System.Environment.GetCommandLineArgs();
        foreach (var arg in args)
        {
            if (arg == "--balance-doctrine-test")
            {
                SkipDoctrineInitialization = true;
                return true;
            }
        }
        return false;
    }

    // M65.1: Strict validation mode (cap overflow = exception)
    public static bool StrictValidation
    {
        get => _strictValidation;
        set => _strictValidation = value;
    }

    private static GameManager GM => GameManager.Instance;
    private static CountryData Player => GM?.PlayerCountryData;

    // Araştırma hızı: temel 1.0 + research_speed modifikatörleri + FocusRewards bonus (M68.1)
    public static float ResearchSpeedMult
    {
        get
        {
            float baseMult = 1f + GetModifier("research_speed");
            // FocusRewards araştırma bonusu (kategori bazlı) — oyuncu ülkesi için
            if (GM != null && GM.HasPlayer)
            {
                string countryId = GM.PlayerCountryId;
                // Bu property genel kullanım için; kategori bazlı bonus GetResearchBonusMultiplier ile alınır
            }
            return baseMult;
        }
    }

    /// <summary>M68.1: Kategori bazlı araştırma hızı çarpanı (FocusRewards bonus dahil)</summary>
    public static float GetResearchSpeedMultiplier(string category)
    {
        float mult = ResearchSpeedMult;
        if (GM != null && GM.HasPlayer)
        {
            mult *= FocusSystem.GetResearchBonusMultiplier(GM.PlayerCountryId, category);
        }
        return mult;
    }

    // ===== Yükleme =====

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        if (!FileAccess.FileExists(CurrentPath))
        {
            GD.PrintErr($"HATA: {CurrentPath} bulunamadı!");
            return;
        }

        try
        {
            var options = new JsonSerializerOptions { IncludeFields = true };
            var list = JsonSerializer.Deserialize<List<Technology>>(FileAccess.GetFileAsString(CurrentPath), options);
            foreach (var t in list)
                if (t?.Id != null) _all[t.Id] = t;

            // M65.1: Doğrulama — prereq çözünürlüğü, döngü, era sıralaması, cap kontrolü
            ValidateTechnologyData();

            GD.Print($"TechnologySystem hazır: {_all.Count} teknoloji yüklendi (senaryo: {ScenarioSystem.ActiveId})");
        }
        catch (System.Exception e)
        {
            GD.PrintErr($"HATA: {CurrentPath} okunamadı: {e.Message}");
        }
    }

    // M65.1: Teknoloji verisi doğrulama
    private static void ValidateTechnologyData()
    {
        var structuralErrors = new Dictionary<string, List<string>>(); // techId -> errors
        var capErrors = new List<string>();

        // 1. Tüm prereq ID'leri çözülüyor mu?
        foreach (var tech in _all.Values)
        {
            foreach (var prereqId in tech.Prerequisites)
            {
                if (!_all.ContainsKey(prereqId))
                {
                    if (!structuralErrors.ContainsKey(tech.Id))
                        structuralErrors[tech.Id] = new List<string>();
                    structuralErrors[tech.Id].Add($"Önkoşul bulunamadı: {prereqId}");
                }
            }
        }

        // 2. Döngü var mı? (DFS ile cycle detection)
        var visited = new HashSet<string>();
        var recStack = new HashSet<string>();

        bool HasCycle(string id)
        {
            if (!_all.TryGetValue(id, out var t)) return false;
            visited.Add(id);
            recStack.Add(id);
            foreach (var p in t.Prerequisites)
            {
                if (!_all.ContainsKey(p)) continue;
                if (!visited.Contains(p))
                {
                    if (HasCycle(p)) return true;
                }
                else if (recStack.Contains(p))
                {
                    return true;
                }
            }
            recStack.Remove(id);
            return false;
        }

        foreach (var tech in _all.Values)
        {
            if (!visited.Contains(tech.Id))
            {
                if (HasCycle(tech.Id))
                {
                    if (!structuralErrors.ContainsKey(tech.Id))
                        structuralErrors[tech.Id] = new List<string>();
                    structuralErrors[tech.Id].Add("Döngü tespit edildi");
                    break;
                }
            }
        }

        // 3. Era sıralaması: node era'sı prereq era'sından erken mi?
        foreach (var tech in _all.Values)
        {
            foreach (var prereqId in tech.Prerequisites)
            {
                if (_all.TryGetValue(prereqId, out var prereq))
                {
                    if (tech.Era < prereq.Era)
                    {
                        if (!structuralErrors.ContainsKey(tech.Id))
                            structuralErrors[tech.Id] = new List<string>();
                        structuralErrors[tech.Id].Add($"Era ({tech.Era}) önkoşul {prereqId} era'sından ({prereq.Era}) önce — geçersiz sıralama");
                    }
                }
            }
        }

        // 4. Cap kontrolü: doktrin etkileri cap'i aşıyor mu? (Category == "Doctrine" için)
        // Cap overflow = sadece uyarı (strict modda exception). Tech atlanmaz.
        CheckDoctrineCapOverflow(capErrors);

        // 4b. Ağaçlar arası cap kontrolü: aynı stat anahtarının (all_* dahil) tüm doktrin tech'lerindeki toplamı cap'i aşıyor mu?
        CheckCrossTreeCapOverflow(capErrors);

        // Yapısal hatalı tech'leri atla ve bağımlılarını uyar
        if (structuralErrors.Count > 0)
        {
            foreach (var kv in structuralErrors)
            {
                string techId = kv.Key;
                _skippedTechs.Add(techId);
                // _all'dan kaldırma YOK — sadece atla işaretleyip uyarı ver; yükleme hata vermeksizin devam eder
                foreach (var err in kv.Value)
                {
                    GD.PrintErr($"[TechValidation] YAPISAL HATA [{techId}]: {err} — tech atlanacak, bağımlılar zincirleme uyarı alacak");
                }
            }

            // Zincirleme uyarı: atlanan tech'e bağımlı olan diğer tech'ler
            var dependents = new Dictionary<string, List<string>>(); // techId -> list of dependents
            foreach (var tech in _all.Values)
            {
                foreach (var prereqId in tech.Prerequisites)
                {
                    if (_skippedTechs.Contains(prereqId))
                    {
                        if (!dependents.ContainsKey(prereqId))
                            dependents[prereqId] = new List<string>();
                        dependents[prereqId].Add(tech.Id);
                    }
                }
            }

            foreach (var kv in dependents)
            {
                string skippedId = kv.Key;
                foreach (var dependentId in kv.Value)
                {
                    GD.PrintErr($"[TechValidation] ZİNCİRLEME UYARI: [{dependentId}] atlanan tech [{skippedId}]'e bağımlı — bu tech de etkisiz/atlanabilir");
                }
            }
        }

        // Cap hatalarını logla (strict modda exception)
        if (capErrors.Count > 0)
        {
            foreach (var err in capErrors)
                GD.PrintErr($"[TechValidation] CAP UYARI: {err}");

            if (_strictValidation)
            {
                throw new System.InvalidOperationException($"Teknoloji cap doğrulama başarısız: {capErrors.Count} hata (strict mode)");
            }
        }

        // Özet log
        int totalStructural = structuralErrors.Count;
        int totalCap = capErrors.Count;
        if (totalStructural > 0 || totalCap > 0)
        {
            GD.Print($"[TechValidation] ÖZET: Yapısal hata (tech atlandı)={totalStructural}, Cap uyarısı (tech atlanmadı)={totalCap}. Strict mode={_strictValidation}");
        }
        else
        {
            GD.Print("[TechValidation] Tüm kontroller başarılı — prereq çözünürlüğü, döngü yok, era sıralaması doğru, cap kontrolü (içerik + ağaçlar arası) geçti");
        }
    }

    // M65.1: Atlanmış tech kontrolü (yapısal hata)
    public static bool IsSkipped(string techId) => _skippedTechs.Contains(techId);

    // M65.2a: Tüketici sistemler tarafından gerçekten bağlanan modifier anahtarlarını kaydet
    public static void RegisterEffect(string key)
    {
        if (!string.IsNullOrEmpty(key))
            _implementedEffects.Add(key);
    }

    // M65.2a: Bir modifier anahtarının tüketici sistemde gerçekten uygulanıp uygulanmadığını kontrol et
    public static bool IsEffectImplemented(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        return _implementedEffects.Contains(key);
    }

    // M65.2a: Ülke-bazlı modifikatör al — önce ülke TechModifiers'a bak, yoksa global _modifiers
    public static float GetCountryModifier(CountryData country, string key)
    {
        if (country != null && country.TechModifiers != null && country.TechModifiers.TryGetValue(key, out float val))
            return val;
        return GetModifier(key);
    }

    // M65.1: Doktrin cap overflow kontrolü
    private static void CheckDoctrineCapOverflow(List<string> errors)
    {
        // Cap tanımı: stat -> cap_bp
        var caps = new Dictionary<string, int>
        {
            // Organization caps (per tree)
            ["organization"] = 3000,
            ["naval_organization"] = 3000,
            ["all_organization"] = 4000,  // M65.2b-1: 2500→4000
            // Attack caps
            ["land_attack"] = 5000,
            ["naval_attack"] = 5000,
            ["air_attack"] = 5000,
            ["strategic_attack"] = 3000,
            ["all_attack"] = 5000,  // M65.2b-1: 2500→5000
            // Defense caps
            ["land_defense"] = 5000,
            ["naval_defense"] = 5000,
            ["air_defense"] = 5000,
            ["all_defense"] = 2500,
            // Other caps
            ["air_superiority"] = 4000,
            ["space_superiority"] = 2000,
            ["cyber_attack"] = 2000,
        };

        // Ağaç bazında bp toplamla (Tree alanı kullan)
        var treeBps = new Dictionary<string, Dictionary<string, int>>();
        foreach (var tech in _all.Values)
        {
            if (tech.Category != "Doctrine" || string.IsNullOrEmpty(tech.Tree)) continue;
            foreach (var kv in tech.Modifiers)
            {
                if (!caps.ContainsKey(kv.Key)) continue; // sadece bilinen cap'li statler
                int bp = (int)Math.Round(kv.Value * 10000); // 0.10 -> 1000 bp
                if (!treeBps.ContainsKey(tech.Tree))
                    treeBps[tech.Tree] = new Dictionary<string, int>();
                treeBps[tech.Tree][kv.Key] = treeBps[tech.Tree].GetValueOrDefault(kv.Key) + bp;
            }
        }

        // Cap kontrolü (ağaç içi)
        foreach (var treeEntry in treeBps)
        {
            string tree = treeEntry.Key;
            foreach (var statEntry in treeEntry.Value)
            {
                string stat = statEntry.Key;
                int totalBp = statEntry.Value;
                if (caps.TryGetValue(stat, out int capBp) && totalBp > capBp)
                {
                    double totalPct = totalBp / 100.0;
                    double capPct = capBp / 100.0;
                    errors.Add($"[CapOverflow] Tree={tree} Stat={stat} Total={totalBp}bp ({totalPct:F1}%) > Cap={capBp}bp ({capPct:F1}%)");
                }
            }
        }
    }

    // M65.1: Ağaçlar arası cap kontrolü — aynı stat anahtarının (all_* dahil) tüm doktrin tech'lerindeki toplamı cap'i aşıyor mu?
    private static void CheckCrossTreeCapOverflow(List<string> errors)
    {
        // Cap tanımı: stat -> cap_bp (aynı tablo)
        var caps = new Dictionary<string, int>
        {
            // Organization caps (per tree + cross-tree)
            ["organization"] = 3000,
            ["naval_organization"] = 3000,
            ["all_organization"] = 4000,  // M65.2b-1: 2500→4000
            // Attack caps
            ["land_attack"] = 5000,
            ["naval_attack"] = 5000,
            ["air_attack"] = 5000,
            ["strategic_attack"] = 3000,
            ["all_attack"] = 5000,  // M65.2b-1: 2500→5000
            // Defense caps
            ["land_defense"] = 5000,
            ["naval_defense"] = 5000,
            ["air_defense"] = 5000,
            ["all_defense"] = 2500,
            // Other caps
            ["air_superiority"] = 4000,
            ["space_superiority"] = 2000,
            ["cyber_attack"] = 2000,
        };

        // Tüm doktrin tech'lerdeki stat toplamları (ağaçlar arası)
        var totalBps = new Dictionary<string, int>();
        foreach (var tech in _all.Values)
        {
            if (tech.Category != "Doctrine") continue;
            foreach (var kv in tech.Modifiers)
            {
                if (!caps.ContainsKey(kv.Key)) continue;
                int bp = (int)Math.Round(kv.Value * 10000);
                totalBps[kv.Key] = totalBps.GetValueOrDefault(kv.Key) + bp;
            }
        }

        foreach (var kv in totalBps)
        {
            string stat = kv.Key;
            int totalBp = kv.Value;
            if (caps.TryGetValue(stat, out int capBp) && totalBp > capBp)
            {
                double totalPct = totalBp / 100.0;
                double capPct = capBp / 100.0;
                errors.Add($"[CrossTreeCapOverflow] Stat={stat} Total={totalBp}bp ({totalPct:F1}%) > Cap={capBp}bp ({capPct:F1}%)");
            }
        }
    }

    // M17.1: Senaryo değişince cache'i temizle
    public static void ResetForScenario()
    {
        _all.Clear();
        _researched.Clear();
        _active.Clear();
        _modifiers.Clear();
        _skippedTechs.Clear();
        _loaded = false;
        _initialized = false;
    }

    // M17.1: Senaryo verisi yükle (ülke gerekmez) — LogLoadCountsForAll için
    public static void LoadScenarioData()
    {
        EnsureLoaded();
    }

    // Oyuncu ülkesi seçilince sıfırla (GameManager.SetPlayerCountry)
    public static void Initialize()
    {
        EnsureLoaded();
        _researched.Clear();
        _active.Clear();
        _modifiers.Clear();

        // M65.2a: Test modunda doktrin tech'lerini atla
        if (SkipDoctrineInitialization)
        {
            _initialized = true;
            GD.Print($"TechnologySystem: sıfırlandı (DOKTRİN TECH ATLA) — Slot={Player?.ResearchSlots ?? 0}, Hız={ResearchSpeedMult:F2}x");
            return;
        }

        // M17.4: Başlangıç teknolojileri — teknoloji seviyesine göre (modern senaryo).
        // Era <= eşiğe sahip tüm teknolojiler araştırılmış sayılır; modifikatörleri toplanır.
        // 1936 senaryosunda eşik 0 → davranış değişmez.
        // M65.1: Yapısal hatalı (atlanan) tech'ler başlangıçta da atlanır
        int startEra = CountryDatabase.GetStartingTechEra(Player);
        int granted = 0;
        if (startEra > 0)
        {
            foreach (var t in _all.Values)
            {
                if (t.Era > startEra) continue;
                if (IsSkipped(t.Id))
                {
                    GD.Print($"[Tech] ATLANIYOR (başlangıç, yapısal hata): {t.Name}");
                    continue;
                }
                _researched.Add(t.Id);
                foreach (var kv in t.Modifiers)
                    _modifiers[kv.Key] = _modifiers.GetValueOrDefault(kv.Key) + kv.Value;
                granted++;
            }
        }

        _initialized = true;
        GD.Print($"TechnologySystem: sıfırlandı — Slot={Player?.ResearchSlots ?? 0}, " +
                 $"Hız={ResearchSpeedMult:F2}x, Başlangıç teknolojisi={granted} (tech seviyesi={Player?.TechLevel ?? 1}, era eşiği={startEra})");

        // M65.2a: Initialize country TechModifiers with starting tech + building effects
        RecalculateAllCountryTechModifiers();
    }

    // ===== Günlük tick =====

    public static void DailyTick()
    {
        if (!_initialized || _active.Count == 0) return;

        // Kategori bazlı araştırma hızı (M68.1: FocusRewards bonus dahil)
        for (int i = 0; i < _active.Count; i++)
        {
            var ar = _active[i];
            float gain = 1f * GetResearchSpeedMultiplier(ar.Tech.Category); // günlük araştırma puanı (slot başına)
            ar.ProgressDays += gain;

            if (ar.ProgressDays >= ar.Tech.Cost)
            {
                CompleteResearch(ar);
                _active.RemoveAt(i);
                i--;
            }
        }
    }

    // Tamamlanınca: researched'e ekle, modifikatörleri topla, logla
    private static void CompleteResearch(ActiveResearch ar)
    {
        var t = ar.Tech;
        _researched.Add(t.Id);

        foreach (var kv in t.Modifiers)
            _modifiers[kv.Key] = _modifiers.GetValueOrDefault(kv.Key) + kv.Value;

        GD.Print($"[Tech] Araştırma tamam: {t.Name} ({t.Category}, {t.Era}) — " +
                 $"toplam {t.Effects.Count} etki");

        // Ekonomi modifikatörleri EconomySystem'e sinyalsiz yansır (getter'lar buradan okur)
        // Tüm ülkelerin modifikatörlerini yeniden hesapla (teknoloji değişikliği etkileyebilir)
        RecalculateAllCountryTechModifiers();
    }

    // M65.2a: Tüm ülkelerin TechModifiers sözlüğünü yeniden hesapla
    // Çağrılır: araştırma tamamlandığında, bina değiştiğinde, örgüt üyelikleri değiştiğinde
    public static void RecalculateAllCountryTechModifiers()
    {
        GD.Print($"[TechSystem] RecalculateAllCountryTechModifiers called - countries: {CountryDatabase.All().Count(c => c != null)}");
        int count = 0;
        foreach (var country in CountryDatabase.All())
        {
            if (country == null) continue;
            RecalculateCountryTechModifiers(country);
            count++;
            if (count <= 5)
                GD.Print($"[TechSystem] Recalculated [{country.Id}]: TechModifiers count={country.TechModifiers?.Count ?? -1}");
        }
        GD.Print($"[TechSystem] RecalculateAllCountryTechModifiers done - {count} countries processed");
    }

    // M65.2a: Tek bir ülkenin TechModifiers sözlüğünü yeniden hesapla
    // Birleştirir: araştırılan tech modifikatörleri + bina etkileri + örgüt askerî verimliliği
    // Balance test variant filter uygulanır (none|attack|defense|org|all|nobuildings|doctrine)
    public static void RecalculateCountryTechModifiers(CountryData country)
    {
        if (country == null) return;

        var mods = new Dictionary<string, float>();

        // 1. Araştırılan teknoloji modifikatörleri (global)
        foreach (var kv in _modifiers)
            mods[kv.Key] = kv.Value;

        // 2. Bina etkileri (BuildingSystem'den)
        try
        {
            var buildingMods = BuildingSystem.GetCountryTechModifiers(country.Id);
            foreach (var kv in buildingMods)
                mods[kv.Key] = mods.GetValueOrDefault(kv.Key) + kv.Value;
        }
        catch { /* BuildingSystem henüz hazır değilse görmezden gel */ }

        // 3. Örgüt askerî verimliliği -> "all_organization" modifikatörüne ekle
        // NATO vb. örgüt bonusları doktrin tech'lerinden ("organization") ayrı tutulur,
        // çünkü "organization" cap'i (0.30) doktrin tech'leri için tasarlanmıştır.
        // "all_organization" cap'i (0.25) genel/çapraz modifikatörler içindir.
        try
        {
            float orgMult = OrganizationSystem.GetMilitaryEfficiencyMultiplier(country.Id);
            if (orgMult > 1f)
            {
                // organization bonusu = mult - 1 (ör. 1.10 -> 0.10 = 10%)
                // _modifiers ve TechModifiers raw float formatında saklanır (0.10 = 10%)
                float orgBonus = orgMult - 1f;
                mods["all_organization"] = mods.GetValueOrDefault("all_organization") + orgBonus;
            }
        }
        catch { /* OrganizationSystem henüz hazır değilse görmezden gel */ }

        // M65.2a: Apply balance test variant filter if active
        ApplyBalanceVariantFilter(mods, _balanceVariantFilter);

        country.TechModifiers = mods;
    }

    // M65.2a: Apply balance test variant filter to a modifiers dictionary
    private static void ApplyBalanceVariantFilter(Dictionary<string, float> mods, string variant)
    {
        if (string.IsNullOrEmpty(variant) || variant == "none" || variant == "all") return;

        var keysToRemove = new List<string>();

        switch (variant.ToLowerInvariant())
        {
            case "attack":
                foreach (var kv in mods)
                {
                    string key = kv.Key;
                    if (!(key.Contains("attack") || key.Contains("strategic") || key.Contains("air_attack") || key.Contains("naval_attack") || key.Contains("land_attack") || key == "all_attack"))
                        keysToRemove.Add(key);
                }
                break;
            case "defense":
                foreach (var kv in mods)
                {
                    string key = kv.Key;
                    if (!(key.Contains("defense") || key == "all_defense" || key.Contains("land_defense") || key.Contains("naval_defense") || key.Contains("air_defense")))
                        keysToRemove.Add(key);
                }
                break;
            case "org":
                foreach (var kv in mods)
                {
                    string key = kv.Key;
                    if (!(key.Contains("organization") || key == "all_organization" || key.Contains("naval_organization")))
                        keysToRemove.Add(key);
                }
                break;
            case "nobuildings":
                // Building effects are prefixed with "building_"
                foreach (var kv in mods)
                {
                    if (kv.Key.StartsWith("building_"))
                        keysToRemove.Add(kv.Key);
                }
                break;
            case "doctrine":
                // Doctrine techs already skipped via SkipDoctrineInitialization
                break;
        }

        foreach (var key in keysToRemove)
            mods.Remove(key);
    }

    // ===== Araştırma API (UI'dan) =====

    // Bu teknoloji araştırılabilir mi? (araştırılmamış, önkoşullar tamam, slot boş değilse UI kararı verir)
    public enum ResearchStatus { Researched, InProgress, Available, MissingPrereq }

    public static ResearchStatus GetStatus(string techId)
    {
        EnsureLoaded();
        // M65.1: Atlanmış tech'ler Available olamaz
        if (IsSkipped(techId)) return ResearchStatus.MissingPrereq;
        if (_researched.Contains(techId)) return ResearchStatus.Researched;
        if (_active.Exists(a => a.Tech.Id == techId)) return ResearchStatus.InProgress;
        if (!PrereqsMet(techId)) return ResearchStatus.MissingPrereq;
        return ResearchStatus.Available;
    }

    public static bool PrereqsMet(string techId)
    {
        if (!_all.TryGetValue(techId, out var t)) return false;
        foreach (var p in t.Prerequisites)
            // M65.1: Atlanmış önkoşul da sağlanmamış sayılır
            if (!_researched.Contains(p) || IsSkipped(p)) return false;
        return true;
    }

    public static bool StartResearch(string techId)
    {
        EnsureLoaded();
        if (!_all.TryGetValue(techId, out var t)) return false;

        // M65.1: Yapısal hatalı tech atlanmasın
        if (IsSkipped(techId))
        {
            GD.Print($"[Tech] ATLANIYOR (yapısal hata): {t.Name} — araştırma başlatılamaz");
            return false;
        }

        if (GetStatus(techId) != ResearchStatus.Available)
        {
            GD.Print($"[Tech] Başlatılamadı: {t.Name} (durum: {GetStatus(techId)})");
            return false;
        }

        int slots = Player?.ResearchSlots ?? 2;
        if (_active.Count >= slots)
        {
            GD.Print($"[Tech] Slot dolu: {_active.Count}/{slots} — {t.Name} başlatılamadı");
            return false;
        }

        _active.Add(new ActiveResearch { Tech = t });
        GD.Print($"[Tech] Araştırma başladı: {t.Name} ({t.Cost} gün, hız {ResearchSpeedMult:F2}x, " +
                 $"slot {_active.Count}/{slots})");
        return true;
    }

    public static void CancelResearch(string techId)
    {
        var ar = _active.Find(a => a.Tech.Id == techId);
        if (ar != null)
        {
            GD.Print($"[Tech] Araştırma iptal: {ar.Tech.Name} ({ar.ProgressDays:F0}/{ar.Tech.Cost} gün)");
            _active.Remove(ar);
        }
    }

    // ===== Sorgular (UI) =====

    public static IReadOnlyDictionary<string, Technology> All
    {
        get { EnsureLoaded(); return _all; }
    }

    // M65.1: Yapısal hatasız (atlanmamış) tech'ler — UI için güvenli liste
    public static IReadOnlyDictionary<string, Technology> AllValid
    {
        get
        {
            EnsureLoaded();
            return _all.Where(kvp => !IsSkipped(kvp.Key)).ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        }
    }

    public static IReadOnlyCollection<string> ResearchedIds => _researched;
    public static IReadOnlyList<ActiveResearch> ActiveResearchList => _active;
    public static int ResearchSlots => Player?.ResearchSlots ?? 2;
    public static int UsedSlots => _active.Count;

    // Toplanmış modifikatör (ör. "construction_speed" → 0.10 + 0.10 = 0.20)
    public static float GetModifier(string key) => _modifiers.GetValueOrDefault(key);

    // M65.2a: Centralize doctrine caps — returns cap as float (0.25 = 25%)
    public static float GetCap(string key)
    {
        // Cap tanımı: stat -> cap (float format, 0.25 = 2500 bp = 25%)
        var caps = new Dictionary<string, float>
        {
            // Organization caps
            ["organization"] = 0.30f,        // 3000 bp
            ["naval_organization"] = 0.30f,  // 3000 bp
            ["all_organization"] = 0.40f,    // 4000 bp (M65.2b-1: 0.25→0.40 cap raise for cross-tree headroom)
            // Attack caps
            ["land_attack"] = 0.50f,         // 5000 bp
            ["naval_attack"] = 0.50f,        // 5000 bp
            ["air_attack"] = 0.50f,          // 5000 bp
            ["strategic_attack"] = 0.30f,    // 3000 bp
            ["all_attack"] = 0.50f,          // 5000 bp (M65.2b-1: 0.25→0.50 cap raise for cross-tree headroom)
            // Defense caps
            ["land_defense"] = 0.50f,        // 5000 bp
            ["naval_defense"] = 0.50f,       // 5000 bp
            ["air_defense"] = 0.50f,         // 5000 bp
            ["all_defense"] = 0.25f,         // 2500 bp
            // Other caps
            ["air_superiority"] = 0.40f,     // 4000 bp
            ["space_superiority"] = 0.20f,   // 2000 bp
            ["cyber_attack"] = 0.20f,        // 2000 bp
        };
        return caps.GetValueOrDefault(key, 1.0f); // default no cap
    }

    // M9: Odak sisteminden kalıcı modifikatör ekle (toplanır — örn. research_speed
    // odaklara özel araştırma bonusu verir). TechnologySystem oyuncuya özeldir;
    // yalnızca oyuncunun odak efektleri buraya yazar.
    public static void AddModifier(string key, float value)
    {
        _modifiers[key] = _modifiers.GetValueOrDefault(key) + value;
    }

    // Kategori listesi (UI filtresi için; JSON'daki benzersiz kategoriler, atlanmışlar hariç)
    public static List<string> GetCategories()
    {
        EnsureLoaded();
        var set = new SortedSet<string>();
        foreach (var t in _all.Values)
            if (!IsSkipped(t.Id)) set.Add(t.Category);
        return new List<string>(set);
    }

    // ===== M12: Save/Load =====

    public static SaveSystem.TechnologySave GetSaveData()
    {
        return new SaveSystem.TechnologySave
        {
            Researched = _researched.ToArray(),
            Active = _active.Select(a => new SaveSystem.ActiveResearchSave
            {
                TechId = a.Tech.Id,
                ProgressDays = a.ProgressDays
            }).ToArray(),
            Modifiers = new Dictionary<string, float>(_modifiers),
            DoctrineXPByTree = new Dictionary<string, Dictionary<string, int>>(_doctrineXPByTree)
        };
    }

    public static void LoadSaveData(SaveSystem.TechnologySave data)
    {
        if (data == null) return;
        EnsureLoaded();
        _researched.Clear();
        if (data.Researched != null)
            foreach (var id in data.Researched) _researched.Add(id);
        _active.Clear();
        if (data.Active != null)
            foreach (var a in data.Active)
                if (_all.TryGetValue(a.TechId, out var tech))
                    _active.Add(new ActiveResearch { Tech = tech, ProgressDays = a.ProgressDays });
        _modifiers.Clear();
        if (data.Modifiers != null)
            foreach (var kv in data.Modifiers) _modifiers[kv.Key] = kv.Value;

        // M65.2b: Load doctrine XP
        _doctrineXPByTree.Clear();
        if (data.DoctrineXPByTree != null)
            foreach (var kv in data.DoctrineXPByTree)
                _doctrineXPByTree[kv.Key] = new Dictionary<string, int>(kv.Value);

        _initialized = true;
        GD.Print($"TechnologySystem: state yüklendi — Researched={_researched.Count}, Active={_active.Count}, Modifiers={_modifiers.Count}, DoctrineXP countries={_doctrineXPByTree.Count}");
    }

    // ===== M51: EspionageSystem için gerekli API =====

    /// <summary>
    /// Belirli bir ülke için hırsızlanabilecek/araştırılabilecek teknolojileri döndürür.
    /// Oyuncu için: henüz araştırılmamış ve önkoşulları sağlanan teknolojiler.
    /// AI/hedef ülke için: o ülke araştırdığı teknolojiler (bilgi hırsızlığı için).
    /// </summary>
    public static List<string> GetResearchableTechsForCountry(string countryId)
    {
        EnsureLoaded();
        var result = new List<string>();

        if (countryId == GameManager.Instance?.PlayerCountryId)
        {
            // Oyuncu ülkesine hırsızlık: henüz araştırılmamış, önkoşulları sağlanan techler
            foreach (var tech in _all.Values)
            {
                // M65.1: Atlanmış tech'leri filtrele
                if (!_researched.Contains(tech.Id) && !_active.Exists(a => a.Tech.Id == tech.Id) && PrereqsMet(tech.Id) && !IsSkipped(tech.Id))
                    result.Add(tech.Id);
            }
        }
        else
        {
            // Hedef ülke AI: araştırılmış techler (hırsızlanabilir)
            foreach (var id in _researched)
            {
                result.Add(id);
            }
        }

        return result;
    }

    /// <summary>
    /// Belirli bir ülkeye belirli bir teknoloji için araştırma kredisi ekler (progress günü).
    /// Espionage tech theft için kullanılır.
    /// </summary>
    public static void AddResearchCredit(string countryId, string techId, int creditDays)
    {
        EnsureLoaded();
        // M65.1: Atlanmış tech'e kredi eklenemez
        if (!_all.ContainsKey(techId) || IsSkipped(techId))
        {
            GD.PrintErr($"[TechnologySystem] Bilinmeyen veya atlanmış tech: {techId}");
            return;
        }

        // Eğer zaten araştırılmışsa etkisiz
        if (_researched.Contains(techId))
        {
            GD.Print($"[TechnologySystem] Tech zaten araştırılmış: {techId}, kredi eklenmedi");
            return;
        }

        // Aktif araştırmada varsa progress günlerini artır
        var active = _active.Find(a => a.Tech.Id == techId);
        if (active != null)
        {
            active.ProgressDays += creditDays;
            GD.Print($"[TechnologySystem] Aktif araştırmaya kredi eklendi: {techId} +{creditDays} gün (progress: {active.ProgressDays:F1}/{active.Tech.Cost})");
        }
        else
        {
            // Aktif değilse "kredi bankası" olarak sakla (basit implementasyon: direkt araştırılmış say)
            // Gerçek sistemde ayrı bir kredi dictionary'si olabilirdi, şimdilik basit:
            if (creditDays >= _all[techId].Cost)
            {
                CompleteResearch(new ActiveResearch { Tech = _all[techId] });
                GD.Print($"[TechnologySystem] Kredi ile tam araştırma: {techId} (kredi={creditDays} >= maliyet={_all[techId].Cost})");
            }
            else
            {
                // Henüz bitmedi, ilerleme için _active'a ekle (ama slot sayılmasın - research credit özel durumu)
                _active.Add(new ActiveResearch { Tech = _all[techId], ProgressDays = creditDays });
                GD.Print($"[TechnologySystem] Kredi ile kısmi ilerleme: {techId} +{creditDays} gün");
            }
        }
    }

    /// <summary>
    /// Teknoloji adını ID'den döndürür.
    /// </summary>
    public static string GetTechName(string techId)
    {
        EnsureLoaded();
        if (_all.TryGetValue(techId, out var tech))
            return tech.Name;
        return techId;
    }

    /// <summary>
    /// Test/debug için: belirli bir ülke için "araştırılmış" teknoloji ekler.
    /// Espionage tech theft testleri için AI ülkesinin araştırdığı techleri simüle eder.
    /// </summary>
    public static void AddResearchedTechForTest(string techId)
    {
        EnsureLoaded();
        if (_all.ContainsKey(techId))
        {
            _researched.Add(techId);
            GD.Print($"[TechnologySystem] Test için araştırılmış tech eklendi: {techId}");
        }
        else
        {
            GD.PrintErr($"[TechnologySystem] Test için bilinmeyen tech: {techId}");
        }
    }

    // ===== M65.2b: Doctrine XP Methods =====

    /// <summary>
    /// Gets the doctrine XP for a country and tree.
    /// </summary>
    public static int GetDoctrineXP(string countryId, string tree)
    {
        EnsureLoaded();
        if (_doctrineXPByTree.TryGetValue(countryId, out var treeDict) &&
            treeDict.TryGetValue(tree, out int xp))
            return xp;
        return 0;
    }

    /// <summary>
    /// Adds doctrine XP to a country for a specific tree.
    /// Respects yearly cap (passed by caller).
    /// </summary>
    public static void AddDoctrineXP(string countryId, string tree, int xp)
    {
        EnsureLoaded();
        if (xp <= 0) return;

        if (!_doctrineXPByTree.ContainsKey(countryId))
            _doctrineXPByTree[countryId] = new Dictionary<string, int>();

        int current = _doctrineXPByTree[countryId].GetValueOrDefault(tree, 0);
        _doctrineXPByTree[countryId][tree] = current + xp;
        GD.Print($"[TechnologySystem] Doctrine XP added: {countryId} / {tree} +{xp} = {current + xp}");
    }

    /// <summary>
    /// Checks if a doctrine tech can be unlocked (has enough XP, prereqs met, not already researched).
    /// </summary>
    public static bool CanUnlockDoctrine(string countryId, string techId)
    {
        EnsureLoaded();
        if (!_all.TryGetValue(techId, out var tech)) return false;
        if (tech.Category != "Doctrine" || string.IsNullOrEmpty(tech.Tree)) return false;
        if (_researched.Contains(techId)) return false;
        if (!PrereqsMet(techId)) return false;

        int xp = GetDoctrineXP(countryId, tech.Tree);
        int cost = tech.Cost; // Cost is now XP cost for doctrine techs

        return xp >= cost;
    }

    /// <summary>
    /// Unlocks a doctrine tech for a country, spending the XP.
    /// </summary>
    public static bool UnlockDoctrine(string countryId, string techId)
    {
        EnsureLoaded();
        if (!CanUnlockDoctrine(countryId, techId)) return false;

        if (!_all.TryGetValue(techId, out var tech)) return false;

        int cost = tech.Cost;
        int currentXP = GetDoctrineXP(countryId, tech.Tree);
        _doctrineXPByTree[countryId][tech.Tree] = currentXP - cost;

        _researched.Add(techId);
        foreach (var kv in tech.Modifiers)
            _modifiers[kv.Key] = _modifiers.GetValueOrDefault(kv.Key) + kv.Value;

        GD.Print($"[TechnologySystem] Doctrine unlocked: {countryId} / {techId} (cost={cost} XP, remaining {tech.Tree} XP={currentXP - cost})");

        // Recalculate modifiers for all countries since tech effects are global
        RecalculateAllCountryTechModifiers();
        return true;
    }

    /// <summary>
    /// Gets all unlockable doctrine techs for a country and tree.
    /// </summary>
    public static List<string> GetUnlockableDoctrines(string countryId, string tree)
    {
        EnsureLoaded();
        var result = new List<string>();
        foreach (var tech in _all.Values)
        {
            if (tech.Category != "Doctrine" || tech.Tree != tree) continue;
            if (CanUnlockDoctrine(countryId, tech.Id))
                result.Add(tech.Id);
        }
        return result;
    }

    /// <summary>
    /// Gets all doctrine XP for a country (for UI display).
    /// </summary>
    public static IReadOnlyDictionary<string, int> GetAllDoctrineXP(string countryId)
    {
        EnsureLoaded();
        if (_doctrineXPByTree.TryGetValue(countryId, out var treeDict))
            return treeDict;
        return new Dictionary<string, int>();
    }

    /// <summary>
    /// Yearly cap constants for doctrine XP (from M65.2b plan).
    /// </summary>
    public static int GetYearlyCap(string tree)
    {
        return tree switch
        {
            "Land" => 5000,
            "Air" => 3000,
            "Naval" => 3000,
            "Strategic" => 2000,
            _ => 1000
        };
    }

    /// <summary>
    /// Monthly cap constants for doctrine XP (from M65.2b plan).
    /// </summary>
    public static int GetMonthlyCap(string tree, bool isAtWar)
    {
        return tree switch
        {
            "Land" => isAtWar ? 500 : 100,
            "Air" => isAtWar ? 300 : 60,
            "Naval" => isAtWar ? 300 : 60,
            "Strategic" => isAtWar ? 200 : 40,
            _ => 100
        };
    }
}