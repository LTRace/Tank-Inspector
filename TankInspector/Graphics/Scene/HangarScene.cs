using System;
using System.Collections.Generic;
using System.Linq;
using SharpDX;
using SharpDX.Direct3D9;
using Smellyriver.TankInspector.Graphics.Frameworks;
using System.ComponentModel;
using System.Windows;
using Smellyriver.TankInspector.Graphics.Smaa;
using Smellyriver.TankInspector.Modeling;
using System.Threading;
using System.Threading.Tasks;
using Smellyriver.TankInspector.Design;
using log4net;
using System.Reflection;
using System.Drawing;


namespace Smellyriver.TankInspector.Graphics.Scene
{
	internal partial class HangarScene : SceneBase<D3D9>
    {
        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

	    public static HangarScene Current { get; private set; }

	    private readonly ModelTextureManager _textureManager;

        public HangarScene()
        {
            HangarScene.Current = this;
            _textureManager = new ModelTextureManager();
            _armorColorMapDirty = true;
            _fps = new Fps();

            DependencyPropertyDescriptor textDescr = DependencyPropertyDescriptor.
                FromProperty(TurretProperty, typeof(HangarScene));

            if (textDescr != null)
            {
                textDescr.AddValueChanged(this, delegate
                {
                    UpdateTurret();
                });
            }
            textDescr = DependencyPropertyDescriptor.FromProperty(GunProperty, typeof(HangarScene));

            if (textDescr != null)
            {
                textDescr.AddValueChanged(this, delegate
                {
                    UpdateGun();
                });
            }
            textDescr = DependencyPropertyDescriptor.FromProperty(ChassisProperty, typeof(HangarScene));

            if (textDescr != null)
            {
                textDescr.AddValueChanged(this, delegate
                {
                    UpdateChassis();
                });
            }
            textDescr = DependencyPropertyDescriptor.FromProperty(HullProperty, typeof(HangarScene));
            if (textDescr != null)
            {
                textDescr.AddValueChanged(this, delegate
                {
                    UpdateHull();
                });
            }
        }

        // Each part gets a request number; a finished load is only applied if it is still the latest request
        // for that part. Before, cancelling only stopped continuations that had not started yet, so a slower,
        // older load could finish last and overwrite (or tear down) the newer tank's part.
        private readonly object _meshSwapLock = new object();
        private int _hullRequest, _chassisRequest, _gunRequest, _turretRequest;

        private void UpdateHull()
        {
            this.UpdatePart(Hull, () => ++_hullRequest, () => _hullRequest, m => { var old = _hullMesh; _hullMesh = m; return old; });
        }

        private void UpdateChassis()
        {
            this.UpdatePart(Chassis, () => ++_chassisRequest, () => _chassisRequest, m => { var old = _chassisMesh; _chassisMesh = m; return old; });
        }

        private void UpdateGun()
        {
            this.UpdatePart(Gun, () => ++_gunRequest, () => _gunRequest, m => { var old = _gunMesh; _gunMesh = m; return old; });
        }

        private void UpdateTurret()
        {
            this.UpdatePart(Turret, () => ++_turretRequest, () => _turretRequest, m => { var old = _turretMesh; _turretMesh = m; return old; });
        }

        private void UpdatePart(Model model, Func<int> nextRequest, Func<int> currentRequest, Func<TankMesh, TankMesh> swap)
        {
            if (model == null)
                return;

            int request;
            lock (_meshSwapLock)
                request = nextRequest();

            model.LoadingTask.ContinueWith(_ =>
            {
                lock (_meshSwapLock)
                {
                    if (request != currentRequest())
                        return;     // a newer tank/module was selected meanwhile
                }

                TankMesh mesh;
                try
                {
                    mesh = TankMesh.FromModel(model, Renderer.Device, _textureManager);
                }
                catch (Exception ex)
                {
                    Log.Info("failed to build tank mesh", ex);
                    return;
                }

                TankMesh old;
                lock (_meshSwapLock)
                {
                    if (request != currentRequest())
                    {
                        Disposer.RemoveAndDispose(ref mesh);
                        return;
                    }
                    old = swap(mesh);
                }

                if (old != null)
                {
                    ClearTracerFrom(old);
                    Disposer.RemoveAndDispose(ref old);
                }
            }, TaskScheduler.Default);
        }

        private void ClearTracerFrom(TankMesh mesh)
        {
            Monitor.Enter(_projectileTracer);
            try
            {
                _projectileTracer.RemoveAll(t => t.Hit(mesh));
            }
            finally
            {
                Monitor.Exit(_projectileTracer);
            }
        }

        public Model Turret
        {
            get => (Model)GetValue(TurretProperty);
	        set => SetValue(TurretProperty, value);
        }

        public static readonly DependencyProperty TurretProperty =
            DependencyProperty.Register("Turret", typeof(Model), typeof(HangarScene), new PropertyMetadata(null));

        public Model Gun
        {
            get => (Model)GetValue(GunProperty);
	        set => SetValue(GunProperty, value);
        }

        public static readonly DependencyProperty GunProperty =
            DependencyProperty.Register("Gun", typeof(Model), typeof(HangarScene), new PropertyMetadata(null));

        public Model Chassis
        {
            get => (Model)GetValue(ChassisProperty);
	        set => SetValue(ChassisProperty, value);
        }

        public static readonly DependencyProperty ChassisProperty =
            DependencyProperty.Register("Chassis", typeof(Model), typeof(HangarScene), new PropertyMetadata(null));

        /// <summary>The 2D camouflage (CamouflageItem) to paint on hull, turret and gun; null for none.</summary>
        public object Camouflage
        {
            get => GetValue(CamouflageProperty);
            set => SetValue(CamouflageProperty, value);
        }

        public static readonly DependencyProperty CamouflageProperty =
            DependencyProperty.Register("Camouflage", typeof(object), typeof(HangarScene), new PropertyMetadata(null));

        /// <summary>Live armor view: the shell (LiveArmorShell) to test every plate against; null shows plain thickness.</summary>
        public object LiveArmorShell
        {
            get => GetValue(LiveArmorShellProperty);
            set => SetValue(LiveArmorShellProperty, value);
        }

        public static readonly DependencyProperty LiveArmorShellProperty =
            DependencyProperty.Register("LiveArmorShell", typeof(object), typeof(HangarScene), new PropertyMetadata(null));

        public double LiveArmorDistance
        {
            get => (double)GetValue(LiveArmorDistanceProperty);
            set => SetValue(LiveArmorDistanceProperty, value);
        }

        public static readonly DependencyProperty LiveArmorDistanceProperty =
            DependencyProperty.Register("LiveArmorDistance", typeof(double), typeof(HangarScene), new PropertyMetadata(100.0));

        private void ApplyLiveArmorParameters()
        {
            var shell = this.LiveArmorShell as global::Smellyriver.TankInspector.Graphics.Scene.LiveArmorShell;
            _lightingTankEffect.SetValue("liveArmor", shell != null);
            if (shell == null)
                return;

            _lightingTankEffect.SetValue("livePenetration", (float)shell.PenetrationAt(this.LiveArmorDistance));
            _lightingTankEffect.SetValue("liveCaliber", (float)shell.Caliber);
            _lightingTankEffect.SetValue("liveNormalization", (float)shell.Type.BasicNormalization());
            _lightingTankEffect.SetValue("liveNormalizes", shell.Type.HasNormalizationEffect());
            _lightingTankEffect.SetValue("liveRicochetAngle", (float)Math.Min(shell.Type.RicochetAngle(), 90.0));
            _lightingTankEffect.SetValue("livePenRandom", 0.25f);
        }

        private readonly Dictionary<string, ModelTexture> _camouflageTextures = new Dictionary<string, ModelTexture>();

        private ModelTexture GetCamouflageTexture(Model part, string path)
        {
            if (_camouflageTextures.TryGetValue(path, out var texture))
                return texture;
            try
            {
                texture = _textureManager.LoadTexture(part.Database.PackageDatabase, path, Renderer.Device);
            }
            catch (Exception ex)
            {
                Log.Info($"camouflage texture {path} could not be loaded: {ex.Message}");
                texture = null;
            }
            _camouflageTextures[path] = texture;   // also remember failures, so they aren't retried every frame
            return texture;
        }

        private static float SrgbToLinear(byte value) => (float)Math.Pow(value / 255.0, 2.2);

        /// <summary>Sets the camouflage shader values for one part (HULL, TURRET or GUN); the chassis never gets one.</summary>
        private void ApplyCamouflage(Effect effect, Model part, string partKey)
        {
            var use = false;
            try
            {
                var item = this.Camouflage as CamouflageItem;
                var module = part?.ModelObject as Smellyriver.TankInspector.Modeling.Module;
                if (item != null && module?.Camouflage != null && partKey != null && ModelType == Model.ModelType.Undamaged
                    && item.Palettes.Count > 0)
                {
                    var tiling = item.GetTiling(part.TankObject as Smellyriver.TankInspector.Modeling.Tank, module.Camouflage);
                    var texture = tiling == null ? null : this.GetCamouflageTexture(part, item.Texture);
                    if (texture?.Texture != null)
                    {
                        Renderer.Device.SetTexture(5, texture.Texture);
                        effect.SetValue("camoTiling", new Vector4((float)tiling[0], (float)tiling[1], (float)tiling[2], (float)tiling[3]));
                        item.Rotation.TryGetValue(partKey, out var rotation);
                        effect.SetValue("camoRotation", (float)rotation);

                        var palette = item.Palettes[0];
                        for (var i = 0; i < 4; ++i)
                        {
                            var c = palette[i];
                            effect.SetValue("camoColor" + i, new Vector4(SrgbToLinear(c[0]), SrgbToLinear(c[1]), SrgbToLinear(c[2]), c[3] / 255.0f));
                        }
                        use = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Info("camouflage not applied: " + ex.Message);
                use = false;
            }
            effect.SetValue("useCamouflage", use);
        }

        public Model Hull
        {
            get => (Model)GetValue(HullProperty);
	        set => SetValue(HullProperty, value);
        }

        public static readonly DependencyProperty HullProperty =
            DependencyProperty.Register("Hull", typeof(Model), typeof(HangarScene), new PropertyMetadata(null));

        public Matrix TrackBallTransform
        {
            get => (Matrix)GetValue(TrackBallTransformProperty);
	        set => SetValue(TrackBallTransformProperty, value);
        }

        // Using a DependencyProperty as the backing store for WorldTransform.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TrackBallTransformProperty =
            DependencyProperty.Register("TrackBallTransform", typeof(Matrix), typeof(HangarScene), new PropertyMetadata(Matrix.Identity));

        public Vector3 HullPosition
        {
            get => (Vector3)GetValue(HullPositionProperty);
	        set => SetValue(HullPositionProperty, value);
        }

        public static readonly DependencyProperty HullPositionProperty =
            DependencyProperty.Register("HullPosition", typeof(Vector3), typeof(HangarScene), new PropertyMetadata(Vector3.Zero));

        public Vector3 TurretPosition
        {
            get => (Vector3)GetValue(TurretPositionProperty);
	        set => SetValue(TurretPositionProperty, value);
        }

        public static readonly DependencyProperty TurretPositionProperty =
            DependencyProperty.Register("TurretPosition", typeof(Vector3), typeof(HangarScene), new PropertyMetadata(Vector3.Zero));

        public Vector3 GunPosition
        {
            get => (Vector3)GetValue(GunPositionProperty);
	        set => SetValue(GunPositionProperty, value);
        }

        public static readonly DependencyProperty GunPositionProperty =
            DependencyProperty.Register("GunPosition", typeof(Vector3), typeof(HangarScene), new PropertyMetadata(Vector3.Zero));


        public System.Windows.Media.GradientStopCollection RegularArmorSpectrumStops
        {
            get => (System.Windows.Media.GradientStopCollection)GetValue(RegularArmorSpectrumStopsProperty);
	        set => SetValue(RegularArmorSpectrumStopsProperty, value);
        }

        public static readonly DependencyProperty RegularArmorSpectrumStopsProperty =
            DependencyProperty.Register("RegularArmorSpectrumStops", typeof(System.Windows.Media.GradientStopCollection), typeof(HangarScene), new PropertyMetadata(null, (o, e) => { ((HangarScene)o).InvalidateArmorColorMap(); }));

        public System.Windows.Media.GradientStopCollection SpacingArmorSpectrumStops
        {
            get => (System.Windows.Media.GradientStopCollection)GetValue(SpacingArmorSpectrumStopsProperty);
	        set => SetValue(SpacingArmorSpectrumStopsProperty, value);
        }

        public static readonly DependencyProperty SpacingArmorSpectrumStopsProperty =
            DependencyProperty.Register("SpacingArmorSpectrumStops", typeof(System.Windows.Media.GradientStopCollection), typeof(HangarScene), new PropertyMetadata(null, (o, e) => { ((HangarScene)o).InvalidateArmorColorMap(); }));


        public double RegularArmorValueSelectionBegin
        {
            get => (double)GetValue(RegularArmorValueSelectionBeginProperty);
	        set => SetValue(RegularArmorValueSelectionBeginProperty, value);
        }

        public static readonly DependencyProperty RegularArmorValueSelectionBeginProperty =
            DependencyProperty.Register("RegularArmorValueSelectionBegin", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));


        public double RegularArmorValueSelectionEnd
        {
            get => (double)GetValue(RegularArmorValueSelectionEndProperty);
	        set => SetValue(RegularArmorValueSelectionEndProperty, value);
        }

        public static readonly DependencyProperty RegularArmorValueSelectionEndProperty =
            DependencyProperty.Register("RegularArmorValueSelectionEnd", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double SpacingArmorValueSelectionBegin
        {
            get => (double)GetValue(SpacingArmorValueSelectionBeginProperty);
	        set => SetValue(SpacingArmorValueSelectionBeginProperty, value);
        }

        public static readonly DependencyProperty SpacingArmorValueSelectionBeginProperty =
            DependencyProperty.Register("SpacingArmorValueSelectionBegin", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double SpacingArmorValueSelectionEnd
        {
            get => (double)GetValue(SpacingArmorValueSelectionEndProperty);
	        set => SetValue(SpacingArmorValueSelectionEndProperty, value);
        }

        public static readonly DependencyProperty SpacingArmorValueSelectionEndProperty =
            DependencyProperty.Register("SpacingArmorValueSelectionEnd", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double TankThickestArmor
        {
            get => (double)GetValue(TankThickestArmorProperty);
	        set => SetValue(TankThickestArmorProperty, value);
        }

        public static readonly DependencyProperty TankThickestArmorProperty =
            DependencyProperty.Register("TankThickestArmor", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double TankThinnestArmor
        {
            get => (double)GetValue(TankThinnestArmorProperty);
	        set => SetValue(TankThinnestArmorProperty, value);
        }

        public static readonly DependencyProperty TankThinnestArmorProperty =
            DependencyProperty.Register("TankThinnestArmor", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));



        public double TankThickestSpacingArmor
        {
            get => (double)GetValue(TankThickestSpacingArmorProperty);
	        set => SetValue(TankThickestSpacingArmorProperty, value);
        }

        public static readonly DependencyProperty TankThickestSpacingArmorProperty =
            DependencyProperty.Register("TankThickestSpacingArmor", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double TankThinnestSpacingArmor
        {
            get => (double)GetValue(TankThinnestSpacingArmorProperty);
	        set => SetValue(TankThinnestSpacingArmorProperty, value);
        }

        public static readonly DependencyProperty TankThinnestSpacingArmorProperty =
            DependencyProperty.Register("TankThinnestSpacingArmor", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public Model.ModelType ModelType
        {
            get => (Model.ModelType)GetValue(ModelTypeProperty);
	        set => SetValue(ModelTypeProperty, value);
        }

        public static readonly DependencyProperty ModelTypeProperty =
            DependencyProperty.Register("ModelType", typeof(Model.ModelType), typeof(HangarScene), new PropertyMetadata(Model.ModelType.Undamaged));

        public bool HasRegularArmorHintValue
        {
            get => (bool)GetValue(HasRegularArmorHintValueProperty);
	        set => SetValue(HasRegularArmorHintValueProperty, value);
        }

        public static readonly DependencyProperty HasRegularArmorHintValueProperty =
            DependencyProperty.Register("HasRegularArmorHintValue", typeof(bool), typeof(HangarScene), new PropertyMetadata(false));

        public bool HasSpacingArmorHintValue
        {
            get => (bool)GetValue(HasSpacingArmorHintValueProperty);
	        set => SetValue(HasSpacingArmorHintValueProperty, value);
        }


        public static readonly DependencyProperty HasSpacingArmorHintValueProperty =
            DependencyProperty.Register("HasSpacingArmorHintValue", typeof(bool), typeof(HangarScene), new PropertyMetadata(false));

        public double RegularArmorHintValue
        {
            get => (double)GetValue(RegularArmorHintValueProperty);
	        set => SetValue(RegularArmorHintValueProperty, value);
        }

        public static readonly DependencyProperty RegularArmorHintValueProperty =
            DependencyProperty.Register("RegularArmorHintValue", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

        public double SpacingArmorHintValue
        {
            get => (double)GetValue(SpacingArmorHintValueProperty);
	        set => SetValue(SpacingArmorHintValueProperty, value);
        }

        // Using a DependencyProperty as the backing store for SpacingArmorHintValue.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SpacingArmorHintValueProperty =
            DependencyProperty.Register("SpacingArmorHintValue", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));




        public bool IsHitTestEnabled
        {
            get => (bool)GetValue(IsHitTestEnabledProperty);
	        set => SetValue(IsHitTestEnabledProperty, value);
        }

        public static readonly DependencyProperty IsHitTestEnabledProperty =
            DependencyProperty.Register("IsHitTestEnabled", typeof(bool), typeof(HangarScene), new PropertyMetadata(true));

        public System.Windows.Point MousePoition
        {
            get => (System.Windows.Point)GetValue(MousePoitionProperty);
	        set => SetValue(MousePoitionProperty, value);
        }

        // Using a DependencyProperty as the backing store for MousePoition.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty MousePoitionProperty =
            DependencyProperty.Register("MousePoition", typeof(System.Windows.Point), typeof(HangarScene), new PropertyMetadata(new System.Windows.Point(),
                (d, e) => ((HangarScene)d).OnMousePoitionChanged((System.Windows.Point)e.OldValue, (System.Windows.Point)e.NewValue)));

        private void OnMousePoitionChanged(System.Windows.Point oldPoint,System.Windows.Point newPoint)
        {
            if (this.IsHitTestEnabled)
            {
                var x = (float)MousePoition.X;
                var y = (float)MousePoition.Y;

                var ray = GetPickRay(x, y);
                var invWorldTrans = Matrix.Invert(TrackBallTransform);
                ray.Position = invWorldTrans.TransformCoord(ray.Position);
                ray.Direction = invWorldTrans.TransformNormal(ray.Direction);
                ray.Direction.Normalize();

                if (!TryPickTracer(ray))
                    TryHitTestCollisionModel(ray);
            }
        }


        public int TriangleCount
        {
            get => (int)GetValue(TriangleCountProperty);
	        set => SetValue(TriangleCountProperty, value);
        }

        // Using a DependencyProperty as the backing store for TriangleCount.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TriangleCountProperty =
            DependencyProperty.Register("TriangleCount", typeof(int), typeof(HangarScene), new PropertyMetadata(0));

        public ShootTestResult ShootTestResult
        {
            get => (ShootTestResult)GetValue(ShootTestResultProperty);
	        set => SetValue(ShootTestResultProperty, value);
        }

        public static readonly DependencyProperty ShootTestResultProperty =
            DependencyProperty.Register("ShootTestResult", typeof(ShootTestResult), typeof(HangarScene), new PropertyMetadata(null));



        public TestShellInfo TestShell
        {
            get => (TestShellInfo)GetValue(TestShellProperty);
	        set => SetValue(TestShellProperty, value);
        }

        // Using a DependencyProperty as the backing store for TestShell.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TestShellProperty =
            DependencyProperty.Register("TestShell", typeof(TestShellInfo), typeof(HangarScene), new PropertyMetadata(new TestShellInfo(ShellType.AP, 0.0),
                (d, e) => ((HangarScene)d).OnTestShellChanged((TestShellInfo)e.OldValue, (TestShellInfo)e.NewValue)));

        private void OnTestShellChanged(TestShellInfo oldValue, TestShellInfo newValue)
        {

            Monitor.Enter(_projectileTracer);
            try
            {
                foreach (var tracer in _projectileTracer)
                {
                    tracer.Refresh(newValue);
                }
            }
            finally
            {
                Monitor.Exit(_projectileTracer);
            }

        }

        public bool IsMouseOverModel
        {
            get => (bool)GetValue(IsMouseOverModelProperty);
	        set => SetValue(IsMouseOverModelProperty, value);
        }

        public static readonly DependencyProperty IsMouseOverModelProperty =
            DependencyProperty.Register("IsMouseOverModel", typeof(bool), typeof(HangarScene), new PropertyMetadata(false));

        public double Fps
        {
            get => (double)GetValue(FpsProperty);
	        set => SetValue(FpsProperty, value);
        }

        public static readonly DependencyProperty FpsProperty =
            DependencyProperty.Register("Fps", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));



        public double TurretYaw
        {
            get => (double)GetValue(TurretYawProperty);
	        set => SetValue(TurretYawProperty, value);
        }

        // Using a DependencyProperty as the backing store for TurretYaw.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TurretYawProperty =
            DependencyProperty.Register("TurretYaw", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));



        public double GunPitch
        {
            get => (double)GetValue(GunPitchProperty);
	        set => SetValue(GunPitchProperty, value);
        }

        // Using a DependencyProperty as the backing store for GunPitch.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty GunPitchProperty =
            DependencyProperty.Register("GunPitch", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0));

       


        public CameraMode CameraMode
        {
            get => (CameraMode)GetValue(CameraModeProperty);
	        set => SetValue(CameraModeProperty, value);
        }

        // Using a DependencyProperty as the backing store for CameraMode.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CameraModeProperty =
            DependencyProperty.Register("CameraMode", typeof(CameraMode), typeof(HangarScene), new PropertyMetadata(CameraMode.TrackBall,
                (d, e) => ((HangarScene)d).OnCameraModeChanged((CameraMode)e.OldValue, (CameraMode)e.NewValue)));



        public double ShotDistance
        {
            get => (double)GetValue(ShotDistanceProperty);
	        set => SetValue(ShotDistanceProperty, value);
        }

        // Using a DependencyProperty as the backing store for ShotDistance.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ShotDistanceProperty =
            DependencyProperty.Register("ShotDistance", typeof(double), typeof(HangarScene), new PropertyMetadata(100.0,
                (d, e) => ((HangarScene)d).OnShotDistanceChanged((double)e.OldValue, (double)e.NewValue)));

        private void OnShotDistanceChanged(double oldValue, double newValue)
        {
            _shotPosition.Z = (float)-newValue;
            UpdateView();
        }

        public double Zoom
        {
            get => (double)GetValue(ZoomProperty);
	        set => SetValue(ZoomProperty, value);
        }

        // Using a DependencyProperty as the backing store for ZoomTransform.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ZoomProperty =
            DependencyProperty.Register("Zoom", typeof(double), typeof(HangarScene), new PropertyMetadata(0.0,
                (d, e) => ((HangarScene)d).OnZoomTransformChanged((double)e.OldValue, (double)e.NewValue)));

        private void OnZoomTransformChanged(double oldZoom, double newZoom)
        {
            UpdateView();
        }

        private void UpdateView()
        {
            _view = Matrix.LookAtLH(this.CameraPosition, _targetPosition, Vector3.UnitY);
            _invView = Matrix.Invert(_view);
            if (_width > 0 && _height > 0)
                _proj = this.CreateProjection(_width, _height);
            _viewProj = Matrix.Multiply(_view, _proj);
        }

        // sniper view: the camera stays put and Zoom is the scope magnification (narrower field of view)
        private const float SniperCameraDistance = 14.0f;

        /// <summary>Orthographic camera (O / Numpad 5): no perspective, everything at one scale like a blueprint.</summary>
        public bool IsOrthographic
        {
            get => (bool)GetValue(IsOrthographicProperty);
            set => SetValue(IsOrthographicProperty, value);
        }

        public static readonly DependencyProperty IsOrthographicProperty =
            DependencyProperty.Register("IsOrthographic", typeof(bool), typeof(HangarScene), new PropertyMetadata(false,
                (d, e) => ((HangarScene)d).UpdateView()));

        private bool UsesOrthographic => this.IsOrthographic && this.CameraMode != CameraMode.Sniper;

        private Matrix CreateProjection(int width, int height)
        {
            var fov = (float)Math.PI / 4.0f;
            var near = 0.1f;

            var zoom = Math.Max(this.Zoom, 0.01);
            if (this.UsesOrthographic)
            {
                // same framing as the perspective view at the orbit point, so switching doesn't jump
                var viewHeight = (float)(2.0 * (14.0 / zoom) * Math.Tan(fov / 2.0));
                // the near plane sits behind the camera: zooming far in never cuts into the tank
                return Matrix.OrthoLH(viewHeight * width / height, viewHeight, -300.0f, 400.0f);
            }
            if (this.CameraMode == CameraMode.Sniper)
            {
                fov = (float)(2.0 * Math.Atan(Math.Tan(Math.PI / 8.0) / zoom));
            }
            else
            {
                // let the camera get really close without the near plane cutting into the tank
                var distance = 14.0 / zoom;
                near = (float)Math.Max(0.002, Math.Min(0.1, distance * 0.02));
            }

            return Matrix.PerspectiveFovLH(fov, (float)width / (float)height, near, 707.0f);
        }

        public Vector3 LookDirection
        {
            get => (Vector3)GetValue(LookDirectionProperty);
	        set => SetValue(LookDirectionProperty, value);
        }

        // Using a DependencyProperty as the backing store for LookDirection.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LookDirectionProperty =
            DependencyProperty.Register("LookDirection", typeof(Vector3), typeof(HangarScene), new PropertyMetadata(Vector3.ForwardLH,
                (d, e) => ((HangarScene)d).OnLookDirectionChanged((Vector3)e.OldValue, (Vector3)e.NewValue)));

        private void OnLookDirectionChanged(Vector3 oldDirection, Vector3 newDirection)
        {
            var shot = Matrix.LookAtLH(_shotPosition, _targetPosition, Vector3.UnitY);
            var invShot = Matrix.Invert(shot);
            var newTarget  = shot.TransformCoord(_targetPosition);
            newTarget.X += newDirection.X;
            newTarget.Y -= newDirection.Y;
            newTarget = invShot.TransformCoord(newTarget);

            var targetDir = newTarget - _shotPosition;
            targetDir.Normalize();
            newTarget = _shotPosition + targetDir * (_targetPosition - _shotPosition).Length();

            //to do new target in tank~
            _targetPosition = newTarget;
            UpdateView();
        }

        private void OnCameraModeChanged(CameraMode oldMode,CameraMode newMode)
        {
            const float animationSpeed = 25.0f;
            this.UpdateView();
            if(newMode == CameraMode.TrackBall)
            {
                if (_targetPosition != Vector3.Zero)
                {
                    _animationDirection = Vector3.Normalize(_targetPosition) * animationSpeed;
                    _remainingTime = _targetPosition.Length() / animationSpeed;
                }
            }       
        }

	    private const double MaxHighlightDelta = 0.35;
	    private const double MaxLowlightDelta = 0.25;

        private double _highLightValue;


        private Matrix _proj;
        private Matrix _view;
        private Matrix _invView;
        private Matrix _viewProj;
        private Matrix _turretTrans;
        private Matrix _gunTrans;
        private Matrix _hullTrans;
        private Matrix _chassisTrans;

        private TankMesh _hullMesh;
        private TankMesh _turretMesh;
        private TankMesh _gunMesh;
        private TankMesh _chassisMesh;

        private Surface _positionSurface;
        private Surface _normalSurface;
        private Surface _colorSurface;
        private Surface _finalColorSurface;
        private Surface _depthStencil;

        private Texture _normalMap;
        private Texture _positionMap;
        private Texture _colorMap;
        private Texture _finalColorMap;
        private Texture _randomMap;
        private Texture _armorColorMap;
        private bool _armorColorMapDirty;
       
        private QuadRender _quadRender;

        private Effect _clearGBufferEffect;
        private Effect _renderGBufferEffect;
        private Effect _showGBufferEffect;
        private Effect _lightingTankEffect;
        private Effect _buildArmorColorEffect;

        // _renderGBufferEffect/_lightingTankEffect point at one of these pairs, chosen each frame
        private Effect _renderGBufferEffectPbr;
        private Effect _lightingTankEffectPbr;
        private Effect _renderGBufferEffectClassic;
        private Effect _lightingTankEffectClassic;

        /// <summary>
        /// Picks the PBR shaders when enabled and they compiled, otherwise the classic (original) ones, and passes
        /// the per-frame lighting inputs.
        /// </summary>
        private void SelectLightingEffects()
        {
            var usePbr = ApplicationSettings.Default.PbrLightingEnabled
                         && _renderGBufferEffectPbr != null && _lightingTankEffectPbr != null;
            _renderGBufferEffect = usePbr ? _renderGBufferEffectPbr : _renderGBufferEffectClassic;
            _lightingTankEffect = usePbr ? _lightingTankEffectPbr : _lightingTankEffectClassic;
            // the classic shader assumed a fixed camera; specular and reflections need the real one
            _lightingTankEffect.SetValue("cameraPosition", this.CameraPosition);
        }

        private SMAA _smaa;
        private int _width;
        private int _height;
        private readonly Fps _fps;

        private CollisionModelHitTestResult _lastHitTestResult;

        private readonly List<ProjectileTracer> _projectileTracer = new List<ProjectileTracer>();

        private Vector3 _targetPosition = Vector3.Zero;
        private Vector3 _animationDirection = Vector3.Zero;
        private double _remainingTime = 0;

        private Vector3 _shotPosition = new Vector3(0, 0, -100);
        

        private Vector3 CameraPosition 
        {
            get 
            {
                var dir = _shotPosition-_targetPosition;
                dir.Normalize();
                if (this.CameraMode == CameraMode.Sniper)
                    return _targetPosition + dir * SniperCameraDistance;
                return _targetPosition + dir*14.0f / (float)Math.Max(Zoom, 0.01);
            }  
        }


        private void UpdateTargetPositionAnimation(double deltaTime)
        {
            if (_remainingTime > 0)
            {
                _targetPosition -= _animationDirection * (float)deltaTime;
                _remainingTime -= deltaTime;

                if (_remainingTime < 0)
                {
                    _targetPosition = Vector3.Zero;
                }

                UpdateView();
            }
        }

        private void SetViewProj(int width,int height)
        {
            _view = Matrix.LookAtLH(this.CameraPosition, _targetPosition, Vector3.UnitY);
            _invView = Matrix.Invert(_view);
            _proj = this.CreateProjection(width, height);
            _viewProj = Matrix.Multiply(_view, _proj);
        }

	    private void OnRenderResetted(object sender, DrawEventArgs e)
        {
            int w = (int)Math.Ceiling(e.RenderSize.Width);
            int h = (int)Math.Ceiling(e.RenderSize.Height);
            ResetScene(w, h);
        }

        private void ResetScene(int width, int height)
        {
            Log.InfoFormat("hangar scene reset to ({0},{1}) ", width, height);

            var device = Renderer.Device;
            _width = width;
            _height = height;
            SetViewProj(width, height);

            Disposer.RemoveAndDispose(ref _depthStencil);       
            Disposer.RemoveAndDispose(ref _quadRender);
            Disposer.RemoveAndDispose(ref _finalColorSurface);
            Disposer.RemoveAndDispose(ref _colorSurface);
            Disposer.RemoveAndDispose(ref _positionSurface);
            Disposer.RemoveAndDispose(ref _normalSurface);
            Disposer.RemoveAndDispose(ref _finalColorMap);
            Disposer.RemoveAndDispose(ref _colorMap);
            Disposer.RemoveAndDispose(ref _positionMap);
            Disposer.RemoveAndDispose(ref _normalMap);

            _normalMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            _positionMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            _colorMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            _finalColorMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A8R8G8B8, Pool.Default);
            _normalSurface = _normalMap.GetSurfaceLevel(0);
            _positionSurface = _positionMap.GetSurfaceLevel(0);
            _colorSurface = _colorMap.GetSurfaceLevel(0);
            _finalColorSurface = _finalColorMap.GetSurfaceLevel(0);
            _quadRender = new QuadRender(device, width, height);

            _smaa.Reset(width, height, _quadRender);

            this.ResetHud(width, height);

            _depthStencil = Surface.CreateDepthStencil(device, width, height, Format.D24S8, MultisampleType.None, 0, true);

            device.DepthStencilSurface = _depthStencil;
        }

        public void HdShot(int width, int height, string filename)
        {
            var pixels = this.RenderShot(width, height);
            SaveBgraPng(pixels, width, height, filename);
        }

        /// <summary>Renders the current camera view off-screen; returns BGRA pixels (top row first), transparent background.</summary>
        public byte[] RenderShot(int width, int height)
            => this.RenderShot(width, height, _view, this.CreateProjection(width, height), this.TrackBallTransform, this.CameraPosition);

        /// <summary>
        /// Renders an orthographic view of the tank, as it sits in the tank's own axes (front = +Z), for the armour export.
        /// <paramref name="direction"/> points from the tank towards the camera.
        /// </summary>
        public byte[] RenderOrthographicShot(int width, int height, Vector3 direction, Vector3 up, float viewWidth, Vector3 center)
        {
            direction.Normalize();
            var eye = center + direction * 50.0f;
            var view = Matrix.LookAtLH(eye, center, up);
            var proj = Matrix.OrthoLH(viewWidth, viewWidth * height / width, 0.1f, 120.0f);
            return this.RenderShot(width, height, view, proj, Matrix.Identity, eye);
        }

        internal static void SaveBgraPng(byte[] pixels, int width, int height, string filename)
        {
            using (var output = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                var data = output.LockBits(new System.Drawing.Rectangle(0, 0, width, height), System.Drawing.Imaging.ImageLockMode.WriteOnly,
                                           System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                for (var y = 0; y < height; ++y)
                    System.Runtime.InteropServices.Marshal.Copy(pixels, y * width * 4, data.Scan0 + y * data.Stride, width * 4);
                output.UnlockBits(data);
                output.Save(filename, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private byte[] RenderShot(int width, int height, Matrix view, Matrix proj, Matrix trackBall, Vector3 cameraPosition)
        {
            Log.InfoFormat("hangar scene shot to picture ({0},{1}) ", width, height);

            var device = Renderer.Device;
            this.SelectLightingEffects();
            _lightingTankEffect.SetValue("cameraPosition", cameraPosition);

            if (ModelType == Model.ModelType.Collision && (_armorColorMapDirty || _armorColorMap == null))
            {
                var previousTarget = device.GetRenderTarget(0);
                this.UpdateArmorColorMap();
                device.SetRenderTarget(0, previousTarget);
                previousTarget.Dispose();
            }

            var viewProj = Matrix.Multiply(view, proj);

            var normalMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            var positionMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            var colorMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A16B16G16R16F, Pool.Default);
            var finalColorMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A8R8G8B8, Pool.Default);
            var dstMap = new Texture(device, width, height, 1, Usage.RenderTarget, Format.A8R8G8B8, Pool.Default);
            var normalSurface = normalMap.GetSurfaceLevel(0);
            var positionSurface = positionMap.GetSurfaceLevel(0);
            var colorSurface = colorMap.GetSurfaceLevel(0);
            var finalColorSurface = finalColorMap.GetSurfaceLevel(0);
            var dstSurface = dstMap.GetSurfaceLevel(0);
            var quadRender = new QuadRender(device, width, height);    

            var depthStencil = Surface.CreateDepthStencil(device,width,height,Format.D24S8,MultisampleType.None,0,true);
            device.DepthStencilSurface = depthStencil;

            var smaa = new SMAA(device, 1, 1, SMAA.Preset.PresetUltra);

            smaa.Reset(width, height, quadRender);

            device.BeginScene();

            var backupSurface = device.GetRenderTarget(0);
            this.RenderShadowMap(trackBall);

            device.SetRenderTarget(0, colorSurface);
            device.SetRenderTarget(1, normalSurface);
            device.SetRenderTarget(2, positionSurface);

            device.Clear(ClearFlags.Target | ClearFlags.ZBuffer | ClearFlags.Stencil, new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);

            _clearGBufferEffect.Technique = _clearGBufferEffect.GetTechnique(0);
            _clearGBufferEffect.Begin();
            _clearGBufferEffect.BeginPass(0);

            quadRender.Render(Renderer.Device);

            _clearGBufferEffect.EndPass();
            _clearGBufferEffect.End();

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetRenderState(RenderState.CullMode, Cull.None);
            }

            int triangleCount = 0;

            _renderGBufferEffect.Technique = _renderGBufferEffect.GetTechnique(0);
            _renderGBufferEffect.SetValue("viewProj", viewProj);
            _renderGBufferEffect.SetValue("world", trackBall);
            _renderGBufferEffect.SetValue("maxAnisotropy", 16);

            if (ModelType == Model.ModelType.Collision)
            {
                _renderGBufferEffect.SetValue("useArmor", true);
            }
            else
            {
                _renderGBufferEffect.SetValue("useArmor", false);
            }

            _turretTrans = Matrix.Identity * Matrix.RotationY((float)DxUtils.ConvertDegreesToRadians(-TurretYaw));
            _renderGBufferEffect.SetValue("world", _turretTrans * trackBall);

            this.ApplyCamouflage(_renderGBufferEffect, Turret, "TURRET");
            if (_turretMesh != null)
                _turretMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _gunTrans = Matrix.RotationX((float)DxUtils.ConvertDegreesToRadians(-GunPitch)) * Matrix.Translation(GunPosition) * _turretTrans;
            _renderGBufferEffect.SetValue("world", _gunTrans * trackBall);

            this.ApplyCamouflage(_renderGBufferEffect, Gun, "GUN");
            if (_gunMesh != null)
                _gunMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _hullTrans = Matrix.Translation(-TurretPosition);
            _renderGBufferEffect.SetValue("world", _hullTrans * trackBall);

            this.ApplyCamouflage(_renderGBufferEffect, Hull, "HULL");
            if (_hullMesh != null)
                _hullMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _chassisTrans = _hullTrans * Matrix.Translation(-HullPosition);
            _renderGBufferEffect.SetValue("world", _chassisTrans * trackBall);

            this.ApplyCamouflage(_renderGBufferEffect, Chassis, null);
            if (_chassisMesh != null)
                _chassisMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetRenderState(RenderState.CullMode, Cull.Counterclockwise);
            }

            device.SetRenderTarget(0, finalColorSurface);      
            device.SetRenderTarget(1, null);
            device.SetRenderTarget(2, null);

            device.Clear(ClearFlags.Target | ClearFlags.ZBuffer , new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);

            device.SetTexture(0, colorMap);
            device.SetTexture(1, normalMap);
            device.SetTexture(2, positionMap);
            device.SetTexture(3, _randomMap);

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetTexture(4, _armorColorMap);

                _lightingTankEffect.SetValue("tankThickestArmor", (float)TankThickestArmor + 0.125f);
                _lightingTankEffect.SetValue("tankThinnestArmor", (float)TankThinnestArmor - 0.125f);
                _lightingTankEffect.SetValue("tankThickestSpacingArmor", (float)TankThickestSpacingArmor + 0.125f);
                _lightingTankEffect.SetValue("tankThinnestSpacingArmor", (float)TankThinnestSpacingArmor - 0.125f);

                var regularArmorValueSelectionMax = (float)Math.Max(RegularArmorValueSelectionBegin, RegularArmorValueSelectionEnd);
                var regularArmorValueSelectionMin = (float)Math.Min(RegularArmorValueSelectionBegin, RegularArmorValueSelectionEnd);

                _lightingTankEffect.SetValue("regularArmorValueSelectionMax", regularArmorValueSelectionMax + 0.4f);
                _lightingTankEffect.SetValue("regularArmorValueSelectionMin", regularArmorValueSelectionMin - 0.4f);

                var spacingArmorValueSelectionMax = (float)Math.Max(SpacingArmorValueSelectionBegin, SpacingArmorValueSelectionEnd);
                var spacingArmorValueSelectionMin = (float)Math.Min(SpacingArmorValueSelectionBegin, SpacingArmorValueSelectionEnd);

                _lightingTankEffect.SetValue("spacingArmorValueSelectionMax", spacingArmorValueSelectionMax + 0.4f);
                _lightingTankEffect.SetValue("spacingArmorValueSelectionMin", spacingArmorValueSelectionMin - 0.4f);

                _lightingTankEffect.SetValue("hasRegularArmorHintValue", false);
                _lightingTankEffect.SetValue("hasSpacingArmorHintValue", false);
                _lightingTankEffect.SetValue("useBlackEdge", ApplicationSettings.Default.CollisionModelStrokeEnabled);
                this.ApplyLiveArmorParameters();

                _lightingTankEffect.Technique = _lightingTankEffect.GetTechnique(1);
            }
            else
            {
                _lightingTankEffect.Technique = _lightingTankEffect.GetTechnique(0);
            }

            this.ApplyShadowParameters();
            _lightingTankEffect.SetValue("useSSAO", ApplicationSettings.Default.SSAOEnabled);

            _lightingTankEffect.Begin();
            _lightingTankEffect.BeginPass(0);

            quadRender.Render(device);

            _lightingTankEffect.EndPass();
            _lightingTankEffect.End();

            device.SetRenderTarget(0, dstSurface);
            device.Clear(ClearFlags.Target | ClearFlags.ZBuffer | ClearFlags.Stencil, new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);
            smaa.Apply(finalColorMap, finalColorMap, dstSurface);

            device.SetRenderTarget(0,backupSurface);

            device.EndScene();
            device.Present();

            var shootMap = new Texture(device, width, height, 1, Usage.None, Format.A8R8G8B8, Pool.SystemMemory);
            var shootMapSurface = shootMap.GetSurfaceLevel(0);

            device.GetRenderTargetData(dstSurface, shootMapSurface);


            var pixels = new byte[width * height * 4];
            var locked = shootMap.LockRectangle(0, LockFlags.ReadOnly);
            for (var y = 0; y < height; ++y)
                System.Runtime.InteropServices.Marshal.Copy(locked.DataPointer + y * locked.Pitch, pixels, y * width * 4, width * 4);
            shootMap.UnlockRectangle(0);

            device.DepthStencilSurface = _depthStencil;

            Disposer.RemoveAndDispose(ref shootMapSurface);
            Disposer.RemoveAndDispose(ref shootMap);
            Disposer.RemoveAndDispose(ref depthStencil);
            Disposer.RemoveAndDispose(ref smaa);      
            Disposer.RemoveAndDispose(ref quadRender);
            Disposer.RemoveAndDispose(ref dstSurface);
            Disposer.RemoveAndDispose(ref finalColorSurface);
            Disposer.RemoveAndDispose(ref colorSurface);
            Disposer.RemoveAndDispose(ref positionSurface);
            Disposer.RemoveAndDispose(ref normalSurface);
            Disposer.RemoveAndDispose(ref dstMap);
            Disposer.RemoveAndDispose(ref finalColorMap);
            Disposer.RemoveAndDispose(ref colorMap);
            Disposer.RemoveAndDispose(ref positionMap);
            Disposer.RemoveAndDispose(ref normalMap);
            return pixels;
        }

        // ---- key-light shadow map ------------------------------------------------------------------------------
        // The PBR lighting's key light casts shadows: each frame the tank's depth is drawn from the light into a
        // 2048x2048 float texture (orthographic), and LightingTank.fx compares against it with soft PCF.
        private const int ShadowMapSize = 2048;
        private const float ShadowExtent = 20.0f;    // metres covered by the shadow map: the biggest tanks with their guns
        // must match pbrKeyDir in LightingTank.fx
        private static readonly Vector3 KeyLightDirection = Vector3.Normalize(new Vector3(0.8f, -0.9f, 0.45f));

        private Texture _shadowMap;
        private Surface _shadowSurface;
        private Surface _shadowDepth;
        private Matrix _lightViewProj;
        private bool _shadowMapValid;

        private bool ShadowsActive
            => ModelType == Model.ModelType.Undamaged
               && _renderGBufferEffect != null && _renderGBufferEffect == _renderGBufferEffectPbr
               && _lightingTankEffect == _lightingTankEffectPbr
               && ApplicationSettings.Default.ShadowsEnabled;

        private void EnsureShadowResources(Device device)
        {
            if (_shadowMap != null)
                return;
            _shadowMap = new Texture(device, ShadowMapSize, ShadowMapSize, 1, Usage.RenderTarget, Format.R32F, Pool.Default);
            _shadowSurface = _shadowMap.GetSurfaceLevel(0);
            _shadowDepth = Surface.CreateDepthStencil(device, ShadowMapSize, ShadowMapSize, Format.D24S8, MultisampleType.None, 0, true);
        }

        private void DisposeShadowResources()
        {
            Disposer.RemoveAndDispose(ref _shadowSurface);
            Disposer.RemoveAndDispose(ref _shadowDepth);
            Disposer.RemoveAndDispose(ref _shadowMap);
            _shadowMapValid = false;
        }

        /// <summary>Draws the tank's depth as seen from the key light. Call inside BeginScene, before the G-buffer.</summary>
        private void RenderShadowMap(Matrix trackBall)
        {
            _shadowMapValid = false;
            var device = Renderer.Device;
            device.SetTexture(6, null);     // last frame's shadow map may not stay bound while we draw into it
            if (!this.ShadowsActive)
                return;

            Surface previousTarget = null;
            Surface previousDepth = null;
            try
            {
                this.EnsureShadowResources(device);

                // the light looks at the middle of the tank (the orbit point sits on the turret ring, the hull below it)
                var centre = Vector3.TransformCoordinate(new Vector3(0, -1.0f, 0), trackBall);
                var up = Math.Abs(KeyLightDirection.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitZ;
                var lightView = Matrix.LookAtLH(centre - KeyLightDirection * 40.0f, centre, up);
                var lightProj = Matrix.OrthoLH(ShadowExtent, ShadowExtent, 1.0f, 80.0f);
                _lightViewProj = lightView * lightProj;

                previousTarget = device.GetRenderTarget(0);
                previousDepth = device.DepthStencilSurface;
                device.SetRenderTarget(0, _shadowSurface);
                device.SetRenderTarget(1, null);
                device.SetRenderTarget(2, null);
                device.DepthStencilSurface = _shadowDepth;
                device.Clear(ClearFlags.Target | ClearFlags.ZBuffer, new SharpDX.Color(1.0f, 1.0f, 1.0f, 1.0f), 1.0f, 0);
                device.SetRenderState(RenderState.CullMode, Cull.None);

                var effect = _renderGBufferEffect;
                effect.Technique = effect.GetTechnique("ShadowDepth");
                effect.SetValue("viewProj", _lightViewProj);
                effect.SetValue("useCamouflage", false);

                int triangles = 0;
                var turretTrans = Matrix.RotationY((float)DxUtils.ConvertDegreesToRadians(-TurretYaw));
                var gunTrans = Matrix.RotationX((float)DxUtils.ConvertDegreesToRadians(-GunPitch)) * Matrix.Translation(GunPosition) * turretTrans;
                var hullTrans = Matrix.Translation(-TurretPosition);
                var chassisTrans = hullTrans * Matrix.Translation(-HullPosition);

                effect.SetValue("world", turretTrans * trackBall);
                _turretMesh?.Render(effect, ref triangles, ModelType);
                effect.SetValue("world", gunTrans * trackBall);
                _gunMesh?.Render(effect, ref triangles, ModelType);
                effect.SetValue("world", hullTrans * trackBall);
                _hullMesh?.Render(effect, ref triangles, ModelType);
                effect.SetValue("world", chassisTrans * trackBall);
                _chassisMesh?.Render(effect, ref triangles, ModelType);

                _shadowMapValid = true;
            }
            catch (SharpDXException ex)
            {
                // no float render targets (very old GPUs) or a lost device: render without shadows
                Log.Info("shadow map unavailable: " + ex.Message);
                this.DisposeShadowResources();
            }
            finally
            {
                device.SetRenderState(RenderState.CullMode, Cull.Counterclockwise);
                if (previousTarget != null)
                {
                    device.SetRenderTarget(0, previousTarget);
                    previousTarget.Dispose();
                }
                if (previousDepth != null)
                {
                    device.DepthStencilSurface = previousDepth;
                    previousDepth.Dispose();
                }
                _renderGBufferEffect.Technique = _renderGBufferEffect.GetTechnique(0);
            }
        }

        /// <summary>Hands the shadow map to the lighting pass (texture slot 6).</summary>
        private void ApplyShadowParameters()
        {
            var use = _shadowMapValid && this.ShadowsActive && _shadowMap != null;
            _lightingTankEffect.SetValue("useShadows", use);
            if (!use)
                return;
            Renderer.Device.SetTexture(6, _shadowMap);
            _lightingTankEffect.SetValue("lightViewProj", _lightViewProj);
            _lightingTankEffect.SetValue("shadowTexel", 1.0f / ShadowMapSize);
        }

        private void RenderGBuffer()
        {
            this.RenderShadowMap(TrackBallTransform);
            SetGBuffer();
            ClearGBuffer();
            var device = Renderer.Device;

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetRenderState(RenderState.CullMode, Cull.None);
            }

            if (ApplicationSettings.Default.WireframeMode)
            {
                
                device.SetRenderState(RenderState.FillMode, FillMode.Wireframe);
                RenderScene();
                device.SetRenderState(RenderState.FillMode, FillMode.Solid);
            }
            else
            {
                RenderScene();
            }

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetRenderState(RenderState.CullMode, Cull.Counterclockwise);
            }

            ResolveGBuffer();
        }

        private void RenderScene()
        {
            var device = Renderer.Device;


            int triangleCount = 0;

            _renderGBufferEffect.Technique = _renderGBufferEffect.GetTechnique(0);
            _renderGBufferEffect.SetValue("viewProj", _viewProj);


            _renderGBufferEffect.SetValue("world", TrackBallTransform);

            if (ModelType == Model.ModelType.Collision)
            {
                _renderGBufferEffect.SetValue("useArmor", true);
            }
            else
            {
                _renderGBufferEffect.SetValue("useArmor", false);
            }

            _renderGBufferEffect.Begin();
            _renderGBufferEffect.BeginPass(1);

            if( Monitor.TryEnter(_projectileTracer))
            {
                try
                {
                    foreach (var tracer in _projectileTracer)
                    {
                        tracer.Render();
                    }
                }
                finally
                {
                    Monitor.Exit(_projectileTracer);
                }
            }
            _renderGBufferEffect.EndPass();
            _renderGBufferEffect.End();



            _turretTrans = Matrix.Identity * Matrix.RotationY((float)DxUtils.ConvertDegreesToRadians(-TurretYaw));
            _renderGBufferEffect.SetValue("world", _turretTrans * TrackBallTransform);
            _renderGBufferEffect.SetValue("maxAnisotropy", ApplicationSettings.Default.AnisotropicFilterLevel);

            this.ApplyCamouflage(_renderGBufferEffect, Turret, "TURRET");
            if (_turretMesh != null)
                _turretMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _gunTrans = Matrix.RotationX((float)DxUtils.ConvertDegreesToRadians(-GunPitch)) * Matrix.Translation(GunPosition) * _turretTrans;
            _renderGBufferEffect.SetValue("world", _gunTrans * TrackBallTransform);

            this.ApplyCamouflage(_renderGBufferEffect, Gun, "GUN");
            if (_gunMesh != null)
                _gunMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _hullTrans = Matrix.Translation(-TurretPosition);
            _renderGBufferEffect.SetValue("world", _hullTrans * TrackBallTransform);

            this.ApplyCamouflage(_renderGBufferEffect, Hull, "HULL");
            if (_hullMesh != null)
                _hullMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            _chassisTrans = _hullTrans*Matrix.Translation(-HullPosition);
            _renderGBufferEffect.SetValue("world", _chassisTrans * TrackBallTransform);

            //device.SetRenderState(RenderState.AlphaTestEnable, true);
            //device.SetRenderState(RenderState.AlphaRef,1);
            //device.SetRenderState(RenderState.AlphaFunc, Compare.Greater);
            
            this.ApplyCamouflage(_renderGBufferEffect, Chassis, null);
            if (_chassisMesh != null)
                _chassisMesh.Render(_renderGBufferEffect, ref triangleCount, ModelType);

            TriangleCount = triangleCount;
            //device.SetRenderState(RenderState.AlphaTestEnable, false); 
        }


        private void ClearGBuffer()
        {
            _clearGBufferEffect.Technique = _clearGBufferEffect.GetTechnique(0);
            _clearGBufferEffect.Begin();
            _clearGBufferEffect.BeginPass(0);
            _quadRender.Render(Renderer.Device);
            _clearGBufferEffect.EndPass();
            _clearGBufferEffect.End();
        }

        private void ResolveGBuffer()
        {
            var device = Renderer.Device;
            //device.SetRenderTarget(0, null);
            device.SetRenderTarget(1, null);
            device.SetRenderTarget(2, null);
        }

        private void SetGBuffer()
        {
            var device = Renderer.Device;
            device.SetRenderTarget(0, _colorSurface);
            device.SetRenderTarget(1, _normalSurface);
            device.SetRenderTarget(2, _positionSurface);
        }


        protected override void Attach()
        {
            if (Renderer == null)
                return;

            this.Renderer.Resetted += OnRenderResetted;
            var device = Renderer.Device;


            // Compiles the effect
            _showGBufferEffect = Effect.FromFile(device, @"Graphics\Effect\ShowGBuffer.fx", ShaderFlags.None);
            
            _clearGBufferEffect = Effect.FromFile(device, @"Graphics\Effect\ClearGBuffer.fx", ShaderFlags.None);

            _renderGBufferEffectClassic = Effect.FromFile(device, @"Graphics\Effect\RenderGBufferClassic.fx", ShaderFlags.None);

            _lightingTankEffectClassic = Effect.FromFile(device, @"Graphics\Effect\LightingTankClassic.fx", ShaderFlags.None);

            // PBR shaders: if they fail to compile on this machine, log the compiler output and keep the classic ones
            try
            {
                _renderGBufferEffectPbr = Effect.FromFile(device, @"Graphics\Effect\RenderGBuffer.fx", ShaderFlags.None);
                _lightingTankEffectPbr = Effect.FromFile(device, @"Graphics\Effect\LightingTank.fx", ShaderFlags.None);
                Log.Info("PBR lighting shaders compiled");
            }
            catch (Exception e)
            {
                Log.Error("PBR lighting shaders failed to compile, using classic lighting: " + e.Message, e);
                Disposer.RemoveAndDispose(ref _renderGBufferEffectPbr);
                Disposer.RemoveAndDispose(ref _lightingTankEffectPbr);
            }

            _renderGBufferEffect = _renderGBufferEffectClassic;
            _lightingTankEffect = _lightingTankEffectClassic;

            _buildArmorColorEffect = Effect.FromFile(device, @"Graphics\Effect\BuildArmorColor.fx", ShaderFlags.None);

            _randomMap = Texture.FromFile(device, @"Graphics\Texture\random.dds");

            _smaa = new SMAA(device, 1, 1, SMAA.Preset.PresetUltra);

            Log.Info("hangar scene attached to device");

            this.InitializeHud(device);

            ResetScene(1, 1);
        }


        public override void Dispose()
        {
            Detach();
            base.Dispose();
        }

        protected override void Detach()
        {
            //reset 
            this.DisposeShadowResources();
            Disposer.RemoveAndDispose(ref _depthStencil);
            Disposer.RemoveAndDispose(ref _quadRender);
            Disposer.RemoveAndDispose(ref _finalColorSurface);
            Disposer.RemoveAndDispose(ref _colorSurface);
            Disposer.RemoveAndDispose(ref _positionSurface);
            Disposer.RemoveAndDispose(ref _normalSurface);
            Disposer.RemoveAndDispose(ref _finalColorMap);
            Disposer.RemoveAndDispose(ref _colorMap);
            Disposer.RemoveAndDispose(ref _positionMap);
            Disposer.RemoveAndDispose(ref _normalMap);

            //model
            Disposer.RemoveAndDispose(ref _hullMesh);
            Disposer.RemoveAndDispose(ref _chassisMesh);
            Disposer.RemoveAndDispose(ref _turretMesh);
            Disposer.RemoveAndDispose(ref _gunMesh);


            //effect
            Disposer.RemoveAndDispose(ref _showGBufferEffect);
            Disposer.RemoveAndDispose(ref _clearGBufferEffect);
            _renderGBufferEffect = null;
            _lightingTankEffect = null;
            Disposer.RemoveAndDispose(ref _renderGBufferEffectPbr);
            Disposer.RemoveAndDispose(ref _lightingTankEffectPbr);
            Disposer.RemoveAndDispose(ref _renderGBufferEffectClassic);
            Disposer.RemoveAndDispose(ref _lightingTankEffectClassic);
            Disposer.RemoveAndDispose(ref _buildArmorColorEffect);
            //other
            Disposer.RemoveAndDispose(ref _armorColorMap);
            Disposer.RemoveAndDispose(ref _randomMap);
            Disposer.RemoveAndDispose(ref _smaa);

            Log.Info("hangar scene detached");
        }

        public override void RenderScene(DrawEventArgs args)
        {
            UpdateTargetPositionAnimation(args.DeltaTime.TotalSeconds);

            TestUpdateModel(args.DeltaTime.TotalSeconds);


            var device = Renderer.Device;
            this.SelectLightingEffects();
            device.Clear(ClearFlags.Target | ClearFlags.ZBuffer | ClearFlags.Stencil, new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);

            var dst = device.GetRenderTarget(0);

            if (ModelType == Model.ModelType.Collision && _armorColorMapDirty) 
            {
                UpdateArmorColorMap();
            }

            device.BeginScene();
            // always close the scene: an exception mid-frame used to leave it open, and from then on every
            // BeginScene failed with D3DERR_INVALIDCALL (blank/crashing 3D view)
            try
            {
            RenderGBuffer();

            if (ApplicationSettings.Default.SMAAEnabled)
            {
                device.SetRenderTarget(0, _finalColorSurface);             
            }
            else
            {
                device.SetRenderTarget(0, dst);
            }

            device.Clear(ClearFlags.Target | ClearFlags.ZBuffer , new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);

            device.SetTexture(0, _colorMap);
            device.SetTexture(1, _normalMap);
            device.SetTexture(2, _positionMap);
            device.SetTexture(3, _randomMap);

            if (ModelType == Model.ModelType.Collision)
            {
                device.SetTexture(4, _armorColorMap);

                _lightingTankEffect.SetValue("tankThickestArmor", (float)TankThickestArmor + 0.125f);
                _lightingTankEffect.SetValue("tankThinnestArmor", (float)TankThinnestArmor - 0.125f);
                _lightingTankEffect.SetValue("tankThickestSpacingArmor", (float)TankThickestSpacingArmor + 0.125f);
                _lightingTankEffect.SetValue("tankThinnestSpacingArmor", (float)TankThinnestSpacingArmor - 0.125f);

                var regularArmorValueSelectionMax = (float)Math.Max(RegularArmorValueSelectionBegin, RegularArmorValueSelectionEnd);
                var regularArmorValueSelectionMin = (float)Math.Min(RegularArmorValueSelectionBegin, RegularArmorValueSelectionEnd);

                _lightingTankEffect.SetValue("regularArmorValueSelectionMax", regularArmorValueSelectionMax + 0.4f);
                _lightingTankEffect.SetValue("regularArmorValueSelectionMin", regularArmorValueSelectionMin - 0.4f);

                var spacingArmorValueSelectionMax = (float)Math.Max(SpacingArmorValueSelectionBegin, SpacingArmorValueSelectionEnd);
                var spacingArmorValueSelectionMin = (float)Math.Min(SpacingArmorValueSelectionBegin, SpacingArmorValueSelectionEnd);

                _lightingTankEffect.SetValue("spacingArmorValueSelectionMax", spacingArmorValueSelectionMax + 0.4f);
                _lightingTankEffect.SetValue("spacingArmorValueSelectionMin", spacingArmorValueSelectionMin - 0.4f);

                _lightingTankEffect.SetValue("hasRegularArmorHintValue", HasRegularArmorHintValue);
                _lightingTankEffect.SetValue("hasSpacingArmorHintValue", HasSpacingArmorHintValue);

                if (HasRegularArmorHintValue)
                {
                    _lightingTankEffect.SetValue("regularArmorHintValue", (float)RegularArmorHintValue);
                }

                if (HasSpacingArmorHintValue)
                {
                    _lightingTankEffect.SetValue("spacingArmorHintValue", (float)SpacingArmorHintValue);
                }

                _highLightValue = MaxHighlightDelta + MaxHighlightDelta * Math.Cos(args.TotalTime.TotalSeconds * 7.4);

                _lightingTankEffect.SetValue("highLightValue", (float)_highLightValue);

                _lightingTankEffect.SetValue("useBlackEdge", ApplicationSettings.Default.CollisionModelStrokeEnabled);
                this.ApplyLiveArmorParameters();
                
                _lightingTankEffect.Technique = _lightingTankEffect.GetTechnique(1);
            }
            else
            {
                _lightingTankEffect.Technique = _lightingTankEffect.GetTechnique(0);
            }

            this.ApplyShadowParameters();
            _lightingTankEffect.SetValue("useSSAO",ApplicationSettings.Default.SSAOEnabled);

            _lightingTankEffect.Begin();
            _lightingTankEffect.BeginPass(0);

            _quadRender.Render(device);

            _lightingTankEffect.EndPass();
            _lightingTankEffect.End();

            this.RenderHud(args);


            if (ApplicationSettings.Default.SMAAEnabled)
            {
                device.SetRenderTarget(0, dst);
                device.Clear(ClearFlags.Target | ClearFlags.ZBuffer | ClearFlags.Stencil, new SharpDX.Color(0, 0, 0, 0), 1.0f, 0);
                _smaa.Apply(_finalColorMap, _finalColorMap, dst);
            }

            if (_fps != null)
            {
                _fps.AddFrame(args.TotalTime);
                this.Fps = _fps.Value;
            }

            UpdateHitTest();
            }
            finally
            {
                Renderer.Device.EndScene();
            }
        }

        private void UpdateHitTest()
        {
            if (IsHitTestEnabled && CameraMode == CameraMode.Sniper)
            {
                var ray = new Ray(_shotPosition, _targetPosition - _shotPosition);
                var invWorldTrans = Matrix.Invert(TrackBallTransform);
                ray.Position = invWorldTrans.TransformCoord(ray.Position);
                ray.Direction = invWorldTrans.TransformNormal(ray.Direction);
                ray.Direction.Normalize();

                TryHitTestCollisionModel(ray);
            }
        }

        private void TestUpdateModel(double p)
        {
            //TurretRotationAngle = TurretRotationAngle + p ;
        }

        private bool TryPickTracer(Ray ray)
        {
            var result = new ProjectileTracerHitTestResult();
            foreach (var tracer in _projectileTracer)
            {
                tracer.HitTest(ray, ref result);
            }

            if(result.ProjectileTracerHits.Count == 0)
                return false;

            var closesetTracer = result.ClosesetHit.Value.Tracer;

            TryHitTestCollisionModel(closesetTracer.TracerRay);

            return true;
        }

        private void TryHitTestCollisionModel(Ray ray)
        {
            var result = new CollisionModelHitTestResult(ray);

            TryHitTestTankMeshCollisionModel(ray, _hullMesh, _hullTrans, ref result);
            TryHitTestTankMeshCollisionModel(ray, _turretMesh, _turretTrans, ref result);
            TryHitTestTankMeshCollisionModel(ray, _gunMesh, _gunTrans, ref result);
            TryHitTestTankMeshCollisionModel(ray, _chassisMesh, _chassisTrans, ref result);

            _lastHitTestResult = result;

            var closesetArmorHit = result.ClosesetArmorHit;

            if (closesetArmorHit.HasValue)
            {
                if (closesetArmorHit.Value.Armor.IsSpacingArmor)
                {
                    var closesetSpacingArmorHit = closesetArmorHit.Value;

                    if (!HasSpacingArmorHintValue)
                        HasSpacingArmorHintValue = true;

                    if (SpacingArmorHintValue != closesetSpacingArmorHit.Armor.Value)
                        SpacingArmorHintValue = closesetSpacingArmorHit.Armor.Value;

                    var closesetRegularArmorHit = result.ClosesetRegularArmorHit;
                    if (closesetRegularArmorHit.HasValue)
                    {
                        if (!HasRegularArmorHintValue)
                            HasRegularArmorHintValue = true;

                        if (RegularArmorHintValue != closesetRegularArmorHit.Value.Armor.Value)
                            RegularArmorHintValue = closesetRegularArmorHit.Value.Armor.Value;
                    }
                    else
                    {
                        if (HasRegularArmorHintValue)
                            HasRegularArmorHintValue = false;
                    }
                }
                else
                {
                    if (HasSpacingArmorHintValue)
                        HasSpacingArmorHintValue = false;

                    var closesetRegularArmorHit = closesetArmorHit;
                    if (closesetRegularArmorHit.HasValue)
                    {
                        if (!HasRegularArmorHintValue)
                            HasRegularArmorHintValue = true;

                        if (RegularArmorHintValue != closesetRegularArmorHit.Value.Armor.Value)
                            RegularArmorHintValue = closesetRegularArmorHit.Value.Armor.Value;
                    }
                    else
                    {
                        if (HasRegularArmorHintValue)
                            HasRegularArmorHintValue = false;
                    }
                }

                if(!IsMouseOverModel)
                    IsMouseOverModel = true;
            }
            else
            {
                if (HasSpacingArmorHintValue)
                    HasSpacingArmorHintValue = false;
                if (HasRegularArmorHintValue)
                    HasRegularArmorHintValue = false;

                if (IsMouseOverModel)
                    IsMouseOverModel = false;
            }
            
                
           var shotTestResult = result.GetShootTestResult(TestShell);

           if (this.ShootTestResult != shotTestResult)
               ShootTestResult = shotTestResult;
        }

        private static Vector3 CalculateNormal(ref Vector3 p1, ref Vector3 p2, ref Vector3 p3)
        {
            float w0, w1, w2, v0, v1, v2, nx, ny, nz;
            w0 = p2.X - p1.X; w1 = p2.Y - p1.Y; w2 = p2.Z - p1.Z;
            v0 = p3.X - p1.X; v1 = p3.Y - p1.Y; v2 = p3.Z - p1.Z;
            nx = (w1 * v2 - w2 * v1);
            ny = (w2 * v0 - w0 * v2);
            nz = (w0 * v1 - w1 * v0);
            return new Vector3(nx, ny, nz);
        }

        private void TryHitTestTankMeshCollisionModel(Ray ray, TankMesh mesh, Matrix trans,ref CollisionModelHitTestResult result)
        {
            if (mesh == null)
                return;

            if (mesh.CollisionGroup == null)
                return;

            var invTrans = Matrix.Invert(trans);
            ray.Position = invTrans.TransformCoord(ray.Position);
            ray.Direction = invTrans.TransformNormal(ray.Direction);
            ray.Direction.Normalize();

            var collisionGroup = mesh.CollisionGroup.ToArray();

            foreach (var group in collisionGroup)
            {
                foreach (var theTriangle in group.Triangles)
                {
                    var triangle = theTriangle;
					if (ray.Intersects(ref triangle.V1, ref triangle.V2, ref triangle.V3, out float distance))
					{
						var normal = HangarScene.CalculateNormal(ref triangle.V1, ref triangle.V2, ref triangle.V3);
						normal.Normalize();
						var dot = Math.Abs(Vector3.Dot(ray.Direction, -normal));
						result.Hits.Add(new CollisionModelHit { Distance = distance, Armor = group.Armor, InjectionCosine = dot, Mesh = mesh });
					}
				}
            }
        }

        public void AddProjectileTracer()
        {
            if (_lastHitTestResult == null || _lastHitTestResult.Hits.Count == 0)
                return;
            
            var tracer = new ProjectileTracer(Renderer.Device,_lastHitTestResult.HitRay,_lastHitTestResult.OrderedHits,TestShell);

            _projectileTracer.Add(tracer);
        }

        public void AddProjectileTracers()
        {
            if (_lastHitTestResult == null || _lastHitTestResult.Hits.Count == 0)
                return;

            var random = new Random();

            for (int i = 0; i != 20; ++i)
            {
                var randomDir = _lastHitTestResult.HitRay.Direction +
                    new Vector3(random.NextFloat(-0.05f, 0.05f), random.NextFloat(-0.05f, 0.05f), random.NextFloat(-0.05f, 0.05f));
                randomDir.Normalize();
                var ray = new Ray(_lastHitTestResult.HitRay.Position, randomDir);

                var result = new CollisionModelHitTestResult(ray);

                TryHitTestTankMeshCollisionModel(ray, _hullMesh, _hullTrans, ref result);
                TryHitTestTankMeshCollisionModel(ray, _turretMesh, _turretTrans, ref result);
                TryHitTestTankMeshCollisionModel(ray, _gunMesh, _gunTrans, ref result);
                TryHitTestTankMeshCollisionModel(ray, _chassisMesh, _chassisTrans, ref result);

                if (result.Hits.Count != 0)
                {

                    var tracer = new ProjectileTracer(Renderer.Device, result.HitRay, result.OrderedHits, TestShell);

                    Monitor.Enter(_projectileTracer);
                    try
                    {
                        _projectileTracer.Add(tracer);
                    }
                    finally
                    {
                        Monitor.Exit(_projectileTracer);
                    }
                    
                }
            }
        }

        private Ray GetPickRay(float x, float y)
        {
            var halfViewportWidth = (float)_width / 2;
            var halfViewportHeight = (float)_height / 2;
            var viewportCenterX = halfViewportWidth;
            var viewportCenterY = halfViewportHeight;

            var xn = (x - viewportCenterX) / halfViewportWidth;
            var yn = -(y - viewportCenterY) / halfViewportHeight;


            var px = xn / _proj[0, 0];
            var py = yn / _proj[1, 1];

            // orthographic: parallel rays, starting from the pixel's place on a plane well behind the camera
            var ray = this.UsesOrthographic
                ? new Ray(new Vector3(px, py, -300.0f), new Vector3(0, 0, 1.0f))
                : new Ray(Vector3.Zero, new Vector3(px, py, 1.0f));

            ray.Position = _invView.TransformCoord(ray.Position);
            ray.Direction = _invView.TransformNormal(ray.Direction);
            ray.Direction.Normalize();

            return ray;
        }

	    private void InvalidateArmorColorMap()
        {
            _armorColorMapDirty = true;
        }


	    private struct StopPointVertex
        {
            public float Offset;
            public ColorBGRA Color;
        }

        private void UpdateArmorColorMap()
        {
            Log.Info("update armor color map."); 
            var device = Renderer.Device;

            Disposer.RemoveAndDispose(ref _armorColorMap);
            _armorColorMap = new Texture(device, 1024, 1, 1, Usage.RenderTarget, Format.A8R8G8B8, Pool.Default);

            using (var armorColorSurface = _armorColorMap.GetSurfaceLevel(0))
            {
                device.SetRenderTarget(0, armorColorSurface);
                //

                using (var vertexDeclaration = new VertexDeclaration(device, new[]
                {
                    new VertexElement(0,0,DeclarationType.Float1,DeclarationMethod.Default,DeclarationUsage.Position,0),
                    new VertexElement(0,4,DeclarationType.Color,DeclarationMethod.Default,DeclarationUsage.Color,0),
                    VertexElement.VertexDeclarationEnd
                }))
                {
                    device.VertexDeclaration = vertexDeclaration;

                    var vertices = RegularArmorSpectrumStops.Select(
                        (p) =>
                        {
                            return new StopPointVertex
                            {
                                Offset = (float)p.Offset - 1.0f,
                                Color = new ColorBGRA(p.Color.R, p.Color.G, p.Color.B, p.Color.A)
                            };
                        }).ToArray();
                    var verticesSpacing = SpacingArmorSpectrumStops.Select(
                    (p) =>
                    {
                        return new StopPointVertex
                        {
                            Offset = (float)p.Offset,
                            Color = new ColorBGRA(p.Color.R, p.Color.G, p.Color.B, p.Color.A)
                        };
                    }).ToArray();

                    _buildArmorColorEffect.Technique = _buildArmorColorEffect.GetTechnique(0);
                    _buildArmorColorEffect.Begin();
                    _buildArmorColorEffect.BeginPass(0);
                    device.DrawUserPrimitives(PrimitiveType.LineStrip,0, vertices.Length - 1, vertices);
                    device.DrawUserPrimitives(PrimitiveType.LineStrip,0, verticesSpacing.Length - 1, verticesSpacing);
                    _buildArmorColorEffect.EndPass();
                    _buildArmorColorEffect.End();
                }          
            }
            _armorColorMapDirty = false;
        }



        public void ClearAllProjectileTracer()
        {
            Monitor.Enter(_projectileTracer);
            try
            {
                _projectileTracer.Clear();
            }
            finally
            {
                Monitor.Exit(_projectileTracer);
            }          
        }


    }
}
