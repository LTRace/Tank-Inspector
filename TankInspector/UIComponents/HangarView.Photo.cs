using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Ookii.Dialogs.Wpf;
using SharpDX;
using Smellyriver.TankInspector.Export;
using Smellyriver.TankInspector.Graphics.Scene;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>Photo mode and the armour image export of the hangar.</summary>
    public partial class HangarView
    {
        private void EnterPhotoMode_Click(object sender, RoutedEventArgs e) => this.SetPhotoMode(true);

        private void ExitPhotoMode_Click(object sender, RoutedEventArgs e) => this.SetPhotoMode(false);

        private void TakePhoto_Click(object sender, RoutedEventArgs e) => this.TakePhoto();

        private void ExportArmour_Click(object sender, RoutedEventArgs e) => this.ExportArmourImage();

        // yaw/pitch of the trackball for exact views: the camera looks along +Z, the tank's front is +Z
        private static readonly Dictionary<string, Tuple<double, double>> SnapViews = new Dictionary<string, Tuple<double, double>>
        {
            { "front", Tuple.Create(180.0, 0.0) },
            { "rear", Tuple.Create(0.0, 0.0) },
            { "side", Tuple.Create(90.0, 0.0) },          // front pointing right
            { "otherside", Tuple.Create(-90.0, 0.0) },
            { "top", Tuple.Create(90.0, -90.0) },         // seen from above, front pointing right
            { "bottom", Tuple.Create(90.0, 90.0) },
        };

        private void SnapView_Click(object sender, RoutedEventArgs e) => this.SnapTo((sender as FrameworkElement)?.Tag as string);

        internal void SnapTo(string view)
        {
            if (view == null || !SnapViews.TryGetValue(view, out var angles) || this.ViewModel?.Tank == null)
                return;
            Capture3DInputBorder.SnapView(angles.Item1, angles.Item2);
            this.Focus();
        }

        internal void ToggleOrthographic()
        {
            var model = this.ViewModel?.ModelView;
            if (model != null)
                model.IsOrthographic = !model.IsOrthographic;
            this.Focus();
        }

        private void SetPhotoMode(bool on)
        {
            if (this.ViewModel == null || (on && (!this.ViewModel.IsModelViewShown || this.ViewModel.Tank == null)))
                return;
            this.ViewModel.IsPhotoMode = on;

            // panels inside the 3D view area that aren't covered by the sniper-mode styles (3D style and camo pickers, armour picker)
            foreach (UIElement child in this.ModelViewContainer.Children)
            {
                if (child == this.PhotoModePanel || child == this.ModelViewContainer.Children[0])
                    continue;
                child.Opacity = on ? 0 : 1;
                child.IsHitTestVisible = !on;
            }
            this.Focus();
        }

        /// <summary>F12 in photo mode: a photo with the chosen size, shape and background.</summary>
        private void TakePhotoModePhoto()
        {
            var vm = this.ViewModel;
            var tankName = vm.Tank?.Tank?.HyphenFullKey ?? "tank";
            var dialog = new VistaSaveFileDialog
            {
                Filter = "PNG image (*.png)|*.png",
                AddExtension = true,
                DefaultExt = "png",
                CheckPathExists = true,
                OverwritePrompt = true,
                Title = "Save photo",
            };
            var filename = tankName + ".png";
            foreach (var chr in Path.GetInvalidFileNameChars())
                filename = filename.Replace(chr, '_');
            dialog.FileName = filename;
            if (dialog.ShowDialog() != true)
                return;

            PhotoComposer.GetPhotoSize(vm.PhotoAspect, vm.PhotoWidth, this.ModelViewContainer.ActualWidth, this.ModelViewContainer.ActualHeight,
                                       out var width, out var height);
            var path = dialog.FileName;
            var background = vm.PhotoBackground;
            vm.IsTakingPhoto = true;

            // let the "taking photo" overlay show before the (slow) render
            this.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var pixels = HangarScene.Current.RenderShot(width, height);
                    PhotoComposer.EnsureTransparentBackground(pixels, width, height);
                    PhotoComposer.ApplyBackground(pixels, width, height, background);
                    HangarScene.SaveBgraPng(pixels, width, height, path);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("The photo couldn't be taken: " + ex.Message, "Photo mode", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                finally
                {
                    vm.IsTakingPhoto = false;
                }
            }), DispatcherPriority.ContextIdle);
        }

        private bool _exportingArmour;

        /// <summary>Saves the armour from six angles as one picture, in the colours of the armour view (thickness or Live).</summary>
        internal void ExportArmourImage()
        {
            var vm = this.ViewModel;
            if (vm?.Tank == null || _exportingArmour || !vm.IsModelViewShown)
                return;

            var tankName = vm.Tank.Name ?? ((Smellyriver.TankInspector.Modeling.ITankInfo)vm.Tank.Tank).Key;
            var dialog = new VistaSaveFileDialog
            {
                Filter = "PNG image (*.png)|*.png",
                AddExtension = true,
                DefaultExt = "png",
                CheckPathExists = true,
                OverwritePrompt = true,
                Title = "Save armour image",
            };
            var filename = tankName + " armour.png";
            foreach (var chr in Path.GetInvalidFileNameChars())
                filename = filename.Replace(chr, '_');
            dialog.FileName = filename;
            if (dialog.ShowDialog() != true)
                return;

            _exportingArmour = true;
            var path = dialog.FileName;
            var wasShowingArmour = vm.IsShowingCollisionModel;
            if (!wasShowingArmour)
                vm.IsShowingCollisionModel = true;
            vm.IsTakingPhoto = true;

            // give the scene a few frames to switch to the armour model
            var frames = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (s, e) =>
            {
                if (++frames < (wasShowingArmour ? 1 : 6))
                    return;
                timer.Stop();
                try
                {
                    this.RenderArmourSheet(path, tankName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("The armour image couldn't be saved: " + ex.Message, "Armour image", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                finally
                {
                    vm.IsTakingPhoto = false;
                    if (!wasShowingArmour)
                        vm.IsShowingCollisionModel = false;
                    _exportingArmour = false;
                }
            };
            timer.Start();
        }

        private void RenderArmourSheet(string path, string tankName)
        {
            var scene = HangarScene.Current;
            var vm = this.ViewModel;
            const int size = 2560;
            const float viewWidth = 20f;           // metres across each render: room for the longest guns
            var center = new Vector3(0, -1.2f, 0);  // the turret pivot is the origin; the hull sits below it

            var views = new List<Tuple<string, Vector3, Vector3>>
            {
                Tuple.Create("Front", new Vector3(0, 0, 1), Vector3.UnitY),
                Tuple.Create("Side", new Vector3(1, 0, 0), Vector3.UnitY),
                Tuple.Create("Rear", new Vector3(0, 0, -1), Vector3.UnitY),
                Tuple.Create("Front 3/4", new Vector3(0.75f, 0.45f, 0.8f), Vector3.UnitY),
                Tuple.Create("Top", new Vector3(0, 1, 0), new Vector3(-1, 0, 0)),
                Tuple.Create("Rear 3/4", new Vector3(0.75f, 0.45f, -0.8f), Vector3.UnitY),
            };

            var sheet = new ArmourSheet
            {
                Title = tankName + " — armour",
                Subtitle = BuildSubtitle(),
                ThinnestArmor = scene.TankThinnestArmor,
                ThickestArmor = scene.TankThickestArmor,
                ThinnestSpaced = scene.TankThinnestSpacingArmor,
                ThickestSpaced = scene.TankThickestSpacingArmor,
                IsLive = vm.ModelView != null && vm.ModelView.IsLiveArmor,
                LiveShellText = DescribeLiveShell(vm.ModelView?.ActiveLiveArmorShell as Smellyriver.TankInspector.Graphics.Scene.LiveArmorShell),
            };
            if (scene.RegularArmorSpectrumStops != null)
                sheet.RegularStops = scene.RegularArmorSpectrumStops
                    .Select(st => new ArmourSheet.ColorStop { Offset = st.Offset, Color = System.Drawing.Color.FromArgb(st.Color.R, st.Color.G, st.Color.B) }).ToList();
            if (scene.SpacingArmorSpectrumStops != null)
                sheet.SpacedStops = scene.SpacingArmorSpectrumStops
                    .Select(st => new ArmourSheet.ColorStop { Offset = st.Offset, Color = System.Drawing.Color.FromArgb(st.Color.R, st.Color.G, st.Color.B) }).ToList();

            foreach (var view in views)
            {
                var pixels = scene.RenderOrthographicShot(size, size, view.Item2, view.Item3, viewWidth, center);
                sheet.Views.Add(new ArmourSheet.View { Label = view.Item1, Pixels = pixels, Width = size, Height = size });
            }

            sheet.Save(path);
        }

        private static string DescribeLiveShell(Smellyriver.TankInspector.Graphics.Scene.LiveArmorShell shell)
        {
            if (shell == null)
                return null;
            var text = string.IsNullOrEmpty(shell.Shooter) ? shell.ShellName : shell.Shooter + ", " + shell.ShellName;
            return $"{text} ({shell.P100:0} mm pen)";
        }

        private string BuildSubtitle()
        {
            var tank = this.ViewModel?.Tank;
            if (tank == null)
                return "";
            var parts = new List<string>();
            try
            {
                parts.Add("Tier " + ((Smellyriver.TankInspector.Modeling.ITankInfo)tank.Tank).Tier);
                if (tank.LoadedModules?.Turret?.Name != null)
                    parts.Add("turret: " + tank.LoadedModules.Turret.Name);
                if (tank.LoadedModules?.Gun?.Name != null)
                    parts.Add("gun: " + tank.LoadedModules.Gun.Name);
            }
            catch (Exception)
            {
            }
            parts.Add("same scale in every view");
            return string.Join("  ·  ", parts);
        }
    }
}
