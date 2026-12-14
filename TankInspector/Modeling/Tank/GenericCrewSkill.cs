namespace Smellyriver.TankInspector.Modeling
{
    /// <summary>
    /// A crew skill/perk this build has no dedicated model for (e.g. perks added by the 1.x/2.x crew reworks).
    /// It is listed with its localized name/description but applies no modifiers.
    /// </summary>
    internal class GenericCrewSkill : CrewSkill
    {
        private readonly CrewRoleType _role;

        public GenericCrewSkill(Database database, string key)
            : base(database)
        {
            if (key.StartsWith("commander_"))
                _role = CrewRoleType.Commander;
            else if (key.StartsWith("driver_"))
                _role = CrewRoleType.Driver;
            else if (key.StartsWith("gunner_"))
                _role = CrewRoleType.Gunner;
            else if (key.StartsWith("loader_"))
                _role = CrewRoleType.Loader;
            else if (key.StartsWith("radioman_"))
                _role = CrewRoleType.Radioman;
            else
                _role = CrewRoleType.All;
        }

        public override DuplicatedCrewSkillPolicy DuplicatedCrewSkillPolicy => DuplicatedCrewSkillPolicy.Highest;

        protected override CrewSkillType Type => CrewSkillType.Skill;

        public override CrewRoleType CrewRole => _role;

        public override string[] EffectiveDomains => new[] { "crewSkill:" + this.Key };

        protected override void Execute(ModificationContext context, double level)
        {
        }

        protected override void Clear(ModificationContext context)
        {
        }
    }
}
