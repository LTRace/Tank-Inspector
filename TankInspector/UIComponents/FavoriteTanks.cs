using System;
using System.Collections.Generic;
using System.Linq;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Favourite tanks (right-click a tank in the tech tree). Kept separately for World of Tanks and Mir Tankov,
    /// whose tank lists differ. Keys are the tanks' "nation:key" ids.
    /// </summary>
    internal sealed class FavoriteTanks
    {
        public static FavoriteTanks Current { get; } = new FavoriteTanks();

        /// <summary>Raised (with this instance as sender) whenever a favourite is added or removed.</summary>
        public event EventHandler Changed;

        private HashSet<string> _keys;
        private bool _keysAreMirTankov;
        private string _keysRootPath;

        private static bool IsMirTankovNow()
        {
            try
            {
                return MirTankovText.IsMirTankov(Database.Current?.RootPath);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private HashSet<string> Keys
        {
            get
            {
                var rootPath = Database.Current?.RootPath;
                if (_keys != null && string.Equals(rootPath, _keysRootPath, StringComparison.OrdinalIgnoreCase))
                    return _keys;
                var mirTankov = IsMirTankovNow();
                _keysRootPath = rootPath;
                if (_keys == null || _keysAreMirTankov != mirTankov)
                {
                    string stored;
                    try
                    {
                        stored = mirTankov ? ApplicationSettings.Default.FavoriteTanksMirTankov : ApplicationSettings.Default.FavoriteTanksWot;
                    }
                    catch (Exception)
                    {
                        stored = string.Empty;
                    }
                    _keys = new HashSet<string>((stored ?? string.Empty).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
                    _keysAreMirTankov = mirTankov;
                }
                return _keys;
            }
        }

        public bool Contains(Tank tank) => tank != null && this.Keys.Contains(tank.ColonFullKey);

        public void Toggle(Tank tank)
        {
            if (tank == null)
                return;
            var keys = this.Keys;
            if (!keys.Remove(tank.ColonFullKey))
                keys.Add(tank.ColonFullKey);
            this.Save();
            this.Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The favourite tanks that exist in the loaded game.</summary>
        public List<Tank> GetTanks(Database database)
        {
            var result = new List<Tank>();
            if (database == null)
                return result;
            foreach (var key in this.Keys)
            {
                try
                {
                    if (database.GetTank(key) is Tank tank && tank.IsValid)
                        result.Add(tank);
                }
                catch (Exception)
                {
                    // a tank removed by a patch: just skip it
                }
            }
            return result.OrderBy(t => t.Tier).ThenBy(t => t.ShortName ?? t.Name).ToList();
        }

        private void Save()
        {
            try
            {
                var value = string.Join("|", _keys.OrderBy(k => k));
                if (_keysAreMirTankov)
                    ApplicationSettings.Default.FavoriteTanksMirTankov = value;
                else
                    ApplicationSettings.Default.FavoriteTanksWot = value;
                ApplicationSettings.Default.Save();
            }
            catch (Exception)
            {
            }
        }
    }
}
