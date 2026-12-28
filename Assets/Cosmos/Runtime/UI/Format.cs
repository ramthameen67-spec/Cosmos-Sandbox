using System;
using System.Globalization;
using Cosmos.Simulation;

namespace Cosmos.Runtime
{
    /// <summary>Human-readable units for the inspector and HUD.</summary>
    public static class Format
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Sci(double v)
        {
            if (v == 0.0) return "0";
            int exp = (int)Math.Floor(Math.Log10(Math.Abs(v)));
            double m = v / Math.Pow(10.0, exp);
            return m.ToString("0.00", Inv) + " × 10^" + exp;
        }

        public static string Num(double v)
        {
            double a = Math.Abs(v);
            if (a >= 1e6 || (a > 0.0 && a < 1e-3)) return Sci(v);
            if (a >= 1000.0) return v.ToString("N0", Inv);
            if (a >= 100.0) return v.ToString("0", Inv);
            if (a >= 10.0) return v.ToString("0.0", Inv);
            if (a >= 1.0) return v.ToString("0.00", Inv);
            return v.ToString("0.000", Inv);
        }

        public static string Mass(double kg)
        {
            if (kg >= 0.05 * PhysicalConstants.SolarMass) return Num(kg / PhysicalConstants.SolarMass) + " Suns";
            if (kg >= 0.1 * PhysicalConstants.JupiterMass) return Num(kg / PhysicalConstants.JupiterMass) + " Jupiters";
            if (kg >= 0.001 * PhysicalConstants.EarthMass) return Num(kg / PhysicalConstants.EarthMass) + " Earths";
            return Sci(kg) + " kg";
        }

        public static string Radius(double m)
        {
            if (m >= 0.08 * PhysicalConstants.SolarRadius) return Num(m / PhysicalConstants.SolarRadius) + " solar radii";
            if (m >= 1000.0) return (m / 1000.0).ToString("N0", Inv) + " km";
            return Num(m) + " m";
        }

        public static string Distance(double m)
        {
            if (double.IsInfinity(m) || double.IsNaN(m)) return "-";
            if (m < 1e9) return (m / 1000.0).ToString("N0", Inv) + " km";
            if (m < 0.1 * PhysicalConstants.AU) return Num(m / 1e9) + " million km";
            if (m < 2000.0 * PhysicalConstants.AU) return Num(m / PhysicalConstants.AU) + " AU";
            return Num(m / PhysicalConstants.LightYear) + " ly";
        }

        public static string Duration(double s)
        {
            if (double.IsInfinity(s) || double.IsNaN(s)) return "-";
            double a = Math.Abs(s);
            if (a < 60.0) return Num(s) + " s";
            if (a < 3600.0) return Num(s / 60.0) + " min";
            if (a < 2.0 * 86400.0) return Num(s / 3600.0) + " hours";
            if (a < 2.0 * PhysicalConstants.SecondsPerYear) return Num(s / 86400.0) + " days";
            return Num(s / PhysicalConstants.SecondsPerYear) + " years";
        }

        /// <summary>Simulated time passing per real second.</summary>
        public static string Rate(double simPerSecond)
        {
            double a = simPerSecond;
            if (a >= PhysicalConstants.SecondsPerYear) return Num(a / PhysicalConstants.SecondsPerYear) + " years/s";
            if (a >= 86400.0) return Num(a / 86400.0) + " days/s";
            if (a >= 3600.0) return Num(a / 3600.0) + " hours/s";
            if (a >= 60.0) return Num(a / 60.0) + " min/s";
            return Num(a) + " s/s";
        }

        public static string Speed(double metresPerSecond)
        {
            return metresPerSecond >= 1000.0 ? Num(metresPerSecond / 1000.0) + " km/s" : Num(metresPerSecond) + " m/s";
        }

        public static string Temperature(double kelvin)
        {
            return kelvin.ToString("N0", Inv) + " K (" + (kelvin - 273.15).ToString("N0", Inv) + " °C)";
        }

        public static string Energy(double joules)
        {
            string s = Sci(joules) + " J";
            if (joules > 4.2e21) s += " (" + Num(joules / 4.2e23) + "× Chicxulub)";
            return s;
        }
    }
}
