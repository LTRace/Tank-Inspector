using System;
using System.IO;
using System.Text.RegularExpressions;
using Smellyriver.TankInspector.Modeling;
using Smellyriver.TankInspector.IO;
using Smellyriver.TankInspector.UIComponents;
using System.Threading.Tasks;
using log4net;
using System.Reflection;

namespace Smellyriver.TankInspector.Graphics
{
	internal class Model : NotificationObject
    {
        public Task LoadingTask { get; set; }

        public ModelVisual Visual { get; private set; }

        public ModelPrimitive Primitive { get; private set; }

        public ModelVisual CollisionVisual { get; private set; }

        public ModelPrimitive CollisionPrimitive { get; private set; }

        private readonly ITankObject _tankObject;

        private readonly ModelViewModel _modelViewerViewModel;

        public Database Database => _modelViewerViewModel.Database;

	    public string ModelName => _tankObject.ShortName;

	    public IHasArmor ArmorObject => (IHasArmor)_tankObject;

	    public IHasModel ModelObject => (IHasModel)_tankObject;

	    public ITank TankObject => (ITank)ModuleViewModel.Owner.Tank;


	    public ModuleViewModel ModuleViewModel { get; }

        public enum ModelType
        {
            Undamaged,
            Collision,
            Destroyed,
            Exploded,
        };

        private static readonly ILog Log = SafeLog.GetLogger(MethodBase.GetCurrentMethod().DeclaringType.Name);

        /// <summary>One retry for transient failures (e.g. memory pressure while several parts load at once).</summary>
        private static T WithRetry<T>(Func<T> load)
        {
            try
            {
                return load();
            }
            catch (FileNotFoundException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Info("model load failed, retrying once: " + ex.Message);
                GC.Collect();
                return load();
            }
        }

        private PackageStream OpenVisualFile(string modelFile)
        {
            var visualFile = Path.ChangeExtension(modelFile, ".visual");    // pre 10.0
            if (!PackageStream.IsFileExisted(this.Database.PackageDatabase, visualFile))
                visualFile = Path.ChangeExtension(modelFile, ".visual_processed");  // post 10.0

            return new PackageStream(this.Database.PackageDatabase, visualFile);
        }

        private PackageStream OpenPrimitiveFile(string modelFile)
        {
            var primitiveFile = Path.ChangeExtension(modelFile, ".primitives");    // pre 10.0
            if (!PackageStream.IsFileExisted(this.Database.PackageDatabase, primitiveFile))
                primitiveFile = Path.ChangeExtension(modelFile, ".primitives_processed");  // post 10.0

            // some 3D styles (Snow Leopard, Kursk Battle, Winged Hussar...) only re-texture the tank: their _skins
            // folder has its own .visual but shares the geometry of the normal model
            if (!PackageStream.IsFileExisted(this.Database.PackageDatabase, primitiveFile))
            {
                var baseFile = Regex.Replace(primitiveFile.Replace('\\', '/'), "/_skins/[^/]+/", "/", RegexOptions.IgnoreCase);
                if (baseFile != primitiveFile && PackageStream.IsFileExisted(this.Database.PackageDatabase, baseFile))
                    primitiveFile = baseFile;
            }

            return new PackageStream(this.Database.PackageDatabase, primitiveFile);
        }


        public Model(ModelViewModel modelViewerViewModel, ITankObject tankObject, ModuleViewModel moduleViewModel)
        {
            ModuleViewModel = moduleViewModel;
            _modelViewerViewModel = modelViewerViewModel;
            _tankObject = tankObject;
            DispatchUniqueProperty();

            var model = this.ModelObject.Model.GetUndamaged(modelViewerViewModel?.ModelSet);

            LoadingTask = Task.Factory.StartNew(() =>
            {
                try
                {
                    using (Diagnostics.PotentialExceptionRegion)
                    {
                        this.Visual = Model.WithRetry(() =>
                        {
                            using (var visualStream = this.OpenVisualFile(model))
                                return ModelVisual.ReadFrom(visualStream);
                        });
                    }
                }
                catch (Exception e)
                {
                    Log.Info("exception occurred when load visual", e);
                }
            }).ContinueWith((_) =>
            {
                try
                {
                    using (Diagnostics.PotentialExceptionRegion)
                    {
                        if (this.Visual != null)
                        {
                            this.Primitive = Model.WithRetry(() =>
                            {
                                using (var modelStream = this.OpenPrimitiveFile(model))
                                    return ModelPrimitive.ReadFrom(modelStream, this.Visual, false);
                            });
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Info("exception occurred when load primitive", e);
                }
            });


            var collisionModel = this.ModelObject.Model.Collision;
            var collisionFromHavok = false;

            LoadingTask = LoadingTask.ContinueWith((_) =>
            {
                try
                {
                    using (Diagnostics.PotentialExceptionRegion)
                    {
                        // WoT 1.2x+: the collision .visual/.primitives files are gone; armour is in a Havok file
                        // next to where the .model used to be (collision_client/Hull.havok)
                        var havokFile = collisionModel == null ? null : Path.ChangeExtension(collisionModel, ".havok");
                        if (havokFile != null && PackageStream.IsFileExisted(this.Database.PackageDatabase, havokFile))
                        {
                            byte[] havokData;
                            using (var havokStream = new PackageStream(this.Database.PackageDatabase, havokFile))
                            using (var buffer = new MemoryStream())
                            {
                                havokStream.CopyTo(buffer);
                                havokData = buffer.ToArray();
                            }

                            HavokCollisionModel.Build(havokData, out ModelVisual havokVisual, out ModelPrimitive havokPrimitive);
                            this.AssignArmor(havokVisual);
                            this.CollisionPrimitive = havokPrimitive;
                            this.CollisionVisual = havokVisual;
                            collisionFromHavok = true;
                            return;
                        }

                        using (var visualStream = this.OpenVisualFile(collisionModel))
                        {
                            var collisionVisual = ModelVisual.ReadFrom(visualStream);
                            this.AssignArmor(collisionVisual);
                            this.CollisionVisual = collisionVisual;
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Info("exception occurred when load collision visual", e);
                }
            }).ContinueWith((_) =>
            {
                try
                {
                    using (Diagnostics.PotentialExceptionRegion)
                    {
                        if (this.CollisionVisual != null && !collisionFromHavok)
                        {
                            using (var modelStream = OpenPrimitiveFile(collisionModel))
                            {
                                this.CollisionPrimitive = ModelPrimitive.ReadFrom(modelStream, CollisionVisual, true);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Info("exception occurred when load collision primitive", e);
                }
            });
        }

        /// <summary>Links each armour group (material identifier "armor_7", "gun", ...) to the part's armour values.</summary>
        private void AssignArmor(ModelVisual collisionVisual)
        {
            foreach (var renderSet in collisionVisual.RenderSets)
            {
                foreach (var groupKv in renderSet.Geometry.ModelPrimitiveGroups)
                {
                    var material = groupKv.Value.Material;
                    material.ShowArmor = true;

                    if (ArmorObject?.Armor != null && ArmorObject.Armor.TryGetArmorValue(material.Identifier, out ArmorGroup armor))
                        material.Armor = armor;
                    else
                        material.Armor = new ArmorGroup();
                }
            }
        }

        private void DispatchUniqueProperty()
        {
            if (_tankObject is Chassis)
            {
                var chassis = (Chassis)_tankObject;
                _modelViewerViewModel.HullPosition = chassis.HullPosition.ToPoint3D();
            }
            else if (_tankObject is Hull)
            {
                var hull = (Hull)_tankObject;
                _modelViewerViewModel.TurretPosition = hull.TurretPosition.ToPoint3D();
            }
            else if (_tankObject is Turret)
            {
                var turret = (Turret)_tankObject;
                _modelViewerViewModel.GunPosition = turret.GunPosition.ToPoint3D();
            }
        }
    }
}
