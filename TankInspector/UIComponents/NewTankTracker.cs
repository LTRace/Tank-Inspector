using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Remembers which tanks the previous game version had, so tanks added by a patch get a NEW badge in the tech
    /// tree. File (Cache\known-tanks-<game folder hash>.txt): line 1 = game version, line 2 = tank keys of that version, line 3 = tank
    /// keys of the version before it. The badge stays for the whole patch and moves on with the next one.
    /// </summary>
    internal static class NewTankTracker
    {
        private static readonly object Sync = new object();
        private static Database _database;
        private static HashSet<string> _newKeys = new HashSet<string>();

        private static string _filePath = Path.Combine("Cache", "known-tanks.txt");
        private static string FilePath => _filePath;

        /// <summary>One file per game folder, so switching between e.g. World of Tanks and Mir Tankov doesn't mark
        /// every tank of the other game as new.</summary>
        private static string GetFilePath(Database database)
        {
            var root = (database.RootPath ?? string.Empty).Trim().TrimEnd('\\', '/').ToLowerInvariant();
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                var hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(root));
                var hex = BitConverter.ToString(hash, 0, 4).Replace("-", string.Empty).ToLowerInvariant();
                return Path.Combine("Cache", $"known-tanks-{hex}.txt");
            }
        }

        public static bool IsNew(Tank tank)
        {
            if (tank?.Database == null)
                return false;
            Ensure(tank.Database);
            return _newKeys.Contains(tank.ColonFullKey);
        }

        private static void Ensure(Database database)
        {
            if (ReferenceEquals(_database, database))
                return;
            lock (Sync)
            {
                if (ReferenceEquals(_database, database))
                    return;
                _filePath = GetFilePath(database);
                _newKeys = Compute(database);
                _database = database;
            }
        }

        private static HashSet<string> Compute(Database database)
        {
            var result = new HashSet<string>();
            try
            {
                var version = database.Version ?? string.Empty;
                var current = new HashSet<string>(database.Nations.Values
                    .SelectMany(n => n.Tanks.Values)
                    .Where(t => t.IsValid)
                    .Select(t => t.ColonFullKey));

                string fileVersion = null;
                HashSet<string> fileKeys = null, previousKeys = null;
                if (File.Exists(FilePath))
                {
                    var lines = File.ReadAllLines(FilePath);
                    if (lines.Length >= 3)
                    {
                        fileVersion = lines[0];
                        fileKeys = Split(lines[1]);
                        previousKeys = Split(lines[2]);
                    }
                }

                if (fileVersion == null)
                {
                    // first run with this feature: nothing is "new" yet
                    Save(version, current, current);
                    return result;
                }

                if (fileVersion != version)
                {
                    // a new game version: what we knew becomes the baseline
                    previousKeys = fileKeys;
                    Save(version, current, previousKeys);
                }

                foreach (var key in current)
                    if (!previousKeys.Contains(key))
                        result.Add(key);
            }
            catch (Exception)
            {
                // the badge is cosmetic; never let it break the tech tree
            }
            return result;
        }

        private static HashSet<string> Split(string line)
            => new HashSet<string>((line ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        private static void Save(string version, IEnumerable<string> current, IEnumerable<string> previous)
        {
            Directory.CreateDirectory("Cache");
            File.WriteAllLines(FilePath, new[]
            {
                version.Replace('\n', ' ').Replace('\r', ' '),
                string.Join(" ", current.OrderBy(k => k)),
                string.Join(" ", previous.OrderBy(k => k)),
            });
        }
    }
}
