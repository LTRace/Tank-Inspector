using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Media3D;
using Smellyriver.TankInspector.Graphics;
using Smellyriver.TankInspector.Modeling;
using Smellyriver.Wpf;
using Smellyriver.Wpf.Converters;
using System.Windows.Input;
using Smellyriver.TankInspector.Graphics.Scene;
using Smellyriver.TankInspector.Design;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace Smellyriver.TankInspector.UIComponents
{
	internal partial class ModelViewModel : DependencyNotificationObject
    {
        public enum ModelStateEnum
        {
            Loading,
            Loaded,
        }

        private CameraMode _cameraMode;
        public CameraMode CameraMode
        {
            get => _cameraMode;
	        set
            {
                _cameraMode = value;
                this.RaisePropertyChanged(() => this.CameraMode);
            }
        }

        private ModelStateEnum _modelState;
        public ModelStateEnum ModelState
        {
            get => _modelState;
	        set
            {
                _modelState = value;
                this.RaisePropertyChanged(() => this.ModelState);
            }
        }
        private float _fov;
        public float Fov
        {
            get { return _fov; }
            set
            {
                if (value > 10.0f && value < 80.0f)
                {
                    _fov = value;
                    this.RaisePropertyChanged(() => this.Fov);
                }
            }
        }

        private Point3D _turretPosition;
        public Point3D TurretPosition
        {
            get => _turretPosition;
	        set
            {
                _turretPosition = value;
                this.RaisePropertyChanged(() => this.TurretPosition);
            }
        }

        private Point3D _gunPosition;
        public Point3D GunPosition
        {
            get => _gunPosition;
	        set
            {
                _gunPosition = value;
                this.RaisePropertyChanged(() => this.GunPosition);
            }
        }

        private Point3D _hullPosition;
        public Point3D HullPosition
        {
            get => _hullPosition;
	        set
            {
                _hullPosition = value;
                this.RaisePropertyChanged(() => this.HullPosition);
            }
        }

        private Model.ModelType _modelType;
        public Model.ModelType ModelType
        {
            get => _modelType;
	        set
            {
                _modelType = value;
                this.RaisePropertyChanged(() => this.ModelType);
                this.RaisePropertyChanged(() => this.IsCollisionModel);
            }
        }

        public bool IsCollisionModel => this.ModelType == Model.ModelType.Collision;

	    private string _nationName;
        public string NationName
        {
            get => _nationName;
	        set
            {
                _nationName = value;
                this.RaisePropertyChanged(() => this.NationName);
            }
        }

        public Database Database => this.Tank.Tank.Database;

	    private TankViewModel _tank;
        public TankViewModel Tank
        {
            get => _tank;
	        set
            {
                ModelName = value.Name;
                NationName = value.NationKey;
                _tank = value;

                this.UpdateAvailableStyles();
                this.UpdateAvailableCamouflages();

                TankRebind(value, HullProperty);
                TankRebind(value, TurretProperty);
                TankRebind(value, GunProperty);
                TankRebind(value, ChassisProperty);
                
                this.RaisePropertyChanged(() => this.Tank);
                this.RaisePropertyChanged(() => this.TankThickestArmor);
                this.RaisePropertyChanged(() => this.TankThinnestArmor);
                this.RaisePropertyChanged(() => this.TankThickestSpacingArmor);
                this.RaisePropertyChanged(() => this.TankThinnestSpacingArmor);
            }
        }



        public double Fps
        {
            get => (double)GetValue(FpsProperty);
	        set => SetValue(FpsProperty, value);
        }

        // Using a DependencyProperty as the backing store for FPS.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty FpsProperty =
            DependencyProperty.Register("Fps", typeof(double), typeof(ModelViewModel), new PropertyMetadata(0.0));

        public int TriangleCount
        {
            get => (int)GetValue(TriangleCountProperty);
	        set => SetValue(TriangleCountProperty, value);
        }

        // Using a DependencyProperty as the backing store for TriangleCount.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TriangleCountProperty =
            DependencyProperty.Register("TriangleCount", typeof(int), typeof(ModelViewModel), new PropertyMetadata(0));


        private ShootTestResult _shootTestResult;
        public ShootTestResult ShootTestResult
        {
            get => _shootTestResult;
	        set
            {
                _shootTestResult = value;
                this.RaisePropertyChanged(() => this.ShootTestResult);
            }
        }

        private TestShellInfo _testShell;
        public TestShellInfo TestShell
        {
            get => _testShell;
	        set
            {
                _testShell = value;
                this.RaisePropertyChanged(() => this.TestShell);
            }
        }


        private bool _isMouseOverModel;
        public bool IsMouseOverModel
        {
            get => _isMouseOverModel;
	        set
            {
                _isMouseOverModel = value;
                this.RaisePropertyChanged(() => this.IsMouseOverModel);
            }
        }

        public double VehicleYaw
        {
            get => (double)GetValue(VehicleYawProperty);
	        set => SetValue(VehicleYawProperty, value);
        }

        public static readonly DependencyProperty VehicleYawProperty =
            DependencyProperty.Register("VehicleYaw", typeof(double), typeof(ModelViewModel), new PropertyMetadata(0.0));

        public double TurretYaw
        {
            get => (double)GetValue(TurretYawProperty);
	        set => SetValue(TurretYawProperty, value);
        }

        public static readonly DependencyProperty TurretYawProperty =
            DependencyProperty.Register("TurretYaw", typeof(double), typeof(ModelViewModel), new PropertyMetadata(0.0));

        public double GunPitch
        {
            get => (double)GetValue(GunPitchProperty);
	        set => SetValue(GunPitchProperty, value);
        }

        public static readonly DependencyProperty GunPitchProperty =
            DependencyProperty.Register("GunPitch", typeof(double), typeof(ModelViewModel), new PropertyMetadata(0.0));




        private List<StyleOption> _availableStyles = new List<StyleOption>();
        public List<StyleOption> AvailableStyles
        {
            get => _availableStyles;
            private set
            {
                _availableStyles = value;
                this.RaisePropertyChanged(() => this.AvailableStyles);
                this.RaisePropertyChanged(() => this.HasStyles);
            }
        }

        public bool HasStyles => _availableStyles.Count > 1;

        /// <summary>The 3D style model set used for new models (null = the tank's standard models).</summary>
        public string ModelSet { get; private set; }

        private bool _isOrthographic;

        /// <summary>Orthographic (blueprint) camera instead of perspective.</summary>
        public bool IsOrthographic
        {
            get => _isOrthographic;
            set
            {
                if (_isOrthographic == value)
                    return;
                _isOrthographic = value;
                this.RaisePropertyChanged(() => this.IsOrthographic);
            }
        }

        private StyleOption _selectedStyle;
        public StyleOption SelectedStyle
        {
            get => _selectedStyle;
            set
            {
                if (value == null || value == _selectedStyle)
                    return;
                _selectedStyle = value;
                var changed = this.ModelSet != value.ModelSet;
                this.ModelSet = value.ModelSet;
                this.RaisePropertyChanged(() => this.SelectedStyle);

                if (changed && _tank != null)
                {
                    // recreate the part models with the chosen set
                    TankRebind(_tank, HullProperty);
                    TankRebind(_tank, TurretProperty);
                    TankRebind(_tank, GunProperty);
                    TankRebind(_tank, ChassisProperty);
                }
            }
        }

        // ---- 2D camouflages ----------------------------------------------------------------------------

        // one collection for the lifetime of the view: replacing a ComboBox's ItemsSource dropped its selection
        // (the box showed empty); the "None" entry stays in it and stays selected
        private static readonly CamouflageOption NoCamouflage = new CamouflageOption { Name = "None", Item = null };
        private readonly System.Collections.ObjectModel.ObservableCollection<CamouflageOption> _availableCamouflages
            = new System.Collections.ObjectModel.ObservableCollection<CamouflageOption> { NoCamouflage };
        public System.Collections.ObjectModel.ObservableCollection<CamouflageOption> AvailableCamouflages => _availableCamouflages;

        public bool HasCamouflages => _availableCamouflages.Count > 1;

        private void SetCamouflageOptions(IEnumerable<CamouflageOption> options)
        {
            this.SelectedCamouflage = NoCamouflage;
            while (_availableCamouflages.Count > 1)
                _availableCamouflages.RemoveAt(_availableCamouflages.Count - 1);
            foreach (var option in options)
                _availableCamouflages.Add(option);
            this.RaisePropertyChanged(() => this.HasCamouflages);
            this.RaisePropertyChanged(() => this.SelectedCamouflage);
        }

        private CamouflageOption _selectedCamouflage;
        public CamouflageOption SelectedCamouflage
        {
            get => _selectedCamouflage;
            set
            {
                if (value == null || value == _selectedCamouflage)
                    return;
                _selectedCamouflage = value;
                this.RaisePropertyChanged(() => this.SelectedCamouflage);
                this.Camouflage = value.Item;
            }
        }

        private object _camouflage;
        /// <summary>The CamouflageItem drawn on the tank (null = none). Read by the hangar scene.</summary>
        public object Camouflage
        {
            get => _camouflage;
            private set
            {
                _camouflage = value;
                this.RaisePropertyChanged(() => this.Camouflage);
            }
        }

        private int _camouflageRequest;

        private void UpdateAvailableCamouflages()
        {
            this.SetCamouflageOptions(Enumerable.Empty<CamouflageOption>());

            var tank = _tank?.Tank;
            if (tank == null)
                return;

            var request = ++_camouflageRequest;
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

            // the camouflage list is read from the game files the first time; keep the UI responsive meanwhile
            System.Threading.Tasks.Task.Run(() =>
            {
                var options = new List<CamouflageOption>();
                try
                {
                    var database = tank.Database;
                    var text = database.TextData;
                    var items = database.Camouflages.GetAvailable(tank);
                    var named = items.Select(i => new CamouflageOption
                                     {
                                         Item = i,
                                         Name = CamouflageOption.MakeName(text, i),
                                     })
                                     .OrderBy(o => o.SeasonOrder)
                                     .ThenBy(o => o.Name, System.StringComparer.CurrentCultureIgnoreCase)
                                     .ToList();
                    options.AddRange(named);
                }
                catch (System.Exception)
                {
                    // camouflages are cosmetic: never let them break loading a tank
                }

                dispatcher.BeginInvoke(new System.Action(() =>
                {
                    if (request != _camouflageRequest)
                        return;
                    this.SetCamouflageOptions(options);
                }));
            });
        }

        private void UpdateAvailableStyles()
        {
            var styles = new List<StyleOption> { new StyleOption { Name = "Standard", ModelSet = null } };
            try
            {
                var tank = _tank?.Tank;
                var setNames = new SortedSet<string>();
                if (tank != null)
                {
                    var parts = new List<object> { tank.Hull };
                    parts.AddRange(tank.AvailableChassis.Values);
                    parts.AddRange(tank.AvailableTurrets.Values);
                    foreach (var part in parts.OfType<IHasModel>())
                        if (part.Model?.Sets != null)
                            foreach (var name in part.Model.Sets.Keys)
                                setNames.Add(name);
                }

                foreach (var name in setNames)
                    styles.Add(new StyleOption { Name = this.GetStyleDisplayName(name), ModelSet = name });
            }
            catch (System.Exception)
            {
                // styles are cosmetic: never let them break loading a tank
            }

            _selectedStyle = styles[0];
            this.ModelSet = null;
            this.AvailableStyles = styles;
            this.RaisePropertyChanged(() => this.SelectedStyle);
            // replacing a ComboBox's ItemsSource clears its selection; re-apply ours once it has processed the list
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                new System.Action(() => this.RaisePropertyChanged(() => this.SelectedStyle)),
                System.Windows.Threading.DispatcherPriority.Background);
        }

        private string GetStyleDisplayName(string modelSet)
        {
            try
            {
                var textData = this.Tank.Tank.Database.TextData;
                var text = textData.GetText("#vehicle_customization:special_style/" + modelSet);
                if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith("$missing") && !text.Contains("special_style/"))
                    return text;

                // the model set name doesn't always match the text key: "SnowLeopard" -> special_style/snow_leopard,
                // "WingedHussar" -> special_style/50TP_prototyp_WingedHussar
                string Normalize(string s) => s.Replace("_", string.Empty).ToLowerInvariant();
                var wanted = Normalize(modelSet);
                string bestKey = null;
                foreach (var id in textData.GetMessageIds("vehicle_customization"))
                {
                    if (!id.StartsWith("special_style/"))
                        continue;
                    var name = id.Substring("special_style/".Length);
                    if (name.Contains("/") || name.EndsWith("_desc") || name.EndsWith("_description"))
                        continue;
                    var normalized = Normalize(name);
                    if ((normalized == wanted || normalized.EndsWith(wanted)) && (bestKey == null || id.Length < bestKey.Length))
                        bestKey = id;
                }
                if (bestKey != null)
                {
                    text = textData.GetText("#vehicle_customization:" + bestKey);
                    if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith("$missing"))
                        return text;
                }
            }
            catch (System.Exception)
            {
            }
            // "KurskBattle" -> "Kursk Battle"
            return System.Text.RegularExpressions.Regex.Replace(modelSet.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ");
        }

        private void TankRebind(TankViewModelBase newTank, DependencyProperty modelProperty)
        {
            if (_tank != null)
            {
                BindingOperations.ClearBinding(this, modelProperty);
            }

            var binding = new Binding(modelProperty.Name);
            binding.Source = newTank.LoadedModules;
            binding.Converter = ValueConverter.Create(
                o => new Model(this, ((ModuleViewModel)o).Module, (ModuleViewModel)o)
                );
            BindingOperations.SetBinding(this, modelProperty, binding);
        }

        private bool _hasHoverModel;
        public bool HasHoverModel
        {
            get => _hasHoverModel;
	        set
            {
                _hasHoverModel = value;
                this.RaisePropertyChanged(() => this.HasHoverModel);
            }
        }

        private Model _hoverModel;
        public Model HoverModel
        {
            get => _hoverModel;
	        set
            {
                if (_hoverModel == value) return;

                _hoverModel = value;
                HasHoverModel = value != null;
                if (_hoverModel != null)
                {
                    ModuleViewModel = _hoverModel.ModuleViewModel;
                }

                this.RaisePropertyChanged(() => this.HoverModel);
            }
        }

        private ModuleViewModel _moduleViewModel;
        public ModuleViewModel ModuleViewModel
        {
            get => _moduleViewModel;
	        set
            {
                _moduleViewModel = value;
                this.RaisePropertyChanged(() => this.ModuleViewModel);
            }
        }

        public Model Turret
        {
            get => (Model)GetValue(TurretProperty);
	        set => SetValue(TurretProperty, value);
        }

        public static readonly DependencyProperty TurretProperty =
            DependencyProperty.Register("Turret", typeof(Model), typeof(ModelViewModel), new PropertyMetadata(null));

        public Model Gun
        {
            get => (Model)GetValue(GunProperty);
	        set => SetValue(GunProperty, value);
        }

        public static readonly DependencyProperty GunProperty =
            DependencyProperty.Register("Gun", typeof(Model), typeof(ModelViewModel), new PropertyMetadata(null));

        public Model Chassis
        {
            get => (Model)GetValue(ChassisProperty);
	        set => SetValue(ChassisProperty, value);
        }

        public static readonly DependencyProperty ChassisProperty =
            DependencyProperty.Register("Chassis", typeof(Model), typeof(ModelViewModel), new PropertyMetadata(null));

        public Model Hull
        {
            get => (Model)GetValue(HullProperty);
	        set => SetValue(HullProperty, value);
        }

        public static readonly DependencyProperty HullProperty =
            DependencyProperty.Register("Hull", typeof(Model), typeof(ModelViewModel), new PropertyMetadata(null));


        public static Model GetModel(DependencyObject obj)
        {
            return (Model)obj.GetValue(ModelProperty);
        }

        public static void SetModel(DependencyObject obj, Model value)
        {
            obj.SetValue(ModelProperty, value);
        }

        public static readonly DependencyProperty ModelProperty =
            DependencyProperty.RegisterAttached("Model", typeof(Model), typeof(ModelViewModel), new PropertyMetadata(null));

        private string _modelName;
        public string ModelName
        {
            get => _modelName;
	        set
            {
                _modelName = value;
                this.RaisePropertyChanged(() => this.ModelName);
            }
        }

        private CommandBindingCollection _commandBindings;

        public Vector3D LookDirection
        {
            get => (Vector3D)GetValue(LookDirectionProperty);
	        set => SetValue(LookDirectionProperty, value);
        }

        // Using a DependencyProperty as the backing store for LookDirection.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LookDirectionProperty =
            DependencyProperty.Register("LookDirection", typeof(Vector3D), typeof(ModelViewModel), new PropertyMetadata(new Vector3D(0,0,1)));

       
        public Transform3D TrackBallTransform
        {
            get => (Transform3D)GetValue(WorldTransformProperty);
	        set => SetValue(WorldTransformProperty, value);
        }

        // Using a DependencyProperty as the backing store for WorldTransform.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty WorldTransformProperty =
            DependencyProperty.Register("TrackBallTransform", typeof(Transform3D), typeof(ModelViewModel), new PropertyMetadata(Transform3D.Identity));

        public Point MousePosition
        {
            get => (Point)GetValue(MousePositionProperty);
	        set => SetValue(MousePositionProperty, value);
        }

        // Using a DependencyProperty as the backing store for MousePosition.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty MousePositionProperty =
            DependencyProperty.Register("MousePosition", typeof(Point), typeof(ModelViewModel), new PropertyMetadata(new Point(0.0,0.0)));



        public double Zoom
        {
            get => (double)GetValue(ZoomProperty);
	        set => SetValue(ZoomProperty, value);
        }

        // Using a DependencyProperty as the backing store for Zoom.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ZoomProperty =
            DependencyProperty.Register("Zoom", typeof(double), typeof(ModelViewModel), new PropertyMetadata(0.0));

        public double Distance
        {
            get => (double)GetValue(DistanceProperty);
	        set => SetValue(DistanceProperty, value);
        }

        public static readonly DependencyProperty DistanceProperty =
            DependencyProperty.Register("Distance", typeof(double), typeof(ModelViewModel), new PropertyMetadata(100.0));
        

        private RenderActivityLevel _renderActivityLevel;
        public RenderActivityLevel RenderActivityLevel
        {
            get => _renderActivityLevel;
	        set
            {
                _renderActivityLevel = value;
                this.RaisePropertyChanged(() => this.RenderActivityLevel);
            }
        }

        public ModelViewModel(CommandBindingCollection commandBindings)
        {
            _commandBindings = commandBindings;
            this.Fov = 75;
            this.InitializeLiveArmor();
        }
    }

    /// <summary>One entry of the hangar's camouflage picker.</summary>
    public sealed class CamouflageOption
    {
        public string Name { get; set; }

        /// <summary>The CamouflageItem, or null for "None".</summary>
        public object Item { get; set; }

        internal int SeasonOrder
        {
            get
            {
                switch ((this.Item as CamouflageItem)?.Season?.ToLowerInvariant())
                {
                    case null: return -1;
                    case "summer": return 0;
                    case "winter": return 1;
                    case "desert": return 2;
                    default: return 3;
                }
            }
        }

        internal static string MakeName(LocalizationDatabase text, CamouflageItem item)
        {
            string name = null;
            if (!string.IsNullOrEmpty(item.UserString))
            {
                var localized = text.GetText(item.UserString);
                if (!string.IsNullOrWhiteSpace(localized) && !localized.StartsWith("$missing") && !localized.StartsWith("#"))
                    name = localized.Trim();
            }
            if (name == null)
                name = System.IO.Path.GetFileNameWithoutExtension(item.Texture ?? ("#" + item.Id)).Replace('_', ' ');

            switch (item.Season?.ToLowerInvariant())
            {
                case "summer": return name + " (Summer)";
                case "winter": return name + " (Winter)";
                case "desert": return name + " (Desert)";
                default: return name;
            }
        }

        public override string ToString() => this.Name;
    }

    /// <summary>One entry of the hangar's 3D style picker.</summary>
    public sealed class StyleOption
    {
        public string Name { get; set; }
        public string ModelSet { get; set; }
        public override string ToString() => this.Name;
    }
}
