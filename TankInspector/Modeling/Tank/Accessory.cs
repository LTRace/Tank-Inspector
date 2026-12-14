using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
	internal abstract class Accessory : Commodity, ISectionDeserializable
    {

        private string _name;
        public string Name => _name;

	    private string _description;
        public string Description => _description;

	    public string Icon { get; private set; }

	    private VehicleFilter _vehicleFilter;
        public VehicleFilter VehicleFilter => _vehicleFilter;

	    public Accessory(Database database)
            : base(database)
        {

        }

        protected override bool DeserializeSection(string name, XmlReader reader)
        {

            switch (name)
            {
                case "userString":
                    reader.ReadLocalized(this.Database, out _name);
                    return true;
                case "description":
                    reader.ReadLocalized(this.Database, out _description);
                    return true;
                case "longDescriptionSpecial":      // 1.10+ equipment: no <description>, only special descriptions
                    reader.ReadLocalized(this.Database, out string longDescription);
                    if (string.IsNullOrEmpty(_description) || _description.StartsWith("$missing"))
                        _description = longDescription;
                    return true;
                case "icon":
                    string icon;
                    reader.Read(out icon);
                    icon = (icon ?? "").Trim();
                    if (icon.EndsWith(" 0 0"))
                        icon = icon.Substring(0, icon.Length - 4);
                    // 1.x+: a bare icon name ("improvedVentilation") instead of "../maps/icons/artefact/x.png"
                    if (icon.Length > 0 && !icon.Contains("/"))
                        icon = "../maps/icons/artefact/" + icon + ".png";
                    this.Icon = icon;
                    return true;
                case "vehicleFilter":
                    reader.Read(out _vehicleFilter);
                    return true;
                case "id":
                    return false;
                default:
                    return base.DeserializeSection(name, reader);
            }
        }


        protected override bool IsWrapped => true;

	    public bool CanBeUsedBy(ITank tank)
        {
            return _vehicleFilter == null ? true : _vehicleFilter.Allows(tank);
        }

        public abstract double GetWeight(double tankWeight);
    }
}
