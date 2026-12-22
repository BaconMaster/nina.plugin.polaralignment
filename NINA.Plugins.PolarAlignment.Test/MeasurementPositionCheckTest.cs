using FluentAssertions;
using NUnit.Framework;

namespace NINA.Plugins.PolarAlignment.Test {
    [TestFixture]
    public class MeasurementPositionCheckTest {

        /// <summary>
        /// Rotates the start vector around the celestial pole with Rodrigues' formula, which is a
        /// different route to the same points than the hour angle formulas.
        /// </summary>
        [TestCase(50, 1, 48, 10, true)]
        [TestCase(50, 1, 48, 10, false)]
        [TestCase(35, 300, 48, 25, true)]
        [TestCase(20, 120, 5, 30, false)]
        [TestCase(37, 181, -35, 10, true)]
        [TestCase(37, 181, -35, 10, false)]
        [TestCase(60, 45, -35, 20, true)]
        public void Predict_MatchesRotationAroundTheCelestialPole(double altitude, double azimuth, double latitude, double distance, bool east) {
            var axis = Unit(latitude, 0);
            var start = Unit(altitude, azimuth);

            var positions = MeasurementPositionCheck.Predict(altitude, azimuth, latitude, distance, east);

            positions.Should().HaveCount(3);
            for (var i = 0; i < positions.Count; i++) {
                // The sky turns westwards, which is a negative rotation around the north celestial pole.
                var angle = (east ? 1 : -1) * i * distance * Math.PI / 180;
                var expected = Rotate(start, axis, angle);
                var actual = Unit(positions[i].AltitudeDegrees, positions[i].AzimuthDegrees);
                for (var c = 0; c < 3; c++) {
                    actual[c].Should().BeApproximately(expected[c], 1e-9);
                }
            }
        }

        [Test]
        public void Predict_EastSweepFromTheUpperMeridianLowersTheMountOnTheEastSide() {
            var east = MeasurementPositionCheck.Predict(60, 180, 48, 30, true);
            var west = MeasurementPositionCheck.Predict(60, 180, 48, 30, false);

            east[2].AzimuthDegrees.Should().BeInRange(0, 180);
            west[2].AzimuthDegrees.Should().BeInRange(180, 360);
            east[2].AltitudeDegrees.Should().BeLessThan(60);
            west[2].AltitudeDegrees.Should().BeApproximately(east[2].AltitudeDegrees, 1e-9);
        }

        [Test]
        public void FindPositionsBelowHorizon_UsesTheCustomHorizonAtTheAzimuthOfEachPoint() {
            var positions = new[] {
                new MeasurementPosition(1, 30, 10, 0),
                new MeasurementPosition(2, 25, 20, 0),
                new MeasurementPosition(3, 20, 30, 0)
            };

            var issues = MeasurementPositionCheck.FindPositionsBelowHorizon(positions, azimuth => azimuth == 20 ? 26 : 10);

            issues.Should().ContainSingle().Which.Should().StartWith("Measurement point 2 ");
        }

        [Test]
        public void FindPositionsBelowHorizon_NeverAllowsLessThanZeroAltitude() {
            var positions = new[] { new MeasurementPosition(1, -1, 10, 0), new MeasurementPosition(2, 1, 10, 0) };

            MeasurementPositionCheck.FindPositionsBelowHorizon(positions, null).Should().ContainSingle();
            MeasurementPositionCheck.FindPositionsBelowHorizon(positions, _ => -5).Should().ContainSingle();
        }

        [TestCase(true, null)]
        [TestCase(false, 2)]
        public void FindMeridianCrossing_FromTheDefaultStartOnlyHappensTowardsTheWest(bool east, int? crossingPoint) {
            // 1° east of the pole and 2° above it is an hour angle of about -18° at this latitude
            AssertCrossing(MeasurementPositionCheck.Predict(50, 1, 48, 20, east), crossingPoint);
        }

        [TestCase(-15, -5, 5, 3)]
        [TestCase(-5, 5, 15, 2)]
        [TestCase(5, 15, 25, null)]
        [TestCase(175, 185, 195, 2)]
        [TestCase(-165, -175, -185, 3)]
        [TestCase(0, 10, 20, null)]
        [TestCase(0, -10, -20, null)]
        [TestCase(-20, -10, 0, null)]
        public void FindMeridianCrossing_ReportsTheFirstSweepThatCrosses(double first, double second, double third, int? crossingPoint) {
            AssertCrossing(new[] {
                new MeasurementPosition(1, 45, 0, first),
                new MeasurementPosition(2, 45, 0, second),
                new MeasurementPosition(3, 45, 0, third)
            }, crossingPoint);
        }

        private static void AssertCrossing(IReadOnlyList<MeasurementPosition> positions, int? crossingPoint) {
            var crossing = MeasurementPositionCheck.FindMeridianCrossing(positions);
            if (crossingPoint == null) {
                crossing.Should().BeNull();
            } else {
                crossing.Should().EndWith($"measurement point {crossingPoint}.");
            }
        }

        /// <summary>Unit vector with north, west and up as its right-handed axes.</summary>
        private static double[] Unit(double altitude, double azimuth) {
            var (sinAlt, cosAlt) = Math.SinCos(altitude * Math.PI / 180);
            var (sinAz, cosAz) = Math.SinCos(azimuth * Math.PI / 180);
            return new[] { cosAlt * cosAz, -cosAlt * sinAz, sinAlt };
        }

        private static double[] Rotate(double[] v, double[] k, double angle) {
            var (sin, cos) = Math.SinCos(angle);
            var dot = v[0] * k[0] + v[1] * k[1] + v[2] * k[2];
            var cross = new[] { k[1] * v[2] - k[2] * v[1], k[2] * v[0] - k[0] * v[2], k[0] * v[1] - k[1] * v[0] };
            return Enumerable.Range(0, 3).Select(i => v[i] * cos + cross[i] * sin + k[i] * dot * (1 - cos)).ToArray();
        }
    }
}
