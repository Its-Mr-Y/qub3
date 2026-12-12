using UnityEditor;

namespace Qub3.UnityClient.Editor
{
    // Keep the existing art/build pipeline intact, but gate soundtrack-enabled builds on real media imports.
    public static class SoundtrackBuild
    {
        [MenuItem("QUB3/Build Linux with original soundtrack")]
        public static void Linux()
        {
            AudioImport.Validate();
            Build.Linux();
        }

        [MenuItem("QUB3/Build Windows with original soundtrack")]
        public static void Windows()
        {
            AudioImport.Validate();
            Build.Windows();
        }

        [MenuItem("QUB3/Build macOS with original soundtrack")]
        public static void Mac()
        {
            AudioImport.Validate();
            Build.Mac();
        }
    }
}
