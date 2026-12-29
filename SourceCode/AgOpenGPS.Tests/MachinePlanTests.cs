using System;
using System.IO;
using AgOpenGPS.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class MachinePlanTests
    {
        private string dir;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "MachinePlan_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(dir, true);

        private static MachinePlan Plan(string machine, string values, string path) =>
            new MachinePlan { Machine = machine, Values = values, Fence = MachinePlanFiles.FenceKey("1,2\n3,4\n"), RecPath = path };

        private MachinePlan Load(string machine, string values, string fence = "1,2\n3,4\n") =>
            MachinePlanFiles.Load(dir, machine, values, MachinePlanFiles.FenceKey(fence));

        [Test]
        public void EveryMachine_HasItsOwnPlan()
        {
            MachinePlanFiles.Save(dir, Plan("tractor - drill", "W3", "three"));
            MachinePlanFiles.Save(dir, Plan("tractor - sprayer 15/24", "W15", "fifteen"));
            Assert.That(Load("tractor - drill", "W3").RecPath, Is.EqualTo("three"));
            Assert.That(Load("tractor - sprayer 15/24", "W15").RecPath, Is.EqualTo("fifteen"));
            Assert.That(Load("tractor - plough", "W3"), Is.Null);
        }

        [Test]
        public void AnotherWidthOrBoundary_IsNotTaken()
        {
            MachinePlanFiles.Save(dir, Plan("a", "W3", "three"));
            Assert.That(Load("a", "W4"), Is.Null);
            Assert.That(Load("a", "W3", "1,2\n3,5\n"), Is.Null);
        }

        [Test]
        public void ActivePlan_IsFoundAgain()
        {
            Assert.That(MachinePlanFiles.LoadActive(dir), Is.Null);
            MachinePlan plan = Plan("a", "W3", "three");
            MachinePlanFiles.Save(dir, plan);
            MachinePlanFiles.SaveActive(dir, plan.Id);
            Assert.That(MachinePlanFiles.LoadActive(dir), Is.EqualTo(plan.Id));
            Assert.That(MachinePlanFiles.LoadById(dir, plan.Id).RecPath, Is.EqualTo("three"));
        }
    }
}
