using System;
using System.Collections.Generic;
using System.Xml;
using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.Prefabs2;
using Bannerlord.UIExtenderEx.ViewModels;
using SOTOR.AbilitySystem;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ViewModelCollection.Encyclopedia.Pages;
using TaleWorlds.CampaignSystem.ViewModelCollection.Party;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;

namespace SOTOR
{

    public static class SotorTroopInfo
    {
        public static bool Shows(CharacterObject troop)
            => troop != null && !troop.IsHero && troop.StringId != null && troop.StringId.StartsWith("sotor_", StringComparison.Ordinal);

        public static List<TooltipProperty> Build(CharacterObject troop)
        {
            var list = new List<TooltipProperty>();
            if (!Shows(troop)) return list;
            try
            {
                list.Add(Row(SotorText.Rendered("sotor_troopinfo_title"), "", TooltipProperty.TooltipPropertyFlags.Title));
                list.Add(Row(SotorText.Rendered("sotor_troopinfo_health"), Health(troop).ToString(), TooltipProperty.TooltipPropertyFlags.RundownResult));
                AddDamage(list, troop);
                AddSection(list, "sotor_troopinfo_amplification", Amplifiers(troop), true);
                AddSection(list, "sotor_troopinfo_resistances", Resistances(troop), false);
                AddAttributes(list, troop);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troop info: {troop.StringId} failed: {ex.GetType().Name}: {ex.Message}");
            }
            return list;
        }

        private static int Health(CharacterObject troop)
        {
            var model = Campaign.Current?.Models?.CharacterStatsModel;
            return model != null ? (int)model.MaxHitpoints(troop, false).ResultNumber : troop.HitPoints;
        }

        private static List<(DamageType, float)> Proportions(CharacterObject troop)
        {
            if (SotorSpectralDead.IsSpectral(troop))
                return new List<(DamageType, float)> { (DamageType.Frost, SotorSpectralDead.FrostShare), (DamageType.Physical, 1f - SotorSpectralDead.FrostShare) };
            if (SotorNecromanticChampionHelper.ChampionTierOf(troop) >= 0)
                return new List<(DamageType, float)> { (DamageType.Magical, SotorNecromanticChampionHelper.MagicalShare), (DamageType.Physical, 1f - SotorNecromanticChampionHelper.MagicalShare) };
            if (SotorWitchHunters.Rank(troop) > 0)
                return new List<(DamageType, float)> { (DamageType.Holy, SotorWitchHunters.HolyShare), (DamageType.Physical, 1f - SotorWitchHunters.HolyShare) };
            return new List<(DamageType, float)> { (DamageType.Physical, 1f) };
        }

        private static void AddDamage(List<TooltipProperty> list, CharacterObject troop)
        {
            var equipment = troop.FirstBattleEquipment;
            if (equipment == null) return;
            var parts = Proportions(troop);
            bool first = true;
            for (int i = (int)EquipmentIndex.Weapon0; i <= (int)EquipmentIndex.Weapon3; i++)
            {
                var weapon = equipment[(EquipmentIndex)i].Item?.PrimaryWeapon;
                if (weapon == null) continue;
                int damage;
                string label;
                if (weapon.IsMeleeWeapon)
                {
                    damage = Math.Max(weapon.SwingDamage, weapon.ThrustDamage);
                    label = weapon.RelevantSkill == DefaultSkills.Polearm ? "sotor_troopinfo_dmg_polearm" : "sotor_troopinfo_dmg_melee";
                }
                else if (weapon.IsRangedWeapon && !weapon.IsAmmo)
                {
                    damage = weapon.MissileDamage;
                    label = "sotor_troopinfo_dmg_ranged";
                }
                else continue;
                if (first)
                {
                    list.Add(Separator());
                    first = false;
                }
                list.Add(Row(SotorText.Rendered(label), damage.ToString(), TooltipProperty.TooltipPropertyFlags.RundownResult));
                if (parts.Count > 1)
                {
                    foreach (var (type, share) in parts)
                        list.Add(Row(TypeName(type), ((int)(damage * share)).ToString()));
                }
            }
        }

        private static List<(DamageType, float)> Amplifiers(CharacterObject troop)
        {
            var amps = new List<(DamageType, float)>();
            if (SotorSpectralDead.IsSpectral(troop)) amps.Add((DamageType.Frost, SotorSpectralDead.FrostAmp));
            float magical = SotorNecromanticChampionHelper.MagicalAmpFor(troop);
            if (magical > 0f) amps.Add((DamageType.Magical, magical));
            float vampire = SotorMythicHooks.TroopPhysicalDamage(troop);
            if (vampire > 0f) amps.Add((DamageType.Physical, vampire));
            float holy = SotorWitchHunters.HolyAmp(troop);
            if (holy > 0f) amps.Add((DamageType.Holy, holy));
            return amps;
        }

        private static List<(DamageType, float)> Resistances(CharacterObject troop)
        {
            var resists = new List<(DamageType, float)>();
            if (SotorSpectralDead.IsSpectral(troop))
            {
                resists.Add((DamageType.Physical, SotorSpectralDead.PhysicalResist));
                resists.Add((DamageType.Holy, -SotorSpectralDead.HolyWeakness));
            }
            if (SotorMythicHooks.IsVampireTroop(troop))
            {
                resists.Add((DamageType.Physical, SotorMythicHooks.TroopPhysicalResist(troop)));
                resists.Add((DamageType.Holy, -SotorMythicHooks.TroopHolyWeakness));
            }
            float magic = SotorWitchHunters.MagicResist(troop);
            if (magic > 0f) resists.Add((DamageType.Magical, magic));
            return resists;
        }

        private static void AddSection(List<TooltipProperty> list, string headerId, List<(DamageType, float)> rows, bool signed)
        {
            if (rows.Count == 0) return;
            list.Add(Separator());
            list.Add(Row(SotorText.Rendered(headerId), "", TooltipProperty.TooltipPropertyFlags.RundownResult));
            foreach (var (type, value) in rows)
            {
                int percent = (int)Math.Round(value * 100f);
                string text = (signed && percent > 0 ? "+" : "") + percent + "%";
                list.Add(Row(type == DamageType.All ? SotorText.Rendered("sotor_troopinfo_ward") : TypeName(type), text));
            }
        }

        private static void AddAttributes(List<TooltipProperty> list, CharacterObject troop)
        {
            var lines = new List<string>();
            if (SkeletonUpkeep.IsSkeletonChar(troop))
            {
                lines.Add(SotorText.Rendered("sotor_troopinfo_attr_undead"));
                lines.Add(SotorText.Rendered("sotor_troopinfo_attr_crumble"));
            }
            if (SotorMythicHooks.IsVampireTroop(troop)) lines.Add(SotorText.Rendered("sotor_troopinfo_attr_unbreakable"));

            float killHeal = SotorMythicHooks.TroopKillHeal(troop);
            if (killHeal > 0f)
            {
                var heal = SotorText.GetObject("sotor_vp2_troopinfo_attr_kill_heal");
                heal.SetTextVariable("HP", (int)killHeal);
                lines.Add(heal.ToString());
            }

            foreach (var target in troop.UpgradeTargets ?? new CharacterObject[0])
            {
                if (!SotorMythicHooks.UpgradeLocked(target)) continue;

                lines.Add(SotorText.Rendered(SotorMythicHooks.UpgradeNeedsKnighthood(target)
                    ? "sotor_vp2_troopinfo_attr_knighted" : "sotor_troopinfo_attr_bloodkeep"));
                break;
            }
            if (troop.StringId == SotorRogueNecromancer.TroopId) lines.Add(SotorText.Rendered("sotor_troopinfo_attr_caster"));
            if (lines.Count == 0) return;
            list.Add(Separator());
            foreach (var line in lines)
                list.Add(new TooltipProperty("", Pad + line + Pad, 0, false, TooltipProperty.TooltipPropertyFlags.MultiLine));
        }

        private static string TypeName(DamageType type) => SotorText.Rendered("sotor_troopinfo_type_" + type.ToString().ToLowerInvariant());

        private const string Pad = "\u00A0\u00A0";

        private static TooltipProperty Row(string label, string value,
            TooltipProperty.TooltipPropertyFlags flags = TooltipProperty.TooltipPropertyFlags.None)
            => new TooltipProperty(string.IsNullOrEmpty(label) ? label : Pad + label, string.IsNullOrEmpty(value) ? value : value + Pad, 0, false, flags);

        private static TooltipProperty Separator() => new TooltipProperty("", "", 0, false, TooltipProperty.TooltipPropertyFlags.DefaultSeperator);
    }

    [ViewModelMixin("RefreshValues")]
    public class SotorTroopInfoPartyMixin : BaseViewModelMixin<PartyCharacterVM>
    {
        private BasicTooltipViewModel _hint;
        private bool _shows;

        public SotorTroopInfoPartyMixin(PartyCharacterVM vm)
            : base(vm)
        {
            Refresh();
        }

        public override void OnRefresh()
        {
            Refresh();
        }

        [DataSourceProperty]
        public BasicTooltipViewModel SotorTroopInfoHint
        {
            get => _hint;
            set
            {
                if (value == _hint) return;
                _hint = value;
                OnPropertyChangedWithValue(value, nameof(SotorTroopInfoHint));
            }
        }

        [DataSourceProperty]
        public bool SotorHasTroopInfo
        {
            get => _shows;
            set
            {
                if (value == _shows) return;
                _shows = value;
                OnPropertyChangedWithValue(value, nameof(SotorHasTroopInfo));
            }
        }

        private void Refresh()
        {
            try
            {
                var troop = ViewModel?.Troop.Character;
                SotorHasTroopInfo = SotorTroopInfo.Shows(troop);
                SotorTroopInfoHint = SotorHasTroopInfo ? new BasicTooltipViewModel(() => SotorTroopInfo.Build(troop)) : null;
            }
            catch (Exception ex)
            {

                SotorLog.Warn($"Troop info: party row failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    [ViewModelMixin]
    public class SotorTroopInfoUnitPageMixin : BaseViewModelMixin<EncyclopediaUnitPageVM>
    {
        private BasicTooltipViewModel _hint;
        private bool _shows;

        public SotorTroopInfoUnitPageMixin(EncyclopediaUnitPageVM vm)
            : base(vm)
        {
            Refresh();
        }

        [DataSourceProperty]
        public BasicTooltipViewModel SotorTroopInfoHint
        {
            get => _hint;
            set
            {
                if (value == _hint) return;
                _hint = value;
                OnPropertyChangedWithValue(value, nameof(SotorTroopInfoHint));
            }
        }

        [DataSourceProperty]
        public bool SotorHasTroopInfo
        {
            get => _shows;
            set
            {
                if (value == _shows) return;
                _shows = value;
                OnPropertyChangedWithValue(value, nameof(SotorHasTroopInfo));
            }
        }

        private void Refresh()
        {
            try
            {
                var troop = ViewModel?.Obj as CharacterObject;
                SotorHasTroopInfo = SotorTroopInfo.Shows(troop);
                SotorTroopInfoHint = SotorHasTroopInfo ? new BasicTooltipViewModel(() => SotorTroopInfo.Build(troop)) : null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Troop info: unit page failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    [PrefabExtension("PartyTroopTuple", "descendant::ButtonWidget[@Id='LockButton']")]
    internal class SotorTroopInfoPartyExtension : PrefabExtensionInsertPatch
    {
        private readonly XmlDocument _document = new XmlDocument();

        public SotorTroopInfoPartyExtension()
        {
            _document.LoadXml(
                @"<Widget DoNotPassEventsToChildren=""false"" WidthSizePolicy=""Fixed"" HeightSizePolicy=""Fixed"" SuggestedWidth=""30"" SuggestedHeight=""30"" HorizontalAlignment=""Right"" VerticalAlignment=""Center"" MarginRight=""130"" Sprite=""sotor_troop_info_icon"" IsVisible=""@SotorHasTroopInfo"">
  <Children>
    <HintWidget DataSource=""{SotorTroopInfoHint}"" WidthSizePolicy=""StretchToParent"" HeightSizePolicy=""StretchToParent"" Command.HoverBegin=""ExecuteBeginHint"" Command.HoverEnd=""ExecuteEndHint"" />
  </Children>
</Widget>");
        }

        public override InsertType Type => InsertType.Prepend;

        [PrefabExtensionXmlDocument]
        public XmlDocument GetPrefabExtension() => _document;
    }

    [PrefabExtension("EncyclopediaUnitPage", "descendant::ListPanel[@DataSource='{CurrentSelectedEquipmentSet}']")]
    internal class SotorTroopInfoUnitPageExtension : PrefabExtensionInsertPatch
    {
        private readonly XmlDocument _document = new XmlDocument();

        public SotorTroopInfoUnitPageExtension()
        {
            _document.LoadXml(
                @"<Widget DoNotPassEventsToChildren=""false"" WidthSizePolicy=""Fixed"" HeightSizePolicy=""Fixed"" SuggestedWidth=""35"" SuggestedHeight=""35"" HorizontalAlignment=""Left"" VerticalAlignment=""Center"" MarginLeft=""15"" Sprite=""sotor_troop_info_icon_large"" IsVisible=""@SotorHasTroopInfo"">
  <Children>
    <HintWidget DataSource=""{SotorTroopInfoHint}"" WidthSizePolicy=""StretchToParent"" HeightSizePolicy=""StretchToParent"" Command.HoverBegin=""ExecuteBeginHint"" Command.HoverEnd=""ExecuteEndHint"" />
  </Children>
</Widget>");
        }

        public override InsertType Type => InsertType.Prepend;

        [PrefabExtensionXmlDocument]
        public XmlDocument GetPrefabExtension() => _document;
    }
}
