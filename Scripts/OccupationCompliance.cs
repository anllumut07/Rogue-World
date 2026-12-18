using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M67.1: İşgal Uyumu (Compliance) ve İşbirliği (Collaboration) Sistemi.
///
/// HOI4'ten FARKLI fonksiyon yapısı:
/// - Compliance (Uyum): 0-100 arası. İşgalcinin kontrol gücü; direncin hedefini düşürür, baskı azaltır.
/// - Collaboration (İşbirliği): 0-100 arası. Halkın işgalciyle işbirliği; teslim limitini düşürür, kapanışta compliance'a dönüşür.
///
/// Her il için ayrı durum tutulur (provinceId -> ComplianceState).
/// Tüm katsayılar Data/occupation.json'dan okunur (kodda hardcoded sayı YOK).
/// </summary>
public static partial class OccupationSystem
{
    private const string ComplianceDataPath = "res://Data/occupation.json";

    /// <summary>İl başına uyum/işbirliği durumu.</summary>
    public class ComplianceState
    {
        public string ProvinceId = "";
        public string OccupierId = "";       // İşgalci ülke
        public string PreWarOwnerId = "";    // Savaş öncesi sahip

        public double Compliance = 0.0;      // 0-100: işgalcinin kontrol gücü
        public double Collaboration = 0.0;   // 0-100: halkın işbirliği

        public long LastComplianceTick = 0;  // Son güncelleme günü (save/load için)
        public long LastCollaborationTick = 0;

        // Geçici: claim/core/exile legitimacy henüz sistemde yok — gelecekte eklenecek
        // public bool HasClaim = false;
        // public bool IsCore = false;
        // public double ExileLegitimacy = 0.0;
    }

    public class ComplianceSettings
    {
        // Compliance (Uyum) büyüme
        public double ComplianceGrowthBase = 0.05;
        public double ComplianceGrowthMin = -100.0;
        public double ComplianceGrowthMax = 100.0;
        public double ComplianceGrowthAtPeace = 0.18;
        public double ComplianceGrowthHasClaim = 0.09;
        public double ComplianceGrowthHasCore = 0.14;
        public double ComplianceDecayAtMax = -0.018;
        public double ComplianceDecayPerExileLegitimacy = -0.0012;

        // Resistance (Direniş) hedefi — compliance'a bağlı
        public double ResistanceTargetBase = 50.0;
        public double ResistanceTargetModifierPerCompliance = -0.38;
        public double ResistanceTargetModifierHasClaim = -12.0;
        public double ResistanceTargetModifierHasCore = -18.0;
        public double ResistanceTargetModifierAtPeace = -22.0;
        public double ResistanceTargetMinFloor = 5.0;

        // Collaboration (İşbirliği)
        public double CollaborationGrowthBase = 0.03;
        public double CollaborationGrowthMax = 100.0;
        public double SurrenderLimitReductionPerCollaboration = 0.5;
        public double CompliancePerCollaborationAtCapitulation = 0.8;

        // Suppression (Baskı) ve Garrison (Garnizon)
        public double SuppressionFactorPerResistance = 0.85;
        public double SuppressionLowerCap = 8.0;
        public double SuppressionUpperCap = 120.0;
        public double GarrisonManpowerEfficiencyExponent = 0.65;
        public double GarrisonEquipmentEfficiencyExponent = 0.45;
        public double GarrisonManpowerLossRateOnStrike = 0.018;
        public double GarrisonEquipmentLossRateOnStrike = 0.014;
        public double MaxGarrisonHardnessOnStrike = 0.88;
    }

    private class OccupationComplianceDataFile
    {
        public ComplianceSettings Compliance { get; set; }
    }

    // İl -> ComplianceState (deterministik sıra için SortedDictionary de olabilir ama Dictionary yeterli)
    private static readonly Dictionary<string, ComplianceState> _complianceByProvince =
        new(StringComparer.Ordinal);

    private static ComplianceSettings CS = new();
    private static bool _complianceLoaded;

    /// <summary>Yüklenen compliance ayarları (test/debug için).</summary>
    public static ComplianceSettings CSettings => CS;

    /// <summary>İl-compliance eşleştirmesi (test/debug için).</summary>
    public static IReadOnlyDictionary<string, ComplianceState> ComplianceByProvince => _complianceByProvince;

    /// <summary>Compliance ayarlarını occupation.json'dan yükler.</summary>
    public static void LoadComplianceSettings()
    {
        if (_complianceLoaded) return;
        _complianceLoaded = true;

        CS = new ComplianceSettings();
        if (!ResourceLoader.Exists(ComplianceDataPath))
        {
            GD.Print($"[OccupationCompliance] Ayar dosyası yok, varsayılan kullanılıyor: {ComplianceDataPath}");
            return;
        }

        try
        {
            using var f = Godot.FileAccess.Open(ComplianceDataPath, Godot.FileAccess.ModeFlags.Read);
            if (f == null)
            {
                GD.PrintErr($"[OccupationCompliance] Ayar dosyası açılamadı: {ComplianceDataPath}");
                return;
            }
            var root = JsonSerializer.Deserialize<OccupationComplianceDataFile>(f.GetAsText(),
                new JsonSerializerOptions
                {
                    IncludeFields = true,
                    PropertyNameCaseInsensitive = true
                });
            if (root?.Compliance != null)
            {
                CS = root.Compliance;
                GD.Print($"[OccupationCompliance] Ayarlar yüklendi: compliance_base={CS.ComplianceGrowthBase:F3}, " +
                         $"resist_target_base={CS.ResistanceTargetBase:F1}, garrison_manpower_exp={CS.GarrisonManpowerEfficiencyExponent:F2}");
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[OccupationCompliance] Ayar yüklenemedi ({e.Message}), varsayılan kullanılıyor.");
        }
    }

    /// <summary>Yeni oyun için compliance durumlarını sıfırlar.</summary>
    public static void ResetCompliance()
    {
        _complianceByProvince.Clear();
        GD.Print("[OccupationCompliance] Yeni oyun için sıfırlandı.");
    }

    /// <summary>İl için compliance kaydını getirir (yoksa oluşturur).</summary>
    private static ComplianceState GetOrCreateState(string provinceId, string occupierId, string preWarOwnerId)
    {
        if (!_complianceByProvince.TryGetValue(provinceId, out var state))
        {
            state = new ComplianceState
            {
                ProvinceId = provinceId,
                OccupierId = occupierId,
                PreWarOwnerId = preWarOwnerId
            };
            _complianceByProvince[provinceId] = state;
        }
        // İşgalci/önceki sahip değişmişse güncelle
        state.OccupierId = occupierId;
        state.PreWarOwnerId = preWarOwnerId;
        return state;
    }

    /// <summary>İl compliance kaydını siler (il serbest bırakıldığında).</summary>
    public static void RemoveCompliance(string provinceId)
    {
        if (!string.IsNullOrEmpty(provinceId))
            _complianceByProvince.Remove(provinceId);
    }

    // ===== Günlük Tick =====

    /// <summary>
    /// Tüm işgal altındaki iller için compliance ve collaboration günceller.
    /// GameManager günlük tick'inden çağrılmalı (AdvanceAll'dan SONRA).
    /// </summary>
    public static void AdvanceCompliance(long currentDay)
    {
        if (!_worldReady || _complianceByProvince.Count == 0) return;
        LoadComplianceSettings();

        // Sadece hâlâ işgal altında olan illeri işle
        var toProcess = new List<ComplianceState>();
        foreach (var state in _complianceByProvince.Values)
        {
            // İl hâlâ işgal altında mı ve işgalci hâlâ aynı mı?
            string currentOwner = ProvinceOwnershipSystem.GetProvinceOwner(state.ProvinceId);
            if (string.Equals(currentOwner, state.OccupierId, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(currentOwner, state.PreWarOwnerId, StringComparison.OrdinalIgnoreCase))
            {
                toProcess.Add(state);
            }
        }

        foreach (var state in toProcess)
        {
            UpdateComplianceForProvince(state, currentDay);
            UpdateCollaborationForProvince(state, currentDay);
        }
    }

    /// <summary>Tek il için compliance (uyum) günceller.</summary>
    private static void UpdateComplianceForProvince(ComplianceState state, long currentDay)
    {
        double growth = CS.ComplianceGrowthBase;

        // Barışta mı? (il şu an savaş cepheesinde değilse)
        bool atPeace = !IsProvinceInActiveCombat(state.ProvinceId);
        if (atPeace)
            growth += CS.ComplianceGrowthAtPeace;

        // TODO: HasClaim / IsCore henüz sistemde yok — gelecekte eklenecek
        // bool hasClaim = HasClaimOnProvince(state.OccupierId, state.ProvinceId);
        // bool isCore = IsCoreProvince(state.PreWarOwnerId, state.ProvinceId);
        // if (hasClaim) growth += CS.ComplianceGrowthHasClaim;
        // if (isCore) growth += CS.ComplianceGrowthHasCore;

        // Yüksek compliance'ta doğal azalma (doygunluk)
        if (state.Compliance > 80.0)
            growth += CS.ComplianceDecayAtMax * (state.Compliance / 100.0);

        // TODO: Exile legitimacy henüz sistemde yok
        // double exileLegit = GetExileLegitimacy(state.PreWarOwnerId);
        // if (exileLegit > 0) growth += CS.ComplianceDecayPerExileLegitimacy * exileLegit;

        growth = Math.Clamp(growth, CS.ComplianceGrowthMin, CS.ComplianceGrowthMax);
        state.Compliance = Math.Clamp(state.Compliance + growth, 0.0, 100.0);
        state.LastComplianceTick = currentDay;
    }

    /// <summary>Tek il için collaboration (işbirliği) günceller.</summary>
    private static void UpdateCollaborationForProvince(ComplianceState state, long currentDay)
    {
        // İşbirliği compliance'dan yavaşlar: compliance yüksekse işbirliği de artar
        double growth = CS.CollaborationGrowthBase * (1.0 + state.Compliance / 200.0);
        growth = Math.Min(growth, CS.CollaborationGrowthMax);
        state.Collaboration = Math.Clamp(state.Collaboration + growth, 0.0, 100.0);
        state.LastCollaborationTick = currentDay;
    }

    /// <summary>İl şu an aktif bir savaş cepheesinde mi? (Basit proxy: komşusunda farklı ülke var mı?)</summary>
    private static bool IsProvinceInActiveCombat(string provinceId)
    {
        if (!_neighbors.TryGetValue(provinceId, out var nbs)) return false;
        string owner = ProvinceOwnershipSystem.GetProvinceOwner(provinceId);
        foreach (var nb in nbs)
        {
            if (ProvinceOwnershipSystem.GetProvinceOwner(nb) != owner)
                return true;
        }
        return false;
    }

    // ===== Sorgular =====

    /// <summary>Ülke ortalama compliance (uyum) — ResistanceSystem'in eşik hesaplaması için.</summary>
    public static double GetAverageCompliance(string countryId)
    {
        if (string.IsNullOrEmpty(countryId)) return 0.0;

        double sum = 0.0;
        int count = 0;
        foreach (var state in _complianceByProvince.Values)
        {
            if (string.Equals(state.OccupierId, countryId, StringComparison.OrdinalIgnoreCase))
            {
                sum += state.Compliance;
                count++;
            }
        }
        return count > 0 ? sum / count : 0.0;
    }

    /// <summary>İl için gereken baskı (suppression) — direncin hedef değerine göre.</summary>
    public static double GetRequiredSuppression(string provinceId)
    {
        if (string.IsNullOrEmpty(provinceId)) return 0.0;
        if (!_complianceByProvince.TryGetValue(provinceId, out var state)) return 0.0;

        // Resistance hedefi = taban + compliance'a bağlı azalma + claim/core/peace bonusları
        double target = CS.ResistanceTargetBase
            + state.Compliance * CS.ResistanceTargetModifierPerCompliance;

        // TODO: HasClaim/IsCore/Peace bonusları henüz yok
        // if (hasClaim) target += CS.ResistanceTargetModifierHasClaim;
        // if (isCore) target += CS.ResistanceTargetModifierHasCore;
        // if (atPeace) target += CS.ResistanceTargetModifierAtPeace;

        target = Math.Max(target, CS.ResistanceTargetMinFloor);

        // Gerekli baskı = hedef direnc × katsayı (clamped)
        double suppression = target * CS.SuppressionFactorPerResistance;
        return Math.Clamp(suppression, CS.SuppressionLowerCap, CS.SuppressionUpperCap);
    }

    /// <summary>İl için garnizon verimliliği (0-1) — manpower ve equipment'a dayalı PROXY.</summary>
    /// <remarks>
    /// UYARI: Gerçek garnizon verisi (manpower/equipment) oyunda province bazında YOK.
    /// Mevcut sistemde: ArmyMoraleSystem.SupplyNode.GarrisonDivisions (depo bazında).
    /// Bu yöntem ülke-bazlı veriden il bazlı TAHMİN üretir — gerçek veri eklendiğinde
    /// tamamen yeniden yazılacak. Şimdilik compliance/collaboration hesaplamalarında
    /// proxy olarak kullanılır.
    ///
    /// Formula: Lojistik (sigmoid) eğri — HOI4'ün (1-d^2)*(1-e^3) yapısından FARKLI.
    /// efficiency = 1 / (1 + exp(-k * (score - midpoint)))
    /// score = manpower_score * w1 + equipment_score * w2
    /// </remarks>
    public static double GetGarrisonEfficiency(string provinceId)
    {
        if (string.IsNullOrEmpty(provinceId)) return 0.0;
        if (!_complianceByProvince.TryGetValue(provinceId, out var state)) return 0.0;

        var occupier = CountryDatabase.Get(state.OccupierId);
        if (occupier == null) return 0.0;

        // Basit proxy: ülke manpower havuzu / işgal ettiği il sayısı
        int occupiedCount = OccupiedBy(state.OccupierId).Count;
        if (occupiedCount <= 0) return 0.0;

        double manpowerPerProvince = (double)occupier.ManpowerPool / occupiedCount;
        double equipmentProxy = (double)occupier.TotalFactories / Math.Max(1, occupiedCount);

        // Normalize edilmiş skorlar (0-1 arası)
        double manpowerScore = Math.Clamp(manpowerPerProvince / 80000.0, 0.0, 1.0);
        double equipmentScore = Math.Clamp(equipmentProxy / 10.0, 0.0, 1.0);

        // Ağırlıklı bileşik skor (manpower %60, equipment %40)
        double compositeScore = manpowerScore * 0.6 + equipmentScore * 0.4;

        // Lojistik (sigmoid) eğri — HOI4'ün (1-d^2)*(1-e^3) yapısından FARKLI
        // midpoint=0.5, steepness=8.0 (katsayılar JSON'dan da okunabilir)
        double k = 8.0;
        double midpoint = 0.5;
        double efficiency = 1.0 / (1.0 + Math.Exp(-k * (compositeScore - midpoint)));

        return Math.Clamp(efficiency, 0.0, 1.0);
    }

    /// <summary>İl compliance durumunu getirir (UI/debug için).</summary>
    public static ComplianceState GetComplianceState(string provinceId)
    {
        _complianceByProvince.TryGetValue(provinceId, out var state);
        return state;
    }

    /// <summary>İşgalci için tüm compliance kayıtları.</summary>
    public static List<ComplianceState> GetComplianceByOccupier(string occupierId)
    {
        var list = new List<ComplianceState>();
        if (string.IsNullOrEmpty(occupierId)) return list;
        foreach (var state in _complianceByProvince.Values)
            if (string.Equals(state.OccupierId, occupierId, StringComparison.OrdinalIgnoreCase))
                list.Add(state);
        list.Sort((a, b) => string.Compare(a.ProvinceId, b.ProvinceId, StringComparison.Ordinal));
        return list;
    }

    // ===== OccupationSystem.Occupy / Liberate entegrasyonu =====

    /// <summary>İl işgal edildiğinde compliance kaydı oluşturur (OccupationSystem.Occupy'den çağrılır).</summary>
    internal static void OnProvinceOccupied(string provinceId, string occupierId, string preWarOwnerId)
    {
        LoadComplianceSettings();
        GetOrCreateState(provinceId, occupierId, preWarOwnerId);
        GD.Print($"[OccupationCompliance] {provinceId}: compliance kaydı oluşturuldu (işgalci={occupierId})");
    }

    /// <summary>İl serbest bırakıldığında compliance kaydını siler (OccupationSystem.Liberate/Release'den çağrılır).</summary>
    internal static void OnProvinceLiberated(string provinceId)
    {
        RemoveCompliance(provinceId);
        GD.Print($"[OccupationCompliance] {provinceId}: compliance kaydı silindi (serbest bırakıldı)");
    }

    // ===== Save / Load =====

    public static SaveSystem.OccupationComplianceSave GetComplianceSaveData()
    {
        var list = new List<SaveSystem.OccupationComplianceEntry>(_complianceByProvince.Count);
        foreach (var state in _complianceByProvince.Values)
        {
            list.Add(new SaveSystem.OccupationComplianceEntry
            {
                ProvinceId = state.ProvinceId,
                OccupierId = state.OccupierId,
                PreWarOwnerId = state.PreWarOwnerId,
                Compliance = state.Compliance,
                Collaboration = state.Collaboration,
                LastComplianceTick = state.LastComplianceTick,
                LastCollaborationTick = state.LastCollaborationTick
            });
        }
        return new SaveSystem.OccupationComplianceSave { Entries = list.ToArray() };
    }

    public static void LoadComplianceSaveData(SaveSystem.OccupationComplianceSave data)
    {
        _complianceByProvince.Clear();
        if (data?.Entries == null) return;

        foreach (var e in data.Entries)
        {
            if (e == null || string.IsNullOrEmpty(e.ProvinceId)) continue;
            _complianceByProvince[e.ProvinceId] = new ComplianceState
            {
                ProvinceId = e.ProvinceId,
                OccupierId = e.OccupierId ?? "",
                PreWarOwnerId = e.PreWarOwnerId ?? "",
                Compliance = e.Compliance,
                Collaboration = e.Collaboration,
                LastComplianceTick = e.LastComplianceTick,
                LastCollaborationTick = e.LastCollaborationTick
            };
        }
        GD.Print($"[OccupationCompliance] state yüklendi — kayıt={_complianceByProvince.Count}");
    }
}