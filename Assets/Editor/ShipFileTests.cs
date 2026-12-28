using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
{
    public class ShipFileTests
    {
        private string _folder;
        private string _path;

        [SetUp]
        public void CreateFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "sj-files-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _path = Path.Combine(_folder, "draft.json");
        }

        [TearDown]
        public void DeleteFolder()
        {
            Directory.Delete(_folder, true);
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
            var file = List().Single();
            Assert.AreEqual((ShipFault)fault, file.Fault);
            Assert.AreEqual(name, file.Name);
            Assert.AreEqual(File.GetLastWriteTime(_path), file.Saved);
            Assert.IsFalse(file.Kept);
            Assert.AreEqual((ShipFault)fault != ShipFault.None, file.Deletable, "The only good save is not offered to the bin");
            Assert.AreEqual((ShipFault)fault == ShipFault.None,
                ShipBlueprintFile.TryLoad(_path, ShipBlueprintTests.Catalog(), out _, out _), "The list and Open agree");
        }

        // The parser gets no say in whether the list appears.
        [Test]
        public void WhateverGoesWrongWithAFileItIsListed()
        {
            File.WriteAllText(_path, JsonUtility.ToJson(ShipBlueprintTests.Mochi()));
            File.WriteAllText(Copy(1), "damaged");
            // Without a catalog, looking up a part throws. That says nothing about the ship, so it is not offered to the bin.
            var files = ShipFile.List(_path, null);
            CollectionAssert.AreEqual(new[] { ShipFault.Busy, ShipFault.Damaged }, files.Select(file => file.Fault));
            Assert.IsFalse(files[0].Deletable);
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
                Assert.AreEqual(ShipFault.Damaged, List().Single().Fault);
                MachineTime.Under(500, clock.Elapsed.TotalMilliseconds, content[..4]);
                ShipBlueprintFile.TryLoad(_path, ShipBlueprintTests.Catalog(), out _, out var error);
                Assert.AreEqual(reason, error, content[..4]);
            }
        }

        [Test]
        public void CopiesFollowTheSaveInTheOrderTheyWereKept()
        {
            Assert.IsEmpty(ShipFile.List(Path.Combine(_folder, "none", "draft.json"), ShipBlueprintTests.Catalog()), "No folder yet");
            foreach (var number in new[] { 10, 2, 1 })
            {
                File.WriteAllText(Copy(number), "damaged");
            }
            File.WriteAllText(_path + ".tmp", "damaged");
            File.WriteAllText(Path.Combine(_folder, "other.unreadable-1.json"), "damaged");
            CollectionAssert.AreEqual(new[] { Copy(1), Copy(2), Copy(10) }, List().Select(file => file.Path));
            File.WriteAllText(_path, "damaged");
            CollectionAssert.AreEqual(new[] { _path, Copy(1), Copy(2), Copy(10) }, List().Select(file => file.Path));
            CollectionAssert.AreEqual(new[] { false, true, true, true }, List().Select(file => file.Kept));
        }

        [Test]
        public void ACopyThatReadsAgainIsAGoodShipThatCanGo()
        {
            File.WriteAllText(Copy(1), JsonUtility.ToJson(ShipBlueprintTests.Mochi()));
            var file = List().Single();
            Assert.AreEqual(ShipFault.None, file.Fault);
            Assert.IsTrue(file.Deletable);
            Assert.IsTrue(file.TryDelete(ShipBlueprintTests.Catalog(), out var error), error);
            Assert.IsEmpty(Directory.GetFiles(_folder));
        }

        [Test]
        public void DeletingTakesOnlyTheFileThePlayerSaw()
        {
            File.WriteAllText(_path, "damaged");
            File.WriteAllText(Copy(1), "damaged");
            var (draft, copy) = (List()[0], List()[1]);
            Assert.IsTrue(copy.TryDelete(ShipBlueprintTests.Catalog(), out var error), error);
            CollectionAssert.AreEqual(new[] { _path }, Directory.GetFiles(_folder));

            // Something else put a good ship there since.
            var good = JsonUtility.ToJson(ShipBlueprintTests.Mochi());
            File.WriteAllText(_path, good);
            Assert.IsTrue(draft.TryDelete(ShipBlueprintTests.Catalog(), out error), error);
            Assert.AreEqual(good, File.ReadAllText(_path));
            // Nor does the good one go when asked for itself.
            Assert.IsTrue(List()[0].TryDelete(ShipBlueprintTests.Catalog(), out error), error);
            Assert.AreEqual(good, File.ReadAllText(_path));

            // Another broken file in the place of the one that was seen.
            File.WriteAllText(_path, "damaged");
            draft = List()[0];
            File.SetLastWriteTime(_path, draft.Saved.AddMinutes(1));
            Assert.IsTrue(draft.TryDelete(ShipBlueprintTests.Catalog(), out error), error);
            Assert.IsTrue(File.Exists(_path));
        }

        // Elsewhere an open file can still be read or deleted.
        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void AFileInUseIsNotCalledDamagedAndStays()
        {
            File.WriteAllText(Copy(1), "damaged");
            var seen = List().Single();
            using (new FileStream(Copy(1), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var file = List().Single();
                Assert.AreEqual(ShipFault.Busy, file.Fault);
                Assert.IsNull(file.Name);
                Assert.IsFalse(file.Deletable);
                Assert.IsTrue(seen.TryDelete(ShipBlueprintTests.Catalog(), out _), "Not what was seen any more");
            }
            Assert.IsTrue(File.Exists(Copy(1)));
            using (new FileStream(Copy(1), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.IsFalse(seen.TryDelete(ShipBlueprintTests.Catalog(), out var error));
                Assert.IsNotEmpty(error);
            }
            Assert.IsTrue(File.Exists(Copy(1)));
        }

        // The enum is internal, so a public test takes its number.
        private static TestCaseData Case(string name, string content, ShipFault fault, string ship)
        {
            return new TestCaseData(content, (int)fault, ship).SetName(name);
        }

        private List<ShipFile> List()
        {
            return ShipFile.List(_path, ShipBlueprintTests.Catalog());
        }

        private string Copy(int number)
        {
            return Path.Combine(_folder, $"draft.unreadable-{number}.json");
        }
    }
}
