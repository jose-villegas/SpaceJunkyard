#if UNITY_ANDROID
using System.IO;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace SpaceJunkyard.Presentation.Editor
{
    // A development reinstall should measure a first start without Android restoring the previous install's data.
    internal sealed class DevelopmentBackup : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
    {
        private const string LauncherManifest = "../launcher/src/main/AndroidManifest.xml";
        private const string ApplicationElement = "application";
        private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
        private const string AllowBackupAttribute = "allowBackup";
        private const string Disabled = "false";

        private static bool _developmentAndroid;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            _developmentAndroid = report.summary.platform == BuildTarget.Android &&
                (report.summary.options & BuildOptions.Development) != 0;
        }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (!_developmentAndroid)
            {
                return;
            }

            // The application manifest takes precedence over the Unity library and the plugins.
            var manifest = Path.Combine(path, LauncherManifest);
            var document = XDocument.Load(manifest, LoadOptions.PreserveWhitespace);
            var application = document.Root?.Element(ApplicationElement) ??
                throw new BuildFailedException("The generated Android launcher manifest has no application.");
            XNamespace android = AndroidNamespace;
            application.SetAttributeValue(android + AllowBackupAttribute, Disabled);
            document.Save(manifest, SaveOptions.DisableFormatting);
        }
    }
}
#endif
