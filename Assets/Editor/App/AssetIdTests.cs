using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SpaceJunkyard.Tests.App
{
    // Unity ignores a file whose id it cannot read, and gives one of two files with the same id another.
    public class AssetIdTests
    {
        private const string Label = "guid: ";

        [Test]
        public void EveryAssetHasAnIdOfItsOwn()
        {
            // Opening the files is what takes the time, so many are read at once.
            var assets = Directory.GetFiles("Assets", "*.meta", SearchOption.AllDirectories)
                .AsParallel().AsOrdered().Select(path => (Path: path, Id: IdIn(path))).ToArray();
            Assert.IsNotEmpty(assets);
            var unreadable = assets.Where(asset => !Regex.IsMatch(asset.Id, @"\A[0-9a-f]{32}\z"));
            var shared = assets.GroupBy(asset => asset.Id).Where(same => same.Count() > 1).SelectMany(same => same);
            CollectionAssert.IsEmpty(unreadable.Concat(shared));
        }

        private static string IdIn(string path)
        {
            var line = File.ReadLines(path).FirstOrDefault(text => text.StartsWith(Label, StringComparison.Ordinal));
            return line?.Substring(Label.Length) ?? "";
        }
    }
}
