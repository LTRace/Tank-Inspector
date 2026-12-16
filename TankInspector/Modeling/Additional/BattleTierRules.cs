using Smellyriver.Serialization;
using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using Smellyriver.Utilities;

namespace Smellyriver.TankInspector.Modeling
{
    [Serializable]
    public class BattleTierRules
    {
        private const string BattleTierRulesConfigFile = "Additional/BattleTiers.xml";

        public static BattleTierRules Current { get; private set; }

        static BattleTierRules()
        {
            BattleTierRules.Current = BattleTierRules.Load(BattleTierRulesConfigFile);
        }

        public static BattleTierRules Load(string file)
        {
            using (Diagnostics.PotentialExceptionRegion)
            {
                return Serializer.Deserialize<BattleTierRules>(file);
            }
        }

        [XmlAttribute]
        public string GameVersion { get; set; }

        [XmlArrayItem("Rule")]
        public List<RegularBattleTierRule> Regular { get; set; }
        [XmlArrayItem("Rule")]
        public List<SpecialBattleTierRule> Special { get; set; }

        private Dictionary<int, Dictionary<TankClass, BattleTierSpan>> _regularRules;
        private Dictionary<string, BattleTierSpan> _specialRules;

        private BattleTierRules()
        {
            this.Regular = new List<RegularBattleTierRule>();
            this.Special = new List<SpecialBattleTierRule>();
        }

        public void Save(string file)
        {
            Serializer.Serialize(this, file);
        }

        private readonly object _rulesLock = new object();

        internal void AnalyseRules()
        {
            var regularRules = new Dictionary<int, Dictionary<TankClass, BattleTierSpan>>();

            foreach (var regularRule in this.Regular)
            {
				regularRules.GetOrCreate(regularRule.VehicleTier, out Dictionary<TankClass, BattleTierSpan> classDict);
				classDict[regularRule.Class] = regularRule.BattleTier;
            }

            var specialRules = new Dictionary<string, BattleTierSpan>();

            foreach (var specialRule in this.Special)
            {
                specialRules[specialRule.Vehicle] = specialRule.BattleTier;
            }
            lock (_rulesLock)
            {
                _specialRules = specialRules;
                _regularRules = regularRules;
            }
        }


        internal BattleTierSpan GetBattleTiers(Tank tank)
        {
            if (_regularRules == null)
            {
                lock (_rulesLock)
                {
                    if (_regularRules == null)
                        this.AnalyseRules();
                }
            }

			if (_specialRules.TryGetValue(tank.ColonFullKey, out BattleTierSpan battleTier))
				return BattleTierRules.Clamp(battleTier, tank.Tier);
	        if (_regularRules.ContainsKey(tank.Tier) && _regularRules[tank.Tier].ContainsKey(tank.Class))
		        return BattleTierRules.Clamp(_regularRules[tank.Tier][tank.Class], tank.Tier);
	        return BattleTierRules.Clamp(new BattleTierSpan(tank.Tier, tank.Tier + 2), tank.Tier);
        }

        /// <summary>
        /// The battle tier is the highest vehicle tier in the battle, so nothing goes above the top tier (XI).
        /// The rules file predates tier XI and used to allow "XII".
        /// Bounds are also kept between the tank's own tier and XI.
        /// </summary>
        private static BattleTierSpan Clamp(BattleTierSpan span, int vehicleTier)
        {
            // a battle can't be below the tank's own tier (some old per-tank rules are from before tier changes)
            var max = Database.MaxTankTier;
            var from = Math.Max(Math.Min(span.From, max), vehicleTier);
            var to = Math.Max(Math.Min(span.To, max), from);
            return new BattleTierSpan(from, to);
        }

        internal void WriteBattleTiers(IEnumerable<Tank> tanks)
        {

            foreach (var tank in tanks)
            {
				tank.BattleTiers = this.GetBattleTiers(tank);
			}
        }
    }
}
