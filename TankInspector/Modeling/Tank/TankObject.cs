using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
    [Serializable]
    [DebuggerDisplay("{Name}({Key})")]
    internal abstract class TankObject : Commodity, ICloneable, ITankObject, IHasModel
    {
        public abstract TankObjectType ObjectType { get; }

        public virtual TankObjectKey ObjectKey => new TankObjectKey(this.ObjectType, this.Key);

	    private string _name;

        [Stat("Name", DataAnalysis.ComparisonMode.NotComparable)]
        public string Name
        {
            get => _name;
	        protected set => _name = value;
        }

        private string _shortName;

        public string ShortName
        {
            get
            {
	            if (string.IsNullOrEmpty(_shortName))
                    return this.Name;
	            return _shortName;
            }
            protected set { _shortName = value; }
        }

        private int _tier;

        [Stat("Tier", DataAnalysis.ComparisonMode.Plain)]
        public int Tier
        {
            get => _tier;
	        protected set => _tier = value;
        }

        private ModelInfo _model;

        public ModelInfo Model
        {
            get => _model;
	        protected set => _model = value;
        }

        private List<UnlockInfo> _unlocks;
        public IEnumerable<UnlockInfo> Unlocks => _unlocks;

	    public TankObject(Database database)
            : base(database)
        {
            _unlocks = new List<UnlockInfo>();
            _model = new ModelInfo();
        }

        protected override bool DeserializeSection(string name, XmlReader reader)
        {
            switch (name)
            {
                case "userString":
                    reader.ReadLocalized(this.Database, out _name);
                    return true;
                case "shortUserString":
                    reader.ReadLocalized(this.Database, out _shortName);
                    return true;
                case "level":
                    // some levels are represented in float
                    double level;
                    reader.Read(out level);
                    _tier = (int)level;
                    return true;
                case "unlocks":
                    while (reader.IsStartElement())
                    {
                        var unlockInfo = new UnlockInfo();
                        unlockInfo.Deserialize(reader);
                        _unlocks.Add(unlockInfo);
                    }
                    return true;
                case "models":
                    _model.Deserialize(reader);
                    return true;
                case "hitTester":
                    // pre 9.15: <collisionModel>; post 9.15: <collisionModelClient>/<collisionModelServer> in any order;
                    // newer clients may omit the client model or add extra sections (e.g. per track pair)
                    string clientModel = null, serverModel = null, legacyModel = null;
                    while (reader.IsStartElement())
                    {
                        var hitTesterSection = reader.Name;
                        if (hitTesterSection == "collisionModelClient" || hitTesterSection == "collisionModelServer" || hitTesterSection == "collisionModel")
                        {
                            reader.ReadStartElement();
                            reader.Read(out string modelPath);
                            while (reader.IsStartElement())
                                reader.Skip();
                            reader.ReadEndElement();

                            if (hitTesterSection == "collisionModelClient") clientModel = modelPath;
                            else if (hitTesterSection == "collisionModelServer") serverModel = modelPath;
                            else legacyModel = modelPath;
                        }
                        else
                            reader.Skip();
                    }

                    _model.Collision = clientModel ?? legacyModel ?? serverModel;
                    return true;

                default:
                    return base.DeserializeSection(name, reader);
            }

        }

        public virtual object Clone()
        {
            var tankObject = (Module)this.MemberwiseClone();
            tankObject._unlocks = new List<UnlockInfo>();
            foreach (var unlockInfo in this._unlocks)
                tankObject._unlocks.Add(unlockInfo);

            return tankObject;
        }

        public override string ToString()
        {
            return $"{this.ObjectType.ToString()}: {this.Name}";
        }
    }
}
