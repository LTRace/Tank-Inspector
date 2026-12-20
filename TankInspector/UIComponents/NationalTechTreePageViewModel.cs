using Smellyriver.TankInspector.Modeling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace Smellyriver.TankInspector.UIComponents
{
	internal class NationalTechTreePageViewModel : TankGalleryPageViewModel
    {
        private const int TankTiers = Modeling.Database.MaxTankTier;

        public int Rows { get; private set; }
        public int Columns { get; private set; }

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading;
	        set
            {
                _isLoading = value;
                this.RaisePropertyChanged(() => this.IsLoading);
            }
        }

        private List<NationalTechTreeNodeViewModel> _nodes = new List<NationalTechTreeNodeViewModel>();
        public IEnumerable<NationalTechTreeNodeViewModel> Nodes => _nodes;

	    public NationalDatabase Nation { get; }

        /// <summary>
        /// 7x7 (Onslaught) vehicles: most carry the game's "comp7" tag; a few (e.g. GB147_FV4025_Contriver_7x7)
        /// only have "_7x7" in their key, so both are checked.
        /// </summary>
        /// <summary>Frontline ("FL") vehicles: tagged "epic_battles" by the game (all 30 also end in "_FL").</summary>
        internal static bool IsFrontline(Tank tank)
            => (tank.Tags != null && tank.Tags.Contains("epic_battles"))
               || (tank.Key != null && (tank.Key.EndsWith("_FL", StringComparison.OrdinalIgnoreCase)
                                        || tank.Key.IndexOf("_FL_", StringComparison.OrdinalIgnoreCase) >= 0));

        internal static bool Is7x7(Tank tank)
            => (tank.Tags != null && tank.Tags.Contains("comp7"))
               || (tank.Key != null && tank.Key.IndexOf("7x7", StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool HasTag(Tank tank, params string[] tags)
            => tank.Tags != null && tags.Any(t => tank.Tags.Contains(t));

        /// <summary>Steel Hunter (battle royale) vehicles, e.g. the KV-13 SH.</summary>
        internal static bool IsSteelHunter(Tank tank) => HasTag(tank, "battle_royale");

        /// <summary>Things that aren't playable tanks: coastal bunkers / pillboxes, the Spectator (observer),
        /// map-training dummies and environment objects.</summary>
        internal static bool IsNonTankVehicle(Tank tank)
            => HasTag(tank, "bunkerTurret", "observer", "maps_training", "spawned",
                      "stationary", "supply", "aircraft")   // Mir Tankov: supply bunkers, MLRS, the airship
               || (tank.Key != null && (tank.Key.StartsWith("Env_", StringComparison.OrdinalIgnoreCase)
                                        || tank.Key.IndexOf("Pillbox", StringComparison.OrdinalIgnoreCase) >= 0
                                        || tank.Key.IndexOf("Bunker", StringComparison.OrdinalIgnoreCase) >= 0
                                        || tank.Key.Equals("Observer", StringComparison.OrdinalIgnoreCase)));

        /// <summary>Event / special-mode copies (Halloween and other events, Fallout, Blogger battles; in Mir Tankov also
        /// portal-mode and clan-wars copies and event bosses).</summary>
        internal static bool IsEventTank(Tank tank)
            => HasTag(tank, "event_battles", "bot_hunter", "fallout", "bob",
                      "portal", "mode_hidden", "hidden_in_hangar", "clanWarsBattles");   // Mir Tankov: portal / event modes, clan-wars copies

        /// <summary>The Favorites page (right-click a tank → Add to Favorites): saved tanks of every nation, by tier.</summary>
        public bool IsFavoritesPage { get; }

        public bool IsEmpty => _nodes.Count == 0;

        public NationalTechTreePageViewModel(CommandBindingCollection commandBindings, TankGalleryViewModel owner, TechTreeLayout layout, NationalDatabase nation,
                                             IEnumerable<Tank> customTanks = null)
            : base(commandBindings, owner)
        {
            this.Nation = nation;
            this.IsFavoritesPage = customTanks != null;
            this.Build(commandBindings, layout, nation, customTanks);
            System.Windows.WeakEventManager<TechTreeFilter, EventArgs>.AddHandler(TechTreeFilter.Current, nameof(TechTreeFilter.Changed), this.OnFilterChanged);
        }

        private void OnFilterChanged(object sender, EventArgs e) => this.RaiseMatchesChanged();

        private void RaiseMatchesChanged()
        {
            this.RaisePropertyChanged(() => this.MatchCount);
            this.RaisePropertyChanged(() => this.ShowMatchCount);
            this.RaisePropertyChanged(() => this.HasNoMatches);
        }

        /// <summary>Tanks on this page matching the tech tree search and filters.</summary>
        public int MatchCount => TechTreeFilter.Current.IsActive ? _nodes.Count(n => TechTreeFilter.Current.Matches(n.Tank)) : _nodes.Count;

        /// <summary>A search is typed and this page has matches: the nation tab shows the count.</summary>
        public bool ShowMatchCount => TechTreeFilter.Current.HasSearch && this.MatchCount > 0;

        /// <summary>Search/filters are on and nothing on this page matches: the nation tab is dimmed.</summary>
        public bool HasNoMatches => TechTreeFilter.Current.IsActive && this.MatchCount == 0;

        /// <summary>Rebuilds the Favorites page after a tank was added or removed.</summary>
        internal void ReloadCustomTanks(IEnumerable<Tank> customTanks)
        {
            this.Build(this.CommandBindings, null, null, customTanks ?? new Tank[0]);
            this.RaisePropertyChanged(() => this.Rows);
            this.RaisePropertyChanged(() => this.Nodes);
            this.RaisePropertyChanged(() => this.IsEmpty);
            this.RaiseMatchesChanged();
        }

        private void Build(CommandBindingCollection commandBindings, TechTreeLayout layout, NationalDatabase nation, IEnumerable<Tank> customTanks)
        {
            this.IsLoading = true;

            const int columns = TankTiers;

            var nodes = new List<NationalTechTreeNodeViewModel>();

            var nodeTankMap = new Dictionary<TechTreeLayoutNode, Tank>();

            var tanksInTechTree = new HashSet<Tank>();

            var rowMap = new Dictionary<int, int>();

            int definedRows;
            if (layout == null)
                definedRows = 0;
            else
                definedRows = layout.GridDefinition.Rows;

            // 1. build a node grid, solve situations where two tanks are occupying one cell

            var occupiedCells = new List<TechTreeLayoutNode[]>();
            for (int row = 0; row < definedRows + 1; ++row)
                occupiedCells.Add(new TechTreeLayoutNode[columns]);

            if (layout != null)
            {

                var t1TankRow = 0;

                foreach (var node in layout.Nodes)
                {
					if (layout.TechTree.Nation.Tanks.TryGetValue(node.TankKey, out Tank tank))
					{
						var row = node.Row;
						if (rowMap.TryGetValue(row, out int mappedRow))
							row = mappedRow;

						while (occupiedCells[row][tank.Tier - 1] != null)
						{
							// two tanks are occupying one cell, insert a row
							++row;
							if (row == occupiedCells.Count)
								occupiedCells.Insert(row, new TechTreeLayoutNode[columns]);
						}

						rowMap[node.Row] = row;

						occupiedCells[row][tank.Tier - 1] = node;
						nodeTankMap[node] = tank;
						tanksInTechTree.Add(tank);

						if (tank.Tier == 1 && !tank.IsPremiumTank && !tank.IsObsoleted)
							t1TankRow = row;
					}
				}

                // remove empty rows
                for (int row = occupiedCells.Count - 1; row >= 0; --row)
                    if (occupiedCells[row].All(node => node == null))
                        occupiedCells.RemoveAt(row);
                    else
                        break;

                // place T1 tank in vertical center 
                var newT1TankRow = (int)Math.Round(occupiedCells.Count / 2.0);
                var sign = newT1TankRow > t1TankRow ? -1 : 1;
                for (int row = newT1TankRow; row != t1TankRow; row += sign)
                {
                    if (occupiedCells[row][0] == null)
                    {
                        var t1Node = occupiedCells[t1TankRow][0];
                        if (t1Node == null)
                            break;
                        var newT1Node = new TechTreeLayoutNode(t1Node.TankKey, row, t1Node.Column, t1Node.UnlockTanks);
                        occupiedCells[row][0] = newT1Node;
                        occupiedCells[t1TankRow][0] = null;
                        nodeTankMap[newT1Node] = nodeTankMap[t1Node];
                        nodeTankMap.Remove(t1Node);
                        break;
                    }
                }
            }

            // 2. find out tanks which are existed and valid, but not appeared in the techtree
            var techTreeRowCount = occupiedCells.Count;

            var hide7x7 = ApplicationSettings.Default.Hide7x7Tanks;
            var hideFrontline = ApplicationSettings.Default.HideFrontlineTanks;
            var hideSteelHunter = ApplicationSettings.Default.HideSteelHunterTanks;
            var hideNonTank = ApplicationSettings.Default.HideNonTankVehicles;
            var hideEvent = ApplicationSettings.Default.HideEventTanks;
            var candidates = customTanks ?? (nation != null ? (IEnumerable<Tank>)nation.Tanks.Values : new Tank[0]);
            var isCustom = customTanks != null;
            if (isCustom)
            {
                // Favorites: one band of rows per group (nation or class), or all together by tier
                var valid = candidates.Where(t => t != null && t.IsValid && t.Tier >= 1 && t.Tier <= columns).ToList();
                foreach (var group in FavoriteTanks.GroupForDisplay(valid))
                {
                    var firstRow = Math.Max(techTreeRowCount, occupiedCells.Count);
                    foreach (var tank in group)
                        PlaceTank(occupiedCells, nodeTankMap, tank, firstRow, columns);
                }
            }
            else
            foreach (var tank in candidates)
                if (!isCustom && !tanksInTechTree.Contains(tank) && tank.IsValid
                    && !(hide7x7 && NationalTechTreePageViewModel.Is7x7(tank))
                    && !(hideFrontline && NationalTechTreePageViewModel.IsFrontline(tank))
                    && !(hideSteelHunter && NationalTechTreePageViewModel.IsSteelHunter(tank))
                    && !(hideNonTank && NationalTechTreePageViewModel.IsNonTankVehicle(tank))
                    && !(hideEvent && NationalTechTreePageViewModel.IsEventTank(tank)))
                    PlaceTank(occupiedCells, nodeTankMap, tank, techTreeRowCount, columns);


            this.Rows = occupiedCells.Count;
            this.Columns = columns;

            // 3. create node viewmodels
            for (int row = 1; row < occupiedCells.Count; ++row)
                for (int column = 0; column < columns; ++column)
                {
                    var node = occupiedCells[row][column];
                    if (node != null)
                        nodes.Add(new NationalTechTreeNodeViewModel(commandBindings, nodeTankMap[node], row, column, node.UnlockTanks)
                        {
                            ShowNation = customTanks != null,
                        });
                }


            _nodes = nodes;
            if (_nodes.Count == 0)
                this.IsLoading = false;     // nothing for the view to lay out (empty Favorites page)

            // IsLoading will be set by the view, after all controls are populated
            //this.IsLoading = false;

        }

        private static void PlaceTank(List<TechTreeLayoutNode[]> occupiedCells, Dictionary<TechTreeLayoutNode, Tank> nodeTankMap, Tank tank, int firstRow, int columns)
        {
            var row = firstRow;
            while (true)
            {
                if (occupiedCells.Count <= row)
                    occupiedCells.Insert(row, new TechTreeLayoutNode[columns]);
                else if (occupiedCells[row][tank.Tier - 1] != null)
                    ++row;
                else
                {
                    var node = new TechTreeLayoutNode(tank.Key, row, tank.Tier - 1, null);
                    occupiedCells[row][tank.Tier - 1] = node;
                    nodeTankMap[node] = tank;
                    break;
                }
            }
        }

    }
}
