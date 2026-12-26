// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

namespace AgOpenWeb.Services.Tests;

[TestFixture]
public class AgOpenGpsFieldsZipTests
{
    private string _root = "";

    [SetUp] public void SetUp() => _root = Directory.CreateTempSubdirectory("fieldszip").FullName;
    [TearDown] public void TearDown() => Directory.Delete(_root, true);

    private static MemoryStream Zip(params string[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var entry in entries)
                using (var w = new StreamWriter(archive.CreateEntry(entry).Open())) w.Write(entry);
        stream.Position = 0;
        return stream;
    }

    [Test]
    public void The_fields_of_a_Fields_folder_are_copied()
    {
        var result = AgOpenGpsFieldsZip.Extract(Zip("Fields/Đurđa/Field.txt", "Fields/Đurđa/Boundary.txt", "Fields/Đurđa/Sections.txt",
            "Fields/Njiva 2/Field.txt", "Fields/notes.txt"), _root);
        Assert.That(result, Is.EqualTo((2, 0)));
        Assert.That(Directory.GetDirectories(_root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "Đurđa", "Njiva 2" }));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "Đurđa")).Select(Path.GetFileName), Is.EquivalentTo(new[] { "Field.txt", "Boundary.txt" }));
    }

    [Test]
    public void A_field_that_is_here_stays_as_it_is()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Njiva"));
        Assert.That(AgOpenGpsFieldsZip.Extract(Zip("Njiva/Field.txt"), _root), Is.EqualTo((0, 1)));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "Njiva")), Is.Empty);
    }

    [Test]
    public void Nothing_is_written_outside_the_fields_folder()
    {
        var inner = Directory.CreateDirectory(Path.Combine(_root, "Fields")).FullName;
        AgOpenGpsFieldsZip.Extract(Zip("../../evil/Field.txt", "a/../Field.txt", "../Field.txt"), inner);
        Assert.That(Directory.GetFileSystemEntries(_root).Select(Path.GetFileName), Is.EqualTo(new[] { "Fields" }));
    }
}
