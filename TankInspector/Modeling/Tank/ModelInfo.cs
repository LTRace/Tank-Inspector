using System;
using System.Collections.Generic;
using System.Xml;

namespace Smellyriver.TankInspector.Modeling
{
    [Serializable]
    internal class ModelInfo : ISectionDeserializable, ICloneable
    {
        private string _undamaged;
        
        public string Undamaged
        {
            get => _undamaged;
	        set => _undamaged = value;
        }

        private string _destroyed;
        
        public string Destroyed
        {
            get => _destroyed;
	        set => _destroyed = value;
        }

        private string _exploded;
        
        public string Exploded
        {
            get => _exploded;
	        set => _exploded = value;
        }

        private string _collision;
        
        public string Collision
        {
            get => _collision;
	        set => _collision = value;
        }


        // 3D styles: <sets><StyleSetName><undamaged>...</undamaged>...</StyleSetName></sets>
        private Dictionary<string, ModelInfo> _sets;

        public Dictionary<string, ModelInfo> Sets => _sets;

        public string GetUndamaged(string modelSet)
        {
            if (!string.IsNullOrEmpty(modelSet) && _sets != null
                && _sets.TryGetValue(modelSet, out ModelInfo set) && !string.IsNullOrEmpty(set.Undamaged))
                return set.Undamaged;
            return _undamaged;
        }

        public void Deserialize(XmlReader reader)
        {
            SectionDeserializableImpl.Deserialize(this, reader);
        }

        bool ISectionDeserializable.DeserializeSection(string name, XmlReader reader)
        {
            switch (name)
            {
                case "undamaged":
                    reader.Read(out _undamaged);
                    return true;
                case "destroyed":
                    reader.Read(out _destroyed);
                    return true;
                case "exploded":
                    reader.Read(out _exploded);
                    return true;
                case "sets":
                    while (reader.IsStartElement())
                    {
                        var setName = reader.Name;
                        reader.ReadStartElement();
                        var set = new ModelInfo();
                        set.Deserialize(reader);
                        reader.ReadEndElement();
                        if (_sets == null)
                            _sets = new Dictionary<string, ModelInfo>();
                        _sets[setName] = set;
                    }
                    return true;
                default:
                    return false;
            }
        }


        bool ISectionDeserializable.IsWrapped => false;


	    public object Clone()
        {
            return this.MemberwiseClone();
        }
    }
}
