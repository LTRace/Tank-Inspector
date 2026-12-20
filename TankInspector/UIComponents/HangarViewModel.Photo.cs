namespace Smellyriver.TankInspector.UIComponents
{
    internal partial class HangarViewModel
    {
        private bool _isPhotoMode;

        /// <summary>Photo mode (P): hides the hangar's panels, previews a background and takes high-resolution photos.</summary>
        public bool IsPhotoMode
        {
            get => _isPhotoMode;
            set
            {
                if (_isPhotoMode == value)
                    return;
                _isPhotoMode = value;
                if (value && this.IsInSniperMode)
                    this.IsInSniperMode = false;
                this.RaisePropertyChanged(() => this.IsPhotoMode);
                this.RaisePropertyChanged(() => this.IsHangarUiHidden);
            }
        }

        /// <summary>The hangar's panels are hidden (sniper view or photo mode).</summary>
        public bool IsHangarUiHidden => this.IsInSniperMode || this.IsPhotoMode;

        public string PhotoBackground
        {
            get => ApplicationSettings.Default.PhotoModeBackground ?? "dark";
            set
            {
                ApplicationSettings.Default.PhotoModeBackground = value;
                ApplicationSettings.Default.Save();
                this.RaisePropertyChanged(() => this.PhotoBackground);
            }
        }

        public string PhotoAspect
        {
            get => ApplicationSettings.Default.PhotoModeAspect ?? "view";
            set
            {
                ApplicationSettings.Default.PhotoModeAspect = value;
                ApplicationSettings.Default.Save();
                this.RaisePropertyChanged(() => this.PhotoAspect);
            }
        }

        public int PhotoWidth
        {
            get => ApplicationSettings.Default.PhotoModeWidth;
            set
            {
                ApplicationSettings.Default.PhotoModeWidth = value;
                ApplicationSettings.Default.Save();
                this.RaisePropertyChanged(() => this.PhotoWidth);
            }
        }
    }
}
