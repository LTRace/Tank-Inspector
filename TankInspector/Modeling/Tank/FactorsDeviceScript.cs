using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
    /// <summary>
    /// Optional devices since WoT 1.10 (StaticOptionalDevice, Upgradable*/Upgraded*, ImprovedConfiguration,
    /// ExtraHealthReserve, RotationMechanisms, LowNoiseTracks, ...) describe their effects as a generic list:
    /// <code>
    /// &lt;factors&gt;&lt;factor&gt;
    ///   &lt;attribute&gt;miscAttrs/gunReloadTimeFactor&lt;/attribute&gt;
    ///   &lt;type&gt;mul&lt;/type&gt;                 (mul | add)
    ///   &lt;valueByLevel&gt;0.9 0.885&lt;/valueByLevel&gt;  (normal slot, specialization slot)
    /// &lt;/factor&gt;&lt;/factors&gt;
    /// </code>
    /// Each factor is published under the same domains the pre-1.10 scripts used
    /// ("staticFactorDevice:&lt;attr&gt;" for mul, "staticAdditiveDevice:&lt;attr&gt;" for add),
    /// so existing view models pick the values up unchanged.
    /// </summary>
    internal class FactorsDeviceScript : EquipmentScript
    {
        internal struct Factor
        {
            public string Attribute;
            public bool IsAdditive;
            public double[] ValueByLevel;
            public double Value => this.ValueByLevel != null && this.ValueByLevel.Length > 0
                ? this.ValueByLevel[0]
                : (this.IsAdditive ? 0.0 : 1.0);
        }

        private readonly List<Factor> _factors = new List<Factor>();
        public IReadOnlyList<Factor> Factors => _factors;

        public string ScriptType { get; }

        public FactorsDeviceScript(Database database, string scriptType)
            : base(database)
        {
            this.ScriptType = scriptType;
        }

        private static string DomainOf(Factor f)
            => (f.IsAdditive ? "staticAdditiveDevice:" : "staticFactorDevice:") + f.Attribute;

        public override string[] EffectiveDomains => _factors.Select(DomainOf).Distinct().ToArray();

        public override bool DeserializeSection(string name, XmlReader reader)
        {
            if (name == "factors")
            {
                while (reader.IsStartElement("factor"))
                {
                    reader.ReadStartElement();
                    _factors.Add(ReadFactor(reader));
                    reader.ReadEndElement();
                }
                return true;
            }
            return base.DeserializeSection(name, reader);
        }

        private static Factor ReadFactor(XmlReader reader)
        {
            var factor = new Factor();
            while (reader.IsStartElement())
            {
                var tag = reader.Name;
                reader.ReadStartElement();
                var text = reader.ReadString().Trim();
                switch (tag)
                {
                    case "attribute":
                        factor.Attribute = text;
                        break;
                    case "type":
                        factor.IsAdditive = text == "add";
                        break;
                    case "value":
                    case "valueByLevel":
                        factor.ValueByLevel = text.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries)
                                                  .Select(v => double.Parse(v, CultureInfo.InvariantCulture))
                                                  .ToArray();
                        break;
                }
                while (reader.IsStartElement())
                    reader.Skip();
                reader.ReadEndElement();
            }
            return factor;
        }

        public override void Execute(ModificationContext context, object args)
        {
            foreach (var factor in _factors)
            {
                if (string.IsNullOrEmpty(factor.Attribute))
                    continue;
                var domain = DomainOf(factor);
                var existing = context.GetValue(domain, factor.Attribute);
                double value;
                if (existing == null)
                    value = factor.Value;
                else
                    value = factor.IsAdditive ? existing.Value + factor.Value : existing.Value * factor.Value;
                context.SetValue(domain, factor.Attribute, value);
            }
        }
    }
}
