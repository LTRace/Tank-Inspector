using System;
using System.Collections.Generic;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
    [Serializable]
    internal class Hull : DamageableModule , IHasArmor, IHull
    {
        public override ModuleType Type => ModuleType.Hull;

	    protected override bool IsWrapped => false;

	    private AmmoBay _ammoBay;
        [StatSubItem("AmmoBay")]
        public AmmoBay AmmoBay
        {
            get => _ammoBay;
	        set => _ammoBay = value;
        }

        IAmmoBay IHull.AmmoBay => _ammoBay;

	    private Armor _armor;
        public Armor Armor
        {
            get => _armor;
	        set => _armor = value;
        }

        // the hull lists one position per turret slot; the getter used to Dequeue(), so every read
        // (e.g. viewing the same tank a second time) consumed it and later reads crashed with "Queue empty"
        private readonly List<Vector3D> _turretPositions = new List<Vector3D>();
        public Vector3D TurretPosition
        {
            get
            {
                lock (_turretPositions)
                    return _turretPositions.Count > 0 ? _turretPositions[0] : default(Vector3D);
            }
            set
            {
                lock (_turretPositions)
                {
                    _turretPositions.Clear();
                    _turretPositions.Add(value);
                }
            }
        }

        private PrimaryArmorKeys _primaryArmorKeys;

        [Stat("HullFrontalArmorFullName", DataAnalysis.ComparisonMode.HigherBetter)]
        public double FrontalArmor => _armor.ArmorGroups[_primaryArmorKeys.Front].Value;

	    [Stat("HullSideArmorFullName", DataAnalysis.ComparisonMode.HigherBetter)]
        public double SideArmor => _armor.ArmorGroups[_primaryArmorKeys.Side].Value;

	    [Stat("HullRearArmorFullName", DataAnalysis.ComparisonMode.HigherBetter)]
        public double RearArmor => _armor.ArmorGroups[_primaryArmorKeys.Rear].Value;

	    public Hull(Database database)
            : base(database)
        {
                
        }


        protected override bool DeserializeSection(string name, XmlReader reader)
        {
            switch (name)
            {
                case "armor":
                    _armor = new Armor(((Tank)this.Owner).Nation.Database);
                    _armor.Deserialize(reader);
                    return true;

                case "primaryArmor":
                    reader.Read(out _primaryArmorKeys);
                    return true;

                case "ammoBayHealth":
                    _ammoBay = new AmmoBay(this.Database);
                    _ammoBay.Deserialize(reader);
                    return true;


                case "turretPositions":

                    while (!reader.Name.Equals("turretPositions"))
                    {
                        reader.ReadStartElement(reader.Name);
                        Vector3D pos;
                        reader.Read(out pos);
                        lock (_turretPositions)
                            _turretPositions.Add(pos);
                        reader.ReadEndElement();
                    }
                    return true;

                case "swinging":
                case "exhaust":
                case "fakeTurrets":
                case "emblemSlots":
                case "camouflage":
                case "animateEmblemSlots":
                case "AODecals": //?
                case "turretHardPoints":
                case "variants": // todo
                case "hangarShadowTexture":

                    return false;


                default:
                    if (base.DeserializeSection(name, reader))
                        return true;
                    else
                        return false;
            }

        }
    }
}
