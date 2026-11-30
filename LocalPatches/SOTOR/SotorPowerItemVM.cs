using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR
{

    public class SotorPowerItemVM : ViewModel
    {
        private readonly SotorSpellBookVM _book;
        private readonly Hero _hero;
        private readonly string _power;
        private string _requirementText = "";
        private bool _isSelected;
        private bool _isLocked;
        private MBBindingList<SotorStatItemVM> _statItems = new MBBindingList<SotorStatItemVM>();
        private readonly BasicTooltipViewModel _abilityHint;

        public SotorPowerItemVM(SotorSpellBookVM book, Hero hero, string power)
        {
            _book = book;
            _hero = hero;
            _power = power;
            _abilityHint = new BasicTooltipViewModel(() => Description);
            RefreshFromState();
        }

        [DataSourceProperty]
        public string Name => AbilityFactory.GetTemplate(_power)?.Name ?? SotorText.Rendered(NameId(_power));

        public string Description => SotorText.Rendered(DescriptionId(_power));

        [DataSourceProperty]
        public string SpriteName => Icon(_power);

        [DataSourceProperty]
        public BasicTooltipViewModel AbilityHint => _abilityHint;

        [DataSourceProperty]
        public MBBindingList<SotorStatItemVM> AbilityStatItems
        {
            get => _statItems;
            set { if (value != _statItems) { _statItems = value; OnPropertyChangedWithValue(value, nameof(AbilityStatItems)); } }
        }

        [DataSourceProperty]
        public string RequirementText
        {
            get => _requirementText;
            set { if (value != _requirementText) { _requirementText = value; OnPropertyChangedWithValue(value, nameof(RequirementText)); } }
        }

        [DataSourceProperty]
        public bool IsSelected
        {
            get => _isSelected;
            set { if (value != _isSelected) { _isSelected = value; OnPropertyChangedWithValue(value, nameof(IsSelected)); } }
        }

        [DataSourceProperty]
        public bool IsLocked
        {
            get => _isLocked;
            set { if (value != _isLocked) { _isLocked = value; OnPropertyChangedWithValue(value, nameof(IsLocked)); } }
        }

        public void ExecuteToggle() => _book.TogglePowerStaged(_power);

        public void ExecuteBeginHint() => _abilityHint.ExecuteBeginHint();

        public void ExecuteEndHint() => _abilityHint.ExecuteEndHint();

        public void RefreshFromState()
        {
            var block = _book.PowerBlock(_power);
            IsLocked = block != SotorPowers.Block.None;
            IsSelected = _book.IsPowerHeldStaged(_power);
            RequirementText = RequirementFor(_power, block);
            AbilityStatItems = BuildRows(SotorArcaneConduitHelper.StagedPieces(_hero, _book.StagedLevel));
        }

        private const int RowsPerPower = 5;

        private MBBindingList<SotorStatItemVM> BuildRows(int pieces)
        {
            var rows = new List<SotorStatItemVM> { Row("sotor_pw_lbl_name", Name) };
            switch (_power)
            {
                case SotorPowers.Conduit:
                    rows.Add(Row("sotor_pw_lbl_charges", (1 + pieces).ToString()));
                    rows.Add(Row("sotor_pw_lbl_winds", Pct("sotor_pw_val_winds", SotorArcaneConduitHelper.GetRegenPercent(pieces) * 100f)));
                    rows.Add(Row("sotor_pw_lbl_channeling", Channeling(pieces)));

                    rows.Add(Row("sotor_sb_lbl_cooldown", pieces >= 4
                        ? Var("sotor_pw_val_cd_resets", "COUNT", SotorArcaneConduitHelper.CooldownForPieces(pieces))
                        : Seconds(SotorArcaneConduitHelper.CooldownForPieces(pieces))));
                    break;
                case SotorPowers.Champion:
                    var troop = MBObjectManager.Instance?.GetObject<BasicCharacterObject>(SotorNecromanticChampionHelper.TroopFor(pieces));
                    rows.Add(new SotorStatItemVM(SotorText.Rendered("sotor_pw_lbl_champion"), troop?.Name?.ToString() ?? ""));
                    rows.Add(Row("sotor_pw_lbl_health", SotorNecromanticChampionHelper.ShownHealthFor(_hero, pieces).ToString()));

                    rows.Add(Row("sotor_pw_lbl_crumbles", SotorNecromanticChampionHelper.Crumbles(pieces)
                        ? Var("sotor_pw_val_hp_sec", "HP", SotorNecromanticChampionHelper.DrainPerSecondFor(pieces))
                        : SotorText.Rendered("sotor_pw_val_never")));
                    rows.Add(Row("sotor_pw_lbl_winds_kill", Pct("sotor_pw_val_winds_kill", SotorNecromanticChampionHelper.WindsShareFor(pieces) * 100f)));
                    break;
                case SotorPowers.BlastOfAgony:

                    int agonySteps = SotorMythicPowers.StepsFor(_hero, pieces);
                    rows.Add(Row("sotor_pw_lbl_damage", Var("sotor_sb_val_agony_dmg", "DMG", SotorMythicPowers.AgonyDamageFor(agonySteps))));
                    rows.Add(Row("sotor_pw_lbl_radius", Metres(SotorMythicPowers.AgonyRadiusFor(_hero, agonySteps))));
                    rows.Add(Row("sotor_sb_lbl_cooldown", Seconds(SotorMythicPowers.AgonyCooldownFor(agonySteps))));

                    rows.Add(Row("sotor_pw_lbl_winds_back", WindsBack(SotorMythicPowers.AgonyWindsShareFor(agonySteps))));
                    break;
                case SotorPowers.RedFury:

                    float furyBonus = SotorRedFury.SkillBonusFor(_hero);
                    rows.Add(Row("sotor_pw_lbl_duration", Seconds((int)Math.Round(AbilityFactory.GetTemplate(SotorRedFury.AbilityId)?.Duration ?? 6f))));
                    rows.Add(Row("sotor_vp2_pw_lbl_melee_dmg", PlusPct((SotorRedFury.DamageBase + furyBonus) * 100f)));
                    rows.Add(Row("sotor_vp2_pw_lbl_melee_res", PlusPct((SotorRedFury.ResistBase + furyBonus) * 100f)));

                    rows.Add(Row("sotor_vp2_pw_lbl_heal", Var("sotor_vp2_pw_val_heal", "HP", SotorMythicHooks.FuryKillHeal(_hero))));
                    break;
                default:

                    int mistSteps = SotorMythicPowers.MistStepsFor(_hero);
                    rows.Add(Row("sotor_pw_lbl_duration", Seconds((int)Math.Floor(SotorMythicPowers.MistDurationFor(mistSteps)))));
                    rows.Add(Row("sotor_pw_lbl_in_mist", SotorText.Rendered("sotor_pw_val_untouchable")));
                    rows.Add(Row("sotor_pw_lbl_regain", Regain(SotorMythicPowers.MistHealthFor(mistSteps), SotorMythicPowers.MistWindsFor(mistSteps))));
                    rows.Add(Row("sotor_sb_lbl_cooldown", Seconds(SotorMythicPowers.MistCooldownFor(mistSteps))));
                    break;
            }

            while (rows.Count < RowsPerPower) rows.Add(new SotorStatItemVM(" ", ""));
            rows.Reverse();
            var list = new MBBindingList<SotorStatItemVM>();
            foreach (var r in rows) list.Add(r);
            return list;
        }

        private static SotorStatItemVM Row(string labelId, string value) => new SotorStatItemVM(SotorText.Rendered(labelId), value);

        private static string Channeling(int pieces)
        {
            var parts = new List<string>();
            if (pieces < 4)
            {
                parts.Add(Var("sotor_pw_val_slow", "PCT", pieces >= 2 ? 25 : 50));
                parts.Add(Var("sotor_pw_val_weak", "PCT", pieces >= 1 ? 25 : 75));
            }
            if (pieces >= 3) parts.Add(Var("sotor_pw_val_spell_dmg", "PCT", 30));
            return string.Join(", ", parts);
        }

        private static string Pct(string id, float pct) => Var(id, "PCT", (int)Math.Round(pct));

        private static string Var(string id, string name, int value)
        {
            var t = SotorText.GetObject(id);
            t.SetTextVariable(name, value);
            return t.ToString();
        }

        private static string WindsBack(float share)
        {
            var t = SotorText.GetObject("sotor_pw_val_winds_back");
            t.SetTextVariable("PCT", (share * 100f).ToString("0.#"));
            return t.ToString();
        }

        private static string PlusPct(float pct)
        {
            var t = SotorText.GetObject("sotor_vp2_pw_val_plus_pct");
            t.SetTextVariable("PCT", pct.ToString("0.#"));
            return t.ToString();
        }

        private static string Metres(float metres)
        {
            var t = SotorText.GetObject("sotor_pw_val_metres");
            t.SetTextVariable("M", metres.ToString("0.#"));
            return t.ToString();
        }

        private static string Regain(int health, int winds)
        {
            var t = SotorText.GetObject("sotor_pw_val_regain");
            t.SetTextVariable("HP", health);
            t.SetTextVariable("WINDS", winds);
            return t.ToString();
        }

        private static string Seconds(int seconds)
        {
            var t = SotorText.GetObject("sotor_sb_cooldown_seconds", "{COUNT} seconds");
            t.SetTextVariable("COUNT", seconds);
            return t.ToString();
        }

        private static string RequirementFor(string power, SotorPowers.Block block)
        {
            switch (power)
            {
                case SotorPowers.Champion:
                    return SotorText.Rendered(block == SotorPowers.Block.PlayerOnly ? "sotor_power_req_player" : "sotor_power_req_necromancy");
                case SotorPowers.BlastOfAgony:

                    return SotorText.Rendered("sotor_power_req_ascension");
                case SotorPowers.MistForm:
                    return SotorText.Rendered("sotor_power_req_vampirism");
                case SotorPowers.RedFury:
                    return SotorText.Rendered("sotor_vp2_power_req_red_fury");
                default:
                    return "";
            }
        }

        private static string NameId(string power) => power == SotorPowers.BlastOfAgony ? "sotor_power_agony"
            : power == SotorPowers.RedFury ? "sotor_vp2_power_red_fury" : "sotor_power_mistform";

        private static string DescriptionId(string power)
        {
            switch (power)
            {
                case SotorPowers.Conduit: return "sotor_power_conduit_desc";
                case SotorPowers.Champion: return "sotor_power_champion_desc";

                case SotorPowers.BlastOfAgony: return "sotor_pw_desc_agony";
                case SotorPowers.RedFury: return "sotor_vp2_pw_desc_red_fury";
                default: return "sotor_pw_desc_mistform";
            }
        }

        private static string Icon(string power)
        {
            switch (power)
            {
                case SotorPowers.Conduit: return "arcaneconduit_icon";
                case SotorPowers.Champion: return "theharbinger_icon";
                case SotorPowers.BlastOfAgony: return "blastofagony_icon";
                case SotorPowers.RedFury: return "redfury_icon";
                default: return "mistform_icon";
            }
        }
    }
}
