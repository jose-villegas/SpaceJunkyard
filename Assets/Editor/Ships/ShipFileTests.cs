using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Ships
{
    public class ShipFileTests
    {
        private string _folder;
        private string _path;
        private DesignLibrary _library;

        [SetUp]
        public void CreateFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "sj-files-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _path = Path.Combine(_folder, "draft.json");
            _library = new DesignLibrary(Path.Combine(_folder, "Designs"), ShipBlueprintTests.Catalog());
        }

        [TearDown]
        public void DeleteFolder()
        {
            Directory.Delete(_folder, true);
        }

        [Test]
        public void InterruptedWritesNeverBecomeRowsOrTouchTheOldDraft()
        {
            File.WriteAllText(_path, "old");
            File.WriteAllText(_path + ".tmp", "older");
            Assert.IsEmpty(_library.List());
            var file = Create("One");
            File.WriteAllText(file.Path + ".tmp", "{");
            File.WriteAllText(_library.NewPath() + ".tmp", file.Snapshot);
            Assert.AreEqual("One", _library.List().Single().Name);
            CollectionAssert.AreEqual(new[] { file.Path }, Directory.GetFiles(Path.GetDirectoryName(file.Path)));
            Assert.AreEqual("old", File.ReadAllText(_path));
            Assert.AreEqual("older", File.ReadAllText(_path + ".tmp"));
        }

        [Test]
        public void NamesBelongToOneDesignAndRenameKeepsTheSavedParts()
        {
            var first = Create("  Cafe\u0301 ");
            Assert.AreEqual("Caf\u00e9", first.Name);
            Assert.AreEqual("Caf\u00e9 2", _library.Propose(first.Name));
            var ship = ShipBlueprintTests.Mochi();
            foreach (var (name, reason) in new[]
                     {
                         (" ", DesignFault.Blank), ("MoCHI", DesignFault.Used), ("CAF\u00c9", DesignFault.Used),
                         ("X\nY", DesignFault.Control), (new string('\u00e9', 31), DesignFault.TooLong)
                     })
            {
                ship.Name = name;
                Assert.AreEqual(reason, _library.SaveNew(_library.NewPath(), ship).Fault);
            }
            var other = Create(new string('x', 61));
            Assert.AreEqual(DesignFault.Used, _library.Rename(other, first.Name).Fault);
            var edited = _library.Load(first).Ship;
            edited.Parts.RemoveAt(1);
            var renamed = _library.Rename(first, "CAF\u00c9").File;
            Assert.AreEqual(first.Path, renamed.Path);
            Assert.AreEqual("CAF\u00c9", renamed.Name);
            Assert.AreEqual(edited.Parts.Count + 1, _library.Load(renamed).Ship.Parts.Count);
            Assert.AreEqual(DesignFault.Changed, _library.Replace(first, edited).Fault);
            Assert.AreEqual(DesignFault.Changed, _library.Delete(first).Fault);
        }

        [Test]
        public void SavingTheExampleTwiceKeepsItsFirstFreeName()
        {
            var ship = ShipBlueprintTests.Mochi();
            var path = _library.NewPath();
            Assert.AreEqual("Mochi 2", _library.SaveNew(path, ship, propose: true).File.Name);
            ship.Parts.RemoveAt(1);
            Assert.AreEqual("Mochi 2", _library.Save(path, ship, propose: true).File.Name);
            ship.Name = "Another";
            Assert.AreEqual("Mochi 2", _library.Save(path, ship, propose: true).File.Name, "Only Rename changes it");
        }

        [Test]
        public void HundredsOfDesignsAreListedAndAllTheirNamesAreReserved()
        {
            const int Count = 320;
            Directory.CreateDirectory(Path.GetDirectoryName(_library.NewPath()));
            var ship = ShipBlueprintTests.Mochi();
            var names = Enumerable.Range(1, Count).Select(i => $"Tug {i}").ToArray();
            foreach (var name in names)
            {
                ship.Name = name;
                File.WriteAllText(_library.NewPath(), JsonUtility.ToJson(ship));
            }
            var rows = _library.List();
            CollectionAssert.AreEquivalent(names, rows.Select(row => row.Name));
            ship.Name = "tUG 319";
            var taken = _library.SaveNew(_library.NewPath(), ship);
            Assert.AreEqual(DesignFault.Used, taken.Fault);
            Assert.AreEqual(rows.Single(row => row.Name == "Tug 319").Path, taken.File.Path);
            Assert.AreEqual("Tug 321", _library.Propose("Tug"));
            Assert.AreEqual("Tug 321", _library.Propose("Tug 7"), "One number is enough");
            Assert.AreEqual(new string('\u00e9', 29) + " 2", _library.Propose(new string('\u00e9', 30)), "It still fits the flight");
        }

        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void BrokenAndBusyFilesStayListedAndOnlyTheConfirmedTargetChanges()
        {
            var source = Create("Source");
            var broken = Create("Broken");
            File.WriteAllText(broken.Path, "{\"Name\":\"Broken\",");
            var newer = Create("Future");
            File.WriteAllText(newer.Path, "{\"Version\":99,\"Name\":\"Future\"}");
            var busy = Create("Busy");
            using (new FileStream(busy.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var rows = _library.List();
                Assert.AreEqual(4, rows.Count);
                Assert.AreEqual(ShipFault.Newer, rows.Single(row => row.Path == newer.Path).Inspect().Fault);
                Assert.IsTrue(rows.Single(row => row.Path == busy.Path).Busy);
                var ship = _library.Load(source).Ship;
                Assert.AreEqual(DesignFault.Busy, _library.Replace(busy, ship).Fault);
                ship.Name = "Extra";
                Assert.AreEqual(DesignFault.Busy, _library.SaveNew(_library.NewPath(), ship).Fault);
                var target = rows.Single(row => row.Path == broken.Path).Inspect();
                Assert.AreEqual(ShipFault.Damaged, target.Fault);
                Assert.AreEqual("Broken", _library.Replace(target, ship).File.Name);
                Assert.AreEqual(source.Snapshot, File.ReadAllText(source.Path));
            }
            Assert.AreEqual(DesignFault.None, _library.Rename(source, "New").Fault);
        }

        private ShipFile Create(string name)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = name;
            var result = _library.SaveNew(_library.NewPath(), ship);
            Assert.AreEqual(DesignFault.None, result.Fault);
            return result.File;
        }

        private static IEnumerable<TestCaseData> Files()
        {
            var good = JsonUtility.ToJson(ShipBlueprintTests.Mochi());
            var newer = good.Replace("\"Version\":2", "\"Version\":3");
            yield return Case("A good ship", good, ShipFault.None, "Mochi");
            yield return Case("A newer version", newer, ShipFault.Newer, "Mochi");
            yield return Case("A newer version with a new part", newer.Replace("hold.standard", "hold.gone"), ShipFault.Newer, "Mochi");
            yield return Case("A newer version past the size limit", newer + new string(' ', 140000), ShipFault.Newer, "Mochi");
            yield return Case("A version in other digits", good.Replace("\"Version\":2", "\"Version\":\u0663"), ShipFault.Damaged, "Mochi");
            yield return Case("Line breaks in a good name", good.Replace("\"Mochi\"", "\"Mo\\n\\tchi\""), ShipFault.None, "Mo  chi");
            yield return Case("Line breaks in a damaged name", good.Replace("\"Mochi\"", "\"Mo\\r\\u2028chi\"")[..^9], ShipFault.Damaged, "Mo  chi");
            yield return Case("An unknown part", good.Replace("hold.standard", "hold.gone"), ShipFault.UnknownPart, "Mochi");
            yield return Case("Too large", good + new string(' ', 140000), ShipFault.Damaged, "Mochi");
            yield return Case("Cut short", good[..(good.Length / 2)], ShipFault.Damaged, "Mochi");
            yield return Case("A name with quotes", good.Replace("\"Mochi\"", "\"The \\\"M\\\" \\u5927\"")[..^9], ShipFault.Damaged, "The \"M\" 大");
            yield return Case("A name cut short", "{\"Version\":2,\"Name\":\"Moc", ShipFault.Damaged, null);
            yield return Case("A name past any the game saves", good.Replace("\"Mochi\"", $"\"{new string('M', 5000)}\""), ShipFault.Damaged, null);
            yield return Case("An empty name", good.Replace("\"Mochi\"", "\" \""), ShipFault.Damaged, null);
            yield return Case("No ship at all", "not a design", ShipFault.Damaged, null);
            yield return Case("Empty", "", ShipFault.Damaged, null);
            yield return Case("Null", "null", ShipFault.Damaged, null);
        }

        [TestCaseSource(nameof(Files))]
        public void AFileSaysWhyItDoesNotOpen(string content, int fault, string name)
        {
            File.WriteAllText(_path, content);
            var file = Find();
            Assert.AreEqual((ShipFault)fault, file.Fault);
            Assert.AreEqual(name, file.Name);
            Assert.AreEqual(File.GetLastWriteTime(_path), file.Saved);
            Assert.IsTrue(file.Deletable, "The player's design can be deleted");
            Assert.AreEqual((ShipFault)fault == ShipFault.None,
                ShipBlueprintFile.TryLoad(_path, ShipBlueprintTests.Catalog(), out _, out _), "The list and Open agree");
        }

        // The parser gets no say in whether the list appears.
        [Test]
        public void WhateverGoesWrongWithAFileItIsListed()
        {
            File.WriteAllText(_path, JsonUtility.ToJson(ShipBlueprintTests.Mochi()));
            // Without a catalog, looking up a part throws. That says nothing about the ship, so it is not offered to the bin.
            var file = ShipFile.Find(_path, null);
            Assert.AreEqual((ShipFault.Busy, false), (file.Fault, file.Deletable));
            Assert.IsFalse(ShipBlueprintFile.TryLoad(_path, null, out var ship, out var error), "Opening and saving are told");
            Assert.IsNull(ship);
            Assert.IsNotEmpty(error);
        }

        // As many brackets as a file that is not too large can hold.
        [Test]
        public void DeeplyNestedFilesAreDamagedAndQuick()
        {
            const string TooDeep = "The blueprint is nested too deeply.";
            const string NoJson = "The blueprint is no JSON.";
            var deep = new string('[', 60000);
            foreach (var (content, reason) in new[]
                     {
                         (deep, TooDeep), ("{\"Version\":2,\"Name\":\"Deep\",\"Parts\":" + deep, TooDeep),
                         ("{\"Other\":" + deep + new string(']', 5000), TooDeep), (string.Concat(Enumerable.Repeat("{\"a\":", 12000)), TooDeep),
                         // A quote that opens no text must not hide them.
                         ("/*\"*/" + deep, NoJson), ("{\"Other\":/*\"*/" + deep, NoJson), ("'\"'" + deep, NoJson), ("{'\"':" + deep, NoJson)
                     })
            {
                File.WriteAllText(_path, content);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Assert.AreEqual(ShipFault.Damaged, Find().Fault);
                MachineTime.Under(500, clock.Elapsed.TotalMilliseconds, content[..4]);
                ShipBlueprintFile.TryLoad(_path, ShipBlueprintTests.Catalog(), out _, out var error);
                Assert.AreEqual(reason, error, content[..4]);
            }
        }

        [Test]
        public void NothingSavedIsNothingToList()
        {
            Assert.IsNull(ShipFile.Find(Path.Combine(_folder, "none", "draft.json"), ShipBlueprintTests.Catalog()), "No folder yet");
            File.WriteAllText(_path + ".tmp", "damaged");
            Assert.IsNull(Find());
        }

        [Test]
        public void DeletingTakesOnlyTheFileThePlayerSaw()
        {
            File.WriteAllText(_path, "damaged");
            var seen = Find();
            var library = new DesignLibrary(_folder, ShipBlueprintTests.Catalog());
            Assert.AreEqual(DesignFault.None, library.Delete(seen).Fault);
            Assert.IsEmpty(Directory.GetFiles(_folder));

            // Something else put a good ship there since.
            var good = JsonUtility.ToJson(ShipBlueprintTests.Mochi());
            File.WriteAllText(_path, good);
            Assert.AreEqual(DesignFault.Changed, library.Delete(seen).Fault);
            Assert.AreEqual(good, File.ReadAllText(_path));
            // The good one goes when asked for itself, along with any interrupted save beside it.
            File.WriteAllText(_path + ".tmp", good);
            Assert.AreEqual(DesignFault.None, library.Delete(Find()).Fault);
            Assert.IsEmpty(Directory.GetFiles(_folder));

            // Another broken file in the place of the one that was seen.
            File.WriteAllText(_path, "damaged");
            seen = Find();
            File.SetLastWriteTime(_path, seen.Saved.AddMinutes(1));
            Assert.AreEqual(DesignFault.Changed, library.Delete(seen).Fault);
            Assert.IsTrue(File.Exists(_path));
        }

        // Elsewhere an open file can still be read or deleted.
        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void AFileInUseIsNotCalledDamagedAndStays()
        {
            var library = new DesignLibrary(_folder, ShipBlueprintTests.Catalog());
            File.WriteAllText(_path, "damaged");
            var seen = Find();
            using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var file = Find();
                Assert.AreEqual(ShipFault.Busy, file.Fault);
                Assert.IsNull(file.Name);
                Assert.IsFalse(file.Deletable);
                Assert.AreEqual(DesignFault.Busy, library.Delete(seen).Fault);
            }
            Assert.IsTrue(File.Exists(_path));
            using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.AreEqual(DesignFault.WriteFailed, library.Delete(seen).Fault);
            }
            Assert.IsTrue(File.Exists(_path));
        }

        // The enum is internal, so a public test takes its number.
        private static TestCaseData Case(string name, string content, ShipFault fault, string ship)
        {
            return new TestCaseData(content, (int)fault, ship).SetName(name);
        }

        private ShipFile Find()
        {
            return ShipFile.Find(_path, ShipBlueprintTests.Catalog());
        }
    }
}
