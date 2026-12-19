using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// FocusSystem için odak ödül çeşitliliği (M68.1) — partial class.
/// Mevcut FocusEffects'e ek olarak 5 yeni ödül türü sağlar:
/// (a) Süreli Ulusal Etki (TimedNationalEffect)
/// (b) Anlık Bina İnsası (InstantBuilding)
/// (c) Araştırma Bonusu (ResearchBonusEffect)
/// (d) Ekipman Stoksuna Ekleme (EquipmentStockpile)
/// (e) Ülkeye Özel Kural Bayrağı (CountryFlagEffect)
/// Veri: Data/focus_rewards.json (odak ID -> ödül listesi)
/// </summary>
public static partial class FocusSystem
{
    // ===== Yeni Ödül Veri Modelleri =====

    /// <summary>(a) Süreli ulusal etki — N gün süren modifikatör</summary>
    public class TimedNationalEffect
    {
        public string EffectId = "";
        public string Name = "";
        public string Description = "";
        public int RemainingDays = 0;
        public Dictionary<string, float> Modifiers = new();
    }

    /// <summary>(b) Anlık bina insası — inşaat kuyruğunu atlayıp anında tamamla</summary>
    public class InstantBuilding
    {
        public string BuildingType = ""; // CivilianFactory, MilitaryFactory, Dockyard, AirBase, RocketSite, SyntheticRefinery, RadarStation, Infrastructure, AntiAir, Fort
        public int Count = 0;
    }

    /// <summary>(c) Araştırma bonusu — kategori/süre/kullanım sayısı bazlı hız bonusu</summary>
    public class ResearchBonusEffect
    {
        public string Category = "";          // TechnologySystem kategori: Infantry, Armor, Air, Naval, Industry, Electronics, SecretWeapons
        public int RemainingDays = 0;         // 0 = süre bazlı değil
        public int UsesRemaining = 0;         // 0 = kullanım bazlı değil
        public float SpeedBonusPercent = 0f;  // 0.25 = %25
    }

    /// <summary>(d) Ekipman stok ekleme — anlık stok artışı</summary>
    public class EquipmentStockpile
    {
        public string EquipmentType = "";     // EquipmentSystem equipment ID
        public int Amount = 0;
    }

    /// <summary>(e) Ülke kural bayrağı — kalıcı veya süreli flag</summary>
    public class CountryFlagEffect
    {
        public string Flag = "";
        public int DurationDays = 0;          // 0 = kalıcı
        public bool Value = true;
    }

    // ===== Odak başına ödül haritası (JSON'dan yüklenir) =====

    private static Dictionary<string, FocusRewardSet> _focusRewards = new();

    public class FocusRewardSet
    {
        public List<TimedNationalEffect> TimedEffects = new();
        public List<InstantBuilding> InstantBuildings = new();
        public List<ResearchBonusEffect> ResearchBonuses = new();
        public List<EquipmentStockpile> EquipmentStockpile = new();
        public List<CountryFlagEffect> CountryFlags = new();
    }

    // ===== Ülke bazlı aktif süreli etkiler (save/load) =====

    private static readonly Dictionary<string, List<TimedNationalEffect>> _activeTimedEffects = new();
    private static readonly Dictionary<string, List<ResearchBonusEffect>> _activeResearchBonuses = new();
    private static readonly Dictionary<string, List<CountryFlagEffect>> _activeCountryFlags = new();

    // ===== Yükleme =====

    /// <summary>FocusRewards.json yükle — EnsureLoaded içinde çağrılır</summary>
    private static void LoadFocusRewards()
    {
        if (_focusRewards.Count > 0) return; // zaten yüklü

        string path = "res://Data/focus_rewards.json";
        if (!FileAccess.FileExists(path))
        {
            GD.Print($"FocusRewards: {path} bulunamadı — yeni ödül türleri pasif");
            return;
        }

        try
        {
            var options = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
            string json = FileAccess.GetFileAsString(path);
            GD.Print($"FocusRewards JSON uzunluk: {json.Length} karakter");
            var wrapper = JsonSerializer.Deserialize<FocusRewardsWrapper>(json, options);
            GD.Print($"FocusRewards wrapper: {(wrapper != null ? "OK" : "NULL")}, FocusRewards: {(wrapper?.FocusRewards != null ? wrapper.FocusRewards.Count : 0)}");
            if (wrapper?.FocusRewards != null)
            {
                _focusRewards = wrapper.FocusRewards;
                foreach (var kv in _focusRewards)
                {
                    GD.Print($"  Odak '{kv.Key}': Timed={kv.Value.TimedEffects?.Count ?? 0}, Building={kv.Value.InstantBuildings?.Count ?? 0}, Research={kv.Value.ResearchBonuses?.Count ?? 0}, Equipment={kv.Value.EquipmentStockpile?.Count ?? 0}, Flags={kv.Value.CountryFlags?.Count ?? 0}");
                }
                int total = _focusRewards.Values.Sum(r => (r.TimedEffects?.Count ?? 0) + (r.InstantBuildings?.Count ?? 0) + (r.ResearchBonuses?.Count ?? 0) + (r.EquipmentStockpile?.Count ?? 0) + (r.CountryFlags?.Count ?? 0));
                GD.Print($"FocusRewards yüklendi: {_focusRewards.Count} odak, {total} yeni ödül");
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"FocusRewards parse hatası: {e.Message}");
        }
    }

    private class FocusRewardsWrapper
    {
        public Dictionary<string, FocusRewardSet> FocusRewards = new();
    }

    // ===== Yeni ödüllerin uygulanması (ApplyFocusEffects içinden çağrılır) =====

    /// <summary>Odak tamamlandığında yeni ödül türlerini uygula</summary>
    private static void ApplyFocusRewards(CountryFocusState st, Focus f)
    {
        if (!_focusRewards.TryGetValue(f.Id, out var rewards)) return;

        var data = CountryDatabase.GetOrCreate(st.CountryId, "");
        if (data == null) return;

        bool isPlayer = GM != null && st.CountryId == GM.PlayerCountryId;

        // (a) Süreli ulusal etkiler
        foreach (var eff in rewards.TimedEffects)
        {
            var active = new TimedNationalEffect
            {
                EffectId = eff.EffectId,
                Name = eff.Name,
                Description = eff.Description,
                RemainingDays = eff.RemainingDays,
                Modifiers = new Dictionary<string, float>(eff.Modifiers)
            };
            _activeTimedEffects.GetOrAdd(st.CountryId, () => new List<TimedNationalEffect>()).Add(active);
            GD.Print($"[FocusReward] {st.CountryId}: Süreli etki başladı — {active.Name} ({active.RemainingDays} gün, {active.Modifiers.Count} modifikatör)");
        }

        // (b) Anlık bina insası
        foreach (var bld in rewards.InstantBuildings)
        {
            for (int i = 0; i < bld.Count; i++)
            {
                EconomySystem.CompleteBuildingInstantly(st.CountryId, bld.BuildingType);
            }
            GD.Print($"[FocusReward] {st.CountryId}: Anlık bina — {bld.BuildingType} x{bld.Count}");
        }

        // (c) Araştırma bonusları
        foreach (var rb in rewards.ResearchBonuses)
        {
            var active = new ResearchBonusEffect
            {
                Category = rb.Category,
                RemainingDays = rb.RemainingDays,
                UsesRemaining = rb.UsesRemaining,
                SpeedBonusPercent = rb.SpeedBonusPercent
            };
            _activeResearchBonuses.GetOrAdd(st.CountryId, () => new List<ResearchBonusEffect>()).Add(active);
            string basis = rb.RemainingDays > 0 ? $"{rb.RemainingDays} gün" : $"{rb.UsesRemaining} kullanım";
            GD.Print($"[FocusReward] {st.CountryId}: Araştırma bonusu — {rb.Category} %{rb.SpeedBonusPercent * 100:F0} ({basis})");
        }

        // (d) Ekipman stok ekleme
        foreach (var eq in rewards.EquipmentStockpile)
        {
            EquipmentSystem.AddToStockpile(st.CountryId, eq.EquipmentType, eq.Amount);
            GD.Print($"[FocusReward] {st.CountryId}: Stok ekleme — {eq.EquipmentType} x{eq.Amount}");
        }

        // (e) Ülke bayrakları
        foreach (var flag in rewards.CountryFlags)
        {
            var active = new CountryFlagEffect
            {
                Flag = flag.Flag,
                DurationDays = flag.DurationDays,
                Value = flag.Value
            };
            _activeCountryFlags.GetOrAdd(st.CountryId, () => new List<CountryFlagEffect>()).Add(active);

            // Kalıcı flag'leri CountryData'ya da yaz (diğer sistemler HasFlag ile sorgular)
            if (flag.DurationDays == 0)
            {
                data.SetFlag(flag.Flag, flag.Value);
            }
            GD.Print($"[FocusReward] {st.CountryId}: Bayrak — {flag.Flag} = {flag.Value} {(flag.DurationDays > 0 ? $"{flag.DurationDays} gün" : "(kalıcı)")}");
        }
    }

    // ===== Günlük tick: süreli etkileri azalt, bitenleri temizle =====

    /// <summary>DailyTick'te çağrılır — süreli etkileri 1 gün azalt, bitenleri kaldır</summary>
    public static void DailyTickRewards()
    {
        // Süreli ulusal etkiler
        foreach (var kv in _activeTimedEffects.ToList())
        {
            var list = kv.Value;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                list[i].RemainingDays--;
                if (list[i].RemainingDays <= 0)
                {
                    GD.Print($"[FocusReward] {kv.Key}: Süreli etki bitti — {list[i].Name}");
                    list.RemoveAt(i);
                }
            }
            if (list.Count == 0) _activeTimedEffects.Remove(kv.Key);
        }

        // Araştırma bonusları (süre bazlı)
        foreach (var kv in _activeResearchBonuses.ToList())
        {
            var list = kv.Value;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].RemainingDays > 0)
                {
                    list[i].RemainingDays--;
                    if (list[i].RemainingDays <= 0)
                    {
                        GD.Print($"[FocusReward] {kv.Key}: Araştırma bonusu bitti — {list[i].Category}");
                        list.RemoveAt(i);
                    }
                }
            }
            if (list.Count == 0) _activeResearchBonuses.Remove(kv.Key);
        }

        // Ülke bayrakları (süreli)
        foreach (var kv in _activeCountryFlags.ToList())
        {
            var list = kv.Value;
            var data = CountryDatabase.GetOrCreate(kv.Key, "");
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].DurationDays > 0)
                {
                    list[i].DurationDays--;
                    if (list[i].DurationDays <= 0)
                    {
                        // Süreli bayrak bitti — CountryData'dan kaldır
                        if (data != null) data.RemoveFlag(list[i].Flag);
                        GD.Print($"[FocusReward] {kv.Key}: Süreli bayrak bitti — {list[i].Flag}");
                        list.RemoveAt(i);
                    }
                }
            }
            if (list.Count == 0) _activeCountryFlags.Remove(kv.Key);
        }
    }

    // ===== Sorgular (diğer sistemler için) =====

    /// <summary>Araştırma hızı çarpanına ek bonus (TechnologySystem.GetResearchSpeedMultiplier çağırır)</summary>
    public static float GetResearchBonusMultiplier(string countryId, string category)
    {
        if (!_activeResearchBonuses.TryGetValue(countryId, out var list)) return 1f;
        float mult = 1f;
        foreach (var rb in list)
        {
            if (rb.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
            {
                if (rb.UsesRemaining > 0)
                {
                    rb.UsesRemaining--;
                    mult += rb.SpeedBonusPercent / 100f;
                    if (rb.UsesRemaining <= 0)
                    {
                        GD.Print($"[FocusReward] {countryId}: Araştırma bonusu kullanıldı — {category} (kalan: {rb.UsesRemaining})");
                    }
                }
                else if (rb.RemainingDays > 0)
                {
                    mult += rb.SpeedBonusPercent / 100f;
                }
            }
        }
        return mult;
    }

    /// <summary>Ülke bayrağı sorgula (CountryData.HasFlag kullanır — kalıcı+süreli)</summary>
    public static bool HasCountryFlag(string countryId, string flag)
    {
        var data = CountryDatabase.GetOrCreate(countryId, "");
        if (data != null && data.HasFlag(flag)) return true;
        if (_activeCountryFlags.TryGetValue(countryId, out var list))
        {
            foreach (var f in list)
                if (f.Flag == flag && f.Value) return true;
        }
        return false;
    }

    // ===== M12: Save/Load =====

    /// <summary>SaveSystem.FocusSave'a eklenecek yeni alanlar</summary>
    public class FocusRewardsSaveData
    {
        public TimedEffectSave[] TimedEffects = Array.Empty<TimedEffectSave>();
        public ResearchBonusSave[] ResearchBonuses = Array.Empty<ResearchBonusSave>();
        public CountryFlagSave[] CountryFlags = Array.Empty<CountryFlagSave>();
    }

    public class TimedEffectSave
    {
        public string CountryId = "";
        public string EffectId = "";
        public string Name = "";
        public string Description = "";
        public int RemainingDays = 0;
        public Dictionary<string, float> Modifiers = new();
    }

    public class ResearchBonusSave
    {
        public string CountryId = "";
        public string Category = "";
        public int RemainingDays = 0;
        public int UsesRemaining = 0;
        public float SpeedBonusPercent = 0f;
    }

    public class CountryFlagSave
    {
        public string CountryId = "";
        public string Flag = "";
        public int DurationDays = 0;
        public bool Value = true;
    }

    /// <summary>GetSaveData için yardımcı — FocusSystem.GetSaveData içinde çağrılır</summary>
    public static FocusRewardsSaveData GetRewardsSaveData()
    {
        var result = new FocusRewardsSaveData
        {
            TimedEffects = _activeTimedEffects.SelectMany(kv => kv.Value.Select(e => new TimedEffectSave
            {
                CountryId = kv.Key,
                EffectId = e.EffectId,
                Name = e.Name,
                Description = e.Description,
                RemainingDays = e.RemainingDays,
                Modifiers = new Dictionary<string, float>(e.Modifiers)
            })).ToArray(),
            ResearchBonuses = _activeResearchBonuses.SelectMany(kv => kv.Value.Select(e => new ResearchBonusSave
            {
                CountryId = kv.Key,
                Category = e.Category,
                RemainingDays = e.RemainingDays,
                UsesRemaining = e.UsesRemaining,
                SpeedBonusPercent = e.SpeedBonusPercent
            })).ToArray(),
            CountryFlags = _activeCountryFlags.SelectMany(kv => kv.Value.Select(e => new CountryFlagSave
            {
                CountryId = kv.Key,
                Flag = e.Flag,
                DurationDays = e.DurationDays,
                Value = e.Value
            })).ToArray()
        };
        return result;
    }

    /// <summary>LoadSaveData için yardımcı — FocusSystem.LoadSaveData içinde çağrılır</summary>
    public static void LoadRewardsSaveData(FocusRewardsSaveData data)
    {
        if (data == null) return;

        _activeTimedEffects.Clear();
        _activeResearchBonuses.Clear();
        _activeCountryFlags.Clear();

        if (data.TimedEffects != null)
        {
            foreach (var s in data.TimedEffects)
            {
                var eff = new TimedNationalEffect
                {
                    EffectId = s.EffectId,
                    Name = s.Name,
                    Description = s.Description,
                    RemainingDays = s.RemainingDays,
                    Modifiers = new Dictionary<string, float>(s.Modifiers)
                };
                _activeTimedEffects.GetOrAdd(s.CountryId, () => new List<TimedNationalEffect>()).Add(eff);
            }
        }

        if (data.ResearchBonuses != null)
        {
            foreach (var s in data.ResearchBonuses)
            {
                var rb = new ResearchBonusEffect
                {
                    Category = s.Category,
                    RemainingDays = s.RemainingDays,
                    UsesRemaining = s.UsesRemaining,
                    SpeedBonusPercent = s.SpeedBonusPercent
                };
                _activeResearchBonuses.GetOrAdd(s.CountryId, () => new List<ResearchBonusEffect>()).Add(rb);
            }
        }

        if (data.CountryFlags != null)
        {
            foreach (var s in data.CountryFlags)
            {
                var flag = new CountryFlagEffect
                {
                    Flag = s.Flag,
                    DurationDays = s.DurationDays,
                    Value = s.Value
                };
                _activeCountryFlags.GetOrAdd(s.CountryId, () => new List<CountryFlagEffect>()).Add(flag);

                // Kalıcı flag'leri CountryData'ya da geri yükle
                if (s.DurationDays == 0)
                {
                    var cdata = CountryDatabase.GetOrCreate(s.CountryId, "");
                    cdata?.SetFlag(s.Flag, s.Value);
                }
            }
        }

        GD.Print($"FocusRewards: state yüklendi — TimedEffects={data.TimedEffects?.Length ?? 0}, ResearchBonuses={data.ResearchBonuses?.Length ?? 0}, CountryFlags={data.CountryFlags?.Length ?? 0}");
    }

    /// <summary>Senaryo değişince cache temizle</summary>
    public static void ResetRewardsForScenario()
    {
        _focusRewards.Clear();
        _activeTimedEffects.Clear();
        _activeResearchBonuses.Clear();
        _activeCountryFlags.Clear();
    }

    // ===== Test kancası =====

    private static bool _rewardsTestMode = false;

    public static void EnableRewardsTestMode() => _rewardsTestMode = true;

    /// <summary>--focus-rewards-test: her ödül türünü test et</summary>
    public static void RunFocusRewardsTest()
    {
        if (!_rewardsTestMode) return;

        GD.Print("=== FOCUS REWARDS TEST BAŞLADI ===");

        // Test verisi yükle (test modunda Data/focus_rewards.json olmalı)
        LoadFocusRewards();

        // Test 1: JSON yüklendi mi?
        bool jsonLoaded = _focusRewards.Count > 0;
        GD.Print($"Test 1 - JSON Yükleme: {(jsonLoaded ? "PASS" : "FAIL")} ({_focusRewards.Count} odak)");

        // Test 2: ger_rearmament ödülleri doğrula
        bool gerRewards = false;
        if (_focusRewards.TryGetValue("ger_rearmament", out var gerReward))
        {
            gerRewards = gerReward.TimedEffects.Count > 0 &&
                         gerReward.InstantBuildings.Count > 0 &&
                         gerReward.ResearchBonuses.Count > 0 &&
                         gerReward.EquipmentStockpile.Count > 0 &&
                         gerReward.CountryFlags.Count > 0;
        }
        GD.Print($"Test 2 - GER Rewards: {(gerRewards ? "PASS" : "FAIL")}");

        // Test 3: test_timed ödülleri doğrula
        bool timedReward = false;
        if (_focusRewards.TryGetValue("test_timed", out var timedRewardData))
        {
            timedReward = timedRewardData.TimedEffects.Count > 0;
        }
        GD.Print($"Test 3 - Test Timed: {(timedReward ? "PASS" : "FAIL")}");

        // Test 4: test_building ödülleri doğrula
        bool buildingReward = false;
        if (_focusRewards.TryGetValue("test_building", out var buildingRewardData))
        {
            buildingReward = buildingRewardData.InstantBuildings.Count > 0;
        }
        GD.Print($"Test 4 - Test Building: {(buildingReward ? "PASS" : "FAIL")}");

        // Test 5: test_research ödülleri doğrula
        bool researchReward = false;
        if (_focusRewards.TryGetValue("test_research", out var researchRewardData))
        {
            researchReward = researchRewardData.ResearchBonuses.Count > 0;
        }
        GD.Print($"Test 5 - Test Research: {(researchReward ? "PASS" : "FAIL")}");

        // Test 6: test_equipment ödülleri doğrula
        bool equipmentReward = false;
        if (_focusRewards.TryGetValue("test_equipment", out var equipmentRewardData))
        {
            equipmentReward = equipmentRewardData.EquipmentStockpile.Count > 0;
        }
        GD.Print($"Test 6 - Test Equipment: {(equipmentReward ? "PASS" : "FAIL")}");

        // Test 7: test_flag ödülleri doğrula
        bool flagReward = false;
        if (_focusRewards.TryGetValue("test_flag", out var flagRewardData))
        {
            flagReward = flagRewardData.CountryFlags.Count > 0;
        }
        GD.Print($"Test 7 - Test Flag: {(flagReward ? "PASS" : "FAIL")}");

        // Test 8: Save/Load round-trip (gerçek odak tamamlama ile)
        GD.Print("--- Test 8: Save/Load Round-trip ---");

        // Test ülkesini ayarla ve oyuncu ülkesine yap
        string testCountry = "TEST";
        var testData = CountryDatabase.GetOrCreate(testCountry, "Test Country");
        testData.CivFactories = 10;
        testData.MilFactories = 5;
        testData.Dockyards = 3;
        testData.ResearchSlots = 2;

        var st = GetOrCreateState(testCountry);
        st.Tree = new FocusTree { Id = "TEST", Name = "Test Tree" };
        st.Tree.Focuses = new List<Focus>
        {
            new Focus { Id = "test_timed", Name = "Test Timed", Cost = 1, Effects = new FocusEffects() },
            new Focus { Id = "test_building", Name = "Test Building", Cost = 1, Effects = new FocusEffects() },
            new Focus { Id = "test_research", Name = "Test Research", Cost = 1, Effects = new FocusEffects() },
            new Focus { Id = "test_equipment", Name = "Test Equipment", Cost = 1, Effects = new FocusEffects() },
            new Focus { Id = "test_flag", Name = "Test Flag", Cost = 1, Effects = new FocusEffects() }
        };
        foreach (var f in st.Tree.Focuses) st.Tree.ById[f.Id] = f;

        // Oyuncu ülkesini TEST yap (DailyTick sadece oyuncu için çalışır)
        var gm = GameManager.Instance;
        if (gm != null)
        {
            gm.SetPlayerCountry(testCountry);
        }

        // Gerçek odakları başlat ve tamamla (her biri için DailyTick çağır)
        string[] testFocuses = { "test_timed", "test_building", "test_research", "test_equipment", "test_flag" };
        foreach (var focusId in testFocuses)
        {
            StartFocusFor(st, focusId, false);
            // Odak tamamlanana kadar DailyTick çağır (cost=1, bu yüzden 1 DailyTick yeterli)
            DailyTick();
            // Ayrıca Rewards DailyTick'i de çağır
            DailyTickRewards();
        }

        // Şimdi save/load test et
        var saveData = GetRewardsSaveData();
        _activeTimedEffects.Clear();
        _activeResearchBonuses.Clear();
        _activeCountryFlags.Clear();
        LoadRewardsSaveData(saveData);
        bool loaded = _activeTimedEffects.Count > 0 || _activeResearchBonuses.Count > 0 || _activeCountryFlags.Count > 0;
        GD.Print($"  Veri yüklendi: {(loaded ? "PASS" : "FAIL")}");

        bool allPass = jsonLoaded && gerRewards && timedReward && buildingReward && researchReward && equipmentReward && flagReward && loaded;
        GD.Print($"=== FOCUS REWARDS TEST SONUÇ: {(allPass ? "PASS ✓" : "FAIL ✗")} ===");

        if (allPass)
        {
            GameManager.Instance?.GetTree()?.Quit(0);
        }
        else
        {
            GameManager.Instance?.GetTree()?.Quit(1);
        }
    }
}

// Yardımcı extension: Dictionary.GetOrAdd
public static class DictExtensions
{
    public static TValue GetOrAdd<TKey, TValue>(this Dictionary<TKey, TValue> dict, TKey key, Func<TValue> factory)
    {
        if (dict.TryGetValue(key, out var value)) return value;
        value = factory();
        dict[key] = value;
        return value;
    }
}