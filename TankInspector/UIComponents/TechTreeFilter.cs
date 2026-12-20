using System;
using System.ComponentModel;
using System.Linq;
using System.Text;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Search box and class/premium filters of the tech tree. Tanks that don't match are dimmed (the tree keeps its shape),
    /// matches of a search get an orange frame. Public so XAML can bind to it.
    /// </summary>
    public sealed class TechTreeFilter : INotifyPropertyChanged
    {
        public static TechTreeFilter Current { get; } = new TechTreeFilter();

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Raised (sender = this) whenever the search or a filter changes.</summary>
        public event EventHandler Changed;

        private string _searchText = string.Empty;
        private string _normalizedSearch = string.Empty;
        private bool _showLight = true, _showMedium = true, _showHeavy = true, _showTankDestroyer = true, _showArtillery = true;
        private int _premiumMode;

        public string SearchText
        {
            get => _searchText;
            set
            {
                value = value ?? string.Empty;
                if (value == _searchText)
                    return;
                _searchText = value;
                _normalizedSearch = Normalize(value);
                this.OnChanged(nameof(this.SearchText));
            }
        }

        public bool ShowLight { get => _showLight; set { if (_showLight != value) { _showLight = value; this.OnChanged(nameof(this.ShowLight)); } } }
        public bool ShowMedium { get => _showMedium; set { if (_showMedium != value) { _showMedium = value; this.OnChanged(nameof(this.ShowMedium)); } } }
        public bool ShowHeavy { get => _showHeavy; set { if (_showHeavy != value) { _showHeavy = value; this.OnChanged(nameof(this.ShowHeavy)); } } }
        public bool ShowTankDestroyer { get => _showTankDestroyer; set { if (_showTankDestroyer != value) { _showTankDestroyer = value; this.OnChanged(nameof(this.ShowTankDestroyer)); } } }
        public bool ShowArtillery { get => _showArtillery; set { if (_showArtillery != value) { _showArtillery = value; this.OnChanged(nameof(this.ShowArtillery)); } } }

        /// <summary>0 = all tanks, 1 = tech tree (researchable) only, 2 = premium and special only.</summary>
        public int PremiumMode { get => _premiumMode; set { if (_premiumMode != value) { _premiumMode = value; this.OnChanged(nameof(this.PremiumMode)); } } }

        public bool HasSearch => _normalizedSearch.Length > 0;

        public bool IsActive => this.HasSearch || _premiumMode != 0
                                || !(_showLight && _showMedium && _showHeavy && _showTankDestroyer && _showArtillery);

        public void Reset()
        {
            _searchText = string.Empty;
            _normalizedSearch = string.Empty;
            _showLight = _showMedium = _showHeavy = _showTankDestroyer = _showArtillery = true;
            _premiumMode = 0;
            foreach (var name in new[] { nameof(this.SearchText), nameof(this.ShowLight), nameof(this.ShowMedium), nameof(this.ShowHeavy),
                                         nameof(this.ShowTankDestroyer), nameof(this.ShowArtillery), nameof(this.PremiumMode) })
                this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            this.OnChanged(null);
        }

        private void OnChanged(string propertyName)
        {
            if (propertyName != null)
                this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.IsActive)));
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.HasSearch)));
            this.Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>"IS-7", "is 7" and "is7" all become "is7"; Cyrillic letters are kept.</summary>
        internal static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (var c in text)
                if (char.IsLetterOrDigit(c))
                    sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        private bool ClassMatches(TankClass tankClass)
        {
            switch (tankClass)
            {
                case TankClass.LightTank: return _showLight;
                case TankClass.MediumTank: return _showMedium;
                case TankClass.HeavyTank: return _showHeavy;
                case TankClass.TankDestroyer: return _showTankDestroyer;
                case TankClass.SelfPropelledGun: return _showArtillery;
                default: return true;
            }
        }

        internal bool Matches(Tank tank)
        {
            if (tank == null)
                return false;
            if (!this.ClassMatches(tank.Class))
                return false;
            if (_premiumMode == 1 && tank.IsPremiumTank)
                return false;
            if (_premiumMode == 2 && !tank.IsPremiumTank)
                return false;
            return !this.HasSearch || this.SearchMatches(tank);
        }

        /// <summary>True when the tank matches the search text (ignores the class filters).</summary>
        internal bool SearchMatches(Tank tank)
        {
            if (!this.HasSearch)
                return false;
            return Normalize(tank.ShortName).Contains(_normalizedSearch)
                   || Normalize(tank.Name).Contains(_normalizedSearch)
                   || Normalize(tank.Key).Contains(_normalizedSearch);
        }
    }
}
