using System;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
	internal abstract class CrewSkill : CrewSkillBase, ISectionDeserializable, IDatabaseObject
    {

        public static CrewSkill Resolve(Database database, XmlReader reader)
        {
            var key = reader.Name;
            CrewSkill skill;
            switch (key)
            {
                case "repair":
                    skill = new RepairSkill(database);
                    break;
                case "fireFighting":
                    skill = new FireFightingSkill(database);
                    break;
                case "camouflage":
                    skill = new CamouflageSkill(database);
                    break;
                case "brotherhood":
                    skill = new BrotherhoodSkill(database);
                    break;
                case "commander_tutor":
                    skill = new TutorSkill(database);
                    break;
                case "commander_expert":
                    skill = new ExpertSkill(database);
                    break;
                case "commander_universalist":
                    skill = new UniversalistSkill(database);
                    break;
                case "commander_sixthSense":
                    skill = new SixthSenseSkill(database);
                    break;
                case "commander_eagleEye":
                    skill = new EagleEyeSkill(database);
                    break;
                case "driver_tidyPerson":
                    skill = new TidyPersonSkill(database);
                    break;
                case "driver_smoothDriving":
                    skill = new SmoothDrivingSkill(database);
                    break;
                case "driver_virtuoso":
                    skill = new VirtuosoSkill(database);
                    break;
                case "driver_badRoadsKing":
                    skill = new BadRoadsKingSkill(database);
                    break;
                case "driver_rammingMaster":
                    skill = new RammingMasterSkill(database);
                    break;
                case "gunner_smoothTurret":
                    skill = new SmoothTurretSkill(database);
                    break;
                case "gunner_gunsmith":
                    skill = new GunsmithSkill(database);
                    break;
                case "gunner_sniper":
                    skill = new SniperSkill(database);
                    break;
                case "gunner_rancorous":
                    skill = new RancorousSkill(database);
                    break;
                case "gunner_woodHunter":
                    skill = new WoodHunterSkill(database);
                    break;
                case "loader_pedant":
                    skill = new PedantSkill(database);
                    break;
                case "loader_desperado":
                    skill = new DesperadoSkill(database);
                    break;
                case "loader_intuition":
                    skill = new IntuitionSkill(database);
                    break;
                case "radioman_finder":
                    skill = new FinderSkill(database);
                    break;
                case "radioman_inventor":
                    skill = new InventorSkill(database);
                    break;
                case "radioman_lastEffort":
                    skill = new LastEffortSkill(database);
                    break;
                case "radioman_retransmitter":
                    skill = new RetransmitterSkill(database);
                    break;
                default:
                    // skills/perks added after 2019 (crew 2.0 rework etc.)
                    skill = new GenericCrewSkill(database, key);
                    break;
            }

            skill.Key = key;
            skill.Deserialize(reader);
            skill.ApplyLocalizationFallbacks();

            return skill;
        }

        private string _name;
        public override string Name => _name;

	    private string _shortDescription;
        public override string ShortDescription => _shortDescription;

	    private string _description;
        public override string Description => _description;

	    private string _icon;
        public override string Icon => _icon;

	    public Database Database { get; }

        public string Key { get; private set; }

        /// <summary>
        /// Since the crew rework, tankmen.xml no longer carries userString/description/icon;
        /// the texts live in crew_perks.mo under "&lt;key&gt;/name" etc. and icons are named after the key.
        /// </summary>
        private void ApplyLocalizationFallbacks()
        {
            if (string.IsNullOrEmpty(_name) || _name.StartsWith("$missing"))
                _name = this.LocalizedOrNull($"#crew_perks:{this.Key}/name") ?? this.Key;

            if (string.IsNullOrEmpty(_description) || _description.StartsWith("$missing"))
            {
                var description = this.LocalizedOrNull($"#crew_perks:{this.Key}/maxLvlDescription")
                                  ?? this.LocalizedOrNull($"#crew_perks:{this.Key}/currentLvlDescription")
                                  ?? "";
                _description = StripFormatting(description);
                var shortDescription = this.LocalizedOrNull($"#crew_perks:{this.Key}/shortDescription");
                _shortDescription = shortDescription != null ? StripFormatting(shortDescription) : _description;
            }

            if (string.IsNullOrEmpty(_icon))
                _icon = this.Key + ".png";
        }

        private string LocalizedOrNull(string key)
        {
            try
            {
                var text = this.Database?.TextData?.GetText(key);
                if (string.IsNullOrEmpty(text) || text.StartsWith("$missing"))
                    return null;
                var messageId = key.Substring(key.IndexOf(':') + 1);
                return text == messageId ? null : text;   // gettext returns the id when the entry is missing
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string StripFormatting(string text)
            => System.Text.RegularExpressions.Regex.Replace(text, @"\{[A-Za-z_]+_(Start|End)\}", "");

        public CrewSkill(Database database)
        {
            this.Database = database;
        }

        public bool DeserializeSection(string name, XmlReader reader)
        {
            switch (name)
            {
                case "userString":
                    reader.ReadLocalized(this.Database, out _name);
                    return true;
                case "description":
                    string description;
                    reader.ReadLocalized(this.Database, out description);
                    this.ParseDescription(description);
                    return true;
                case "icon":
                    reader.Read(out _icon);
                    return true;
                case SectionDeserializableImpl.TitleToken:
                    return false;
                default:
                    if (name == null || reader.IsStartElement())
                        return false;   // nested sections such as <UISettings> are skipped by the caller
                    var text = XmlReaderExtensions.FirstToken(reader.ReadString());
                    if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value))
                        this.Parameters[name] = value;
                    return true;
            }
        }

        private void ParseDescription(string description)
        {
            const string shortDescTag = "<shortDesc>";
            const string shortDescTagEnd = "</shortDesc>";
            var startIndex = description.IndexOf(shortDescTag);
            var endIndex = description.IndexOf(shortDescTagEnd);
            if (startIndex >= 0 && endIndex - startIndex - shortDescTag.Length > 0)                
            {
                _shortDescription = description.Substring(startIndex + shortDescTag.Length, endIndex - startIndex - shortDescTag.Length);
                _description = description.Substring(0, startIndex) + this.ShortDescription + description.Substring(endIndex + shortDescTagEnd.Length);
            }
            else
            {
                _shortDescription = _description = description;
            }

        }

        public bool IsWrapped => true;

	    public void Deserialize(XmlReader reader)
        {
            SectionDeserializableImpl.Deserialize(this, reader);
        }


    }
}
