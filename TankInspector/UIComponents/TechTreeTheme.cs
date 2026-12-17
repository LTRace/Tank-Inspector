using System;
using System.ComponentModel;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>Dark tech tree theme (Preferences). XAML binds to TechTreeTheme.Current.IsDark.</summary>
    public sealed class TechTreeTheme : INotifyPropertyChanged
    {
        public static TechTreeTheme Current { get; } = new TechTreeTheme();

        private bool _isDark;

        private TechTreeTheme()
        {
            try
            {
                _isDark = ApplicationSettings.Default.DarkTechTree;
            }
            catch (Exception)
            {
                _isDark = false;
            }
        }

        public bool IsDark
        {
            get => _isDark;
            set
            {
                if (_isDark == value)
                    return;
                _isDark = value;
                try
                {
                    ApplicationSettings.Default.DarkTechTree = value;
                    ApplicationSettings.Default.Save();
                }
                catch (Exception)
                {
                }
                this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDark)));
                // connection lines are drawn in code: rebuild the trees so they pick up the new colours
                TankGalleryViewModel.RaiseTechTreeFilterChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
