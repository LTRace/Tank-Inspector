using Smellyriver.TankInspector.IO.XmlDecoding;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using Smellyriver.Collection;
using Smellyriver.TankInspector.IO;
using Smellyriver.TankInspector.Design;
using System.Text.RegularExpressions;
using System.Reflection;
using log4net;

namespace Smellyriver.TankInspector.Modeling
{
	internal partial class Database
    {

        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

        public const int MaxTankTier = 11;

        public string Version { get; private set; }

        internal static bool ParseVersion(string version, out uint major, out uint minor, out uint build, out uint revision, out bool isCommonTest)
        {
            var match = Regex.Match(version, @"^\s*v\.(?<major>\d+)\.(?<minor>\d+)\.(?<build>\d+)(\.(?<patch>\d+))?\s+(?<ct>Common Test\s+)?\#(?<revision>\d+)\s*$");
            if (match.Success)
            {
                if (uint.TryParse(match.Groups["major"].Value, out major))
                    if (uint.TryParse(match.Groups["minor"].Value, out minor))
                        if (uint.TryParse(match.Groups["build"].Value, out build))
                            if (uint.TryParse(match.Groups["revision"].Value, out revision))
                            {
                                if (string.IsNullOrEmpty(match.Groups["ct"].Value))
                                    isCommonTest = false;
                                else
                                    isCommonTest = true;

                                return true;
                            }
            }

            major = minor = build = revision = 0;
            isCommonTest = false;

            return false;
        }

        public uint VersionId
        {
            get
            {
				if (Database.ParseVersion(this.Version, out uint major, out uint minor, out uint build, out uint revision, out bool isCommonTest))
					return major * 10000 + minor * 100 + build;

				return 0;
            }
        }


        public DatabaseKey Key { get; private set; }

        private const string ScriptsPackageFile = @"res\packages\scripts.pkg";
        public const string VehiclesFolderInPackage = @"scripts/item_defs/vehicles/";
        private const string VersionFile = @"version.xml";
        private const string TextFolder = @"res\text\LC_MESSAGES";
        private const string CommonVehicleDataFile = @"scripts/item_defs/vehicles/common/vehicle.xml";
        private const string EquipmentDataFile = @"scripts/item_defs/vehicles/common/optional_devices.xml";
        private const string ConsumableDataFile = @"scripts/item_defs/vehicles/common/equipments.xml";
        private const string CrewSkillDataFile = @"scripts/item_defs/tankmen/tankmen.xml";
        /// <summary>
        /// World of Tanks keeps its texts in res\text\LC_MESSAGES; Mir Tankov (Lesta) keeps one folder per language,
        /// e.g. res\text\ru\lc_messages (and be). Returns the folder to use, or null if there is none.
        /// </summary>
        internal static string ResolveTextFolder(string rootPath)
        {
            var direct = Path.Combine(rootPath, TextFolder);
            if (Directory.Exists(direct))
                return direct;

            var textRoot = Path.Combine(rootPath, @"res\text");
            if (!Directory.Exists(textRoot))
                return null;

            foreach (var language in new[] { "en", "ru" })
            {
                var candidate = Path.Combine(textRoot, language, "lc_messages");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            foreach (var languageFolder in Directory.GetDirectories(textRoot))
            {
                var candidate = Path.Combine(languageFolder, "lc_messages");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        internal static bool IsPathValid(string rootPath)
        {
            return File.Exists(Path.Combine(rootPath, VersionFile))
                   && ResolveTextFolder(rootPath) != null
                   && File.Exists(Path.Combine(rootPath, ScriptsPackageFile));

        }

        public LazyDictionary<string, NationalDatabase> Nations { get; }

        public CommonVehicleDatabase CommonVehicleData { get; private set; }

        public EquipmentDatabase EquipmentDatabase { get; private set; }

        public ConsumableDatabase ConsumableDatabase { get; private set; }

        public CrewDatabase CrewDatabase { get; private set; }

        public PackageDatabase PackageDatabase { get; private set; }

        public Dictionary<int, Dictionary<TankClass, BenchmarkTank>> BenchmarkTanks { get; private set; }
        private Dictionary<string, BenchmarkTank> _benchmarkTankDict;
        public IEnumerable<Tank> Tanks
        {
            get
            {
                foreach (var nation in this.Nations.Values)
                    foreach (var tank in nation.Tanks.Values)
                        yield return tank;
            }
        }

        public LocalizationDatabase TextData { get; }

        private CamouflageDatabase _camouflages;
        private readonly object _camouflagesLock = new object();

        /// <summary>All 2D camouflages of the client, read from scripts.pkg the first time they're needed.</summary>
        public CamouflageDatabase Camouflages
        {
            get
            {
                lock (_camouflagesLock)
                    return _camouflages ?? (_camouflages = CamouflageDatabase.Load(this.RootPath));
            }
        }

        public string RootPath { get; }

        public bool IsFullyLoaded { get; private set; }

        public Database(string rootPath)
        {
            if (!Database.IsPathValid(rootPath))
                throw new ArgumentException("invalid root nationName");

            RootPath = rootPath;
            var mirTankovEnglish = MirTankovText.UsesEnglish(RootPath);
            TextData = new LocalizationDatabase(this, ResolveTextFolder(RootPath) ?? Path.Combine(RootPath, TextFolder),
                mirTankovEnglish, mirTankovEnglish ? MirTankovText.FindEnglishTextFolder() : null);
            if (!MirTankovText.IsMirTankov(RootPath))
            {
                try
                {
                    MirTankovText.WorldOfTanksFolderSeen?.Invoke(RootPath);
                }
                catch (Exception)
                {
                }
            }
            this.Nations = new LazyDictionary<string, NationalDatabase>();

            this.ReadVersion();
        }



        public ITank GetTank(string colonFullKey)
        {
            var keyParts = colonFullKey.Split(new[] { ':' }, 2);
            if (keyParts.Length != 2)
                return null;

            if (keyParts[0] == BenchmarkTank.DefaultNationKey)
            {
	            if (_benchmarkTankDict.TryGetValue(keyParts[1], out BenchmarkTank benchmarkTank))
					return benchmarkTank;
	            return null;
            }

			if (!this.Nations.TryGetValue(keyParts[0], out NationalDatabase nation))
				return null;

			if (!nation.Tanks.TryGetValue(keyParts[1], out Tank tank))
				return null;

			return tank;
        }

        public ITank GetTank(uint compDescr)
        {
            return this.Tanks.FirstOrDefault(t => t.GetTypeCompDescrId() == compDescr);
        }

        public BenchmarkTank GetBenchmarkTank(int tier, TankClass @class)
        {
			if (this.BenchmarkTanks.TryGetValue(tier, out Dictionary<TankClass, BenchmarkTank> classBenchmarks))
			{
				if (classBenchmarks.TryGetValue(@class, out BenchmarkTank benchmark))
					return benchmark;
			}

			return null;
        }

        public void FullyLoad()
        {

            Log.InfoFormat("fully loading database: version='{0}', nationName='{1}'", this.Version, this.RootPath);

            if (this.IsFullyLoaded)
            {
                Log.Info("this database is already fully loaded");
                return;
            }

            //this.ReadVersion();

            this.InitializePackages();

            var scriptEntries = PackageStream.GetFileEntries(Path.Combine(RootPath, ScriptsPackageFile));


            var nationEntries = scriptEntries.Where(s => s.StartsWith(VehiclesFolderInPackage)&&s.Length>VehiclesFolderInPackage.Length).Select( s => s.Substring(VehiclesFolderInPackage.Length, s.IndexOf("/", VehiclesFolderInPackage.Length, StringComparison.InvariantCulture) - VehiclesFolderInPackage.Length)).Distinct();
            
            foreach (var nationName in nationEntries)
            {
                if (Database.IsTechTreeFolder(nationName, scriptEntries))
                {
                    var nation = new NationalDatabase(this, nationName);
                    Log.InfoFormat("adding nation database: {0}", nation.Key);
                    this.Nations.Add(nation.Key, nation);
                }
            }

            this.LoadCommonData();
            this.PreloadTanks();

            this.LoadBenchmarkTanks();

            this.IsFullyLoaded = true;

        }

        private void InitializePackages()
        {
            this.PackageDatabase = new PackageDatabase(this);
        }

        /// <summary>
        /// Every vehicle definition is needed right after startup (benchmarks, tech trees, gallery), which used to
        /// parse ~1,300 XML files one by one (~30 s on a 2.x client). Parse them in parallel instead.
        /// </summary>
        private void PreloadTanks()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // One thread per nation: tanks of a nation share registries (module lists, shared modules),
            // so loading a nation's tanks on a single thread avoids races there. CopyTo hands out the stored
            // (not yet loaded) tanks; enumerating .Values would load each one in turn.
            var total = 0;
            System.Threading.Tasks.Parallel.ForEach(this.Nations.Values.ToArray(),
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) },
                nation =>
                {
                    var raw = new KeyValuePair<string, Tank>[nation.Tanks.Count];
                    nation.Tanks.CopyTo(raw, 0);
                    foreach (var kv in raw)
                    {
                        try
                        {
                            kv.Value.EnsureLoaded();
                        }
                        catch (Exception ex)
                        {
                            Log.ErrorFormat("failed to preload tank {0}: {1}", kv.Key, ex.Message);
                        }
                    }
                    System.Threading.Interlocked.Add(ref total, raw.Length);
                });
            var allTanks = new object[total];
            Log.InfoFormat("preloaded {0} tanks in {1} ms", allTanks.Length, watch.ElapsedMilliseconds);
        }

        private void LoadBenchmarkTanks()
        {
            Log.Info("loading benchmark tanks");

			this.BenchmarkTanks = new Dictionary<int, Dictionary<TankClass, BenchmarkTank>>();

			for (var tier = 1; tier <= MaxTankTier; ++tier)
            {
                this.BenchmarkTanks.Add(tier, new Dictionary<TankClass, BenchmarkTank>());
            }

            if (Cache.TryLoadBinary<BenchmarkTank[]>(this.Key, "benchmark_tanks", out BenchmarkTank[] benchmarkTanksArray))
            {
                foreach (var tank in benchmarkTanksArray)
                {
                    this.InitializeBenchmarkTank(tank);
                    this.BenchmarkTanks[tank.Tier].Add(tank.Class, tank);
                }
            }
            else
            {
                Log.Info("load benchmark tanks from cache failed, gonna regenerate");

                for (var tier = 1; tier <= MaxTankTier; ++tier)
                {
                    for (var tankClass = TankClass.LightTank; tankClass <= TankClass.SelfPropelledGun; ++tankClass)
                    {
                        var tanks = this.Tanks.Where(t => !t.IsObsoleted && t.Tier == tier && t.Class == tankClass);
                        if (tanks.Count() > 0)
                        {
                            var key = $"T{tier}{tankClass}BenchmarkTank";

                            Log.InfoFormat("generating benchmark tanks: {0}", key);

                            uint id = ((uint)tier << 4) + (uint)tankClass + 1;
                            var benchmark = BenchmarkTank.Create(key, id, tanks);
                            benchmark.Name = string.Format(App.GetLocalizedString("BenchmarkTankName"), App.GetLocalizedString(tankClass.ToString()), RomanNumberService.GetRomanNumber(tier));
                            benchmark.ShortName = string.Format(App.GetLocalizedString("BenchmarkTankShortName"), App.GetLocalizedString(tankClass.ToString() + "Short"), tier);
                            this.InitializeBenchmarkTank(benchmark);
                            this.BenchmarkTanks[tier].Add(tankClass, benchmark);
                        }
                    }
                }

                benchmarkTanksArray = this.BenchmarkTanks.Values.SelectMany(t => t.Values).ToArray();

                Log.Info("saveing benchmark tanks into cache");

                Cache.SaveBinary(this.Key, "benchmark_tanks", benchmarkTanksArray);
            }

            _benchmarkTankDict = benchmarkTanksArray.ToDictionary(t => t.Key);

        }

        private void InitializeBenchmarkTank(BenchmarkTank benchmark)
        {
            benchmark.AvailableConsumables = this.ConsumableDatabase.Consumables;
            benchmark.AvailableEquipments = this.EquipmentDatabase.Equipments;
            benchmark.Database = this;
        }

        private void LoadCommonData()
        {
            using(var stream = new PackageStream(this.PackageDatabase, CommonVehicleDataFile))
            using (var reader = new BigworldXmlReader(stream))
            {
                this.CommonVehicleData = new CommonVehicleDatabase(this);
                this.CommonVehicleData.Deserialize(reader);
            }

            using (var stream = new PackageStream(this.PackageDatabase, EquipmentDataFile))
            using (var reader = new BigworldXmlReader(stream))
            {
                this.EquipmentDatabase = new EquipmentDatabase(this);
                this.EquipmentDatabase.Deserialize(reader);
            }

            using (var stream = new PackageStream(this.PackageDatabase, ConsumableDataFile))
            using (var reader = new BigworldXmlReader(stream))
            {
                this.ConsumableDatabase = new ConsumableDatabase(this);
                this.ConsumableDatabase.Deserialize(reader);
            }

            using (var stream = new PackageStream(this.PackageDatabase, CrewSkillDataFile))
            using (var reader = new BigworldXmlReader(stream))
            {
                this.CrewDatabase = new CrewDatabase(this);
                this.CrewDatabase.Deserialize(reader);
            }
        }

        internal string ReadVersion()
        {
            using (var stream = File.OpenRead(Path.Combine(RootPath, VersionFile)))
            {
                using (var reader = new XmlTextReader(stream))
                {
                    reader.WhitespaceHandling = WhitespaceHandling.None;
                    reader.ReadToDescendant("version");
                    this.Version = reader.ReadString().Trim();
                    this.Key = new DatabaseKey(this.RootPath, this.Version);
                    return this.Version;
                }
            }
        }

        private static bool IsTechTreeFolder(string nationName, string[] scriptEntries)
        {
            return scriptEntries.Contains($"{VehiclesFolderInPackage}{nationName}/list.xml")
                   && scriptEntries.Contains($"{VehiclesFolderInPackage}{nationName}/customization.xml");
        }

    }
}
