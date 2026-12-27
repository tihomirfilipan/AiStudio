using System.Collections.Generic;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class WorkedPathTests
    {
        // three passes of 100 m, 3 m apart, with 10 m without work between them
        private static List<CRecPathPt> Path()
        {
            var path = new List<CRecPathPt>();
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i <= 100; i++) path.Add(new CRecPathPt(3 * k, i, 0, 10, true));
                for (int i = 1; i <= 10; i++) path.Add(new CRecPathPt((3 * k) + (i * 0.3), 100 + i, 0, 6, false));
            }
            return path;
        }

        // worked strip of a pass, 2.8 m wide
        private static List<vec3> Strip(int pass, double from, double to)
        {
            var strip = new List<vec3> { new vec3(27, 151, 160) };
            for (double n = from; n <= to; n += 2)
            {
                strip.Add(new vec3((3 * pass) - 1.4, n, 0));
                strip.Add(new vec3((3 * pass) + 1.4, n, 0));
            }
            return strip;
        }

        private const int EndOfFirst = 101;

        [Test]
        public void RestWorked_WhenAllLaterPassesAreWorked()
        {
            var patches = new List<List<vec3>> { Strip(1, 0, 98), Strip(2, 2, 100) };
            Assert.That(WorkedPath.IsRestWorked(Path(), EndOfFirst, patches), Is.True);
            Assert.That(WorkedPath.IsRestWorked(Path(), 0, patches), Is.False);
        }

        [Test]
        public void RestNotWorked_WhenAPassOrAPartOfItIsMissing()
        {
            Assert.That(WorkedPath.IsRestWorked(Path(), EndOfFirst, new List<List<vec3>> { Strip(1, 0, 100) }), Is.False);
            Assert.That(WorkedPath.IsRestWorked(Path(), EndOfFirst, new List<List<vec3>> { Strip(1, 0, 100), Strip(2, 0, 80) }), Is.False);
            Assert.That(WorkedPath.IsRestWorked(Path(), EndOfFirst, new List<List<vec3>>()), Is.False);
        }

        [Test]
        public void SameWork_WhenDrivenTheOtherWayRound()
        {
            List<CRecPathPt> turned = Path();
            turned.Reverse();
            Assert.That(WorkedPath.IsSameWork(Path(), turned, 0.6), Is.True);
            List<CRecPathPt> other = Path().GetRange(0, 230);
            Assert.That(WorkedPath.IsSameWork(Path(), other, 0.6), Is.False);
        }

        [Test]
        public void NoWorkLeft_IsNotWorked()
        {
            List<CRecPathPt> path = Path();
            Assert.That(WorkedPath.IsRestWorked(path, path.Count - 5, new List<List<vec3>> { Strip(0, 0, 100) }), Is.False);
        }

        [Test]
        public void OtherStart_IsTheSameFirstPassTheOtherWayRound()
        {
            // every pass the other way round, in the same order
            var other = new List<CRecPathPt>();
            for (int k = 0; k < 3; k++)
            {
                for (int i = 100; i >= 0; i--) other.Add(new CRecPathPt(3 * k, i, System.Math.PI, 10, true));
                for (int i = 1; i <= 10; i++) other.Add(new CRecPathPt((3 * k) + (i * 0.3), -i, System.Math.PI, 6, false));
            }
            Assert.That(WorkedPath.IsOtherStart(Path(), other, 8, 0.6), Is.True);
            Assert.That(WorkedPath.IsOtherStart(Path(), Path(), 8, 0.6), Is.False);
            // begins with the last pass
            other.Reverse(0, other.Count);
            Assert.That(WorkedPath.IsOtherStart(Path(), other, 8, 0.6), Is.False);
            Assert.That(WorkedPath.IsOtherStart(Path(), new List<CRecPathPt>(), 8, 0.6), Is.False);
        }
    }
}
