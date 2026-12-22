using NINA.Core.Utility;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugins.PolarAlignment {

    /// <summary>
    /// A position the mount is expected to point at for one of the three reference measurements.
    /// Azimuth is measured from north through east. The hour angle is zero on the upper meridian and positive
    /// towards the west. It is not wrapped, so two positions of one sweep can be compared directly.
    /// </summary>
    public record MeasurementPosition(int Number, double AltitudeDegrees, double AzimuthDegrees, double HourAngleDegrees);

    /// <summary>
    /// Predicts where the automatic sweep around the right ascension axis will point and compares it with the horizon
    /// and the meridian. The prediction assumes a mount that is already roughly polar aligned, ignores refraction and
    /// leaves out the sky rotation during the measurements (15° per hour).
    /// </summary>
    public static class MeasurementPositionCheck {

        /// <summary>
        /// A sweep that starts or ends this close to the meridian does not count as crossing it.
        /// </summary>
        private const double MeridianToleranceDegrees = 0.05;

        /// <summary>
        /// Returns the start position followed by one position per sweep. A sweep to the east increases the right
        /// ascension and therefore decreases the hour angle, at constant declination.
        /// </summary>
        public static IReadOnlyList<MeasurementPosition> Predict(double altitudeDegrees,
                                                                double azimuthDegrees,
                                                                double latitudeDegrees,
                                                                double sweepDistanceDegrees,
                                                                bool eastDirection,
                                                                int sweeps = 2,
                                                                int firstNumber = 1) {
            var (hourAngle, declination) = ToEquatorial(altitudeDegrees, azimuthDegrees, latitudeDegrees);
            var step = eastDirection ? -sweepDistanceDegrees : sweepDistanceDegrees;

            var positions = new List<MeasurementPosition> {
                new MeasurementPosition(firstNumber, altitudeDegrees, CoreUtil.EuclidianModulus(azimuthDegrees, 360), hourAngle)
            };
            for (var i = 1; i <= sweeps; i++) {
                var nextHourAngle = hourAngle + i * step;
                var (altitude, azimuth) = ToHorizontal(nextHourAngle, declination, latitudeDegrees);
                positions.Add(new MeasurementPosition(firstNumber + i, altitude, azimuth, nextHourAngle));
            }
            return positions;
        }

        /// <summary>
        /// Describes every position that lies below the horizon. A custom horizon can raise the limit above 0° but
        /// never lower it.
        /// </summary>
        public static IReadOnlyList<string> FindPositionsBelowHorizon(IEnumerable<MeasurementPosition> positions, Func<double, double> horizonAltitude) {
            var issues = new List<string>();
            foreach (var position in positions) {
                var horizon = Math.Max(0, horizonAltitude?.Invoke(position.AzimuthDegrees) ?? 0);
                if (position.AltitudeDegrees < horizon) {
                    issues.Add($"Measurement point {position.Number} is expected below the horizon: altitude {position.AltitudeDegrees:0.0}° at azimuth {position.AzimuthDegrees:0.0}°, where the horizon is at {horizon:0.0}°.");
                }
            }
            return issues;
        }

        /// <summary>
        /// Describes the first sweep that crosses the meridian, either above or below the pole. Returns null when no
        /// sweep does.
        /// </summary>
        public static string FindMeridianCrossing(IReadOnlyList<MeasurementPosition> positions) {
            for (var i = 1; i < positions.Count; i++) {
                var low = Math.Min(positions[0].HourAngleDegrees, positions[i].HourAngleDegrees) + MeridianToleranceDegrees;
                var high = Math.Max(positions[0].HourAngleDegrees, positions[i].HourAngleDegrees) - MeridianToleranceDegrees;
                if (low < high && Math.Ceiling(low / 180) * 180 <= high) {
                    return $"The mount is expected to cross the meridian on the way to measurement point {positions[i].Number}.";
                }
            }
            return null;
        }

        private static (double HourAngle, double Declination) ToEquatorial(double altitudeDegrees, double azimuthDegrees, double latitudeDegrees) {
            var (sinAlt, cosAlt) = SinCos(altitudeDegrees);
            var (sinAz, cosAz) = SinCos(azimuthDegrees);
            var (sinLat, cosLat) = SinCos(latitudeDegrees);

            var towardsEquator = sinAlt * cosLat - cosAlt * cosAz * sinLat;
            var towardsWest = -cosAlt * sinAz;
            var towardsNorthPole = sinAlt * sinLat + cosAlt * cosAz * cosLat;
            return (ToDegrees(Math.Atan2(towardsWest, towardsEquator)), ToDegrees(Math.Atan2(towardsNorthPole, Hypotenuse(towardsEquator, towardsWest))));
        }

        private static (double Altitude, double Azimuth) ToHorizontal(double hourAngleDegrees, double declinationDegrees, double latitudeDegrees) {
            var (sinHa, cosHa) = SinCos(hourAngleDegrees);
            var (sinDec, cosDec) = SinCos(declinationDegrees);
            var (sinLat, cosLat) = SinCos(latitudeDegrees);

            var north = sinDec * cosLat - cosDec * cosHa * sinLat;
            var east = -cosDec * sinHa;
            var up = sinDec * sinLat + cosDec * cosHa * cosLat;
            return (ToDegrees(Math.Atan2(up, Hypotenuse(north, east))), CoreUtil.EuclidianModulus(ToDegrees(Math.Atan2(east, north)), 360));
        }

        private static (double Sin, double Cos) SinCos(double degrees) => Math.SinCos(degrees * Math.PI / 180);

        private static double ToDegrees(double radians) => radians * 180 / Math.PI;

        private static double Hypotenuse(double a, double b) => Math.Sqrt(a * a + b * b);
    }
}
