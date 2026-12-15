using System.IO;

namespace IconShapes
{
    internal static class StarterContent
    {
        public static int Install(LibraryStore library)
        {
            var original = library.InstallStarter(1, () => OpenPackage("IconShapes.StarterLibrary.zip"));
            var curated = library.InstallStarter(2, () => OpenPackage("IconShapes.CuratedLibrary.zip"));
            var expanded = library.InstallStarter(3, () => OpenPackage("IconShapes.ScienceLibrary.zip"));
            return original + curated + expanded;
        }

        private static Stream OpenPackage(string name)
        {
            return typeof(StarterContent).Assembly.GetManifestResourceStream(name)
                ?? throw new IOException("安装包中缺少内置素材库。");
        }
    }
}
