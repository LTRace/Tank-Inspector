using System;
using System.Diagnostics.CodeAnalysis;

namespace Smellyriver.TankInspector.Modeling
{
    public enum ShellType
    {
        AP,
        APCR,
        HE,
        PremiumHE,
        HEAT,
        APHE,
        SMOKE,
        APFSDS,     // Mir Tankov (Lesta): armour-piercing fin-stabilized discarding sabot
        FLAME       // Mir Tankov (Lesta): flamethrower
    }

	internal static class ShellTypeExtensions
    {
        public static bool IsKineticShellType(this ShellType type)
        {
            switch (type)
            {
                case ShellType.HE:
                case ShellType.PremiumHE:
                case ShellType.SMOKE:
                case ShellType.FLAME:
                    return false;
                case ShellType.AP:
                case ShellType.APCR:
                case ShellType.APFSDS:
                case ShellType.APHE:
                case ShellType.HEAT:
                    return true;
                default:
                    throw new NotSupportedException();
            }
        }

        public static bool HasNormalizationEffect(this ShellType type)
        {
            switch (type)
            {
                case ShellType.HE:
                case ShellType.PremiumHE:
                case ShellType.HEAT:
                case ShellType.SMOKE:
                case ShellType.FLAME:
                    return false;
                case ShellType.AP:
                case ShellType.APCR:
                case ShellType.APFSDS:
                case ShellType.APHE:          
                    return true;
                default:
                    throw new NotSupportedException();
            }
        }

        public static double BasicNormalization(this ShellType type)
        {
            switch (type)
            {
                case ShellType.HE:
                case ShellType.PremiumHE:
                case ShellType.HEAT:
                case ShellType.SMOKE:
                case ShellType.FLAME:
                    return 0.0;
                case ShellType.AP:
                case ShellType.APHE:
                    return 5.0;
                case ShellType.APCR:
                case ShellType.APFSDS:
                    return 2.0;
                default:
                    throw new NotSupportedException();
            }
        }

        public static double RicochetAngle(this ShellType type)
        {
            switch (type)
            {
                case ShellType.SMOKE:
                    return 0.0;
                case ShellType.HE:  
                case ShellType.PremiumHE:
                case ShellType.FLAME:
                    return 90.0;
                case ShellType.HEAT:
                    return 85.0;
                case ShellType.AP:
                case ShellType.APHE:
                case ShellType.APCR:
                case ShellType.APFSDS:
                    return 70.0;
                default:
                    throw new NotSupportedException();
            }
        }        
    }
}
