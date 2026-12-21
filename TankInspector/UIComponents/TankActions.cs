using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using log4net;
using Ookii.Dialogs.Wpf;
using Smellyriver.TankInspector.Export;
using Smellyriver.TankInspector.Graphics;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>Commands of the tech tree's right-click menu. Context menus live outside the visual tree, so these are static.</summary>
    internal static class TankActions
    {
        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

        private sealed class TankCommand : ICommand
        {
            private readonly Action<Tank> _execute;
            public TankCommand(Action<Tank> execute) { _execute = execute; }
            public event EventHandler CanExecuteChanged { add { CommandManager.RequerySuggested += value; } remove { CommandManager.RequerySuggested -= value; } }
            public bool CanExecute(object parameter) => true;
            public void Execute(object parameter)
            {
                if (!(parameter is Tank tank) || Owner == null)
                    return;
                try
                {
                    _execute(tank);
                }
                catch (Exception e)
                {
                    Log.Error("tank action failed", e);
                    MessageBox.Show(e.Message, "Tank Inspector", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        internal static MainWindowViewModel Owner { get; set; }

        public static ICommand OpenCommand { get; } = new TankCommand(Open);
        public static ICommand ToggleFavoriteCommand { get; } = new TankCommand(t => FavoriteTanks.Current.Toggle(t));
        public static ICommand CompareCommand { get; } = new TankCommand(Compare);
        public static ICommand ReferenceCommand { get; } = new TankCommand(SetReference);
        public static ICommand ExportModelCommand { get; } = new TankCommand(ExportModel);

        private static bool IsInHangar(Tank tank) => Owner.Hangar?.Tank?.Tank?.ColonFullKey == tank.ColonFullKey;

        private static void Open(Tank tank) => Owner.TankGallery.LoadTank(tank);

        /// <summary>Shows the tank in the hangar, keeping its modules if it's already there.</summary>
        private static void ShowInHangar(Tank tank)
        {
            if (IsInHangar(tank))
                Owner.TankGallery.Hide();
            else
                Owner.TankGallery.LoadTank(tank);
        }

        private static void Compare(Tank tank)
        {
            if (Owner.Hangar?.Tank == null)
                Owner.TankGallery.LoadTank(tank);    // the hangar needs a tank before other views can open
            else
                Owner.TankGallery.Hide();
            var compare = Owner.CompareViewModel;
            if (compare.CanAddTank && !compare.Columns.Any(c => c.Tank?.Tank?.ColonFullKey == tank.ColonFullKey))
            {
                var vm = Owner.Hangar.CreateCompareTank(tank);
                if (vm != null)
                    compare.AddTank(vm);
            }
            compare.Show();
        }

        private static void SetReference(Tank tank)
        {
            if (Owner.Hangar?.Tank == null)
            {
                Owner.TankGallery.LoadTank(tank);
                return;
            }
            Owner.Hangar.SelectSearchResultTankAsReferenceTank(tank);
            Owner.TankGallery.Hide();
        }

        private static bool _exporting;

        private static void ExportModel(Tank tank)
        {
            if (_exporting)
                return;
            ShowInHangar(tank);
            _exporting = true;

            // wait for the hangar to load the tank's models, then export what it shows (modules, 3D style)
            WaitForModels(tank, null, parts => ChooseStyleThenExport(tank, parts));
        }

        /// <summary>
        /// Polls until the hangar shows <paramref name="tank"/> with all four part models loaded (and, after a style
        /// change, models other than <paramref name="previous"/>), then calls <paramref name="ready"/> on the UI thread.
        /// </summary>
        private static void WaitForModels(Tank tank, Model[] previous, Action<List<TankModelExporter.Part>> ready)
        {
            var started = DateTime.Now;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (s, e) =>
            {
                var parts = GetParts(tank);
                if (parts == null || (previous != null && parts.Any(p => previous.Contains(p.Model))))
                {
                    if ((DateTime.Now - started).TotalSeconds > 90)
                    {
                        timer.Stop();
                        _exporting = false;
                        MessageBox.Show("The 3D model didn't load, so it couldn't be exported.", "Export 3D model", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    return;
                }
                timer.Stop();
                var tasks = parts.Select(p => p.Model.LoadingTask).Where(t => t != null).ToArray();
                Task.WhenAll(tasks).ContinueWith(_ =>
                    Application.Current.Dispatcher.BeginInvoke(new Action(() => ready(GetParts(tank) ?? parts))));
            };
            timer.Start();
        }

        /// <summary>Tanks with 3D styles: ask which one to export, switch the hangar to it, then export.</summary>
        private static void ChooseStyleThenExport(Tank tank, List<TankModelExporter.Part> parts)
        {
            try
            {
                var mv = Owner.Hangar?.ModelView;
                var styles = mv?.AvailableStyles;
                if (mv == null || styles == null || styles.Count < 2)
                {
                    FinishExport(tank, parts, null);
                    return;
                }

                var chosen = StyleChoiceWindow.Ask(tank.Name ?? tank.Key, styles, mv.SelectedStyle);
                if (chosen == null)
                {
                    _exporting = false;
                    return;
                }
                var styleName = chosen.ModelSet == null ? null : chosen.Name;
                if (chosen == mv.SelectedStyle)
                {
                    FinishExport(tank, parts, styleName);
                    return;
                }

                // the hangar switches to the chosen style (new part models); export once those have loaded
                var previous = parts.Select(p => p.Model).ToArray();
                mv.SelectedStyle = chosen;
                WaitForModels(tank, previous, styled => FinishExport(tank, styled, styleName));
            }
            catch (Exception e)
            {
                _exporting = false;
                Log.Error("model export failed", e);
                MessageBox.Show("Export failed: " + e.Message, "Export 3D model", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static List<TankModelExporter.Part> GetParts(Tank tank)
        {
            try
            {
                var mv = Owner.Hangar?.ModelView;
                if (mv == null || !IsInHangar(tank))
                    return null;
                var models = new[] { mv.Chassis, mv.Hull, mv.Turret, mv.Gun };
                if (models.Any(m => m == null))
                    return null;
                if (models.Any(m => m.TankObject?.ColonFullKey != tank.ColonFullKey))
                    return null;

                var hull = mv.HullPosition;
                var turret = mv.TurretPosition;
                var gun = mv.GunPosition;
                return new List<TankModelExporter.Part>
                {
                    new TankModelExporter.Part { Name = "Chassis", Model = mv.Chassis },
                    new TankModelExporter.Part { Name = "Hull", Model = mv.Hull, X = hull.X, Y = hull.Y, Z = hull.Z },
                    new TankModelExporter.Part { Name = "Turret", Model = mv.Turret, X = hull.X + turret.X, Y = hull.Y + turret.Y, Z = hull.Z + turret.Z },
                    new TankModelExporter.Part { Name = "Gun", Model = mv.Gun, X = hull.X + turret.X + gun.X, Y = hull.Y + turret.Y + gun.Y, Z = hull.Z + turret.Z + gun.Z },
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void FinishExport(Tank tank, List<TankModelExporter.Part> parts, string styleName)
        {
            try
            {
                if (parts.All(p => p.Model.Visual == null || p.Model.Primitive == null))
                {
                    MessageBox.Show("The 3D model didn't load, so it couldn't be exported.", "Export 3D model", MessageBoxButton.OK, MessageBoxImage.Warning);
                    _exporting = false;
                    return;
                }

                var tankName = (tank.Name ?? tank.Key) + (string.IsNullOrEmpty(styleName) ? "" : " - " + styleName);
                var dialog = new VistaSaveFileDialog
                {
                    Filter = "glTF binary for Blender (*.glb)|*.glb",
                    AddExtension = true,
                    DefaultExt = "glb",
                    CheckPathExists = true,
                    OverwritePrompt = true,
                    Title = "Export 3D model of " + tankName,
                };
                var filename = tankName + ".glb";
                foreach (var chr in Path.GetInvalidFileNameChars())
                    filename = filename.Replace(chr, '_');
                dialog.FileName = filename;
                if (dialog.ShowDialog() != true)
                {
                    _exporting = false;
                    return;
                }

                var includeArmor = MessageBox.Show(
                    "Also include the armor (collision) model?\n\nIt's added as a separate set of objects, coloured by thickness, which you can hide in Blender.",
                    "Export 3D model", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

                var path = dialog.FileName;
                var packages = Database.Current.PackageDatabase;
                Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                Task.Run(() =>
                {
                    var exporter = new TankModelExporter();
                    var data = exporter.Export(tankName, parts, includeArmor, packages);
                    File.WriteAllBytes(path, data);
                    return exporter.TextureCount;
                }).ContinueWith(t => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Mouse.OverrideCursor = null;
                    _exporting = false;
                    if (t.IsFaulted)
                    {
                        Log.Error("model export failed", t.Exception);
                        MessageBox.Show("Export failed: " + t.Exception?.GetBaseException().Message, "Export 3D model", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    var answer = MessageBox.Show(
                        $"Saved {Path.GetFileName(path)} ({t.Result} textures).\n\nIn Blender: File → Import → glTF 2.0 (.glb/.gltf).\n\nThe model belongs to Wargaming/Lesta: use it for your own renders, not for re-uploading.\n\nOpen the folder?",
                        "Export 3D model", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (answer == MessageBoxResult.Yes)
                    {
                        try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); }
                        catch (Exception) { }
                    }
                })));
            }
            catch (Exception e)
            {
                Mouse.OverrideCursor = null;
                _exporting = false;
                Log.Error("model export failed", e);
                MessageBox.Show("Export failed: " + e.Message, "Export 3D model", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>Exports the tank currently in the hangar (Ctrl+E in the hangar).</summary>
        internal static void ExportCurrentTank()
        {
            var tank = Owner?.Hangar?.Tank?.Tank as Tank;
            if (tank != null)
                ExportModelCommand.Execute(tank);
        }
    }
}
