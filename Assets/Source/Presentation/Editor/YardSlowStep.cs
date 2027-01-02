using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SpaceJunkyard.Presentation.Editor
{
    // A bake survives one slow step. It is written beside the saved tiles before the bake goes on, so a bake that is started
    // again does not get another one.
    internal sealed class YardSlowStep
    {
        private const string FileName = "slow step.txt";
        private readonly string _file;

        internal bool Used => File.Exists(_file);
        // How large the step was. 0 if the file is damaged; the exception is used all the same.
        internal int Units => int.TryParse(File.ReadLines(_file).FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var units) ? units : 0;

        internal YardSlowStep(string root, string source) => _file = Path.Combine(root, YardTileCheckpoint.FolderName, source, FileName);

        internal void Use(int units, string report)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            using var file = new FileStream(_file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(Encoding.UTF8.GetBytes(units.ToString(CultureInfo.InvariantCulture) + '\n' + report + '\n'));
            file.Flush(true);
        }

        internal void Clear()
        {
            if (Used)
            {
                File.Delete(_file);
            }
        }
    }
}
