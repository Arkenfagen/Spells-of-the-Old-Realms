using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorDramalordCompat
    {
        private const int Spouse = 3, Friend = 1;
        private static bool _looked;
        private static PropertyInfo _instance;
        private static MethodInfo _getRelation;
        private static PropertyInfo _relationship;
        private static Type _relationshipType;

        private static bool Find()
        {
            if (_looked) return _getRelation != null && _relationship != null;
            _looked = true;
            try
            {
                Type relations = AccessTools.TypeByName("Dramalord.Data.DramalordRelations");
                Type relation = AccessTools.TypeByName("Dramalord.Data.HeroRelation");
                _relationshipType = AccessTools.TypeByName("Dramalord.Data.RelationshipType");
                if (relations == null || relation == null || _relationshipType == null) return false;
                _instance = AccessTools.Property(relations, "Instance");
                _getRelation = AccessTools.Method(relations, "GetRelation", new[] { typeof(Hero), typeof(Hero) });
                _relationship = AccessTools.Property(relation, "Relationship");
                bool ok = _instance != null && _getRelation != null && _relationship != null;
                SotorLog.Info(ok ? "Dramalord compat: found; the Path of Blood's divorces and murders end its marriages too."
                                 : "Dramalord compat: Dramalord found but its relations could not be read; its marriages stay as they are.");
                return ok;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dramalord compat: lookup failed ({ex.GetType().Name}): {ex.Message}");
                _getRelation = null;
                return false;
            }
        }

        private static bool _lookedHero;
        private static MethodInfo _getPregnancy, _getAllRelations;

        private static bool FindHeroExtensions()
        {
            if (_lookedHero) return _getPregnancy != null || _getAllRelations != null;
            _lookedHero = true;
            try
            {
                Type ext = AccessTools.TypeByName("Dramalord.Extensions.HeroExtensions");
                if (ext == null) return false;
                _getPregnancy = AccessTools.Method(ext, "GetPregnancy", new[] { typeof(Hero) });
                _getAllRelations = AccessTools.Method(ext, "GetAllRelations", new[] { typeof(Hero) });
                Find();
                SotorLog.Info($"Dramalord compat: its pregnancies {(_getPregnancy != null ? "are" : "are not")} read, its spouses {(_getAllRelations != null ? "are" : "are not")} read (Caliban's maid).");
                return _getPregnancy != null || _getAllRelations != null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dramalord compat: its hero records could not be read ({ex.GetType().Name}): {ex.Message}");
                _getPregnancy = _getAllRelations = null;
                return false;
            }
        }

        internal static bool Pregnant(Hero h)
        {
            if (h == null || !FindHeroExtensions() || _getPregnancy == null) return false;
            try { return _getPregnancy.Invoke(null, new object[] { h }) != null; }
            catch { return false; }
        }

        internal static bool HasSpouse(Hero h)
        {
            if (h == null || !FindHeroExtensions() || _getAllRelations == null || _relationship == null) return false;
            try
            {
                if (!(_getAllRelations.Invoke(null, new object[] { h }) is System.Collections.IDictionary all)) return false;
                foreach (object rel in all.Values)
                    if (rel != null && Convert.ToInt32(_relationship.GetValue(rel)) == Spouse) return true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        internal static void EndMarriage(Hero a, Hero b)
        {
            if (a == null || b == null || !Find()) return;
            try
            {
                object store = _instance.GetValue(null);
                if (store == null) return;
                int ended = 0;
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                {
                    object rel = _getRelation.Invoke(store, new object[] { x, y });
                    if (rel == null || Convert.ToInt32(_relationship.GetValue(rel)) != Spouse) continue;
                    _relationship.SetValue(rel, Enum.ToObject(_relationshipType, Friend));
                    ended++;
                }
                if (ended > 0) SotorLog.Info($"Dramalord compat: {a.Name} and {b.Name} are no longer married in Dramalord's records either.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dramalord compat: ending {a.Name} and {b.Name}'s marriage failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
