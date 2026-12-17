using System;
using Smellyriver.TankInspector.Modeling;

namespace Smellyriver.TankInspector.Graphics.Scene
{
    /// <summary>The shell used by the Live armor view: who fires it, its type, caliber and penetration.</summary>
    public sealed class LiveArmorShell
    {
        public string Shooter { get; set; }
        public string ShellName { get; set; }
        public ShellType Type { get; set; }
        public double Caliber { get; set; }
        public double P100 { get; set; }
        public double P500 { get; set; }

        /// <summary>Penetration at the given distance (game rule: linear between 100 m and 500 m).</summary>
        public double PenetrationAt(double distance)
        {
            if (distance <= 100.0 || this.P500 <= 0.0)
                return this.P100;
            var t = Math.Min((distance - 100.0) / 400.0, 1.0);
            return this.P100 + (this.P500 - this.P100) * t;
        }

        public string Name => $"{this.ShellName} ({TypeName(this.Type)}, {this.P100:F0} mm)";

        public static string TypeName(ShellType type)
        {
            switch (type)
            {
                case ShellType.APCR: return "APCR";
                case ShellType.HEAT: return "HEAT";
                case ShellType.HE: return "HE";
                case ShellType.PremiumHE: return "HE";
                case ShellType.APHE: return "APHE";
                case ShellType.APFSDS: return "APFSDS";
                case ShellType.FLAME: return "Flame";
                default: return "AP";
            }
        }

        public override string ToString() => this.Name;
    }
}
