using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.Core;

namespace SOTOR.AbilitySystem
{

    public class SotorPerks
    {
        private static SotorPerks _instance;
        public static SotorPerks Instance => _instance;

        private PerkObject _entrySpells;
        private PerkObject _adeptSpells;
        private PerkObject _masterSpells;
        private PerkObject _selfish;
        private PerkObject _wellControlled;
        private PerkObject _librarian;
        private PerkObject _storyTeller;
        private PerkObject _overCaster;
        private PerkObject _efficientSpellCaster;
        private PerkObject _improvision;
        private PerkObject _catalyst;
        private PerkObject _dampener;
        private PerkObject _arcaneLink;
        private PerkObject _trueTransmutation;

        public static PerkObject EntrySpells => _instance?._entrySpells;
        public static PerkObject AdeptSpells => _instance?._adeptSpells;
        public static PerkObject MasterSpells => _instance?._masterSpells;
        public static PerkObject Selfish => _instance?._selfish;
        public static PerkObject WellControlled => _instance?._wellControlled;
        public static PerkObject Librarian => _instance?._librarian;
        public static PerkObject StoryTeller => _instance?._storyTeller;
        public static PerkObject OverCaster => _instance?._overCaster;
        public static PerkObject EfficientSpellCaster => _instance?._efficientSpellCaster;
        public static PerkObject Improvision => _instance?._improvision;
        public static PerkObject Catalyst => _instance?._catalyst;
        public static PerkObject Dampener => _instance?._dampener;
        public static PerkObject ArcaneLink => _instance?._arcaneLink;

        public static PerkObject TrueTransmutation => _instance?._trueTransmutation;
        public static PerkObject Archmage => _instance?._trueTransmutation;

        public SotorPerks()
        {
            _instance = this;

            SotorPerkValues.Reload();

            _entrySpells = Create("SotorEntrySpells");
            _adeptSpells = Create("SotorAdeptSpells");
            _masterSpells = Create("SotorMasterSpells");
            _selfish = Create("SotorSelfish");
            _wellControlled = Create("SotorWellControlled");
            _librarian = Create("SotorLibrarian");
            _storyTeller = Create("SotorStoryTeller");
            _overCaster = Create("SotorOverCaster");
            _efficientSpellCaster = Create("SotorEfficientSpellCaster");
            _improvision = Create("SotorImprovision");
            _catalyst = Create("SotorCatalyst");
            _dampener = Create("SotorDampener");
            _arcaneLink = Create("SotorArcaneLink");
            _trueTransmutation = Create("SotorTrueTransmutation");

            InitializeAll();
        }

        private static PerkObject Create(string id)
        {
            return Game.Current.ObjectManager.RegisterPresumedObject(new PerkObject(id));
        }

        private static string Desc(string stringId, params string[] vars)
        {
            var text = SotorText.GetObject(stringId);
            for (int i = 0; i + 1 < vars.Length; i += 2)
            {
                text.SetTextVariable(vars[i], SotorPerkValues.Text(vars[i + 1]));
            }
            return text.ToString();
        }

        private void InitializeAll()
        {
            var sc = SotorSkills.Spellcraft;
            const PartyRole personal = (PartyRole)12;
            const PartyRole partyLeader = (PartyRole)5;
            const PartyRole captain = (PartyRole)13;
            const EffectIncrementType add = (EffectIncrementType)0;
            const EffectIncrementType factor = (EffectIncrementType)1;
            const EffectIncrementType none = (EffectIncrementType)(-1);

            _entrySpells.Initialize(SotorText.Get("sotor_perk_novice_spellcaster_name", "Novice Spellcaster"), sc, 25, null,
                SotorText.Get("sotor_perk_novice_spellcaster_desc", "Gain access to entry level spells."), personal, 0f, none,
                "", (PartyRole)0, 0f, none, (TroopUsageFlags)65535, (TroopUsageFlags)65535);
            _adeptSpells.Initialize(SotorText.Get("sotor_perk_adept_spellcaster_name", "Adept Spellcaster"), sc, 100, null,
                SotorText.Get("sotor_perk_adept_spellcaster_desc", "Gain access to adept level spells. Unlocks the ability to learn the Lore of Necromancy."), personal, 0f, none,
                "", (PartyRole)0, 0f, none, (TroopUsageFlags)65535, (TroopUsageFlags)65535);
            _masterSpells.Initialize(SotorText.Get("sotor_perk_master_spellcaster_name", "Master Spellcaster"), sc, 200, null,
                SotorText.Get("sotor_perk_master_spellcaster_desc", "Gain access to master level spells."), personal, 0f, none,
                "", (PartyRole)0, 0f, none, (TroopUsageFlags)65535, (TroopUsageFlags)65535);

            _selfish.Initialize(SotorText.Get("sotor_perk_selfish_name", "Selfish"), sc, 50, _wellControlled,
                Desc("sotor_perk_selfish_desc", "REDUCTION", SotorPerkValues.SelfishSelfDamageReductionId), personal,
                SotorPerkValues.SelfishSelfDamageMultiplier - 1f, factor,
                Desc("sotor_perk_selfish_desc2", "DURATION", SotorPerkValues.SelfishDurationId), personal,
                SotorPerkValues.SelfishDurationBonus, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _wellControlled.Initialize(SotorText.Get("sotor_perk_well_controlled_name", "Well Controlled"), sc, 50, _selfish,
                Desc("sotor_perk_well_controlled_desc", "REDUCTION", SotorPerkValues.WellControlledFriendlyDamageReductionId), personal,
                SotorPerkValues.WellControlledFriendlyDamageMultiplier - 1f, factor,
                Desc("sotor_perk_well_controlled_desc2", "ADVANTAGE", SotorPerkValues.WellControlledSimAdvantageId), partyLeader,
                SotorPerkValues.WellControlledSimAdvantage, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _librarian.Initialize(SotorText.Get("sotor_perk_librarian_name", "Librarian"), sc, 125, _storyTeller,
                Desc("sotor_perk_librarian_desc", "XP", SotorPerkValues.LibrarianSpellcraftXpId), personal,
                SotorPerkValues.LibrarianXpMultiplier - 1f, factor,
                Desc("sotor_perk_librarian_desc2", "DISCOUNT", SotorPerkValues.LibrarianGoldDiscountId), personal,
                SotorPerkValues.LibrarianGoldMultiplier - 1f, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _storyTeller.Initialize(SotorText.Get("sotor_perk_storyteller_name", "Storyteller"), sc, 125, _librarian,
                Desc("sotor_perk_storyteller_desc", "XP", SotorPerkValues.StorytellerCompanionXpId), partyLeader,
                SotorPerkValues.StorytellerCompanionXp, add,
                Desc("sotor_perk_storyteller_desc2", "MORALE", SotorPerkValues.StorytellerMoraleId), partyLeader,
                SotorPerkValues.StorytellerMorale, add,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _overCaster.Initialize(SotorText.Get("sotor_perk_overcaster_name", "Overcaster"), sc, 150, _efficientSpellCaster,
                Desc("sotor_perk_overcaster_desc", "EFFECT", SotorPerkValues.OvercasterEffectivenessId,
                    "WINDS", SotorPerkValues.OvercasterWindsCostId), personal,
                SotorPerkValues.OvercasterEffectiveness, factor,
                "", (PartyRole)0, SotorPerkValues.OvercasterWindsCost, factor, (TroopUsageFlags)0, (TroopUsageFlags)0);

            _efficientSpellCaster.Initialize(SotorText.Get("sotor_perk_efficient_spellcaster_name", "Efficient Spellcaster"), sc, 150, _overCaster,
                Desc("sotor_perk_efficient_spellcaster_desc", "EFFECT", SotorPerkValues.EfficientEffectivenessId,
                    "WINDS", SotorPerkValues.EfficientWindsCostId), personal,
                -SotorPerkValues.EfficientEffectiveness, factor,
                "", (PartyRole)0, -SotorPerkValues.EfficientWindsCost, factor, (TroopUsageFlags)0, (TroopUsageFlags)0);

            _improvision.Initialize(SotorText.Get("sotor_perk_improvision_name", "Improvision"), sc, 225, _catalyst,
                Desc("sotor_perk_improvision_desc", "WINDS", SotorPerkValues.ImprovisionWindsFloorId), personal,
                SotorPerkValues.ImprovisionWindsFloor, add,
                Desc("sotor_perk_improvision_desc2", "CHANCE", SotorPerkValues.ImprovisionPersuasionId), personal,
                SotorPerkValues.ImprovisionPersuasion, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _catalyst.Initialize(SotorText.Get("sotor_perk_catalyst_name", "Catalyst"), sc, 225, _improvision,
                Desc("sotor_perk_catalyst_desc", "WINDS", SotorPerkValues.CatalystWindsPerItemId), personal,
                SotorPerkValues.CatalystWindsPerItem, add,
                Desc("sotor_perk_catalyst_desc2", "REGEN", SotorPerkValues.CatalystTownRegenId), personal,
                SotorPerkValues.CatalystTownRegenMultiplier - 1f, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _dampener.Initialize(SotorText.Get("sotor_perk_dampener_name", "Dampener"), sc, 250, _arcaneLink,
                Desc("sotor_perk_dampener_desc", "DAMAGE", SotorPerkValues.DampenerOwnSpellDamageId,
                    "RESIST", SotorPerkValues.DampenerFormationSpellResistId), personal,
                -SotorPerkValues.DampenerOwnSpellDamage, factor,
                Desc("sotor_perk_dampener_desc2", "WARD", SotorPerkValues.DampenerWardSaveId), personal,
                -SotorPerkValues.Get(SotorPerkValues.DampenerWardSaveId) / 100f, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _arcaneLink.Initialize(SotorText.Get("sotor_perk_arcane_link_name", "Arcane Link"), sc, 250, _dampener,
                SotorText.Get("sotor_perk_arcane_link_desc", "Any buffs you cast on a friendly unit will now also apply to you even if you are not in range."), personal, 1f, add,
                Desc("sotor_perk_arcane_link_desc2", "DAMAGE", SotorPerkValues.ArcaneLinkFormationDamageId), captain,
                SotorPerkValues.Get(SotorPerkValues.ArcaneLinkFormationDamageId) / 100f, factor,
                (TroopUsageFlags)0, (TroopUsageFlags)0);

            _trueTransmutation.Initialize(SotorText.Get("sotor_perk_archmage_name", "Archmage"), sc, 300, null,
                SotorText.Get("sotor_perk_archmage_desc", "Become an Archmage. Unlocks the restricted High Magic and Dark Magic lores, and lets you set two enchantments on a single item."), personal, 0f, none,
                "", (PartyRole)0, 0f, none, (TroopUsageFlags)65535, (TroopUsageFlags)65535);

            SotorLog.Info("SotorPerks: registered 14 Spellcraft perks.");
        }
    }
}
