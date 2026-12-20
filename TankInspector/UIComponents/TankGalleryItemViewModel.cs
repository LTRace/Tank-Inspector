using Smellyriver.TankInspector.Modeling;
using System.Windows.Input;

namespace Smellyriver.TankInspector.UIComponents
{
	internal class TankGalleryItemViewModel : NotificationObject
    {

        // use Tank instead of TankViewModel here because TankViewModel is too heavy to build,
        // while Tank-s are already existed in memory
        public Tank Tank { get; }

        protected CommandBindingCollection CommandBindings { get; }

        public TankGalleryItemViewModel(CommandBindingCollection commandBindings, Tank tank)
        {
            this.CommandBindings = commandBindings;
            this.Tank = tank;
            System.Windows.WeakEventManager<FavoriteTanks, System.EventArgs>.AddHandler(FavoriteTanks.Current, nameof(FavoriteTanks.Changed), this.OnFavoritesChanged);
            System.Windows.WeakEventManager<TechTreeFilter, System.EventArgs>.AddHandler(TechTreeFilter.Current, nameof(TechTreeFilter.Changed), this.OnFilterChanged);
        }

        private void OnFilterChanged(object sender, System.EventArgs e)
        {
            this.RaisePropertyChanged(() => this.IsDimmed);
            this.RaisePropertyChanged(() => this.IsSearchMatch);
        }

        /// <summary>The tech tree search/filters are on and this tank doesn't match them.</summary>
        public bool IsDimmed => TechTreeFilter.Current.IsActive && !TechTreeFilter.Current.Matches(this.Tank);

        /// <summary>The tank matches the search text (orange frame).</summary>
        public bool IsSearchMatch => TechTreeFilter.Current.HasSearch && TechTreeFilter.Current.Matches(this.Tank);

        private bool _showNation;

        /// <summary>Show a small nation flag on the card (Favorites page, which mixes nations).</summary>
        public bool ShowNation
        {
            get => _showNation;
            set
            {
                _showNation = value;
                this.RaisePropertyChanged(() => this.ShowNation);
            }
        }

        private void OnFavoritesChanged(object sender, System.EventArgs e) => this.RaisePropertyChanged(() => this.IsFavorite);

        /// <summary>The tank is in the Favorites page (star badge; right-click menu shows "Remove from Favorites").</summary>
        public bool IsFavorite => FavoriteTanks.Current.Contains(this.Tank);

        /// <summary>The tank was added by the current game patch (NEW badge in the tech tree).</summary>
        public bool IsNew => NewTankTracker.IsNew(this.Tank);

    }
}
