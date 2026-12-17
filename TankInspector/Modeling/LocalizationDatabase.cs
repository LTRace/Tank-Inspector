using System.Collections.Generic;
using System.IO;
using Smellyriver.TankInspector.IO.MoDecoding;

namespace Smellyriver.TankInspector.Modeling
{
	internal class LocalizationDatabase : DatabaseObject
    {
        public string TextFolder { get; }

        private readonly Dictionary<string, MoData> _moDatum = new Dictionary<string, MoData>();

        /// <summary>Mir Tankov in English: folder of a World of Tanks client's English .mo files (may be null).</summary>
        public string EnglishTextFolder { get; }

        public bool TranslatesToEnglish { get; }

        private readonly Dictionary<string, MoData> _englishMoDatum = new Dictionary<string, MoData>();

        public LocalizationDatabase(Database database, string textFolder, bool translateToEnglish = false, string englishTextFolder = null)
            : base(database)
        {
            this.TextFolder = textFolder;
            this.TranslatesToEnglish = translateToEnglish;
            this.EnglishTextFolder = englishTextFolder;
        }

        public string GetText(string key)
        {
            var info = TextDataInfo.Parse(key);

            if (info.BaseName == "") return info.MessageId;

            var dataBase = GetData(info.BaseName);

            if (dataBase == null)
                return $"$missing: {key}";

            var text = dataBase.Gettext(info.MessageId);
            if (!this.TranslatesToEnglish)
                return text;

            return MirTankovText.Translate(info.BaseName, info.MessageId, text,
                this.EnglishTextFolder == null ? (System.Func<string, MoData>)null : this.GetEnglishData);
        }

        private MoData GetEnglishData(string baseName)
        {
            lock (_englishMoDatum)
            {
                if (!_englishMoDatum.TryGetValue(baseName, out MoData data))
                {
                    var path = Path.Combine(this.EnglishTextFolder, baseName + ".mo");
                    data = File.Exists(path) ? MoData.ReadFrom(path) : null;
                    _englishMoDatum.Add(baseName, data);
                }
                return data;
            }
        }

        /// <summary>All message ids in one .mo file (e.g. "vehicle_customization"), empty if it doesn't exist.</summary>
        public IEnumerable<string> GetMessageIds(string baseName)
        {
            var data = GetData(baseName);
            if (data == null)
                return new string[0];
            lock (_moDatum)
                return new List<string>(data.StringsTable.Keys);
        }

        private MoData GetData(string baseName)
        {
            // tanks are loaded in parallel, so the lazily filled .mo cache must be locked
            lock (_moDatum)
            {
			    if (!_moDatum.TryGetValue(baseName, out MoData database))
			    {
				    var path = Path.Combine(TextFolder, baseName + ".mo");
				    if (!File.Exists(path))
					    return null;

				    database = MoData.ReadFrom(path);

				    _moDatum.Add(baseName, database);
			    }
			    return database;
            }
        }

    }
}
