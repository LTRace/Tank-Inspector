//---------------------------------------------------------------------------
//
// (c) Copyright Microsoft Corporation.
// This source is subject to the Microsoft Limited Permissive License.
// See http://www.microsoft.com/resources/sharedsource/licensingbasics/limitedpermissivelicense.mspx
// All other rights reserved.
//
// This file is part of the 3D Tools for Windows Presentation Foundation
// project.  For more information, see:
// 
// http://CodePlex.com/Wiki/View.aspx?ProjectName=3DTools
//
// The following article discusses the mechanics behind this
// trackball implementation: http://viewport3d.com/trackball.htm
//
// Reading the article is not required to use this sample code,
// but skimming it might be useful.
//
//---------------------------------------------------------------------------

using System;
using System.Windows;
using System.Windows.Media.Media3D;
using Smellyriver.Wpf;

namespace Smellyriver.TankInspector.Graphics
{
    /// <summary>
    ///     Trackball is a utility class which observes the mouse events
    ///     on a specified FrameworkElement and produces a Transform3D
    ///     with the resultant rotation and scale.
    /// 
    ///     Example Usage:
    /// 
    ///         Trackball trackball = new Trackball();
    ///         trackball.EventSource = myElement;
    ///         myViewport3D.Camera.Transform = trackball.Transform;
    /// 
    ///     Because Viewport3Ds only raise events when the mouse is over the
    ///     rendered 3D geometry (as opposed to not when the mouse is within
    ///     the layout bounds) you usually want to use another element as 
    ///     your EventSource.  For example, a transparent border placed on
    ///     top of your Viewport3D works well:
    ///     
    ///         <Grid>
    ///           <ColumnDefinition />
    ///           <RowDefinition />
    ///           <Viewport3D Name="myViewport" ClipToBounds="True" Grid.Row="0" Grid.Column="0" />
    ///           <Border Name="myElement" Background="Transparent" Grid.Row="0" Grid.Column="0" />
    ///         </Grid>
    ///     
    ///     NOTE: The Transform property may be shared by multiple Cameras
    ///           if you want to have auxilary views following the trackball.
    /// 
    ///           It can also be useful to share the Transform property with
    ///           models in the scene that you want to move with the camera.
    ///           (For example, the Trackport3D's headlight is implemented
    ///           this way.)
    /// 
    ///           You may also use a Transform3DGroup to combine the
    ///           Transform property with additional Transforms.
    /// </summary> 
    public class Trackball : DependencyNotificationObject
    {
        //private FrameworkElement _eventSource;
        private Point _previousPosition2D;
        private Vector _vPreviousPosition = new Vector(0, 1);
        private Vector _hPreviousPosition = new Vector(0, 1);

        private readonly Transform3DGroup _transform;
        private readonly AxisAngleRotation3D _yawRotation = new AxisAngleRotation3D();
        private readonly AxisAngleRotation3D _pitchRotation = new AxisAngleRotation3D();
        // pan offset in model space, applied before the rotations so the camera orbits the point at the screen centre
        private readonly TranslateTransform3D _pan = new TranslateTransform3D();
        private Point _panPreviousPosition;
        private bool _hasPanStarted;

        private readonly InertiaValue _yawInertia = new InertiaValue(-145.31973875630851, double.MaxValue, double.MinValue, 1, 4.0, double.MaxValue);
        private readonly InertiaValue _pitchInertia = new InertiaValue(-37.364639593462712, double.MaxValue, double.MinValue, 2, 6.0, double.MaxValue);
        private readonly InertiaValue _zoomInertia = new InertiaValue(1.4,2,0.2,10,0.5,2);

        // "New Zoom": each wheel notch multiplies the zoom by a fixed step and the view glides there
        private const double SmoothZoomStep = 1.12;          // per wheel notch (120)
        private const double SmoothZoomMin = 0.2;
        private const double SmoothZoomMax = 2000.0;         // camera 14/2000 = 7 mm from the orbit point
        private const double SmoothZoomSpeed = 14.0;         // how fast the view catches up (1/s)
        private double _smoothZoom = 1.4;
        private double _smoothZoomTarget = 1.4;

        /// <summary>Use the smooth, unlimited zoom instead of the original inertia zoom (0.2 - 2).</summary>
        public bool SmoothZoomEnabled
        {
            get => _smoothZoomEnabled;
            set
            {
                if (_smoothZoomEnabled == value)
                    return;
                _smoothZoomEnabled = value;
                // carry the current zoom over so switching the option doesn't make the view jump
                if (value)
                    _smoothZoom = _smoothZoomTarget = _zoomInertia.Value;
                else
                    _zoomInertia.Reset(Math.Max(0.2, Math.Min(2.0, _smoothZoom)));
            }
        }
        private bool _smoothZoomEnabled;


        private Vector3D _lookDirection = new Vector3D(0, 0, 1);


        public class InertiaValue
        {
            private readonly double _inertia;
            private readonly double _max;
            private readonly double _min;
            private double _impulse;
            private readonly double _damping;
            private readonly double _maxImpulse;

            public double Value { get; private set; }

            public InertiaValue(double initial, double max, double min, double inertia, double damping, double maxImpulse)
            {
                Value = initial;
                _max = max;
                _min = min;
                _inertia = Math.Abs(inertia);
                _damping =  Math.Abs(damping);
                _maxImpulse = Math.Abs(maxImpulse);
            }

            public EventHandler ValueChanged;

            public void UpdateInertia(double delta)
            {
                if (_impulse > 0)
                {
                    _impulse -= delta * _damping / _inertia;
                    if (_impulse < 0)
                    {
                        _impulse = 0;
                        return;
                    }
                }
                else if(_impulse < 0)
                {
                    _impulse += delta * _damping / _inertia;
                    if (_impulse > 0)
                    {
                        _impulse = 0;
                        return;
                    }
                }

                Value += _impulse;

                if (Value > _max)
                {
                    Value = _max;
                    _impulse = 0;
                }
                else if (Value < _min)
                {
                    Value = _min;
                    _impulse = 0;
                }


                if (ValueChanged != null)
                {
                    ValueChanged(this, new EventArgs());
                }
            }

            public void Reset(double value)
            {
                Value = value;
                _impulse = 0;
            }

            public void Push(double impulse)
            {
                _impulse = impulse / _inertia;
                if (_impulse > _maxImpulse)
                    _impulse = _maxImpulse;
                else if(_impulse < -_maxImpulse)
                     _impulse = -_maxImpulse;
                UpdateInertia(0.0);
            }
        }


        private bool _hasTrackStarted;

        public Trackball()
        {
            _yawRotation.Axis = new Vector3D(0, 1, 0);
            _pitchRotation.Axis = new Vector3D(1, 0, 0);
            _transform = new Transform3DGroup();
            _transform.Children.Add(_pan);
            _transform.Children.Add(new RotateTransform3D(_yawRotation));
            _transform.Children.Add(new RotateTransform3D(_pitchRotation));
            _yawInertia.ValueChanged = Yaw;
            _pitchInertia.ValueChanged = Pitch;
        }

        public void UpdateInertia(double delta)
        {
            _yawInertia.UpdateInertia(delta);
            _pitchInertia.UpdateInertia(delta);
            _zoomInertia.UpdateInertia(delta);

            if (_smoothZoomEnabled && _smoothZoom != _smoothZoomTarget)
            {
                // glide in log space so every step feels the same, close up or far away
                var t = 1.0 - Math.Exp(-SmoothZoomSpeed * Math.Max(delta, 0.0));
                _smoothZoom *= Math.Pow(_smoothZoomTarget / _smoothZoom, t);
                if (Math.Abs(_smoothZoom / _smoothZoomTarget - 1.0) < 0.001)
                    _smoothZoom = _smoothZoomTarget;
            }
        }

        /// <summary>
        ///     A transform to move the camera or scene to the trackball's
        ///     current orientation and scale.
        /// </summary>
        public Transform3D Transform => _transform;

	    public double YawFactor => _yawInertia.Value;

	    public double ZoomFactor => _smoothZoomEnabled ? _smoothZoom : _zoomInertia.Value;

	    public Vector3D LookDirection => _lookDirection;

	    private Vector ProjectToRound(double width, double x)
        {
            if (x < 0) x = 0;
            if (x > width) x = width;

            x = x / (width / 2);

            x = x - 1;

            double z = 1 - x * x;

            return new Vector(x, z);
        }

        public void TrackStart(Point trackPosition,double trackWidth, double trackHeight)
        {
            _previousPosition2D = trackPosition;
            _hPreviousPosition = ProjectToRound(
                trackWidth,
                _previousPosition2D.X);

            _vPreviousPosition = ProjectToRound(
              trackHeight,
             _previousPosition2D.Y);

            _hasTrackStarted = true;
        }

        public void TrackEnd()
        {
            _hasTrackStarted = false;
        }

        public void Zoom(int delta)
        {
            if (_smoothZoomEnabled)
            {
                _smoothZoomTarget *= Math.Pow(SmoothZoomStep, delta / 120.0);
                _smoothZoomTarget = Math.Max(SmoothZoomMin, Math.Min(SmoothZoomMax, _smoothZoomTarget));
                return;
            }

            _zoomInertia.Push((double)(delta) / 500);
        }

        public void Track(Point currentPosition,double width,double height)
        {
            if (_hasTrackStarted)
            {
                var hCurrentPosition = ProjectToRound(width, currentPosition.X);

                double hangle = Vector.AngleBetween(_hPreviousPosition, hCurrentPosition);

                // past straight up/down the tank is upside down on screen, so a horizontal drag has to spin it the other way
                if (Math.Cos(_pitchInertia.Value * Math.PI / 180.0) < 0)
                    hangle = -hangle;

                _yawInertia.Push(hangle);

                _hPreviousPosition = hCurrentPosition;

                var vCurrentPosition = ProjectToRound(height, currentPosition.Y);

                double vangle = Vector.AngleBetween(_vPreviousPosition, vCurrentPosition);

                _pitchInertia.Push(vangle);

                _vPreviousPosition = vCurrentPosition;
            }

            _previousPosition2D = currentPosition;
        }

        public bool IsPanning => _hasPanStarted;

        public void PanStart(Point position)
        {
            _panPreviousPosition = position;
            _hasPanStarted = true;
        }

        public void PanEnd()
        {
            _hasPanStarted = false;
        }

        public void ResetPan()
        {
            _pan.OffsetX = _pan.OffsetY = _pan.OffsetZ = 0;
        }

        /// <summary>
        /// Moves the tank on screen so it follows the mouse (camera distance 14/zoom, 45 degree field of view,
        /// see HangarScene.CameraPosition).
        /// </summary>
        public void Pan(Point currentPosition, double height)
        {
            if (!_hasPanStarted || height < 1)
                return;

            var dx = currentPosition.X - _panPreviousPosition.X;
            var dy = currentPosition.Y - _panPreviousPosition.Y;
            _panPreviousPosition = currentPosition;

            var distance = 14.0 / Math.Max(this.ZoomFactor, 0.01);
            var worldPerPixel = 2.0 * distance * Math.Tan(Math.PI / 8.0) / height;

            // screen-space move (camera looks along +Z with +Y up), taken back into model space through the rotation
            var screenDelta = new Vector3D(dx * worldPerPixel, -dy * worldPerPixel, 0);
            var rotation = new Transform3DGroup();
            rotation.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(_yawRotation.Axis, _yawRotation.Angle)));
            rotation.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(_pitchRotation.Axis, _pitchRotation.Angle)));
            var inverse = rotation.Value;
            inverse.Invert();
            var modelDelta = inverse.Transform(screenDelta);

            _pan.OffsetX += modelDelta.X;
            _pan.OffsetY += modelDelta.Y;
            _pan.OffsetZ += modelDelta.Z;
        }

        public void TrackLook(Point delta)
        {
            double hangle = delta.X/80.0;
            double vangle = delta.Y/80.0;
            _lookDirection.X = hangle;
            _lookDirection.Y = vangle;
            _lookDirection.Z = _lookDirection.Z+0.1;
        }


        /// <summary>Jump to an exact view (front/side/top...): stops any spin and centres the tank again.</summary>
        public void SnapTo(double yaw, double pitch)
        {
            // keep the yaw within a turn of where it is now, so the angle stays small
            var current = _yawInertia.Value;
            yaw += Math.Round((current - yaw) / 360.0) * 360.0;
            _yawInertia.Reset(yaw);
            _pitchInertia.Reset(pitch);
            _yawInertia.UpdateInertia(0.0);
            _pitchInertia.UpdateInertia(0.0);
            this.ResetPan();
        }

        private void Yaw(object sender, EventArgs e)
        {
            _yawRotation.Angle = _yawInertia.Value;
        }


        private void Pitch(object sender, EventArgs e)
        {
            _pitchRotation.Angle = _pitchInertia.Value;
        }
    }
}
