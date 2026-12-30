using System;

namespace Cosmos.Simulation
{
    /// <summary>SI constants and reference values (IAU nominal / CODATA, rounded). All simulation state is SI.</summary>
    public static class PhysicalConstants
    {
        public const double G = 6.67430e-11;                 // m^3 kg^-1 s^-2
        public const double SpeedOfLight = 299792458.0;      // m/s
        public const double StefanBoltzmann = 5.670374419e-8;// W m^-2 K^-4

        public const double AU = 1.495978707e11;             // m
        public const double LightYear = 9.4607304725808e15;  // m
        public const double Parsec = 3.0856775814913673e16;  // m

        public const double SolarMass = 1.98847e30;          // kg
        public const double SolarRadius = 6.957e8;           // m
        public const double SolarLuminosity = 3.828e26;      // W
        public const double SolarTemperature = 5772.0;       // K
        public const double SolarConstantAtEarth = 1361.0;   // W/m^2

        public const double EarthMass = 5.9722e24;           // kg
        public const double EarthRadius = 6.371e6;           // m (mean)
        public const double JupiterMass = 1.89813e27;        // kg
        public const double JupiterRadius = 6.9911e7;        // m (volumetric mean)

        public const double SecondsPerHour = 3600.0;
        public const double SecondsPerDay = 86400.0;
        public const double SecondsPerYear = 31557600.0;     // Julian year

        public const double DegToRad = Math.PI / 180.0;
        public const double RadToDeg = 180.0 / Math.PI;
    }
}
