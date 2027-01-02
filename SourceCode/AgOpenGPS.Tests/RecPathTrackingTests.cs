using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class RecPathTrackingTests
    {
        // 30 m straight, half a circle (radius 6 m) to the right, 40 m straight; the nose turned round for reverse
        private static List<CRecPathPt> UTurn(bool reverse)
        {
            var path = new List<CRecPathPt>();
            void Add(double e, double n, double h, double speed, bool work) =>
                path.Add(new CRecPathPt(e, n, reverse ? h + Math.PI : h, reverse ? -4 : speed, work));
            for (int i = 0; i < 30; i++) Add(0, i, 0, 10, true);
            for (int i = 0; i <= 18; i++)
            {
                double a = Math.PI * i / 18;
                Add(6 - 6 * Math.Cos(a), 30 + 6 * Math.Sin(a), a, 6, false);
            }
            for (int i = 1; i <= 40; i++) Add(12, 30 - i, Math.PI, 10, true);
            return path;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SteerAngle_StaysOnTheTurn(bool reverse)
        {
            List<CRecPathPt> path = UTurn(reverse);
            const double wheelbase = 2.8;
            double e = 0, n = 0, h = path[0].heading, wheels = 0, worst = 0;
            int a = 0;
            for (int tick = 0; tick < 2000 && a < path.Count - 3; tick++)
            {
                double best = double.MaxValue;
                int from = a;
                for (int i = from; i < Math.Min(from + 5, path.Count - 1); i++)
                {
                    double d = Math.Pow(e - path[i].easting, 2) + Math.Pow(n - path[i].northing, 2);
                    if (d < best) { best = d; a = i; }
                }
                double de = path[a + 1].easting - path[a].easting, dn = path[a + 1].northing - path[a].northing;
                double len = Math.Sqrt(de * de + dn * dn);
                double off = (dn * (e - path[a].easting) - de * (n - path[a].northing)) / len;
                double u = (de * (e - path[a].easting) + dn * (n - path[a].northing)) / (len * len);
                worst = Math.Max(worst, Math.Abs(off));

                double speed = Math.Abs(path[a].speed);
                double want = RecPathTracking.SteerAngle(path, a, u, off, h, 5.0, speed, wheelbase);
                wheels += Math.Max(-4, Math.Min(4, want - wheels));
                double step = path[a].speed / 36.0;
                h += step * Math.Tan(wheels * Math.PI / 180) / wheelbase;
                e += Math.Sin(h) * step;
                n += Math.Cos(h) * step;
            }
            Assert.That(a, Is.GreaterThanOrEqualTo(path.Count - 3));
            Assert.That(worst, Is.LessThan(0.45));
            Assert.That(e, Is.EqualTo(12).Within(0.05));
        }

        [Test]
        public void WorkFlagAhead_ChangesAtTheExactDistance()
        {
            List<CRecPathPt> path = UTurn(false);       // work ends at the point 30 m from the start
            Assert.That(RecPathTracking.WorkFlagAhead(path, 27, 2.9), Is.True);
            Assert.That(RecPathTracking.WorkFlagAhead(path, 27, 3.1), Is.False);
        }

        [Test]
        public void PartOfWidth_TurnsOnlyItsSectionsOn()
        {
            const string text = "$RecPath\r\n2\r\n1.000,2.000,0.000,10.0,True,-99,0.00\r\n1.000,3.000,0.000,10.0,True\r\n";
            List<CRecPathPt> path = AgOpenGPS.IO.RecPathFiles.Read(new System.IO.StringReader(text));
            bool[] On(CRecPathPt p)
            {
                var on = new bool[5];                       // five sections of 3 m
                for (int j = 0; j < 5; j++) on[j] = RecPathTracking.IsSectionInPart(p, -7.5 + (3 * j), -4.5 + (3 * j));
                return on;
            }
            Assert.That(path[0].IsPartOfWidth, Is.True);
            Assert.That(On(path[0]), Is.EqualTo(new[] { true, true, true, false, false }));   // the middle one lies half in it
            Assert.That(path[1].IsPartOfWidth, Is.False);
            Assert.That(On(path[1]), Is.EqualTo(new[] { true, true, true, true, true }));
        }

        [Test]
        public void PartOfWidth_IsSavedWithThePath()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RecPathPart_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var path = new List<CRecPathPt> { new CRecPathPt(1, 2, 0, 10, true) { WorkLeft = 0, WorkRight = CRecPathPt.NoLimit }, new CRecPathPt(1, 3, 0, 10, true) };
                AgOpenGPS.IO.RecPathFiles.Save(dir, path);
                List<CRecPathPt> read = AgOpenGPS.IO.RecPathFiles.Load(dir);
                Assert.That(read[0].WorkLeft, Is.EqualTo(0));
                Assert.That(read[0].WorkRight, Is.EqualTo(CRecPathPt.NoLimit));
                Assert.That(read[1].IsPartOfWidth, Is.False);
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }
    }
}
