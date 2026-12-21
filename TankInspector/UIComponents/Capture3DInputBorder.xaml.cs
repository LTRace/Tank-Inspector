using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Smellyriver.TankInspector.Graphics;
using Smellyriver.TankInspector.Design;
using System.Runtime.InteropServices;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Interaction logic for TrackballBorder.xaml
    /// </summary>
    public partial class Capture3DInputBorder : UserControl
    {
        private readonly Trackball _trackball;
        private DateTime _lastTime;

        public Transform3D Transform
        {
            get => (Transform3D)GetValue(TransformProperty);
	        set => SetValue(TransformProperty, value);
        }

        // Using a DependencyProperty as the backing store for Transform.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TransformProperty =
            DependencyProperty.Register("Transform", typeof(Transform3D), typeof(Capture3DInputBorder), new PropertyMetadata(Transform3D.Identity));


        

        public double VehicleYaw
        {
            get => (double)GetValue(VehicleYawProperty);
	        set => SetValue(VehicleYawProperty, value);
        }

        // Using a DependencyProperty as the backing store for VehicleYaw.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty VehicleYawProperty = 
            DependencyProperty.Register("VehicleYaw", typeof(double), typeof(Capture3DInputBorder), new PropertyMetadata(0.0));


        public double Zoom
        {
            get => (double)GetValue(ZoomProperty);
	        set => SetValue(ZoomProperty, value);
        }

        // Using a DependencyProperty as the backing store for Zoom.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ZoomProperty =
            DependencyProperty.Register("Zoom", typeof(double), typeof(Capture3DInputBorder), new PropertyMetadata(0.0));

        


        public CameraMode CameraMode
        {
            get => (CameraMode)GetValue(CarmeraModeProperty);
	        set => SetValue(CarmeraModeProperty, value);
        }

        // Using a DependencyProperty as the backing store for CarmeraMode.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CarmeraModeProperty =
            DependencyProperty.Register("CameraMode", typeof(CameraMode), typeof(Capture3DInputBorder), new PropertyMetadata(CameraMode.TrackBall,
                (d, e) => ((Capture3DInputBorder)d).OnCameraModeChanged((CameraMode)e.OldValue, (CameraMode)e.NewValue)));

        public Vector3D LookDirection
        {
            get => (Vector3D)GetValue(LookDirectionProperty);
	        set => SetValue(LookDirectionProperty, value);
        }

        // Using a DependencyProperty as the backing store for LookDirection.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty LookDirectionProperty =
            DependencyProperty.Register("LookDirection", typeof(Vector3D), typeof(Capture3DInputBorder), new PropertyMetadata(new Vector3D(0,0,1)));

        private Point _lastPoint;

        public Capture3DInputBorder()
        {
            InitializeComponent();
            _trackball = new Trackball();  
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            CompositionTarget.Rendering += CompositionTarget_Rendering;
            ViewSnapRequested += this.OnViewSnapRequested;
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            CompositionTarget.Rendering -= CompositionTarget_Rendering;
            ViewSnapRequested -= this.OnViewSnapRequested;
        }

        /// <summary>Front/side/rear/top view buttons and Numpad keys of the hangar (yaw, pitch in degrees).</summary>
        internal static event Action<double, double> ViewSnapRequested;

        internal static void SnapView(double yaw, double pitch) => ViewSnapRequested?.Invoke(yaw, pitch);

        private void OnViewSnapRequested(double yaw, double pitch) => _trackball.SnapTo(yaw, pitch);

        // sniper scope magnifications, one per mouse-wheel notch
        private static readonly double[] SniperZoomSteps = { 0.7, 1, 2, 4, 8, 16, 25, 40, 60 };
        private const int SniperZoomStartStep = 2;   // 2x, like the game
        private int _sniperZoomStep = SniperZoomStartStep;
        private double _sniperZoom = SniperZoomSteps[SniperZoomStartStep];

	    private void CompositionTarget_Rendering(object sender, EventArgs e)
        {
            var thisTime = DateTime.Now;
            var deltaTime = (thisTime - _lastTime).TotalSeconds;
            _trackball.SmoothZoomEnabled = ApplicationSettings.Default.NewZoomEnabled;
            _trackball.UpdateInertia(deltaTime);
            _lastTime = thisTime;

            // glide to the selected scope step (in log space, so 40x -> 60x feels like 2x -> 4x)
            var targetSniperZoom = SniperZoomSteps[_sniperZoomStep];
            if (_sniperZoom != targetSniperZoom)
            {
                var t = 1.0 - Math.Exp(-12.0 * Math.Max(deltaTime, 0.0));
                _sniperZoom *= Math.Pow(targetSniperZoom / _sniperZoom, t);
                if (Math.Abs(_sniperZoom / targetSniperZoom - 1.0) < 0.002)
                    _sniperZoom = targetSniperZoom;
            }

            Transform = _trackball.Transform;
            LookDirection = _trackball.LookDirection;
            VehicleYaw = 90.0 - _trackball.YawFactor;

            if (CameraMode == CameraMode.Sniper)
            {
                Zoom = _sniperZoom;
            }
            else
            {
                Zoom = _trackball.ZoomFactor;
            }
        }

        private void captureBorder_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (CameraMode == CameraMode.TrackBall)
            {
                var position = e.GetPosition(captureBorder);

                // double-click with the left button centres the tank again
                if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
                {
                    _trackball.ResetPan();
                    return;
                }

                // Left Ctrl + left drag or middle drag moves the camera sideways/up/down instead of rotating
                if (e.ChangedButton == MouseButton.Middle
                    || (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.LeftCtrl)))
                {
                    Mouse.Capture(captureBorder, CaptureMode.Element);
                    _trackball.PanStart(position);
                    return;
                }

                if (e.ChangedButton == MouseButton.Left)
                {
                    Mouse.Capture(captureBorder, CaptureMode.Element);
                    _trackball.TrackStart(position, captureBorder.ActualWidth, captureBorder.ActualHeight);
                }
            }
        }

        private void captureBorder_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (CameraMode == CameraMode.TrackBall)
            {
                Mouse.Capture(captureBorder, CaptureMode.None);
                _trackball.TrackEnd();
                _trackball.PanEnd();
            }
        }

        private void captureBorder_MouseMove(object sender, MouseEventArgs e)
        {
            if (CameraMode == CameraMode.TrackBall)
            {
                if (_trackball.IsPanning)
                    _trackball.Pan(e.GetPosition(captureBorder), captureBorder.ActualHeight);
                else
                    _trackball.Track(e.GetPosition(captureBorder), captureBorder.ActualWidth, captureBorder.ActualHeight);
            }
            else if (CameraMode == CameraMode.Sniper)
            {       
                var point = e.GetPosition(captureBorder);

                if (!this.IsfristSniperFrame)
                {
                    // the higher the scope zoom, the finer the aim (same feel as before at 2x)
                    var sensitivity = 2.0 / Math.Max(_sniperZoom, 0.7);
                    _trackball.TrackLook(new Point((point.X - _lastPoint.X) * sensitivity, (point.Y - _lastPoint.Y) * sensitivity));
                }
                else
                {
                    this.IsfristSniperFrame = false;
                }

                _lastPoint = point;

                var center = PointToScreen(new Point(captureBorder.ActualWidth * 0.5 , captureBorder.ActualHeight*0.5));

                int x = (int)center.X;
                int y = (int)center.Y;

                var pointToScreen = PointToScreen(point);
                var dx = pointToScreen.X - center.X;
                var dy = pointToScreen.Y - center.Y;

                if (Math.Abs(dx) > 100 || Math.Abs(dy) > 100)
                {
                    Capture3DInputBorder.SetCursorPos(x, y);
                    _lastPoint.X -= dx;
                    _lastPoint.Y -= dy;
                }
            }
        }

        private void OnCameraModeChanged(CameraMode cameraMode1, CameraMode newMode)
        {
            if (newMode == CameraMode.Sniper)
            {
                // every time the scope opens it starts at 2x
                _sniperZoomStep = SniperZoomStartStep;
                _sniperZoom = SniperZoomSteps[SniperZoomStartStep];
                // the sniper view aims from the gun; a panned tank would put it off target
                _trackball.TrackEnd();
                _trackball.PanEnd();
                _trackball.ResetPan();
                _lastPoint = Mouse.GetPosition(captureBorder);
                this.IsfristSniperFrame = true;
            }
        }

        private void captureBorder_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (CameraMode == CameraMode.Sniper)
            {
                // one scope step per wheel notch
                var notches = e.Delta / 120;
                if (notches == 0)
                    notches = Math.Sign(e.Delta);
                _sniperZoomStep = Math.Max(0, Math.Min(SniperZoomSteps.Length - 1, _sniperZoomStep + notches));
                return;
            }

            _trackball.Zoom(e.Delta);
        }

        /// <summary>   
        /// 设置鼠标的坐标   
        /// </summary>   
        /// <param name="x">横坐标</param>   
        /// <param name="y">纵坐标</param>   
        [DllImport("User32")]
        public extern static void SetCursorPos(int x, int y);


        public bool IsfristSniperFrame { get; set; }
    }
}
