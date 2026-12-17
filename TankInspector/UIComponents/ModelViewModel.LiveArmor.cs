using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Smellyriver.TankInspector.Graphics.Scene;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>Live armor view (tanks.gg style): colours every plate by the chance that a chosen shell penetrates it
    /// from the current camera direction.</summary>
    internal partial class ModelViewModel
    {
        public static readonly double[] LiveArmorDistances = { 50, 100, 200, 300, 400, 500 };

        public IEnumerable<double> LiveArmorDistanceOptions => LiveArmorDistances;

        public ObservableCollection<LiveArmorShell> LiveArmorShells { get; } = new ObservableCollection<LiveArmorShell>();

        private int _armorViewModeIndex;
        /// <summary>0 = thickness (classic collision colours), 1 = live.</summary>
        public int ArmorViewModeIndex
        {
            get => _armorViewModeIndex;
            set
            {
                _armorViewModeIndex = value;
                try
                {
                    ApplicationSettings.Default.LiveArmorEnabled = value == 1;
                    ApplicationSettings.Default.Save();
                }
                catch (Exception)
                {
                }
                this.RaisePropertyChanged(() => this.ArmorViewModeIndex);
                this.RaisePropertyChanged(() => this.IsLiveArmor);
                this.RaisePropertyChanged(() => this.ActiveLiveArmorShell);
            }
        }

        public bool IsLiveArmor => _armorViewModeIndex == 1;

        private LiveArmorShell _selectedLiveArmorShell;
        public LiveArmorShell SelectedLiveArmorShell
        {
            get => _selectedLiveArmorShell;
            set
            {
                _selectedLiveArmorShell = value;
                this.RaisePropertyChanged(() => this.SelectedLiveArmorShell);
                this.RaisePropertyChanged(() => this.ActiveLiveArmorShell);
                this.RaisePropertyChanged(() => this.LiveArmorPenetrationText);
            }
        }

        private double _liveArmorDistance = 100;
        public double LiveArmorDistance
        {
            get => _liveArmorDistance;
            set
            {
                _liveArmorDistance = value;
                this.RaisePropertyChanged(() => this.LiveArmorDistance);
                this.RaisePropertyChanged(() => this.LiveArmorPenetrationText);
            }
        }

        /// <summary>What the scene uses: the selected shell in Live mode, otherwise null (thickness colours).</summary>
        public object ActiveLiveArmorShell => this.IsLiveArmor ? _selectedLiveArmorShell : null;

        public string LiveArmorPenetrationText
        {
            get
            {
                var shell = _selectedLiveArmorShell;
                if (shell == null)
                    return string.Empty;
                return $"{shell.PenetrationAt(_liveArmorDistance):F0} mm at {_liveArmorDistance:F0} m (±25%)";
            }
        }

        private void InitializeLiveArmor()
        {
            try
            {
                _armorViewModeIndex = ApplicationSettings.Default.LiveArmorEnabled ? 1 : 0;
            }
            catch (Exception)
            {
                _armorViewModeIndex = 0;
            }
        }

        /// <summary>Fills the shell list from the shooters' loaded guns. The reference tank comes first because the usual
        /// question is "can my tank (the reference) pen the tank I'm looking at".</summary>
        internal void SetLiveArmorShooters(TankViewModelBase current, TankViewModelBase reference)
        {
            var previous = _selectedLiveArmorShell;
            var shells = new List<LiveArmorShell>();
            LiveArmorShell preferred = null;

            void AddFrom(TankViewModelBase shooter, bool prefer)
            {
                try
                {
                    var tankInfo = shooter?.Tank as ITankInfo;
                    var gun = shooter?.LoadedModules?.Gun;
                    if (tankInfo == null || gun == null)
                        return;
                    foreach (var shellVm in gun.Shots)
                    {
                        var shell = shellVm?.Shell;
                        if (shell == null || shell.Type == ShellType.SMOKE || shell.PiercingPower == null)
                            continue;
                        var item = new LiveArmorShell
                        {
                            Shooter = tankInfo.ShortName ?? tankInfo.Name,
                            ShellName = $"{tankInfo.ShortName ?? tankInfo.Name}: {shell.Name}",
                            Type = shell.Type,
                            Caliber = shell.Caliber,
                            P100 = shell.PiercingPower.P100,
                            P500 = shell.PiercingPower.P400,
                        };
                        shells.Add(item);
                        if (prefer && preferred == null && shellVm == gun.SelectedShell)
                            preferred = item;
                    }
                }
                catch (Exception)
                {
                    // a half-loaded tank must not break the 3D view
                }
            }

            var regularReference = reference != null && reference != current && reference.Tank is Smellyriver.TankInspector.Modeling.Tank ? reference : null;
            AddFrom(regularReference, true);
            AddFrom(current, regularReference == null);

            this.LiveArmorShells.Clear();
            foreach (var s in shells)
                this.LiveArmorShells.Add(s);

            var keep = previous == null ? null
                : shells.FirstOrDefault(s => s.ShellName == previous.ShellName && s.Type == previous.Type && s.P100 == previous.P100);
            this.SelectedLiveArmorShell = keep ?? preferred ?? shells.FirstOrDefault();
        }
    }
}
