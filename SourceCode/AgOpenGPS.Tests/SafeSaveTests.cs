using System;
using System.IO;
using AgOpenGPS.IO;
using NUnit.Framework;

namespace AgOpenGPS.Tests
{
    public class SafeSaveTests
    {
        private string dir;
        private string file;

        [SetUp]
        public void MakeFolder()
        {
            dir = Path.Combine(Path.GetTempPath(), "SafeSave_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            file = Path.Combine(dir, "TrackLines.txt");
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(dir, true);

        private static string Long(string text) => text + new string('x', 100);

        private void Save(string text) => FileIoUtils.SaveSafely(file, w => w.Write(text));

        [Test]
        public void Save_KeepsTheVersionBefore()
        {
            Save(Long("one"));
            Assert.That(File.Exists(file + ".bak"), Is.False);
            Save(Long("two"));
            Save(Long("three"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(Long("three")));
            Assert.That(File.ReadAllText(file + ".bak"), Is.EqualTo(Long("two")));
            Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(2));
        }

        [Test]
        public void SameContent_LeavesTheBackup()
        {
            Save(Long("one"));
            Save(Long("two"));
            Save(Long("two"));
            Assert.That(File.ReadAllText(file + ".bak"), Is.EqualTo(Long("one")));
        }

        [Test]
        public void EmptyFile_NeverReplacesAGoodBackup()
        {
            Save(Long("good"));
            Save("$TrackLines");
            Save(Long("new"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(Long("new")));
            Assert.That(File.ReadAllText(file + ".bak"), Is.EqualTo(Long("good")));
        }

        [Test]
        public void ErrorWhileWriting_LeavesTheOldFile()
        {
            Save(Long("one"));
            Assert.Throws<InvalidOperationException>(() => FileIoUtils.SaveSafely(file, w =>
            {
                w.Write("half");
                throw new InvalidOperationException();
            }));
            Assert.That(File.ReadAllText(file), Is.EqualTo(Long("one")));
            Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(1));
        }
    }
}
